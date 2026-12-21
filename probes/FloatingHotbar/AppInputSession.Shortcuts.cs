using TeamBar;

internal sealed partial class AppInputSession
{
    internal string ShortcutProfilePrefix { get; }
    internal bool OwnsShortcutWindow(nint window, uint pid) => !IsClosed && workspace.OwnsShortcutWindow(window, pid);
    internal bool UsesWorkspace(FloatingWorkspace value) => !IsClosed && ReferenceEquals(workspace, value);
    internal DetectedClient[] ShortcutClients => IsClosed ? [] : workspace.ShortcutClients;
    internal Backend? MouseBackend => IsClosed ? null : workspace.MouseBackend;
    internal bool SharingReady => Ready && workspace.SharingReady;
    internal Task<bool> SendGroupStep(GroupCommand command, RoutedTap[] taps, Func<bool> valid) =>
        Ready ? workspace.SendGroupStep(command, taps, valid) : Task.FromResult(false);
    internal FloatingWorkspace.GroupReservation ReserveGroupInput() => workspace.ReserveGroupInput();
    internal bool SendSharedCommand(string command) => !IsClosed && workspace.SendSharedCommand(command);
    internal void CancelShortcutRepeats() { if (!IsClosed) workspace.CancelShortcutRepeats(); }
    internal string RunButtonShortcut(string action) =>
        !IsClosed && action.StartsWith(ShortcutProfilePrefix, StringComparison.Ordinal)
            ? workspace.RunButtonShortcut(action[ShortcutProfilePrefix.Length..]) : "Select characters in Action Buttons to run a saved button.";
}

internal sealed partial class FloatingWorkspace
{
    internal DetectedClient[] ShortcutClients => current;
    internal Backend? MouseBackend => backend;
    internal bool SharingReady => Ready && !identityBlocked && !identityUnavailable && !cancelInFlight;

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
        internal bool HasRepeat => owner.repeatRun != null;
        internal bool Draining => owner.tapInFlight || owner.sequenceReadPending;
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
        if (!Ready || cancelInFlight || EqUiInputPause.Active || sequenceRuns.Any(r => r.StepCompletion != null && !r.StepCompletion.Task.IsCompleted)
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

    internal string RunButtonShortcut(string action)
    {
        if (!Ready || live.FloatingHotkeysCleared || EqUiInputPause.Active || cancelInFlight)
            return "Select characters in Action Buttons to run a saved button.";
        bool repeat = action.StartsWith("repeat:", StringComparison.Ordinal);
        if (!repeat && !action.StartsWith("run:", StringComparison.Ordinal)) return "Unknown shortcut.";
        string key = action[(repeat ? 7 : 4)..];
        if (repeat && StopRepeating(key)) return "Repeat stopped.";

        var saved = appliedButtons.FirstOrDefault(b => RepeatActionKeys.Saved(b.Value.Id) == key);
        var team = live.Team.Buttons.FirstOrDefault(b => RepeatActionKeys.Team(b.Id) == key);
        if (saved is null && team is null) return "This shortcut's button is no longer available.";
        if (saved?.Value.Preset == GroupCommand.Assist)
        {
            if (!CheckIdentities() || !StandaloneButtons.Visible(saved.Value, current)) return "Assist is unavailable for the current characters.";
            var snapshot = appliedButtons;
            return DispatchGroupButton(saved.Value, Native.GetForegroundWindow(), () => ReferenceEquals(snapshot, appliedButtons)
                && !live.FloatingHotkeysCleared, repeat, keyboard: true).Message;
        }
        if (saved?.Value.GroupAction is not null) return "Use the group command in Keyboard Shortcuts.";
        if (!CanStartSequence(repeat) || !CheckIdentities()) return "Previous action finishing or character unavailable.";
        var taps = saved is not null
            ? StandaloneButtons.Visible(saved.Value, current) ? StandaloneButtons.Resolve(saved.Value, current) : []
            : Routing.Resolve(live.Team, team!.Id, live.Clients);
        if (taps.Length == 0) return "No active recipients for this button.";

        if (FilterSender(ref taps, ReadInputForeground(), "shortcut") is { } blocked) return blocked;
        var currentButtons = appliedButtons;
        var currentTeam = live.Team;
        busy = true;
        BeginTapSequence(taps, actionKey: key, repeat: repeat, keyboardRepeat: repeat, keyboardShortcut: !repeat,
            sourceValid: () => ReferenceEquals(appliedButtons, currentButtons) && ReferenceEquals(live.Team, currentTeam));
        Write("shortcut_requested", new { action, repeat, id = sequence });
        return repeat ? "Repeating · press the repeat shortcut again to stop." : "Requested saved button.";
    }
}
