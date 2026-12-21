internal sealed partial class FloatingWorkspace
{
    private sealed class SequenceRun(ScheduledTapSequence plan, bool spellChannel = false, bool spellRequest = false,
        Func<bool>? sourceValid = null)
    {
        internal readonly ScheduledTapSequence Plan = plan;
        internal readonly bool SpellChannel = spellChannel, SpellRequest = spellRequest;
        internal readonly Func<bool>? SourceValid = sourceValid;
        internal Func<TeamBar.SpellSendCheck>? BeforeSend;
        // Single-step callers (group commands and the inventory test) wait
        // for release acknowledgement, not just acceptance by the controller.
        internal TaskCompletionSource<bool>? StepCompletion;
        internal string? Rejection;
        internal bool KeyboardRepeat, KeyboardShortcut;
        internal readonly Dictionary<int, TargetCapture> Targets = [];
        internal readonly Dictionary<int, TeamBar.MemberTarget> Selecting = [];
        internal readonly Dictionary<int, TeamBar.MemberTarget> Confirmed = [];
        // Recipients without a usable target, with their unusable readings in a row.
        internal readonly Dictionary<int, int> Waiting = [];
        internal int DeliveryRetries;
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
    private bool CanStartSequence(bool repeat) => !TeamBar.EqUiInputPause.Active &&
        (!busy || sequenceRuns.Count < 9 && (repeat ? repeatRun == null && groupReservations > 0
            : repeatingActionKey != null || groupReservations > 0 || assistRepeat != null));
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
        bool keyboardShortcut = false)
    {
        // Saving an interval never starts repetition. Only this explicit long
        // click opts in, including for old buttons with no saved interval.
        var interval = repeat ? taps[0].RepeatInterval ?? ActionSequenceSettings.DefaultRepeatInterval : null;
        if (repeat && actionKey is null) throw new InvalidOperationException("A repeating button needs an action identity.");
        var run = new SequenceRun(new(taps.Select(t => t with { RepeatInterval = interval }).ToArray(), ChooseRepeatDelay),
            spellChannel, sourceWindow != 0, sourceValid) { StepCompletion = stepCompletion, BeforeSend = beforeSend, KeyboardRepeat = keyboardRepeat, KeyboardShortcut = keyboardShortcut };
        if (keyboardShortcut || stepCompletion != null) priorityRevision++;
        if (sequenceRuns.Count == 0)
        { activeRun = run; sequenceRecipientsSkipped = false; lastSequenceStopStatus = lastRepeatCancellationStatus = null; }
        sequenceRuns.Add(run);
        if (repeat)
        {
            repeatRun = run; repeatingActionKey = actionKey;
            repeatSourceWindow = sourceWindow; repeatSourceValid = sourceValid;
        }
        nextSequenceCheck = 0;
        if (initialTarget is not null) run.Targets.Add(initialTarget.ProcessId, initialTarget);
        SendNextTap();
        Invalidate();
    }

    private string RepeatStatus => repeatRun is { Waiting.Count: > 0 } run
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
            foreach (int pid in run.Plan.ActiveRecipients.Select(t => t.ProcessId).ToArray()) run.Plan.Stop(pid, TapClock());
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

    private void SendNextTap()
    {
        _ = AdvanceSequence();
    }

    private async Task AdvanceSequence()
    {
        if (sequenceReadPending || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return;
        // A group reservation covers the whole select / confirm / command
        // operation, including the gaps between native acknowledgements.
        long revision = priorityRevision;
        var runs = groupReservations > 0
            ? sequenceRuns.Where(r => r.StepCompletion != null).ToArray()
            : sequenceRuns.ToArray();
        if (runs.Length == 0 && groupReservations > 0) return;
        if (!tapInFlight && runs.Any(r => r.KeyboardShortcut && r.Plan.NextReadyAt <= TapClock()))
            runs = runs.Where(r => r.KeyboardShortcut).ToArray();
        bool readingBeforeRelease = tapInFlight;
        sequenceReadPending = true;
        try
        {
            if (groupReservations == 0 && repeatingActionKey is not null && repeatSourceValid is not null && !repeatSourceValid())
            { CancelPendingInput("Repeating button configuration changed", "settings_changed"); return; }
            var guarded = runs.SelectMany(run => run.Plan.ActiveRecipients.Where(a => ActionSequenceTargetGuard.Required(a) &&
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
                        reading.Run.Plan.Stop(reading.Action.ProcessId, TapClock()); sequenceRecipientsSkipped = true;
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
            foreach (var run in runs.Where(sequenceRuns.Contains))
                if (run.Plan.Count == 0 && !run.Plan.InFlight)
                {
                    sequenceRuns.Remove(run);
                    if (run == repeatRun)
                    { repeatRun = null; repeatingActionKey = null; repeatSourceWindow = 0; repeatSourceValid = null; Invalidate(); }
                }
            nextSequenceCheck = TapClock() + 100;
            // A poll started before release may describe the target before the
            // previous action changed it. Only a fresh post-release read can
            // authorize another action; an older read can still stop one.
            if (tapInFlight || readingBeforeRelease) return;
            if (sequenceRuns.Count == 0) { FinishTapSequence(); return; }
            // Manual clicks have priority after the current native key release.
            // Paused runs keep their own deadlines and target baseline.
            var ready = runs.Where(sequenceRuns.Contains).Where(r => r.Plan.NextReadyAt <= TapClock())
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
                else CancelPendingInput("Button configuration changed", "settings_changed");
                return;
            }
            activeRun = ready; pendingSpellTap = ready.SpellRequest;
            var plan = ready.Plan;
            long due = TapClock();
            // A due group-member selection replaces the current target, so it never waits for one.
            foreach (RoutedTap tap in plan.Due(due).Where(t => t.TargetMember is null && ready.Waiting.ContainsKey(t.ProcessId)).ToArray())
                plan.SkipCycle(tap.ProcessId, due);
            if (plan.NextReadyAt > due) { status = SequenceStatus; return; }
            if (ready.Confirmed.Count > 0)
                foreach (var tap in plan.Due(due))
                    if (plan.StartingCycle(tap.ProcessId)) ready.Confirmed.Remove(tap.ProcessId);
            var targets = plan.Due(due).Where(t => t.TargetMember is not null || ready.Confirmed.ContainsKey(t.ProcessId)).ToArray();
            Dictionary<int,RoutedTap>? selections = null;
            if (targets.Length > 0)
            {
                selections = await PrepareMemberTargets(ready, targets, due, revision);
                if (revision != priorityRevision || !sequenceRuns.Contains(ready) || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return;
                if (ready.SourceValid?.Invoke() == false)
                { CancelPendingInput("Group targeting unavailable or settings changed", "settings_changed"); return; }
            }
            if (ready.BeforeSend is { } verify)
            {
                TeamBar.SpellSendCheck result;
                try { result = verify(); }
                catch (Exception e) when (TeamBar.GroupCommandRunner.ReadFailure(e)) { result = TeamBar.SpellSendCheck.Changed; }
                if (result == TeamBar.SpellSendCheck.Cooling)
                {
                    // No native tap or acknowledgement. Only this spell's current cycle is skipped.
                    plan.SkipCoolingSpell(due);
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
                    CancelPendingInput("Ability, shortcut or target changed · wait for the overlay to refresh", "mapping_changed");
                    return;
                }
            }
            var batch = plan.TakeReady(due, selections);
            if (batch.Any(t => t.Scan <= 0 || t.TargetMember is not null || t.GroupAction is not null))
                throw new InvalidOperationException("Unresolved action cannot be sent.");
            if (batch.Length == 0) { status = SequenceStatus; return; }
            pendingSince = TapClock();
            tapInFlight = true;
            if (ready.SpellChannel) backend!.SpellTap(++sequence, batch.Single());
            else backend!.Tap(++sequence, batch);
            Write("sequence_step", new { id = sequence, remaining = plan.Count, targets = batch });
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
