using TeamBar;

internal sealed partial class AppInputSession
{
    internal string ShortcutProfilePrefix { get; }
    internal bool OwnsShortcutWindow(nint window, uint pid) => !IsClosed && workspace.OwnsShortcutWindow(window, pid);
    internal void NoteCharacterSelection(nint window, int pid)
    {
        if (!IsClosed) workspace.NoteCharacterSelection(window, pid);
    }
    internal DetectedClient? AssistSelection(DetectedClient active) => IsClosed ? null : workspace.AssistSelection(active);
    internal bool UsesWorkspace(FloatingWorkspace value) => !IsClosed && ReferenceEquals(workspace, value);
    internal DetectedClient[] ShortcutClients => IsClosed ? [] : workspace.ShortcutClients;
    internal Backend? MouseBackend => IsClosed ? null : workspace.MouseBackend;
    internal bool SharingReady => Ready && workspace.SharingReady;
    internal void RecordCursor(int pid, string state)
    {
        if (!IsClosed) workspace.RecordCursor(pid, state);
    }
    internal Task<bool> SendGroupStep(GroupCommand command, RoutedTap[] taps, Func<bool> valid) =>
        Ready ? workspace.SendGroupStep(command, taps, valid) : Task.FromResult(false);
    internal FloatingWorkspace.GroupReservation ReserveGroupInput() => workspace.ReserveGroupInput();
    internal bool SendSharedCommand(string command) => !IsClosed && workspace.SendSharedCommand(command);
    internal void CancelShortcutRepeats() { if (!IsClosed) workspace.CancelShortcutRepeats(); }
    internal string RunButtonShortcut(string action, Action<ShortcutIgnoreReason>? ignored = null)
    {
        if (!IsClosed && action.StartsWith(ShortcutProfilePrefix, StringComparison.Ordinal))
            return workspace.RunButtonShortcut(action[ShortcutProfilePrefix.Length..], ignored);
        ignored?.Invoke(ShortcutIgnoreReason.SenderUnavailable);
        return "Select characters in Action Buttons to run a saved button.";
    }
}

internal sealed partial class FloatingWorkspace
{
    internal DetectedClient[] ShortcutClients => current;
    internal Backend? MouseBackend => backend;
    internal bool SharingReady => Ready && !identityBlocked && !AllClientsLoading && !cancelInFlight;
    internal void RecordCursor(int pid, string state) => Write("mouse_cursor", new { pid, state });

    internal bool SendSharedCommand(string command)
    {
        if (!connected || backend == null || !sharedKeysSupported) return false;
        if (command != "share-stop" && !SharingReady) return false;
        try { backend.Send(command); return true; }
        catch (InvalidOperationException) { return false; }
    }

    internal sealed class GroupReservation(FloatingWorkspace owner, long revision) : IDisposable
    {
        private bool released;
        internal bool Valid => !released && owner.inputRevision == revision && owner.Ready && !owner.cancelInFlight;
        internal bool RepeatsFor(int pid) => owner.repeatRun?.Plan.ActiveRecipients.Any(t => t.ProcessId == pid) == true;
        internal void RecordLookup(GroupCommandRunner.LookupLog entry) => owner.Write("hotbar_lookup", entry);
        internal void RecordPageRestore(GroupCommandRunner.PageRestoreLog entry)
        {
            owner.Write("hotbar_page_restore", entry);
            if (entry.Outcome != "confirmed") owner.DiscardQueuedButtons(entry.ProcessId);
        }
        internal Action<GroupSnapshot, DetectedClient[]>? ObserveAssist(DetectedClient leader) =>
            owner.ObserveAssist(leader, this);
        internal bool Draining => owner.tapInFlight || owner.sequenceReadPending || owner.HasReservedSteps;
        public void Dispose()
        {
            if (released) return;
            released = true;
            if (--owner.groupReservations == 0 && owner.Ready)
            {
                owner.nextSequenceCheck = 0;
                owner.SendNextTap();
            }
        }
    }

    internal GroupReservation ReserveGroupInput()
    {
        groupReservations++;
        priorityRevision++;
        return new(this, inputRevision);
    }

