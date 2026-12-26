using TeamBar;

internal sealed partial class FloatingWorkspace
{
    internal Func<DetectedClient, GroupHotbutton.SavedBindings> ReadHotbarBindings = GroupHotbutton.ReadForGroup;
    internal Func<DetectedClient, bool> RestoreInputReady = TeamBarApplication.PageInputReady;

    // Temporary input conflicts do not consume either page attempt. Never use
    // the ordinary key wait here: switching to another EQ window is allowed.
    private void WaitForPageReturn(SequenceRun run, int pid, string reason, long now)
    {
        if (!run.InputWait.TryGetValue(pid, out var wait))
            run.InputWait[pid] = (now + 4000, 0);
        else if (now >= wait.Expires)
        {
            DiscardQueuedButtons(pid);
            run.Plan.Stop(pid, now);
            run.InputWait.Remove(pid);
            sequenceRecipientsSkipped = true;
            lastSequenceStopStatus = $"Hotbar page restore skipped · {reason}.";
            TeamBarApplication.Current?.ReportHotbarProblem(lastSequenceStopStatus);
            Write("hotbar_restore_skipped", new { pid, reason });
            return;
        }
        run.Plan.WaitForInput(pid, now);
    }

    private async Task<Dictionary<int, RoutedTap>> PrepareHotbarSteps(SequenceRun run,
        (RoutedTap[] Steps, int Index, HotbarSequence.PageAttempt? SentPage)[] checks, long due, long revision)
    {
        var taps = new Dictionary<int, RoutedTap>();
        var requests = checks.Select(c => (Step: c, Client: current.SingleOrDefault(client =>
            client.ProcessId == c.Steps[c.Index].ProcessId))).ToArray();
        var results = await Task.Run(() => requests.Select(request =>
        {
            var step = request.Step;
            try
            {
                if (request.Client is { UserAssigned: false, ClientChannel: "Live" } client &&
                    GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
                {
                    var files = ReadHotbarBindings(client);
                    var decision = HotbarSequence.Evaluate(step.Steps, step.Index, step.SentPage, TapClock(), files);
                    if (decision.Tap?.ReturnPageKey != null && !RestoreInputReady(client))
                        return new HotbarSequence.Decision(RestoreWait: "text input or focus unavailable");
                    return decision;
                }
            }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
            {
                return step.Steps[step.Index].ReturnPageKey != null
                    ? new HotbarSequence.Decision(RestoreWait: "EQ data unavailable")
                    : new HotbarSequence.Decision(Problem: "Cannot read EQ hotbar pages or key settings.");
            }
            return new HotbarSequence.Decision(Problem: "Verify the Live character and enable Spell Bar Data.");
        }).ToArray());
        if (revision != priorityRevision || !sequenceRuns.Contains(run) || !busy || !connected || cancelInFlight || IsDisposed || Disposing)
            return taps;
        long now = TapClock();
        for (int i = 0; i < requests.Length; i++)
        {
            var (step, client) = requests[i];
            var action = step.Steps[step.Index];
            int pid = action.ProcessId;
            var result = results[i];
            bool expired = now - due >= 400;
            if (result.Problem != null || (expired && action.ReturnPageKey == null) || client == null ||
                !current.Any(c => Identity.Same(client, c)) || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            {
                if (run.Plan.ActivePages.Contains(pid)) DiscardQueuedButtons(pid);
                run.Plan.Stop(pid, now);
                sequenceRecipientsSkipped = true;
                lastSequenceStopStatus = $"{action.Label} · {result.Problem ?? "Hotbar reading expired."}";
                TeamBarApplication.Current?.ReportHotbarProblem(lastSequenceStopStatus);
                Write("hotbar_step_skipped", new { pid, step.Index, reason = lastSequenceStopStatus });
            }
            else if (expired)
                WaitForPageReturn(run, pid, "page reading expired", now);
            else if (result.RestoreWait is { } wait)
                WaitForPageReturn(run, pid, wait, now);
            else
            {
                if (result.PreparedRoute is { } route) run.Plan.PrepareRoute(pid, route);
                if (result.Tap is { } tap)
                {
                    if (result.Attempt is { } attempt)
                    {
                        run.Plan.PreparePage(pid, attempt);
                        if (attempt.Retry) Write("hotbar_page_retry_requested", new { pid, step.Index, action.PageStep });
                    }
                    taps.Add(pid, tap);
                }
                else if (result.PageConfirmed is bool confirmed)
                {
                    run.Plan.ObserveSelection(pid, now, confirmed);
                    if (confirmed)
                    {
                        run.InputWait.Remove(pid);
                        Write("hotbar_page_confirmed", new { pid, action.PageStep, restored = action.ReturnPageKey != null });
                    }
                }
            }
        }
        return taps;
    }
}
