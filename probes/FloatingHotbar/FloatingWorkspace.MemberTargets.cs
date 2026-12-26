using TeamBar;

internal sealed partial class FloatingWorkspace
{
    internal Func<DetectedClient, GroupSnapshot> ReadActionGroup = GroupTargetReader.Capture;
    internal Func<DetectedClient, int, string> ReadPartyKey = GroupTargetReader.PartyKey;

    private async Task<Dictionary<int,RoutedTap>> PrepareMemberTargets(SequenceRun run, RoutedTap[] actions, long due, long revision)
    {
        var selections = new Dictionary<int,RoutedTap>();
        var requests = actions.Select(action => (Action: action,
            Client: current.SingleOrDefault(c => c.ProcessId == action.ProcessId),
            Previous: (action.TargetMember is null ? run.Confirmed : run.Selecting).GetValueOrDefault(action.ProcessId))).ToArray();
        var results = await Task.Run(() => requests.Select(request =>
        {
            try
            {
                if (request.Client is { } client && !client.UserAssigned && GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
                    return MemberTarget.Evaluate(request.Action, ReadActionGroup(client), request.Previous, due,
                        slot => ReadPartyKey(client, slot));
            }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
            {
                return new MemberTarget.Decision(null, Error: error is InvalidDataException ? error.Message : "Cannot read group or keys.");
            }
            return new MemberTarget.Decision(null, Error: "Verify Live character and enable spell bar data.");
        }).ToArray());
        // Discard preempted reads before recording a selection that was never sent.
        if (revision != priorityRevision || !sequenceRuns.Contains(run) || !busy || !connected || cancelInFlight || IsDisposed || Disposing) return selections;
        long now = TapClock();
        for (int i = 0; i < requests.Length; i++)
        {
            var (action, client, _) = requests[i];
            var result = results[i];
            int pid = action.ProcessId;
            if (result.Error is not null || now - due >= 400 || client is null ||
                !current.Any(c => Identity.Same(c, client)) || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            {
                EndBlockedAction(run, pid, now);
                sequenceRecipientsSkipped = true;
                lastSequenceStopStatus = $"{action.Label} · {result.Error ?? "Group reading expired."}";
                Write("group_target_skipped", new { pid, reason = lastSequenceStopStatus });
                continue;
            }
            if (action.TargetMember is null) continue;
            if (result.Select is { } slotKey)
            {
                run.Selecting[pid] = result.Expected!;
                selections.Add(pid, slotKey);
                continue;
            }
            if (result.Confirmed)
            {
                run.Selecting.Remove(pid);
                run.Confirmed[pid] = result.Expected!;
                run.Targets.Remove(pid); run.Waiting.Remove(pid);
            }
            run.Plan.ObserveSelection(pid, now, result.Confirmed);
        }
        return selections;
    }
}
