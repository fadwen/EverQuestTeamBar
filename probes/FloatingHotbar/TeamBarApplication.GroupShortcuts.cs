namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    internal bool RestoreAfterFollow { get; set; }
    private CancellationTokenSource? groupCancellation;
    private Task? groupTask;
    private GroupRequest? runningGroup;
    internal sealed record GroupRequest(GroupCommand Command, DetectedClient Origin, DetectedClient Leader, bool Automatic)
    {
        internal bool SameManualAssist(GroupRequest next) =>
            !Automatic && !next.Automatic && Command == GroupCommand.Assist && next.Command == Command &&
            Identity.Same(Origin, next.Origin) && Identity.Same(Leader, next.Leader);
    }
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

    internal (Task? Work, string Message) GroupShortcut(GroupCommand command, nint leaderWindow, Func<bool>? buttonValid = null,
        StandaloneButton? repeatedAssist = null)
    {
        (Task?, string) Reject(string reason, ShortcutIgnoreReason problem)
        {
            if (buttonValid == null)
            {
                RecordIgnoredShortcut(command.Trigger, problem);
                ReportGroup(command, reason);
            }
            return (null, reason);
        }

        var prior = groupTask is { IsCompleted: false } ? groupTask : null;
        if (prior != null && repeatedAssist != null) return (null, "Group action in progress.");
        var session = AppInputSession.Current;
        if (session is not { Ready: true }) return Reject("Wait for Action Buttons to reconnect.", ShortcutIgnoreReason.SenderUnavailable);
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return Reject("Enable Spell Bar Data in Settings → Memory Reading to verify group members and targets.", ShortcutIgnoreReason.NeedsSpellData);
        var roster = session.ShortcutClients;
        if (leaderWindow == 0 || roster.Where(c => c.Window == leaderWindow.ToInt64()).ToArray() is not [var origin] ||
            origin.UserAssigned || origin.ClientChannel != "Live")
            return Reject("Select a verified Live character to lead.", ShortcutIgnoreReason.NeedsGame);

        // Check focus against the initiating window, even when the last
        // character played is different. An automatic cycle is already pinned.
        var sender = command == GroupCommand.Assist && repeatedAssist == null ? session.AssistSelection(origin) : origin;
        if (sender == null) return Reject(FloatingWorkspace.MissingAssistSelection, ShortcutIgnoreReason.SenderUnavailable);
        var request = new GroupRequest(command, origin, sender, repeatedAssist != null);
        if (prior != null && runningGroup is { Automatic: false } current)
        {
            // A second click during the same selection, page restore or target
            // confirmation belongs to that Assist. Never replay the social.
            if (current.SameManualAssist(request)) return (prior, $"Already assisting {sender.Character.Name}.");
            return Reject($"Wait for {current.Command.Name} to finish.", ShortcutIgnoreReason.ActionBusy);
        }
        if (repeatedAssist != null) roster = AssistRecipients(roster, sender, repeatedAssist);
        runningGroup = request;
        groupTask = RunGroupShortcut(session, request, roster, buttonValid, repeatedAssist, prior);
        return (groupTask, $"{command.Name} {sender.Character.Name} requested.");
    }

    private async Task RunGroupShortcut(AppInputSession session, GroupRequest request, DetectedClient[] roster,
        Func<bool>? buttonValid, StandaloneButton? repeatedAssist, Task? prior)
    {
        var (command, origin, sender, _) = request;
        var keys = groupKeys;
        bool restore = command == GroupCommand.Follow && RestoreAfterFollow;
        // Include the bounded page-confirmation retries and time for the
        // receiving player to finish a short input before returning the bar.
        // Invite types a command for each character and can retry a slow accept.
        // Hold other buttons until it finishes. A repeat or target step could select
        // a player for a character who is about to accept, which would stop them joining.
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(command == GroupCommand.Invite ? 25 : 10));
        using var priority = session.ReserveGroupInput();
        var token = cancellation.Token;
        bool SessionValid() => priority.Valid && !exiting && !disposed && installerExit?.IsRequested != true && (buttonValid?.Invoke() ?? keyboardShortcutsEnabled) &&
            (!restore || RestoreAfterFollow) && !token.IsCancellationRequested && !EqUiInputPause.Active && ReferenceEquals(groupKeys, keys) &&
            GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) && session.Ready &&
            ReferenceEquals(AppInputSession.Current, session) &&
            session.ShortcutClients.Any(c => Identity.Same(c, sender) && !c.UserAssigned) &&
            (origin == sender || session.ShortcutClients.Any(c => Identity.Same(c, origin) && !c.UserAssigned));

        bool HasFocus(bool anyConnected) => GroupFocusAllowed(GameViewWindows.InputRoot(Native.GetForegroundWindow().ToInt64()),
            origin, session.ShortcutClients, anyConnected);
        bool Active() => SessionValid() && HasFocus(repeatedAssist != null);
        // Only page cleanup and accepting an invite can follow a manual focus
        // change to another EQ client. Never redirect the group action or a
        // previous-target toggle.
        bool PageRestoreActive() => SessionValid() && HasFocus(true);
        string? InputBlock(DetectedClient client, RoutedTap tap) => ButtonInputBlock(client, tap);
        string? ReturnBlock(DetectedClient client, RoutedTap tap) => ButtonInputBlock(client, tap, restoringPage: true);
        Task<bool> Send(RoutedTap[] taps, long observed) => BeginStep(taps, observed, Active, InputBlock) ?? Task.FromResult(false);
        Task<bool>? SendPageRestore(RoutedTap[] taps, long observed) => BeginStep(taps, observed, PageRestoreActive, ReturnBlock);

        Task<bool>? BeginStep(RoutedTap[] taps, long observed, Func<bool> allowed, Func<DetectedClient, RoutedTap, string?> block)
        {
            bool Valid() => allowed() && Environment.TickCount64 - observed < 400 &&
                taps.All(tap => roster.Any(c => c.ProcessId == tap.ProcessId && block(c, tap) == null &&
                    session.ShortcutClients.Any(now => Identity.Same(c, now) && !now.UserAssigned)));
            return Valid() ? session.SendGroupStep(command, taps, Valid).WaitAsync(token) : null;
        }

        try
        {
            if (prior != null) await prior.WaitAsync(token);
            groupCancellation = cancellation;
            // Never spend the observation freshness budget waiting for a held
            // key or a background read that started before the shortcut.
            while (priority.Draining && Active()) await Task.Delay(12, token);
            if (!Active())
            {
                if (buttonValid == null)
                {
                    var reason = !SessionValid() ? ShortcutIgnoreReason.GroupChanged : ShortcutIgnoreReason.FocusChanged;
                    RecordIgnoredShortcut(command.Trigger, reason, updateGroup: true);
                }
                return;
            }
            if (command == GroupCommand.Invite)
            {
                // Once the invites are out, the player can switch to another
                // connected character without interrupting the accepts.
                var invite = await GroupInviteRunner.Run(sender, roster, GroupTargetReader.CaptureMembership, c => GroupHotbutton.Read(c).InviteKey(),
                    (taps, observed, starting) => starting ? Send(taps, observed)
                        : BeginStep(taps, observed, PageRestoreActive, InputBlock) ?? Task.FromResult(false),
                    Active, PageRestoreActive, token, static (client, text) => new AbilityCommandGuard(client, text).Check,
                    InputBlock);
                if (buttonValid == null && invite.Ignored is { } ignored) RecordIgnoredShortcut(command.Trigger, ignored);
                ReportGroup(command, invite.Status);
                return;
            }
            bool anySent = false;
            var result = await GroupCommandRunner.Run(command, sender, roster, keys, GroupTargetReader.Capture,
                GroupTargetReader.PartyKey, Send, Active, token, restore ? c => GroupHotbutton.Read(c).LastTargetKey() : null,
                repeatAssist: repeatedAssist != null, waitForAssist: priority.RepeatsFor,
                pageRestoreActive: PageRestoreActive, sendPageRestore: SendPageRestore, pageInputReady: PageInputReady,
                inputBlock: InputBlock, pageInputBlock: ReturnBlock, pageLog: priority.RecordPageRestore,
                confirmedAssist: repeatedAssist != null ? priority.ObserveAssist(sender) : null,
                lookupLog: priority.RecordLookup, deliverySummary: count => anySent = count > 0,
                chatGuard: static (client, text) => new AbilityCommandGuard(client, text).Check);
            if (buttonValid == null && !anySent)
                RecordIgnoredShortcut(command.Trigger, roster.Length < 2 ? ShortcutIgnoreReason.NoReceiver : ShortcutIgnoreReason.GroupUnavailable);
            if (repeatedAssist == null || GroupStatus(command) != result) ReportGroup(command, result);
        }
        catch (OperationCanceledException)
        {
            if (buttonValid == null) RecordIgnoredShortcut(command.Trigger, ShortcutIgnoreReason.GroupChanged);
            ReportGroup(command, $"{command.Name} stopped. Check the connected characters.");
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
        {
            if (buttonValid == null) RecordIgnoredShortcut(command.Trigger, ShortcutIgnoreReason.ActionFailed);
            ReportGroup(command, $"{command.Name} stopped · " + error.Message);
        }
        finally { if (groupCancellation == cancellation) groupCancellation = null; }
    }

    // Called on the reader thread. Inspect focus only, never the chat draft.
    internal static bool PageInputReady(DetectedClient client)
    {
        if (!GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection))
            return GameViewWindows.InputRoot(Native.GetForegroundWindow().ToInt64()) != client.Window;
        try { return EqUiChatReader.ReadShortcutFocus(client) == ShortcutFocus.Game; }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return false; }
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
        if (message.Contains(GroupHotbutton.ShortcutPrompt, StringComparison.Ordinal)) ReportHotbarProblem(message);
        else UpdateInputStatus(message);
    }

    private string? lastHotbarProblem;
    private long lastHotbarNotice;
    internal void ReportHotbarProblem(string message)
    {
        if (exiting || disposed) return;
        UpdateInputStatus(message);
        long now = Environment.TickCount64;
        if (message == lastHotbarProblem && now - lastHotbarNotice < 15000) return;
        lastHotbarNotice = now;
        lastHotbarProblem = message;
        inputBalloon(5000, "Team Bar hotbar shortcuts", message, System.Windows.Forms.ToolTipIcon.Warning);
    }
}
