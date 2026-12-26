using TeamBar;

internal sealed partial class FloatingWorkspace
{
    // A repeated Assist is a series of fresh group observations, never a
    // scheduled series of F-keys. It has its own clock alongside repeatRun.
    private sealed class AssistRepeat(string key, RepeatInterval interval, long sourceWindow,
        bool keyboard, DetectedClient leader, Func<bool> valid, Func<DetectedClient, Func<bool>, Task?> request)
    {
        internal readonly string Key = key;
        internal readonly RepeatInterval Interval = interval;
        internal readonly long SourceWindow = sourceWindow;
        internal readonly bool Keyboard = keyboard;
        internal readonly DetectedClient Leader = leader;
        internal readonly Func<bool> Valid = valid;
        internal long? FocusLostAt;
        internal readonly Func<DetectedClient, Func<bool>, Task?> Request = request;
        internal Task? Cycle;
        internal int CyclesStarted;
        internal long Due;
    }

    private AssistRepeat? assistRepeat;
    private string? AssistLeaderName => assistRepeat?.Leader.Character.Name;
    private string AssistRepeatStatus => $"Assisting {AssistLeaderName} · click to stop";

    private (bool Ok, string Message) DispatchGroupButton(StandaloneButton button, nint foreground,
        Func<bool> unchanged, bool repeat, long sourceWindow = 0, bool keyboard = false)
    {
        if (button.Preset is not { } command) return (false, "The button changed. Refresh it and click again.");
        var app = TeamBarApplication.Current;
        var session = AppInputSession.Current;
        string source = keyboard ? "shortcut" : sourceWindow == 0 ? "floating button" : "dock";
        var senderCheck = ReadSenderWindow();
        (bool Ok, string Message) Result(bool ok, string message)
        {
            RecordSenderCheck(command.Name, source, foreground.ToInt64(), senderCheck, ok, message, command);
            return (ok, message);
        }
        if (app == null || session?.UsesWorkspace(this) != true || !session.Ready)
            return Result(false, "The sender changed. Wait for it to reconnect and click again.");
        if (!unchanged()) return Result(false, "The button or dock changed. Wait for it to refresh and click again.");
        var check = ResolveButtonLeader(senderCheck, foreground.ToInt64(), button, repeat);
        if (check.Leader is not { } leader) return Result(false, check.Problem!);
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return Result(false, "Enable Spell Bar Data in Settings → Memory Reading to verify group members and targets.");
        if (!repeat || command != GroupCommand.Assist)
        {
            var request = app.GroupShortcut(command, (nint)leader.Window, unchanged);
            return Result(request.Work != null, request.Message);
        }
        if (assistRepeat != null) return Result(false, "Stop the other repeating Assist button first.");
        var receivers = TeamBarApplication.AssistRecipients(current, leader, button);
        if (!receivers.Any(c => c.ProcessId != leader.ProcessId && !c.UserAssigned && c.ClientChannel == "Live"))
            return Result(false, $"Select another connected character to assist {leader.Character.Name} on repeat.");
        var run = new AssistRepeat(RepeatActionKeys.Saved(button.Id), button.RepeatInterval ?? ActionSequenceSettings.DefaultRepeatInterval,
            sourceWindow, keyboard, leader,
            () => GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) && AppInputSession.Current?.UsesWorkspace(this) == true,
            (sender, valid) =>
            {
                if (!unchanged()) { StopAssistRepeat("settings_changed"); return null; }
                return app.GroupShortcut(command, (nint)sender.Window, () => valid() && unchanged(), button).Work;
            });
        assistRepeat = run;
        Write("assist_repeat_started", new { actionKey = run.Key, keyboard, leaderProcessId = leader.ProcessId,
            fixedLeader = button.RepeatAssistLeader != null, startedBy = senderCheck.Owner,
            selection = button.RepeatAssistLeader != null ? "fixed" : lastPlayed != null ? "player" :
                repeatRun?.StartingCharacter != null ? "repeat start" : "foreground" });
        Invalidate();
        CheckAssistRepeat();
        return ReferenceEquals(run, assistRepeat) ? Result(true, AssistRepeatStatus) : Result(false, "Assist stopped · check the sending character.");
    }

    private void CheckAssistRepeat()
    {
        if (assistRepeat is not { } run) return;
        bool HasFocus() => TeamBarApplication.GroupFocusAllowed(GameViewWindows.InputRoot(ReadInputForeground()), run.Leader, current, repeatedAssist: true);
        bool HasSource() => ReferenceEquals(assistRepeat, run) && Ready && !cancelInFlight && !EqUiInputPause.Active && run.Valid() &&
            current.Any(c => !c.UserAssigned && Identity.Same(run.Leader, c)) &&
            (run.SourceWindow == 0 || IsWindow((nint)run.SourceWindow) && IsWindowVisible((nint)run.SourceWindow));
        bool Valid() => HasSource() && HasFocus();
        if (!HasSource()) { StopAssistRepeat("source_changed"); return; }
        // Windows can briefly focus the task switcher or no window at all.
        // Never send during that gap, and stop if focus stays outside EQ.
        if (!HasFocus())
        {
            long now = TapClock();
            run.FocusLostAt ??= now;
            if (now - run.FocusLostAt.Value >= 1000) StopAssistRepeat("focus_changed");
            return;
        }
        run.FocusLostAt = null;
        if (run.Cycle is { } prior)
        {
            if (!prior.IsCompleted) return;
            if (!prior.IsCompletedSuccessfully) { StopAssistRepeat("command_failed"); return; }
            run.Cycle = null;
            run.Due = TapClock() + (ChooseRepeatDelay ?? ScheduledTapSequence.ChooseDelay)(run.Interval);
        }
        if (TapClock() < run.Due || groupReservations != 0 || sequenceRuns.Any(r => r.KeyboardShortcut &&
            (r.Plan.InFlight || r.Plan.NextReadyAt <= TapClock() || r.Selecting.Count != 0 || r.Confirmed.Count != 0))) return;
        try
        {
            if (!CheckIdentities() || !HasSource()) { StopAssistRepeat("identity_changed"); return; }
            if (HasFocus())
            {
                run.Cycle = run.Request(run.Leader, Valid);
                if (run.Cycle != null) run.CyclesStarted++;
            }
        }
        catch (InputSettingsPendingException) { run.Due = TapClock() + 100; }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { StopAssistRepeat("settings_unavailable"); }
    }

    private void StopAssistRepeat(string reason)
    {
        if (assistRepeat is not { } run) return;
        assistRepeat = null;
        Write("assist_repeat_stopped", new { actionKey = run.Key, reason });
        status = "Assist repeat stopped";
        Invalidate();
    }
}
