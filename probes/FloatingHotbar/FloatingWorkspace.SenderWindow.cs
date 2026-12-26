using TeamBar;

internal sealed partial class FloatingWorkspace
{
    // Keep the actual focus handle for gesture checks, even when it belongs
    // to a child control of the verified main EQ window.
    internal readonly record struct SenderWindow(long Active, long Root, uint Owner, bool IsGame)
    {
        internal (DetectedClient? Leader, string? Problem) ResolveGroup(DetectedClient[] roster, long pressed,
            StandaloneButton button, bool repeat)
            => Resolve(roster, pressed, group: true, fixedLeader: repeat && button.Preset == GroupCommand.Assist
                ? button.RepeatAssistLeader : null);

        internal (DetectedClient? Leader, string? Problem) Resolve(DetectedClient[] roster, long pressed, bool group, string? fixedLeader = null)
        {
            if (pressed == 0 || Active == 0 || Owner == 0) return (null, "No active window. Click inside the sending EQ window first.");
            if (pressed != Active) return (null, "Focus changed. Keep the sending EQ window active and click again.");
            if (Owner == Environment.ProcessId) return (null, "Team Bar has focus. Click inside the sending EQ window first.");
            long root = Root;
            uint owner = Owner;
            var matches = roster.Where(c => c.Window == root).Take(2).ToArray();
            if (matches.Length == 0)
            {
                if (roster.Any(c => c.ProcessId == owner))
                    return (null, "Another window from this EQ client is active. Close dialogs and click inside the game.");
                return (null, IsGame ? "The active EQ window isn’t connected. Refresh characters in Settings → Diagnostics."
                    : "Another app has focus. Click inside the sending EQ window first.");
            }
            if (matches.Length != 1 || matches[0].ProcessId != owner)
                return (null, "The EQ window identity changed. Refresh characters in Settings → Diagnostics.");
            var sender = matches[0];
            if (group && (sender.UserAssigned || sender.ClientChannel != "Live"))
                return (null, "The leader needs automatic EQ Live detection. Check Screen Detection in Settings → Memory Reading.");
            // Validate the initiating EQ window before looking up the chosen leader.
            // Bind the resolved session once. Never fall back to whoever has focus.
            if (group && fixedLeader is { } name)
            {
                var candidates = roster.Where(c => c.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                if (candidates.Length > 1)
                    return (null, $"Multiple characters match {name}. Connect just one to lead repeated Assist.");
                if (candidates.Length != 1 || candidates[0].UserAssigned || candidates[0].ClientChannel != "Live")
                    return (null, $"Repeated Assist needs {name} connected and automatically detected on EQ Live.");
                sender = candidates[0];
            }
            if (group && !roster.Any(c => c.ProcessId != sender.ProcessId && !c.UserAssigned && c.ClientChannel == "Live"))
                return (null, "Leader verified. Connect another automatically detected Live character.");
            return (sender, null);
        }
    }

    // A game can take foreground before the first repeat key. Keep direct
    // selections for this workspace, independently of either repeat's lifetime.
    private DetectedClient? lastPlayed;
    internal void NoteCharacterSelection(nint window, int pid)
    {
        if (window == 0 || pid <= 0 || EqUiInputPause.Active) return;
        foreach (var client in current)
        {
            if (client.Window != window || client.ProcessId != pid || client.UserAssigned || client.ClientChannel != "Live") continue;
            lastPlayed = client;
            return;
        }
    }

    internal DetectedClient? AssistSelection(DetectedClient active)
    {
        if ((lastPlayed ?? repeatRun?.StartingCharacter) is not { } selected) return active;
        return current.FirstOrDefault(c => Identity.SameCharacterSession(selected, c));
    }

    private (DetectedClient? Leader, string? Problem) ResolveButtonLeader(SenderWindow focus, long pressed, StandaloneButton button, bool repeat)
    {
        var verified = focus.ResolveGroup(current, pressed, button, repeat);
        if (verified.Leader is not { } active || !repeat || button.Preset != GroupCommand.Assist || button.RepeatAssistLeader != null)
            return verified;
        return AssistSelection(active) is { } selected ? (selected, null) : (null, MissingAssistSelection);
    }

    internal const string MissingAssistSelection = "The last selected character is unavailable. Click inside the EQ window you want to assist.";

    private SenderWindow ReadSenderWindow()
    {
        long active = ReadInputForeground();
        GetWindowThreadProcessId((nint)active, out uint owner);
        long root = GameViewWindows.InputRoot(active);
        return new(active, root, owner, ClientSessions.IsEverQuestWindow((nint)root));
    }

    private void RecordSenderCheck(string action, string source, long pressed, SenderWindow focus, bool ok, string message, GroupCommand? command)
    {
        Write("sender_window_check", new { action, source, pressed, focus, connected = current.Length, ok, message });
        TeamBarApplication.Current?.RecordSenderCheck(action, source, current.Length, ok, message, command);
        if (!ok && focus.Active == pressed && focus.IsGame &&
            !current.Any(c => c.Window == focus.Root && c.ProcessId == focus.Owner) &&
            AppInputSession.Current is { } session && session.UsesWorkspace(this))
            session.RequestRosterRefresh(); // No replay. A new click must select the sender.
    }

    private string? FilterSender(ref RoutedTap[] taps, long pressed, string source)
    {
        if (!taps.Any(t => t.SkipActiveCharacter)) return null;
        var focus = ReadSenderWindow();
        var check = focus.Resolve(current, pressed, group: false);
        string? problem = check.Problem;
        if (check.Leader != null)
        {
            taps = Routing.ForForeground(taps, current, check.Leader.Window);
            if (taps.Length == 0) problem = "No other recipients. Connect another character or check this button’s recipients.";
        }
        RecordSenderCheck("All other characters", source, pressed, focus, problem == null, problem ?? "Sender excluded", null);
        return problem;
    }
}
