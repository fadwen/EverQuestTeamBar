namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    internal bool RestoreAfterFollow { get; set; }
    private CancellationTokenSource? groupCancellation;
    private Task? groupTask;
    private ShortcutBinding[] groupKeys = [];
    private readonly Dictionary<GroupCommand, string> groupStatus = [];
    internal string GroupStatus(GroupCommand command) => groupStatus.GetValueOrDefault(command, "");

    internal void GroupShortcut(GroupCommand command, nint leaderWindow, Func<bool>? buttonValid = null)
    {
        // Two commands cannot safely change the same group's targets concurrently.
        if (groupTask is { IsCompleted: false })
        { ReportGroup(command, "Wait for the previous group action to finish."); return; }
        groupTask = RunGroupShortcut(command, leaderWindow, buttonValid);
    }

    private async Task RunGroupShortcut(GroupCommand command, nint leaderWindow, Func<bool>? buttonValid)
    {
        var session = AppInputSession.Current;
        if (session is not { Ready: true })
        { ReportGroup(command, "Wait for Action Buttons to reconnect."); return; }
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
        { ReportGroup(command, "Enable column data to verify group members and targets."); return; }
        var roster = session.ShortcutClients;
        var sender = roster.SingleOrDefault(c => c.Window == leaderWindow.ToInt64());
        if (sender is null || sender.UserAssigned || sender.ClientChannel != "Live")
        { ReportGroup(command, "Select a verified Live character to lead."); return; }

        var keys = groupKeys;
        bool restore = command == GroupCommand.Follow && RestoreAfterFollow;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        groupCancellation = cancellation;
        var token = cancellation.Token;
        bool Active() => !exiting && !disposed && installerExit?.IsRequested != true && (buttonValid?.Invoke() ?? keyboardShortcutsEnabled) &&
            (!restore || RestoreAfterFollow) && !token.IsCancellationRequested && !EqUiInputPause.Active && ReferenceEquals(groupKeys, keys) &&
            GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) && session.Ready &&
            ReferenceEquals(AppInputSession.Current, session) && Native.GetForegroundWindow() == leaderWindow &&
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
            var result = await GroupCommandRunner.Run(command, sender, roster, keys, GroupTargetReader.Capture,
                GroupTargetReader.PartyKey, Send, Active, token, restore ? c => GroupHotbutton.Read(c).LastTargetKey() : null);
            ReportGroup(command, result);
        }
        catch (OperationCanceledException) { ReportGroup(command, $"{command.Name} stopped. Check the connected characters."); }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { ReportGroup(command, $"{command.Name} stopped · " + error.Message); }
        finally { groupCancellation = null; }
    }

    private void ReportGroup(GroupCommand command, string message)
    {
        if (exiting || disposed) return;
        groupStatus[command] = message;
        foreach (var setup in setups.Values) setup.ShowGroupShortcutStatus(command, message);
        UpdateInputStatus(message);
    }
}
