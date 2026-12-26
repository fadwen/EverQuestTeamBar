internal sealed partial class FloatingWorkspace
{
    private sealed class SequenceRun(ScheduledTapSequence plan, bool spellChannel = false, bool spellRequest = false,
        Func<bool>? sourceValid = null)
    {
        internal readonly ScheduledTapSequence Plan = plan;
        internal readonly bool SpellChannel = spellChannel, SpellRequest = spellRequest;
        internal readonly Func<bool>? SourceValid = sourceValid;
        internal Func<TeamBar.SpellSendCheck>? BeforeSend;
        internal TeamBar.AbilityCommandGuard? Command;
        // Single-step callers (group commands and the inventory test) wait
        // for release acknowledgement, not just acceptance by the controller.
        internal TaskCompletionSource<bool>? StepCompletion;
        internal string? Rejection;
        internal bool KeyboardRepeat, KeyboardShortcut;
        internal string? ButtonKey;
        internal long? QueueDeadline;
        // Fallback until the first deliberate EQ interaction in a fresh session.
        internal DetectedClient? StartingCharacter;
        internal readonly Dictionary<int, TargetCapture> Targets = [];
        internal readonly Dictionary<int, TeamBar.MemberTarget> Selecting = [];
        internal readonly Dictionary<int, TeamBar.MemberTarget> Confirmed = [];
        // Recipients without a usable target, with their unusable readings in a row.
        internal readonly Dictionary<int, int> Waiting = [];
        internal readonly Dictionary<int, (long Expires, long Window)> InputWait = [];
        internal int DeliveryRetries;
        internal TeamBar.SpellTargetKind? SpellTarget;
        internal readonly Dictionary<int, AssistGoal> Assisted = [];
        private AssistWait? assistWait;
        internal AssistWait? WaitingForAssist
        {
            get => assistWait;
            set { assistWait = value; Plan.AwaitingAssist = value?.Assist.Leader.ProcessId; }
        }
    }
    private readonly List<SequenceRun> sequenceRuns = [];
    private SequenceRun activeRun = new(new());
    private SequenceRun? repeatRun;
    private ScheduledTapSequence remainingTaps
    {
        get => activeRun.Plan;
        set { ClearSequences(); activeRun = new(value); sequenceRuns.Add(activeRun); }
    }
    // Native cancellation acceptance is separate from confirmation that keys
    // have been released. This survives clearing the remaining managed steps.
    private bool tapInFlight;
    private int groupReservations;
    private long priorityRevision, inputRevision;
    private bool sequenceReadPending;
    private long nextSequenceCheck;
    private Dictionary<int, TargetCapture> originalSequenceTargets => activeRun.Targets;
    private bool sequenceRecipientsSkipped;
    private string? lastSequenceStopStatus, lastRepeatCancellationStatus;
    private string? repeatingActionKey;
    private long pressedAt;
    private bool heldRepeatStarted, pressedInside;
    private long repeatSourceWindow;
    private Func<bool>? repeatSourceValid;
    private bool HasReservedSteps => sequenceRuns.Any(r => r.Plan.HasReservations);
    private bool CanStartSequence(bool repeat, string? key = null) => !inventoryTestPending && !TeamBar.EqUiInputPause.Active &&
        (!busy || sequenceRuns.Count is > 0 and < 9 && (!repeat || repeatRun == null && groupReservations > 0) &&
            (key == null || !sequenceRuns.Any(r => r != repeatRun && r.ButtonKey == key && (r.Plan.InFlight || r.Plan.Count > 0))));

    // Do not let an older click land on a page that failed to restore.
    // A new click always starts with a new lookup, even for the same button.
    private void DiscardQueuedButtons(int pid)
    {
        foreach (var run in sequenceRuns)
            if (run.QueueDeadline != null && run.Plan.Unstarted.Contains(pid))
            {
                run.Plan.Stop(pid);
                Write("button_queue_skipped", new { pid, reason = "page_unconfirmed" });
            }
    }

    private void EndBlockedAction(SequenceRun run, int pid, long now, bool skipCycle = false)
    {
        if (run.Plan.TryFinishPages(pid, now, stopAfter: !skipCycle))
        {
            run.InputWait.Remove(pid);
            Write("hotbar_cleanup_requested", new { pid, skipCycle });
            return;
        }
        if (run.Plan.ActivePages.Contains(pid)) DiscardQueuedButtons(pid);
        if (skipCycle) run.Plan.SkipCycle(pid, now);
        else run.Plan.Stop(pid, now);
    }

    private void AssignButtonTurns(long now)
    {
        // Finish a page change or a text step already in progress first.
        // Otherwise manual buttons take turns in arrival order
        // per client, even if a later request is a keyboard shortcut.
        var occupied = new HashSet<int>();
        if (repeatRun != null) occupied.UnionWith(repeatRun.Plan.ReservedRecipients);
        foreach (var run in sequenceRuns)
        {
            if (run == repeatRun || run.StepCompletion != null) continue;
            if (run.QueueDeadline is long limit && now >= limit)
            {
                foreach (int pid in run.Plan.Unstarted)
                {
                    run.Plan.Stop(pid);
                    lastSequenceStopStatus = "Queued button expired · click again when ready";
                    Write("button_queue_skipped", new { pid, reason = "expired" });
                }
                run.QueueDeadline = null;
            }
            run.Plan.AssignTurns(occupied, groupReservations > 0);
        }
        repeatRun?.Plan.AssignTurns(occupied, groupReservations > 0);
    }
    private void ClearSequences()
    {
        foreach (var run in sequenceRuns)
        {
            run.StepCompletion?.TrySetResult(false);
            run.Plan.Clear();
        }
        activeRun.Plan.Clear(); sequenceRuns.Clear(); repeatRun = null;
        repeatingActionKey = null; repeatSourceWindow = 0; repeatSourceValid = null;
    }
    internal Func<RepeatInterval, int>? ChooseRepeatDelay = null;
    internal Func<DetectedClient, bool, TargetCapture> ReadActionTarget = (client, classifyPets) => classifyPets
        ? TargetDecoder.CaptureForActions(client.ProcessId, client.StartedUtcTicks, MemoryFeature.SpellBarData)
        : TargetDecoder.Capture(client.ProcessId, client.StartedUtcTicks, MemoryFeature.SpellBarData);

    private void BeginTapSequence(RoutedTap[] taps, bool spellChannel = false, string? actionKey = null, bool repeat = false,
        long sourceWindow = 0, Func<bool>? sourceValid = null, TargetCapture? initialTarget = null,
        TaskCompletionSource<bool>? stepCompletion = null, Func<TeamBar.SpellSendCheck>? beforeSend = null, bool keyboardRepeat = false,
        bool keyboardShortcut = false, TeamBar.SpellTargetKind? spellTarget = null, TeamBar.AbilityCommandGuard? command = null)
    {
        // Saving an interval never starts repetition. Only this explicit long
        // click opts in, including for old buttons with no saved interval.
        var interval = repeat ? taps[0].RepeatInterval ?? ActionSequenceSettings.DefaultRepeatInterval : null;
        if (repeat && actionKey is null) throw new InvalidOperationException("A repeating button needs an action identity.");
        var run = new SequenceRun(new(taps.Select(t => t with { RepeatInterval = interval }).ToArray(), ChooseRepeatDelay),
            spellChannel, sourceWindow != 0, sourceValid) { StepCompletion = stepCompletion, BeforeSend = beforeSend, KeyboardRepeat = keyboardRepeat, KeyboardShortcut = keyboardShortcut, SpellTarget = spellTarget };
        run.ButtonKey = actionKey;
        run.Command = command;
        if (keyboardShortcut || stepCompletion != null) priorityRevision++;
        if (!repeat && stepCompletion == null && (sequenceRuns.Count > 0 || groupReservations > 0))
        {
            run.QueueDeadline = TapClock() + 10000;
            Write("button_queued", new { actionKey, keyboardShortcut, groupReservations, clients = run.Plan.Unstarted.ToArray() });
        }
        if (sequenceRuns.Count == 0)
        { activeRun = run; sequenceRecipientsSkipped = false; lastSequenceStopStatus = lastRepeatCancellationStatus = null; }
        sequenceRuns.Add(run);
        if (repeat)
        {
            repeatRun = run; repeatingActionKey = actionKey;
            // Capture the player before dispatching even the first repeat key.
            long foreground = TeamBar.GameViewWindows.InputRoot(ReadInputForeground());
            run.StartingCharacter = current.FirstOrDefault(c => c.Window == foreground && !c.UserAssigned && c.ClientChannel == "Live");
            repeatSourceWindow = sourceWindow; repeatSourceValid = sourceValid;
        }
        nextSequenceCheck = 0;
        if (initialTarget is not null) run.Targets.Add(initialTarget.ProcessId, initialTarget);
        SendNextTap();
        Invalidate();
    }

    private string RepeatStatus => repeatRun is { Plan.HasSuspendedRecipients: true } paused && !paused.Plan.ActiveRecipients.Any()
        ? "Repeating · waiting for a character to reconnect"
        : repeatRun is { Waiting.Count: > 0 } run
        && run.Plan.ActiveRecipients.All(t => run.Waiting.ContainsKey(t.ProcessId) && !run.Plan.Selecting(t.ProcessId))
        ? "Repeating · waiting for a matching target" : "Repeating · click the button to stop";
    private string SequenceStatus => repeatingActionKey is not null ? RepeatStatus : "Sequence paused…";
    private static string ActionKey(Surface surface, int action) => surface.Condition is not null || surface.Group is not null
        ? RepeatActionKeys.Saved(surface.Actions[action].Id) : RepeatActionKeys.Team(surface.Actions[action].Id);
    private bool IsRepeating(Surface surface, int action) => IsRepeatKey(ActionKey(surface, action));
    private bool IsRepeatKey(string key) => repeatingActionKey == key || assistRepeat?.Key == key;
    private bool StopRepeating(string actionKey, string reasonCode = "user_stop")
    {
        if (assistRepeat?.Key == actionKey) { StopAssistRepeat(reasonCode); return true; }
        if (repeatingActionKey != actionKey) return false;
        Write("repeat_stopped", new { id = sequence, actionKey, reasonCode, pendingNativeRelease = tapInFlight });
        if (repeatRun is { } run)
        {
            // Discard future steps while allowing an already-sent tap to release.
            // Its acknowledgement must not cancel unrelated manual actions.
            run.Plan.StopAll();
            if (!run.Plan.InFlight) sequenceRuns.Remove(run);
            repeatRun = null;
            repeatingActionKey = null; repeatSourceWindow = 0; repeatSourceValid = null;
            if (sequenceRuns.Count == 0 && !tapInFlight) FinishTapSequence();
        }
        else CancelPendingInput("Repeating button stopped by click");
        status = "Repeat stopped"; Invalidate(); return true;
    }
    internal void StopRepeatForReconfiguration()
    {
        StopAssistRepeat("configuration_changed");
        if (repeatingActionKey is not null) CancelPendingInput("Button configuration or connected characters changed", "configuration_changed");
    }

    private void RemoveFinishedRuns(IEnumerable<SequenceRun> runs)
    {
        foreach (var run in runs)
        {
            if (run.Plan.Count != 0 || run.Plan.InFlight || run.Plan.HasSuspendedRecipients || !sequenceRuns.Remove(run)) continue;
            if (run != repeatRun) continue;
            repeatRun = null; repeatingActionKey = null; repeatSourceWindow = 0; repeatSourceValid = null;
            Invalidate();
        }
    }

    // Preserve the timing and target guards of unrelated recipients. A key
    // already sent must still drain through the normal release acknowledgement.
    // Only an explicitly repeating action can rejoin, never an interrupted one-shot.
    private void StopUnavailableRecipients()
    {
        if (assistRepeat is { } assist && !IsAvailable(assist.Leader.ProcessId))
            StopAssistRepeat("leader_unavailable");
        if (sequenceRuns.Count == 0) return;
        bool changed = false;
        foreach (var run in sequenceRuns)
        {
            var recipients = run.Plan.ActiveRecipients.ToArray();
            if (recipients.All(t => IsAvailable(t.ProcessId))) continue;
            // Group handshakes and the inventory test expect one atomic result.
            run.StepCompletion?.TrySetResult(false);
            foreach (var tap in recipients)
            {
                if (run.StepCompletion is null && IsAvailable(tap.ProcessId)) continue;
                bool suspend = run == repeatRun && run.StepCompletion is null;
                if (suspend) run.Plan.Suspend(tap.ProcessId, TapClock());
                else run.Plan.Stop(tap.ProcessId, TapClock());
                // A returned character must reconfirm any group selection. Keep
                // the original target baseline for Stop on target change.
                run.Selecting.Remove(tap.ProcessId);
                run.Confirmed.Remove(tap.ProcessId);
                run.Waiting.Remove(tap.ProcessId);
                run.Assisted.Remove(tap.ProcessId);
                if (run.WaitingForAssist?.Assist.Leader.ProcessId == tap.ProcessId) run.WaitingForAssist = null;
                Write(suspend ? "sequence_recipient_suspended" : "sequence_recipient_stopped",
                    new { tap.ProcessId, reasonCode = "RecipientUnavailable", repeating = suspend, pendingNativeRelease = run.Plan.InFlight });
            }
            changed = sequenceRecipientsSkipped = true;
        }
        if (!changed) return;
        priorityRevision++; // Discard an outstanding target read for the old roster.
        RemoveFinishedRuns(sequenceRuns.ToArray());
        if (sequenceRuns.Count == 0 && !tapInFlight) FinishTapSequence();
    }

    private void SendNextTap()
    {
        _ = AdvanceSequence();
    }

    internal Func<DetectedClient, RoutedTap, string?> CheckButtonInput =
        (client, tap) => TeamBar.TeamBarApplication.Current?.ButtonInputBlock(client, tap, restoringPage: tap.ReturnPageKey != null);

    // Group steps have their own observation and acknowledgement contract.
    // For ordinary runs, partition before TakeReady advances the recipients.
    private void HoldConflictingInputs(SequenceRun run, long due, Dictionary<int, RoutedTap>? selections)
    {
        if (run.StepCompletion != null) return;
        foreach (var step in run.Plan.Due(due).ToArray())
        {
            int pid = step.ProcessId;
            var client = current.SingleOrDefault(c => c.ProcessId == pid);
            var tap = selections?.GetValueOrDefault(pid) ?? step;
            string? conflict = client == null ? "recipient unavailable" : CheckButtonInput(client, tap);
            if (step.ReturnPageKey != null)
            {
                long foreground = TeamBar.GameViewWindows.InputRoot(ReadInputForeground());
                if (client == null || !TeamBar.TeamBarApplication.GroupFocusAllowed(foreground, client, current, true))
                    conflict = "EQ focus unavailable";
                if (TapClock() - due >= 400) conflict = "page reading expired";
                if (run.InputWait.TryGetValue(pid, out var pendingReturn) && TapClock() >= pendingReturn.Expires)
                    conflict ??= "input wait expired";
                if (conflict != null) WaitForPageReturn(run, pid, conflict, TapClock());
                else run.InputWait.Remove(pid);
                continue;
            }
            bool waiting = run.InputWait.TryGetValue(pid, out var wait);
            if (!waiting && conflict == null) continue;
            if (run != repeatRun && waiting && (due >= wait.Expires || wait.Window != ReadInputForeground()))
            {
                EndBlockedAction(run, pid, due);
                run.Selecting.Remove(pid);
                run.InputWait.Remove(pid);
                sequenceRecipientsSkipped = true;
                lastSequenceStopStatus = $"{step.Label} · input changed or still busy. Click again when ready.";
                Write("sequence_input_skipped", new { pid, reason = "expired_or_focus_changed" });
                continue;
            }
            if (conflict == null) { run.InputWait.Remove(pid); continue; }
            if (!waiting)
            {
                run.InputWait[pid] = (due + 1000, ReadInputForeground());
                Write("sequence_input_wait", new { pid, reason = conflict });
            }
            if (step.TargetMember != null) run.Selecting.Remove(pid);
            run.Plan.WaitForInput(pid, due);
        }
    }

    private async Task AdvanceSequence()
    {
        if (sequenceReadPending || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return;
        // A group reservation covers the whole select / confirm / command
        // operation, including the gaps between native acknowledgements.
        long revision = priorityRevision;
        var runs = groupReservations > 0
            ? sequenceRuns.Where(r => r.StepCompletion != null || r.Plan.HasReservations).ToArray()
            : sequenceRuns.ToArray();
        if (runs.Length == 0 && groupReservations > 0) return;
        bool readingBeforeRelease = tapInFlight;
        sequenceReadPending = true;
        try
        {
            if (groupReservations == 0 && repeatingActionKey is not null && repeatSourceValid is not null && !repeatSourceValid())
            { CancelPendingInput("Repeating button configuration changed", "settings_changed"); return; }
            // Decide participation before the target reads. If a repeat deadline
            // passes while a read is pending, the next poll checks the new cycle.
            long cycleCheck = TapClock();
            if (!readingBeforeRelease && repeatRun is { } repeat && runs.Contains(repeat) && repeat.Plan.HasSuspendedRecipients)
                foreach (int pid in repeat.Plan.RejoinAvailable(cycleCheck, IsAvailable))
                    Write("sequence_recipient_rejoined", new { ProcessId = pid, inputReplayed = false });
            AssignButtonTurns(cycleCheck);
            if (!tapInFlight && runs.Any(r => r.KeyboardShortcut && r.Plan.NextReadyAt <= cycleCheck))
                runs = runs.Where(r => r.KeyboardShortcut).ToArray();
            var guarded = runs.SelectMany(run => run.Plan.ActiveRecipients.Where(a => ActionSequenceTargetGuard.Required(a) &&
                !run.Plan.Restoring(a.ProcessId) &&
                (!run.Plan.Selecting(a.ProcessId) ||
                    // Keep monitoring during a pause or repeat wait. Suspend the old
                    // baseline only for the actual switch to a new group member.
                    (run.Targets.ContainsKey(a.ProcessId) && !run.Selecting.ContainsKey(a.ProcessId))))
                .Select(action => (Run: run, Action: action))).ToArray();
            if (guarded.Length > 0)
            {
                // Read off the UI thread, with one worker at a time. Never reuse a
                // displayed overlay snapshot to authorize a later game action.
                var recipients = guarded.Select(item => (item.Run, item.Action,
                    Client: current.SingleOrDefault(c => c.ProcessId == item.Action.ProcessId))).ToArray();
                var readings = await Task.Run(() => recipients.Select(recipient =>
                {
                    TargetCapture? capture = null;
                    string? readError = null;
                    long started = System.Diagnostics.Stopwatch.GetTimestamp();
                    try
                    {
                        if (recipient.Client is not null && TeamBar.GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
                            capture = ReadActionTarget(recipient.Client, recipient.Action.TargetRequirement != TargetRequirement.Any);
                    }
                    catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
                        or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
                    {
                        // Record a bounded category, not exception text that may
                        // contain paths, target names or other captured content.
                        readError = error switch
                        {
                            InvalidDataException => "invalid_data", UnauthorizedAccessException => "access_denied",
                            IOException => "io", ArgumentException => "argument",
                            System.ComponentModel.Win32Exception => "win32", _ => "invalid_state"
                        };
                    }
                    return (recipient.Run, recipient.Action, recipient.Client, Capture: capture, ReadError: readError,
                        ReadMilliseconds: Math.Min(60000, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds));
                }).ToArray());
                if (revision != priorityRevision || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return;
                foreach (var reading in readings)
                {
                    if (!sequenceRuns.Contains(reading.Run)) continue;
                    var now = DateTimeOffset.UtcNow;
                    var failure = !TeamBar.GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) ? ActionTargetFailure.ReadingDisabled
                        : reading.Client is null ? ActionTargetFailure.RecipientUnavailable
                        : reading.Capture is null ? ActionTargetFailure.ReadFailed
                        : ActionSequenceTargetGuard.Failure(reading.Client, reading.Action, reading.Capture,
                            reading.Run.Targets.GetValueOrDefault(reading.Action.ProcessId), now);
                    if (reading.Run == repeatRun && reading.Action.StopOnTargetChange &&
                        HandleAssistTarget(reading.Run, reading.Action.ProcessId, reading.Client, reading.Capture, ref failure))
                        continue;
                    int failedReads = ActionSequenceTargetGuard.Unreadable(failure) ? reading.Run.Waiting.GetValueOrDefault(reading.Action.ProcessId) + 1 : 0;
                    if (reading.Run == repeatRun && ActionSequenceTargetGuard.CanWait(reading.Action, failure, failedReads))
                    {
                        if (!reading.Run.Waiting.ContainsKey(reading.Action.ProcessId))
                            Write("sequence_recipient_waiting", new { reading.Action.ProcessId, reasonCode = failure.ToString() });
                        reading.Run.Waiting[reading.Action.ProcessId] = failedReads;
                        continue;
                    }
                    reading.Run.Waiting.Remove(reading.Action.ProcessId);
                    if (failure != ActionTargetFailure.None)
                    {
                        EndBlockedAction(reading.Run, reading.Action.ProcessId, TapClock()); sequenceRecipientsSkipped = true;
                        string reason = ActionSequenceTargetGuard.Message(failure);
                        lastSequenceStopStatus = (reading.Run == repeatRun ? "Repeat stopped · " : "Sequence finished · ") + reason;
                        // A stopped recipient leaves ActiveRecipients, so there
                        // is at most one diagnostic per recipient in this run.
                        Write("sequence_recipient_stopped", new { reading.Action.ProcessId, reason, reasonCode = failure.ToString(),
                            reading.ReadError, reading.ReadMilliseconds, repeating = reading.Run == repeatRun,
                            pendingNativeRelease = tapInFlight, readingBeforeRelease,
                            snapshotAgeMilliseconds = reading.Capture is null ? (double?)null
                                : Math.Clamp((now - reading.Capture.ObservedAtUtc).TotalMilliseconds, -60000, 60000) });
                    }
                    else reading.Run.Targets.TryAdd(reading.Action.ProcessId, reading.Capture!);
                }
            }
            RemoveFinishedRuns(runs);
            nextSequenceCheck = TapClock() + 100;
            // A poll started before release may describe the target before the
            // previous action changed it. Only a fresh post-release read can
            // authorize another action; an older read can still stop one.
            if (tapInFlight || readingBeforeRelease) return;
            if (sequenceRuns.Count == 0) { FinishTapSequence(); return; }
            // Manual clicks have priority after the current native key release.
            // Paused runs keep their own deadlines and target baseline.
            var ready = runs.Where(sequenceRuns.Contains).Where(r => r.Plan.NextReadyAt <= (r == repeatRun ? cycleCheck : TapClock()))
                .OrderBy(r => r.StepCompletion != null ? 0 : r.KeyboardShortcut ? 1 : r == repeatRun ? 3 : 2).FirstOrDefault();
            if (ready is null) { status = SequenceStatus; return; }
            if (ready.SourceValid is not null && !ready.SourceValid())
            {
                if (ready.StepCompletion is { } completion)
                {
                    sequenceRuns.Remove(ready);
                    completion.TrySetResult(false);
                    if (sequenceRuns.Count == 0) FinishTapSequence();
                }
                else SkipStaleButton(ready, "Button configuration changed", "settings_changed");
                return;
            }
            activeRun = ready; pendingSpellTap = ready.SpellRequest;
            var plan = ready.Plan;
            long due = TapClock();
            // A due group-member selection replaces the current target, so it never waits for one.
            foreach (RoutedTap tap in plan.Due(due).Where(t => t.ReturnPageKey == null && t.TargetMember is null && ready.Waiting.ContainsKey(t.ProcessId)).ToArray())
                EndBlockedAction(ready, tap.ProcessId, due, skipCycle: true);
            if (plan.NextReadyAt > due) { status = SequenceStatus; return; }
            if (ready.Confirmed.Count > 0)
                foreach (var tap in plan.Due(due))
                    if (plan.StartingCycle(tap.ProcessId)) ready.Confirmed.Remove(tap.ProcessId);
            Dictionary<int,RoutedTap>? selections = null;
            var hotbars = plan.HotbarChecks(due).ToArray();
            if (hotbars.Length > 0)
            {
                selections = await PrepareHotbarSteps(ready, hotbars, due, revision);
                if (revision != priorityRevision || !sequenceRuns.Contains(ready) || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return;
                if (ready.SourceValid?.Invoke() == false)
                { SkipStaleButton(ready, "Hotbar button configuration changed", "settings_changed"); return; }
            }
            var targets = plan.Due(due).Where(t => t.ReturnPageKey == null &&
                (t.TargetMember is not null || ready.Confirmed.ContainsKey(t.ProcessId))).ToArray();
            if (targets.Length > 0)
            {
                var members = await PrepareMemberTargets(ready, targets, due, revision);
                if (selections == null) selections = members;
                else foreach (var pair in members) selections.Add(pair.Key, pair.Value);
                if (revision != priorityRevision || !sequenceRuns.Contains(ready) || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return;
                if (ready.SourceValid?.Invoke() == false)
                { SkipStaleButton(ready, "Group targeting unavailable or settings changed", "settings_changed"); return; }
            }
            var command = ready.Command;
            var commandStep = command is null ? null : plan.Due(due).SingleOrDefault();
            if (command != null && commandStep is null) return;
            // For generated commands recheck the binding and reuse timer at
            // both ends. The intervening keys only need the pinned chat guard.
            if (ready.BeforeSend is { } verify && (command is null || commandStep!.TextIndex == 1 ||
                commandStep.TextIndex == command.EnterIndex))
            {
                TeamBar.SpellSendCheck result;
                try { result = verify(); }
                catch (Exception e) when (TeamBar.GroupCommandRunner.ReadFailure(e)) { result = TeamBar.SpellSendCheck.Changed; }
                if (commandStep != null && result != TeamBar.SpellSendCheck.Allowed &&
                    (commandStep.TextIndex > 1 || result == TeamBar.SpellSendCheck.Changed))
                {
                    StopAbilityCommand(ready, commandStep.TextIndex > 1
                        ? TeamBar.AbilityCommandGuard.Message(TeamBar.AbilityCommandGuard.Result.Changed)
                        : "Ability or shortcut changed · wait for the dock to refresh");
                    return;
                }
                if (result == TeamBar.SpellSendCheck.Cooling)
                {
                    // No native tap or acknowledgement. Only this spell's current cycle is skipped.
                    if (commandStep != null) plan.SkipCycle(commandStep.ProcessId, due);
                    else plan.SkipCoolingSpell(due);
                    if (plan.Count == 0)
                    {
                        sequenceRuns.Remove(ready);
                        lastSequenceStopStatus = "Ability is on cooldown";
                        if (sequenceRuns.Count == 0) FinishTapSequence();
                    }
                    return;
                }
                if (result == TeamBar.SpellSendCheck.Changed)
                {
                    SkipStaleButton(ready, "Ability, shortcut or target changed · wait for the overlay to refresh", "mapping_changed");
                    return;
                }
            }
            HoldConflictingInputs(ready, due, selections);
            if (command != null)
            {
                if (!plan.Due(due).Any()) return;
                var guard = command.Check(commandStep!.TextIndex, TapClock());
                if (guard == TeamBar.AbilityCommandGuard.Result.Wait)
                {
                    plan.WaitForInput(commandStep.ProcessId, TapClock(), awaitingChat: true);
                    _ = WakeForChatRefresh(ready, commandStep, plan.NextReadyAt);
                    return;
                }
                if (guard != TeamBar.AbilityCommandGuard.Result.Allow)
                {
                    StopAbilityCommand(ready, TeamBar.AbilityCommandGuard.Message(guard));
                    return;
                }
            }
            var batch = plan.TakeReady(due, selections);
            if (batch.Any(t => t.Scan <= 0 || t.RequiresConfirmation || t.ButtonStep != null || t.GroupAction is not null))
                throw new InvalidOperationException("Unresolved action cannot be sent.");
            if (batch.Length == 0) { status = SequenceStatus; return; }
            pendingSince = TapClock();
            tapInFlight = true;
            if (ready.SpellChannel) backend!.SpellTap(++sequence, batch.Single());
            else backend!.Tap(++sequence, batch);
            // Do not reproduce typed text in the journal via individual key names or scans.
            Write("sequence_step", new { id = sequence, remaining = plan.Count,
                targets = batch.Select(t => t.TextIndex == 0 ? t : t with { Key = "Text", Scan = 0, Modifiers = 0 }) });
        }
        catch (TeamBar.InputSettingsPendingException)
        {
            nextSequenceCheck = TapClock() + 100;
            status = "Saved settings updating…";
        }
        catch (TeamBar.InputSettingsReadException)
        {
            CancelPendingInput("Saved input settings are unavailable", "settings_unavailable");
            status = "Repeat stopped · saved settings could not be loaded";
        }
        catch (Exception error)
        {
            if (!IsDisposed && !Disposing) FailSession("Sequence delivery failed · " + error.Message);
        }
        finally
        {
            sequenceReadPending = false;
            // A higher priority request arrived while a target read was pending.
            // Its run was not part of that snapshot. Re-select before dispatch.
            if (revision != priorityRevision && !tapInFlight && busy && connected) SendNextTap();
        }
    }

    // A released character may not be visible in chat until the next frame.
    // Wake the normal dispatcher once, without speeding up its idle timer or
    // bypassing its identity, input, target and exact-prefix checks.
    private async Task WakeForChatRefresh(SequenceRun run, RoutedTap step, long deadline)
    {
        if (SynchronizationContext.Current is null) return; // The regular delivery timer remains the fallback.
        await Task.Delay(ScheduledTapSequence.ChatRefreshMilliseconds);
        if (IsDisposed || Disposing || !IsHandleCreated || InvokeRequired ||
            !connected || !busy || cancelInFlight || tapInFlight || sequenceReadPending ||
            !sequenceRuns.Contains(run) || run.Plan.NextReadyAt != deadline ||
            !run.Plan.Due(TapClock()).Any(due => ReferenceEquals(due, step))) return;
        CheckDelivery();
    }

    private void StopAbilityCommand(SequenceRun run, string message)
    {
        run.Plan.StopAll();
        RemoveFinishedRuns([run]);
        lastSequenceStopStatus = status = message;
        commandNotice = (TapClock() + 6000, message);
        nextSequenceCheck = 0;
        Write("ability_command_stopped", new { message, enterSent = false });
        if (sequenceRuns.Count == 0) FinishTapSequence();
    }

    private void SkipStaleButton(SequenceRun run, string message, string reason)
    {
        // At this point nothing is in flight. A stale queued button must
        // not cancel another character's pending page confirmation.
        if (run == repeatRun || sequenceRuns.Count <= 1)
        {
            CancelPendingInput(message, reason);
            return;
        }
        foreach (var pid in run.Plan.ActivePages) DiscardQueuedButtons(pid);
        sequenceRuns.Remove(run);
        lastSequenceStopStatus = message;
        nextSequenceCheck = 0;
        Write("button_queue_skipped", new { reason });
    }

    private void FinishTapSequence()
    {
        ClearSequences(); originalSequenceTargets.Clear(); busy = pendingSpellTap = false;
        repeatingActionKey = null;
        repeatSourceWindow = 0; repeatSourceValid = null;
        status = lastRepeatCancellationStatus ?? lastSequenceStopStatus
            ?? (sequenceRecipientsSkipped ? "Sequence finished · unmatched or changed targets skipped" : "Tap delivered · foreground kept");
        Invalidate();
    }
}
