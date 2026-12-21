internal static class RepeatSchedulerTests
{
    internal static void Run(string output)
    {
        var checks = new List<string>();
        void Check(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException(reason);
            checks.Add(reason);
        }
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (Exception error) when (error is InvalidOperationException or InvalidDataException)
            { Check(true, reason); return; }
            Check(false, reason);
        }
        var interval = new RepeatInterval(1000, 2000);
        var first = new RoutedTap(11, "ash-shaman", "Ash", "1", 2) { RepeatInterval = interval };
        var second = first with { Key = "2", Scan = 3 };
        var other = first with { ProcessId = 22, PersonaId = "elm-shaman", Label = "Elm", Key = "Alt+3", Scan = 4, Modifiers = 4 };

        int samples = 0;
        int Sample(RepeatInterval range)
        {
            Check(range == interval, "The delay sampler receives the button's configured interval.");
            return ++samples == 1 ? 1000 : 2000;
        }
        var plan = new ScheduledTapSequence([first with { PauseAfterMilliseconds = 5000 }, second with { PauseAfterMilliseconds = 4000 }], Sample);
        Check(plan.TakeReady(10000).Single().Key == "1" && samples == 0 && plan.InFlight,
            "The initial cycle starts with its first action and no repeat delay is sampled prematurely.");
        Reject(() => plan.TakeReady(999999), "Even a distant deadline cannot overlap an unacknowledged keypress.");
        plan.Acknowledge(10100);
        Check(plan.TakeReady(15099).Length == 0 && samples == 0,
            "An action's five-second pause starts at release acknowledgement and cannot be shortened by repetition.");
        Check(plan.TakeReady(15100).Single().Key == "2" && samples == 0,
            "Each cycle runs its second configured action in order before any repeat delay is chosen.");
        plan.Acknowledge(15200);
        Check(samples == 1 && plan.NextReadyAt == 20200 && plan.Count == 2 && !plan.InFlight,
            "The final action's four-second pause is followed by the sampled one-second repeat delay.");
        plan.Acknowledge(16000);
        Check(samples == 1 && plan.NextReadyAt == 20200 && plan.TakeReady(20199).Length == 0,
            "Polling or a duplicate empty acknowledgement cannot resample or shorten the next cycle's deadline.");
        Check(plan.TakeReady(20200).Single().Key == "1", "The next full cycle starts exactly at its allowed deadline.");
        plan.Acknowledge(20300);
        Check(plan.TakeReady(25300).Single().Key == "2", "The repeated cycle preserves the complete configured action order.");
        plan.Acknowledge(25400);
        Check(samples == 2 && plan.NextReadyAt == 31400,
            "The next completed cycle draws a fresh two-second sample instead of reusing the previous delay.");
        plan.Clear(); plan.Acknowledge(1000000);
        Check(plan.Count == 0 && !plan.InFlight && !plan.ActiveRecipients.Any() && plan.TakeReady(long.MaxValue).Length == 0 && samples == 2,
            "Clearing a waiting repeat permanently removes its recipients and cannot schedule another cycle.");

        foreach (int boundary in new[] { 1000, 2000 })
        {
            int calls = 0;
            plan = new([first], _ => { calls++; return boundary; });
            plan.TakeReady(100); plan.Acknowledge(200);
            Check(calls == 1 && plan.NextReadyAt == 200 + boundary && plan.TakeReady(199 + boundary).Length == 0,
                $"The inclusive {boundary}-millisecond repeat endpoint never sends one millisecond early.");
            Check(plan.TakeReady(200 + boundary).Single().ProcessId == 11,
                $"The inclusive {boundary}-millisecond repeat endpoint becomes eligible at the exact deadline.");
        }
        foreach (int invalid in new[] { 999, 2001 })
        {
            plan = new([first], _ => invalid); plan.TakeReady(0);
            Reject(() => plan.Acknowledge(1), $"An out-of-range sampled delay of {invalid} milliseconds is rejected.");
        }
        Reject(() => new ScheduledTapSequence([first with { RepeatInterval = new(999, 2000) }]),
            "A subsecond repeat cannot reach the scheduler even through a direct runtime request.");
        Reject(() => new ScheduledTapSequence([first, other with { RepeatInterval = new(2000, 3000) }]),
            "A single button cannot carry contradictory repeat ranges for different recipients.");

        samples = 0;
        plan = new([first with { PauseAfterMilliseconds = 6000 }, other with { PauseAfterMilliseconds = 3000 },
            other with { Key = "Alt+4", Scan = 5, PauseAfterMilliseconds = 1000 }], _ => { samples++; return 1500; });
        Check(plan.TakeReady(0).Select(t => t.ProcessId).SequenceEqual([11, 22]),
            "A cycle fans out at most one action per recipient in its initial batch.");
        plan.Acknowledge(100);
        Check(samples == 0 && plan.ActiveRecipients.Select(t => t.ProcessId).Order().SequenceEqual([11, 22]),
            "A recipient that finished its own actions remains target-monitored while the rest of a repeat cycle finishes.");
        Check(plan.TakeReady(3099).Length == 0 && samples == 0,
            "The faster recipient cannot restart while another recipient still has an action waiting.");
        Check(plan.TakeReady(3100).Single().ProcessId == 22 && samples == 0,
            "Only the unfinished recipient advances inside the current cycle.");
        plan.Acknowledge(3200);
        Check(samples == 1 && plan.NextReadyAt == 7600 && plan.TakeReady(7599).Length == 0,
            "The shared cycle waits for every final action pause, including one outlasting the last acknowledgement, then adds one shared random delay.");
        Check(plan.TakeReady(7600).Select(t => t.ProcessId).SequenceEqual([11, 22]),
            "Surviving recipients start the next cycle together after the whole-button barrier.");
        plan.Clear();

        samples = 0;
        plan = new([first, other with { PauseAfterMilliseconds = 5000 }, other], _ => { samples++; return 1000; });
        plan.TakeReady(0); plan.Acknowledge(10);
        Check(samples == 0, "Finishing one recipient does not schedule a repeat before unfinished recipients are handled.");
        plan.Stop(22, 100);
        Check(samples == 1 && plan.NextReadyAt == 1100 && plan.ActiveRecipients.Single().ProcessId == 11,
            "Cancelling the unfinished recipient allows the completed survivor to repeat after a fresh delay from cancellation.");
        plan.Stop(22, 500);
        Check(samples == 1 && plan.NextReadyAt == 1100 && plan.TakeReady(1099).Length == 0,
            "Repeated cancellation of the same recipient neither re-enrolls it nor redraws the repeat delay.");
        for (int cycle = 0; cycle < 3; cycle++)
        {
            long due = plan.NextReadyAt;
            Check(plan.TakeReady(due).Single().ProcessId == 11,
                "A stopped recipient stays excluded from every later cycle while its surviving peer continues.");
            plan.Acknowledge(due + 10);
        }
        plan.Stop(11, plan.NextReadyAt - 500);
        int samplesAfterStop = samples;
        plan.Acknowledge(long.MaxValue);
        Check(plan.Count == 0 && !plan.ActiveRecipients.Any() && plan.TakeReady(long.MaxValue).Length == 0 && samples == samplesAfterStop,
            "Stopping the last survivor ends repetition without waiting for or creating another cycle.");

        samples = 0;
        plan = new([first, other], _ => { samples++; return 1000; });
        plan.TakeReady(0); plan.Stop(11, 10);
        Check(plan.InFlight && samples == 0, "Stopping a recipient cannot overlap a batch that still awaits native release.");
        plan.Acknowledge(20);
        Check(samples == 1 && plan.NextReadyAt == 1020 && plan.TakeReady(1020).Single().ProcessId == 22,
            "After native release, only the surviving recipient enters the next cycle.");
        plan.Clear();
        plan.Acknowledge(1030);
        Check(plan.Count == 0 && !plan.InFlight && samples == 1 && plan.TakeReady(long.MaxValue).Length == 0,
            "Clearing an in-flight managed plan cannot restart it when the late acknowledgement arrives.");

        plan = new([first with { RepeatInterval = null, PauseAfterMilliseconds = 50 }, second with { RepeatInterval = null, PauseAfterMilliseconds = 4000 }],
            _ => throw new InvalidOperationException("A finite sequence must never sample a repeat delay."));
        plan.TakeReady(0); plan.Acknowledge(10);
        Check(plan.TakeReady(59).Length == 0 && plan.TakeReady(60).Single().Key == "2",
            "Ordinary finite sequences retain their acknowledgement-based action pauses.");
        plan.Acknowledge(70);
        Check(plan.Count == 0 && !plan.InFlight && plan.TakeReady(long.MaxValue).Length == 0,
            "A normal-click finite sequence ends once, with no repeat and no final unused pause.");
        plan = new([first, second, other], _ => 1000);
        plan.TakeReady(0);
        Check(!plan.DeferUndelivered(10, new Dictionary<int, int> { [11] = 1 }) && plan.InFlight,
            "An incomplete native result cannot authorize a retry or consume the pending batch.");
        Check(!plan.DeferUndelivered(10, new Dictionary<int, int> { [11] = 1, [22] = 4 }) && plan.InFlight,
            "Cancellation or uncertain delivery must never be retried.");
        Check(plan.DeferUndelivered(10, new Dictionary<int, int> { [11] = 1, [22] = 2 }),
            "A completed partial batch can defer only its expired recipient.");
        Check(plan.TakeReady(10).Single().Key == "2", "A successful peer advances without replaying its first key.");
        plan.Acknowledge(20);
        Check(plan.TakeReady(1009).Length == 0 && plan.TakeReady(1010).Single().ProcessId == 22,
            "Only the undelivered recipient retries, after a full second.");
        Check(plan.DeferUndelivered(1020, new Dictionary<int, int> { [22] = 3 }),
            "A confirmed physical-key conflict is also safe to defer.");
        Check(plan.TakeReady(2020).Single().ProcessId == 22, "The failed peer retains its original action on a second retry.");
        plan.Acknowledge(2030);
        Check(plan.NextReadyAt == 3030 && plan.TakeReady(3030).Length == 2,
            "The next repeat cycle starts only after all surviving recipients finish.");
        plan.Stop(22, 3040);
        Check(plan.DeferUnsent(3040), "A preflight rejection can defer a fully unsent repeat batch.");
        Check(plan.TakeReady(4040).Single().ProcessId == 11, "Deferral never revives a stopped recipient.");
        plan.Clear();
        Check(!plan.DeferUnsent(5000) && plan.TakeReady(9999).Length == 0, "Cancellation cannot be undone by a late deferral.");
        plan = new([first, second, other], _ => 1000);
        plan.SkipCycle(11, 0);
        Check(plan.TakeReady(0).Single().ProcessId == 22, "A recipient without a target skips its whole cycle without holding up its peer.");
        bool refused = false; try { plan.SkipCycle(11, 5); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "A cycle cannot be skipped while a key awaits native release.");
        plan.Acknowledge(10);
        Check(plan.NextReadyAt == 1010 && plan.TakeReady(1010).Select(t => t.Key).Order().SequenceEqual(new[] { first.Key, other.Key }.Order()),
            "A skipped recipient rejoins the next cycle from its first action.");
        plan.Acknowledge(1020); plan.Clear();
        plan = new([first, other], _ => 1000); plan.SkipCycle(11, 0); plan.SkipCycle(22, 0);
        Check(plan.NextReadyAt == 1000 && plan.ActiveRecipients.Count() == 2, "Skipping every recipient keeps the repeat alive at its usual interval.");
        plan = new([first with { RepeatInterval = null }]); plan.TakeReady(0);
        Check(!plan.DeferUnsent(10) && plan.InFlight, "Finite clicks never acquire automatic retry behavior.");
        CollectorFormat.WriteNew(output, new { passed = true, checks, gameplayInput = false, processMemoryRead = false, processMemoryWritten = false });
    }
}