    internal Task<bool> SendGroupStep(GroupCommand command, RoutedTap[] taps, Func<bool> valid)
    {
        if (!Ready || cancelInFlight || EqUiInputPause.Active || HasReservedSteps || sequenceRuns.Any(r => r.StepCompletion != null && !r.StepCompletion.Task.IsCompleted)
            || !CheckIdentities() || !valid())
            return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        busy = true;
        BeginTapSequence(taps, sourceValid: valid, stepCompletion: completion);
        Write(command == GroupCommand.Assist ? "assist_step" : "follow_step", new { clients = taps.Select(t => t.ProcessId) });
        return completion.Task;
    }
    internal bool OwnsShortcutWindow(nint window, uint pid) =>
        current.Any(client => client.Window == window.ToInt64() && client.ProcessId == pid);

    internal void CancelShortcutRepeats()
    {
        if (assistRepeat?.Keyboard == true) StopAssistRepeat("shortcuts_paused");
        if (repeatingActionKey is not null && repeatRun?.KeyboardRepeat == true) StopRepeating(repeatingActionKey, "shortcuts_paused");
    }

    internal string RunButtonShortcut(string action, Action<ShortcutIgnoreReason>? ignored = null)
    {
        string Skip(string message, ShortcutIgnoreReason reason = ShortcutIgnoreReason.ButtonUnavailable)
        {
            ignored?.Invoke(reason);
            return message;
        }
        if (!Ready || live.FloatingHotkeysCleared || EqUiInputPause.Active || cancelInFlight)
            return Skip("Select characters in Action Buttons to run a saved button.", ShortcutIgnoreReason.SenderUnavailable);
        bool repeat = action.StartsWith("repeat:", StringComparison.Ordinal);
        if (!repeat && !action.StartsWith("run:", StringComparison.Ordinal)) return Skip("Unknown shortcut.");
        string key = action[(repeat ? 7 : 4)..];
        if (repeat && StopRepeating(key)) return "Repeat stopped.";

        var saved = appliedButtons.FirstOrDefault(b => RepeatActionKeys.Saved(b.Value.Id) == key);
        var team = live.Team.Buttons.FirstOrDefault(b => RepeatActionKeys.Team(b.Id) == key);
        if (saved is null && team is null) return Skip("This shortcut's button is no longer available.");
        if (saved?.Value.Preset == GroupCommand.Assist)
        {
            if (!CheckIdentities() || !StandaloneButtons.Visible(saved.Value, current)) return Skip("Assist is unavailable for the current characters.");
            var snapshot = appliedButtons;
            var request = DispatchGroupButton(saved.Value, Native.GetForegroundWindow(), () => ReferenceEquals(snapshot, appliedButtons)
                && !live.FloatingHotkeysCleared, repeat, keyboard: true);
            return request.Ok ? request.Message : Skip(request.Message, ShortcutIgnoreReason.GroupUnavailable);
        }
        if (saved?.Value.GroupAction is not null) return Skip("Use the group command in Keyboard Shortcuts.");
        if (!CanStartSequence(repeat, key)) return Skip("Previous action finishing or character unavailable.", ShortcutIgnoreReason.ActionBusy);
        if (!CheckIdentities()) return Skip("Previous action finishing or character unavailable.", ShortcutIgnoreReason.SenderUnavailable);
        var taps = saved is not null
            ? StandaloneButtons.Visible(saved.Value, current) ? StandaloneButtons.Resolve(saved.Value, current) : []
            : Routing.Resolve(live.Team, team!.Id, AvailableBindings(live));
        if (taps.Length == 0) return Skip("No active recipients for this button.", ShortcutIgnoreReason.NoReceiver);

        if (FilterSender(ref taps, ReadInputForeground(), "shortcut") is { } blocked) return Skip(blocked, ShortcutIgnoreReason.NeedsGame);
        var currentButtons = appliedButtons;
        var currentTeam = live.Team;
        busy = true;
        BeginTapSequence(taps, actionKey: key, repeat: repeat, keyboardRepeat: repeat, keyboardShortcut: !repeat,
            sourceValid: () => ReferenceEquals(appliedButtons, currentButtons) && ReferenceEquals(live.Team, currentTeam));
        Write("shortcut_requested", new { action, repeat, id = sequence });
        return repeat ? "Repeating · press the repeat shortcut again to stop." : "Requested saved button.";
    }
}
