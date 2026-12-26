using TeamBar;

internal sealed partial class FloatingWorkspace
{
    private sealed record AssistGoal(AssistRepeat Assist, DetectedClient Client, GroupSnapshot Leader);
    private sealed record AssistWait(AssistRepeat Assist, int Cycle, long Until);

    // The group reservation holds normal keys until this callback has run.
    // Bind the result to these exact two repeats, including the pinned leader.
    private Action<GroupSnapshot, DetectedClient[]>? ObserveAssist(DetectedClient leader, GroupReservation hold)
    {
        if (assistRepeat is not { } assist || repeatRun is not { } run || !Identity.Same(leader, assist.Leader) ||
            !run.Plan.ActiveRecipients.Any(t => t.StopOnTargetChange))
            return null;
        return (snapshot, recipients) =>
        {
            if (!hold.Valid || assistRepeat != assist || repeatRun != run || snapshot.Target == null) return;
            foreach (var client in recipients.Append(leader))
            {
                int pid = client.ProcessId;
                if (!run.Plan.ActiveRecipients.Any(t => t.ProcessId == pid && t.StopOnTargetChange) ||
                    !run.Targets.ContainsKey(pid) || !current.Any(c => Identity.Same(c, client))) continue;
                run.Assisted[pid] = new(assist, client, snapshot);
            }
        };
    }

    // An Assist result is only a one-use expectation. A fresh action reading
    // must pass every normal check except equality with the previous target.
    // Return true only when this recipient needs to wait without sending.
    private bool HandleAssistTarget(SequenceRun run, int pid, DetectedClient? client, TargetCapture? capture,
        ref ActionTargetFailure failure)
    {
        run.Assisted.Remove(pid, out var expected);
        if (failure != ActionTargetFailure.TargetChanged)
        {
            if (run.WaitingForAssist?.Assist.Leader.ProcessId == pid) run.WaitingForAssist = null;
            return false;
        }
        if (assistRepeat is not { } assist || client == null || capture?.Target is not { } target ||
            !run.Targets.TryGetValue(pid, out var before) || before.Zone != capture.Zone ||
            run.Selecting.ContainsKey(pid) || run.Confirmed.ContainsKey(pid) || run.Plan.Selecting(pid) ||
            run.SpellTarget == SpellTargetKind.Npc && target.RawType != 1 ||
            run.SpellTarget == SpellTargetKind.Player && target.RawType != 0)
            return false;

        bool leader = Identity.Same(client, assist.Leader);
        if (expected != null && expected.Assist == assist && Identity.Same(client, expected.Client) &&
            capture.Zone == expected.Leader.Zone && GroupCommandRunner.SameTarget(target, expected.Leader.Target))
        {
            if (leader) run.WaitingForAssist = null;
            run.Targets[pid] = capture;
            failure = ActionTargetFailure.None;
            Write("repeat_assist_target_confirmed", new { pid, leader });
            return false;
        }

        // The sender can change targets seconds before the next Assist is due.
        // Only the sender may wait, and only until that next cycle runs.
        if (!leader || expected != null) return false;
        long now = TapClock();
        if (run.WaitingForAssist == null)
        {
            run.WaitingForAssist = new(assist, assist.CyclesStarted, now + assist.Interval.MaximumMilliseconds + 2000);
            Write("repeat_waiting_for_assist", new { pid });
        }
        var wait = run.WaitingForAssist;
        if (wait.Assist != assist || wait.Cycle != assist.CyclesStarted || now >= wait.Until) return false;
        return true;
    }
}
