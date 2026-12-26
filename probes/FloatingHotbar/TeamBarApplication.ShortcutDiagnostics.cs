namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private const int ShortcutHistoryLimit = 20;
    private readonly List<string> ignoredShortcuts = [];
    private (string Action, ShortcutIgnoreReason Reason, long At)? lastIgnored;
    internal IReadOnlyList<string> IgnoredShortcuts => ignoredShortcuts;

    internal void ClearIgnoredShortcuts()
    {
        ignoredShortcuts.Clear();
        lastIgnored = null;
        foreach (var setup in setups.Values) setup.RefreshIgnoredShortcuts();
    }

    // Called from the keyboard listener. Do not probe a process, write a log
    // or touch the diagnostics UI inside the keyboard callback.
    private void QueueIgnoredShortcut(ShortcutBinding binding, nint window, ShortcutIgnoreReason reason)
    {
        if (disposed || exiting || window == 0 || GetWindowThreadProcessId(window, out uint owner) == 0) return;
        var action = binding.Action;
        if (owner == Environment.ProcessId && reason == ShortcutIgnoreReason.Ineligible &&
            ShortcutBlock(binding, window) == ShortcutIgnoreReason.Editing) return;
        if (KeyboardShortcuts.IsButton(action) && AppInputSession.Current is { } session &&
            !action.StartsWith(session.ShortcutProfilePrefix, StringComparison.Ordinal)) return;
        application.Dispatcher.InvokeAsync(() =>
        {
            if (disposed || exiting || GetWindowThreadProcessId(window, out uint current) == 0 || current != owner) return;
            if (owner != Environment.ProcessId &&
                !ClientSessions.IsEverQuestWindow((nint)GameViewWindows.InputRoot(window.ToInt64()))) return;
            if (reason == ShortcutIgnoreReason.Ineligible)
                reason = ShortcutBlock(binding, window) ?? ShortcutIgnoreReason.Ineligible;
            // A recorder can intentionally receive the same chord as an existing binding.
            if (reason == ShortcutIgnoreReason.Editing) return;
            if (reason == ShortcutIgnoreReason.SenderUnavailable && AppInputSession.LoadingToggleWindow(window, owner) != null)
                reason = ShortcutIgnoreReason.Loading;
            RecordIgnoredShortcut(action, reason, updateGroup: true);
        });
    }

    // Keep only a bounded, in-memory list of safe labels. Never retain chords,
    // character names, profile IDs, drafts or low-level error text in this list.
    private void RecordIgnoredShortcut(string action, ShortcutIgnoreReason reason, bool updateGroup = false)
    {
        if (disposed || exiting) return;
        var group = GroupCommand.FromTrigger(action);
        string? label = reason == ShortcutIgnoreReason.ListenerUnavailable ? "Keyboard shortcuts" : group?.Name ?? (action switch
        {
            KeyboardShortcuts.Master => "Toggle keyboard shortcuts",
            KeyboardShortcuts.Buttons => "Toggle saved-button shortcuts",
            KeyboardShortcuts.Overlays => "Toggle action docks",
            KeyboardShortcuts.Sharing => "Toggle key pass-through",
            KeyboardShortcuts.MouseSharing => "Toggle mouse sharing",
            _ when KeyboardShortcuts.IsSwitch(action) => "Switch to character",
            _ when KeyboardShortcuts.IsButton(action) => "Saved button",
            _ => null
        });
        if (label == null) return;
        long now = Environment.TickCount64;
        if (lastIgnored is { } last && last.Action == label && last.Reason == reason && now - last.At < 1000) return;
        lastIgnored = (label, reason, now);
        string explanation = IgnoreExplanation(reason);
        ignoredShortcuts.Insert(0, $"{DateTime.Now:HH:mm:ss} · {label} · {explanation}");
        if (ignoredShortcuts.Count > ShortcutHistoryLimit) ignoredShortcuts.RemoveAt(ShortcutHistoryLimit);
        foreach (var setup in setups.Values) setup.RefreshIgnoredShortcuts();
        if (updateGroup && group != null) ReportGroup(group, $"{label} skipped · {explanation}");
        if (reason is ShortcutIgnoreReason.SenderUnavailable or ShortcutIgnoreReason.Loading
            or ShortcutIgnoreReason.SwitchTarget or ShortcutIgnoreReason.NoReceiver)
            AppInputSession.RequestShortcutRefresh();
    }

    private static string IgnoreExplanation(ShortcutIgnoreReason reason) => reason switch
    {
        ShortcutIgnoreReason.Chat => "EQ chat was active. Close chat and try again.",
        ShortcutIgnoreReason.Loading => "EQ was loading. Try again once the character is back.",
        ShortcutIgnoreReason.SenderUnavailable => "Sender unavailable. Check the active character in the Inventory key test.",
        ShortcutIgnoreReason.FocusChanged => "Focus changed. Keep the same EQ window active through key release.",
        ShortcutIgnoreReason.FocusUnavailable => "Could not verify EQ focus. Close dialogs and check Screen Detection.",
        ShortcutIgnoreReason.LayoutChange => "Wait for the UI layout change to finish.",
        ShortcutIgnoreReason.Cancelled => "Enter or Escape cancelled the pending shortcut.",
        ShortcutIgnoreReason.TimedOut => "Verification timed out. Try again when EQ responds.",
        ShortcutIgnoreReason.Reconfigured => "Settings changed during the shortcut. Press it again.",
        ShortcutIgnoreReason.QueueFull => "Too many shortcuts are waiting. Let them finish and try again.",
        ShortcutIgnoreReason.MissingRelease => "Key release was missed. The previous press was discarded.",
        ShortcutIgnoreReason.ShortcutsPaused => "Keyboard shortcuts are paused. Turn them back on.",
        ShortcutIgnoreReason.ButtonsPaused => "Saved-button shortcuts are paused. Turn them back on.",
        ShortcutIgnoreReason.NeedsGame => "Click inside the leader’s EQ window first.",
        ShortcutIgnoreReason.NeedsSpellData => "Enable Spell Bar Data in Memory Reading.",
        ShortcutIgnoreReason.NeedsDetection => "Enable Screen Detection in Memory Reading.",
        ShortcutIgnoreReason.SwitchTarget => "Could not verify the destination. Wait for the character to finish loading.",
        ShortcutIgnoreReason.AmbiguousTarget => "Multiple windows match that character. Leave only one matching character logged in.",
        ShortcutIgnoreReason.ActivationFailed => "Windows could not activate the destination. Check for dialogs.",
        ShortcutIgnoreReason.ActionBusy => "Another action was finishing. Try again after it completes.",
        ShortcutIgnoreReason.NoReceiver => "No eligible receiver was connected. Check the characters in the Inventory key test.",
        ShortcutIgnoreReason.GroupUnavailable => "The group command was not sent. Check the result in Keyboard Shortcuts.",
        ShortcutIgnoreReason.GroupChanged => "The leader, connection or settings changed before the command could start.",
        ShortcutIgnoreReason.ButtonUnavailable => "Check the button and its recipients in Action Buttons.",
        ShortcutIgnoreReason.ActionFailed => "The request failed. Check the status in Team Bar.",
        ShortcutIgnoreReason.ListenerUnavailable => "Windows could not refresh keyboard shortcuts. Try Refresh in Diagnostics.",
        _ => "Shortcut unavailable. Check the active character and shortcut settings."
    };
}
