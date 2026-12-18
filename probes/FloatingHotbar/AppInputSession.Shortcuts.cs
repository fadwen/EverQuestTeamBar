using TeamBar;

internal sealed partial class AppInputSession
{
    internal string ShortcutProfilePrefix { get; }
    internal bool OwnsShortcutWindow(nint window, uint pid) => !IsClosed && workspace.OwnsShortcutWindow(window, pid);
    internal bool UsesWorkspace(FloatingWorkspace value) => !IsClosed && ReferenceEquals(workspace, value);
    internal DetectedClient[] ShortcutClients => IsClosed ? [] : workspace.ShortcutClients;
    internal Task<bool> SendGroupStep(GroupCommand command, RoutedTap[] taps, Func<bool> valid) =>
        Ready ? workspace.SendGroupStep(command, taps, valid) : Task.FromResult(false);
    internal void CancelShortcutRepeats() { if (!IsClosed) workspace.CancelShortcutRepeats(); }
    internal string RunButtonShortcut(string action) =>
        !IsClosed && action.StartsWith(ShortcutProfilePrefix, StringComparison.Ordinal)
            ? workspace.RunButtonShortcut(action[ShortcutProfilePrefix.Length..]) : "Select characters in Action Buttons to run a saved button.";
}

internal sealed partial class FloatingWorkspace
{
    internal DetectedClient[] ShortcutClients => current;

    private bool DispatchGroupButton(string trigger, nint foreground, Func<bool> unchanged)
    {
        if (GroupCommand.FromTrigger(trigger) is not { } command || TeamBarApplication.Current is not { } app ||
            foreground == 0 || foreground != Native.GetForegroundWindow() ||
            AppInputSession.Current?.UsesWorkspace(this) != true || !unchanged()) return false;
        app.GroupShortcut(command, foreground, unchanged);
        return true;
    }

    internal Task<bool> SendGroupStep(GroupCommand command, RoutedTap[] taps, Func<bool> valid)
    {
        if (!Ready || cancelInFlight || !CanStartSequence(false) || !CheckIdentities() || !valid())
            return Task.FromResult(false);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        busy = true;
        BeginTapSequence(taps, sourceValid: valid, groupCompletion: completion);
        Write(command == GroupCommand.Assist ? "assist_step" : "follow_step", new { clients = taps.Select(t => t.ProcessId) });
        return completion.Task;
    }
    internal bool OwnsShortcutWindow(nint window, uint pid) =>
        current.Any(client => client.Window == window.ToInt64() && client.ProcessId == pid);

    internal void CancelShortcutRepeats()
    {
        if (repeatingActionKey is not null) CancelPendingInput("Keyboard shortcuts paused", "shortcuts_paused");
    }

    internal string RunButtonShortcut(string action)
    {
        if (!Ready || live.FloatingHotkeysCleared || EqUiInputPause.Active || cancelInFlight)
            return "Select characters in Action Buttons to run a saved button.";
        bool repeat = action.StartsWith("repeat:", StringComparison.Ordinal);
        if (!repeat && !action.StartsWith("run:", StringComparison.Ordinal)) return "Unknown shortcut.";
        string key = action[(repeat ? 7 : 4)..];
        if (StopRepeating(key)) return "Repeat stopped.";
        if (!CanStartSequence(repeat) || !CheckIdentities()) return "Previous action finishing or character unavailable.";

        var saved = appliedButtons.FirstOrDefault(b => RepeatActionKeys.Saved(b.Value.Id) == key);
        var team = live.Team.Buttons.FirstOrDefault(b => RepeatActionKeys.Team(b.Id) == key);
        if (saved is null && team is null) return "This shortcut's button is no longer available.";
        if (saved?.Value.GroupAction is not null) return "Use the group command in Keyboard Shortcuts.";
        var taps = saved is not null
            ? StandaloneButtons.Visible(saved.Value, current) ? StandaloneButtons.Resolve(saved.Value, current) : []
            : Routing.Resolve(live.Team, team!.Id, live.Clients);
        if (taps.Length == 0) return "No active recipients for this button.";

        taps = Routing.ForForeground(taps, current, Native.GetForegroundWindow().ToInt64());
        if (taps.Length == 0) return "Select a connected EQ window with another character connected.";
        var currentButtons = appliedButtons;
        var currentTeam = live.Team;
        busy = true;
        BeginTapSequence(taps, actionKey: key, repeat: repeat,
            sourceValid: () => ReferenceEquals(appliedButtons, currentButtons) && ReferenceEquals(live.Team, currentTeam));
        Write("shortcut_requested", new { action, repeat, id = sequence });
        return repeat ? "Repeating · press the repeat shortcut again to stop." : "Requested saved button.";
    }
}
