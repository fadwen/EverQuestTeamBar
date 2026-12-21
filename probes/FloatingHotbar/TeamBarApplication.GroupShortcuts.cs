namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    internal bool RestoreAfterFollow { get; set; }
    private CancellationTokenSource? groupCancellation;
    private Task? groupTask;
    private bool runningAutoAssist;
    private ShortcutBinding[] groupKeys = [];
    private readonly Dictionary<GroupCommand, string> groupStatus = [];
    internal string GroupStatus(GroupCommand command) => groupStatus.GetValueOrDefault(command, "");
    internal string? LastGroupButtonCheck { get; private set; }

    // Keep only the launch check. GroupStatus contains character names and
    // raw EQ details that must not be included in copied diagnostic results.
    internal void RecordSenderCheck(string action, string source, int connected, bool accepted, string message, GroupCommand? command)
    {
        string detail = !accepted ? message : command == null ? "Active character identified and excluded." :
            "Leader verified. See Keyboard Shortcuts for the group result.";
        LastGroupButtonCheck = $"{action} · {source} · {DateTime.Now:HH:mm:ss} · {connected} connected · {detail}";
        if (!accepted && command != null) ReportGroup(command, message);
    }

    internal Task? GroupShortcut(GroupCommand command, nint leaderWindow, Func<bool>? buttonValid = null,
        StandaloneButton? repeatedAssist = null)
    {
        // Let one deliberate command follow an in-progress Assist cycle. Never
        // interrupt a group key between selecting a member and confirming it.
        var prior = groupTask is { IsCompleted: false } ? groupTask : null;
        if (prior != null && (repeatedAssist != null || !runningAutoAssist))
        {
            if (repeatedAssist == null) ReportGroup(command, "Wait for the previous group action to finish.");
            return null;
        }
        runningAutoAssist = repeatedAssist != null;
        return groupTask = RunGroupShortcut(command, leaderWindow, buttonValid, repeatedAssist, prior);
    }

    private async Task RunGroupShortcut(GroupCommand command, nint leaderWindow, Func<bool>? buttonValid,
        StandaloneButton? repeatedAssist, Task? prior)
    {
        var session = AppInputSession.Current;
        if (session is not { Ready: true })
        { ReportGroup(command, "Wait for Action Buttons to reconnect."); return; }
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
        { ReportGroup(command, "Enable Spell Bar Data in Settings → Memory Reading to verify group members and targets."); return; }
        var roster = session.ShortcutClients;
        var sender = roster.SingleOrDefault(c => c.Window == leaderWindow.ToInt64());
        if (sender is null || sender.UserAssigned || sender.ClientChannel != "Live")
        { ReportGroup(command, "Select a verified Live character to lead."); return; }

        if (repeatedAssist != null)
            roster = AssistRecipients(roster, sender, repeatedAssist);
        var keys = groupKeys;
        bool restore = command == GroupCommand.Follow && RestoreAfterFollow;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var priority = session.ReserveGroupInput();
        var token = cancellation.Token;
        bool Active() => priority.Valid && !exiting && !disposed && installerExit?.IsRequested != true && (buttonValid?.Invoke() ?? keyboardShortcutsEnabled) &&
            (!restore || RestoreAfterFollow) && !token.IsCancellationRequested && !EqUiInputPause.Active && ReferenceEquals(groupKeys, keys) &&
            GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) && session.Ready &&
            ReferenceEquals(AppInputSession.Current, session) &&
            GroupFocusAllowed(GameViewWindows.InputRoot(Native.GetForegroundWindow().ToInt64()), sender, session.ShortcutClients, repeatedAssist != null) &&
            session.ShortcutClients.Any(c => Identity.Same(c, sender) && !c.UserAssigned);

        async Task<bool> Send(RoutedTap[] taps, long observed)
        {
            bool Valid() => Active() && Environment.TickCount64 - observed < 400 &&
                taps.All(tap => roster.Any(c => c.ProcessId == tap.ProcessId &&
                    session.ShortcutClients.Any(now => Identity.Same(c, now) && !now.UserAssigned)));
            return Valid() && await session.SendGroupStep(command, taps, Valid).WaitAsync(token);
        }

        try
        {
            if (prior != null) await prior.WaitAsync(token);
            groupCancellation = cancellation;
            // Never spend the observation freshness budget waiting for a held
            // key or a background read that started before the shortcut.
            while (priority.Draining && Active()) await Task.Delay(12, token);
            if (!Active()) return;
            var result = await GroupCommandRunner.Run(command, sender, roster, keys, GroupTargetReader.Capture,
                GroupTargetReader.PartyKey, Send, Active, token, restore ? c => GroupHotbutton.Read(c).LastTargetKey() : null,
                repeatAssist: repeatedAssist != null, waitForAssist: priority.HasRepeat);
            if (repeatedAssist == null || GroupStatus(command) != result) ReportGroup(command, result);
        }
        catch (OperationCanceledException) { ReportGroup(command, $"{command.Name} stopped. Check the connected characters."); }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { ReportGroup(command, $"{command.Name} stopped · " + error.Message); }
        finally { if (groupCancellation == cancellation) groupCancellation = null; }
    }

    // Focus controls permission to continue, never who leads a repeat. Use
    // the full session here, even when the focused character opts out of Assist.
    internal static bool GroupFocusAllowed(long foreground, DetectedClient sender, DetectedClient[] connected, bool repeatedAssist) =>
        foreground != 0 && (foreground == sender.Window || repeatedAssist &&
            connected.Any(c => c.Window == foreground && !c.UserAssigned && c.ClientChannel == "Live"));

    internal static DetectedClient[] AssistRecipients(DetectedClient[] roster, DetectedClient sender, StandaloneButton button) =>
        roster.Where(client => client.ProcessId == sender.ProcessId || button.ReceivesRepeatedAssist(client.Character.Name)).ToArray();

    private void ReportGroup(GroupCommand command, string message)
    {
        if (exiting || disposed) return;
        groupStatus[command] = message;
        foreach (var setup in setups.Values) setup.ShowGroupShortcutStatus(command, message);
        UpdateInputStatus(message);
    }
}
