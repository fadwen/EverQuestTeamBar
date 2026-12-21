// A user-requested sequence. Each recipient has an independent action pause;
// one acknowledged batch is in flight at a time and no keys remain held during pauses.
internal sealed class ScheduledTapSequence
{
    private sealed class Recipient(RoutedTap[] steps)
    {
        internal readonly RoutedTap[] Steps = steps;
        internal int Next;
        internal long ReadyAt;
        internal bool Stopped;
    }
    private readonly Recipient[] recipients;
    private readonly RepeatInterval? repeat;
    private readonly Func<RepeatInterval, int> chooseRepeatDelay;
    private Recipient[] pending = [];
    internal ScheduledTapSequence() { recipients = []; chooseRepeatDelay = ChooseDelay; }
    internal ScheduledTapSequence(RoutedTap[] taps, Func<RepeatInterval, int>? chooseRepeatDelay = null)
    {
        // Retain the existing fan-out and per-character sequence limits.
        TapSequence.Create(taps);
        recipients = taps.GroupBy(t => t.ProcessId).Select(g => new Recipient(g.ToArray())).ToArray();
        repeat = taps[0].RepeatInterval;
        ActionSequenceSettings.ValidateRepeatInterval(repeat);
        if (taps.Any(t => t.RepeatInterval != repeat)) throw new InvalidDataException("A button needs one shared repeat interval.");
        this.chooseRepeatDelay = chooseRepeatDelay ?? ChooseDelay;
    }
    internal int Count => recipients.Where(r => !r.Stopped).Select(r => r.Steps.Length - r.Next).DefaultIfEmpty().Max();
    internal bool InFlight => pending.Length > 0;
    internal long NextReadyAt => recipients.Where(r => !r.Stopped && r.Next < r.Steps.Length)
        .Select(r => r.ReadyAt).DefaultIfEmpty(long.MaxValue).Min();
    internal IEnumerable<RoutedTap> ActiveRecipients => recipients.Where(r => !r.Stopped &&
        (repeat is not null || r.Next < r.Steps.Length || pending.Contains(r))).Select(r => r.Steps[0]);
    internal IEnumerable<RoutedTap> Due(long now) => recipients
        .Where(r => !r.Stopped && r.Next < r.Steps.Length && r.ReadyAt <= now).Select(r => r.Steps[r.Next]);

    internal bool StartingCycle(int pid) => recipients.Any(r => r.Steps[0].ProcessId == pid && r.Next == 0);
    internal bool Selecting(int pid) => recipients.Any(r => r.Steps[0].ProcessId == pid &&
        r.Next < r.Steps.Length && r.Steps[r.Next].TargetMember is not null);

    // A slot key is provisional. Only a fresh read confirming the named player
    // completes the action and starts its pause.
    internal void ObserveSelection(int pid, long now, bool confirmed)
    {
        var recipient = recipients.Single(r => r.Steps[0].ProcessId == pid);
        recipient.ReadyAt = now + (confirmed ? Math.Max(1, recipient.Steps[recipient.Next++].PauseAfterMilliseconds) : 60);
        ScheduleNextCycle(now);
    }

    internal void SkipCoolingSpell(long now)
    {
        if (InFlight || recipients.Length != 1 || recipients[0].Steps.Length != 1 || NextReadyAt > now)
            throw new InvalidOperationException("Only a due single spell can skip a cooldown cycle.");
        SkipCycle(recipients[0].Steps[0].ProcessId, now);
    }

    // Peers finish the cycle without waiting for the recipient that skips it.
    internal void SkipCycle(int processId, long now)
    {
        if (InFlight) throw new InvalidOperationException("Wait for release acknowledgement before skipping a cycle.");
        Recipient recipient = recipients.Single(r => r.Steps[0].ProcessId == processId);
        recipient.Next = recipient.Steps.Length;
        ScheduleNextCycle(now);
    }

    internal RoutedTap[] TakeReady(long now, Dictionary<int,RoutedTap>? selections = null)
    {
        if (InFlight) throw new InvalidOperationException("Wait for release acknowledgement before the next action.");
        pending = recipients.Where(r => !r.Stopped && r.Next < r.Steps.Length && r.ReadyAt <= now).ToArray();
        return pending.Select(r =>
        {
            var step = r.Steps[r.Next++];
            return step.TargetMember is null ? step : selections![step.ProcessId];
        }).ToArray();
    }
    private static void Released(Recipient recipient, long now)
    {
        var step = recipient.Steps[recipient.Next - 1];
        if (step.TargetMember is null) recipient.ReadyAt = checked(now + step.PauseAfterMilliseconds);
        else { recipient.Next--; recipient.ReadyAt = now + 100; }
    }
    internal void Acknowledge(long now)
    {
        foreach (var recipient in pending) Released(recipient, now);
        pending = [];
        ScheduleNextCycle(now);
    }
    // Results 2 (expired before key-down) and 3 (physical key already held)
    // confirm no action key was delivered; native completion also confirms
    // any preparatory modifiers have drained. Never replay successful peers.
    internal bool DeferUndelivered(long now, IReadOnlyDictionary<int, int> results)
    {
        if (repeat is null || pending.Length == 0 || results.Count != pending.Length
            || pending.Any(r => !results.TryGetValue(r.Steps[0].ProcessId, out int result) || result is not (1 or 2 or 3))
            || !results.Values.Any(result => result is 2 or 3)) return false;
        foreach (var recipient in pending)
        {
            if (results[recipient.Steps[0].ProcessId] == 1)
                Released(recipient, now);
            else
            {
                recipient.Next--;
                recipient.ReadyAt = checked(now + 1000);
            }
        }
        pending = [];
        ScheduleNextCycle(now);
        return true;
    }
    internal bool DeferUnsent(long now) => DeferUndelivered(now,
        pending.ToDictionary(r => r.Steps[0].ProcessId, _ => 2));
    private void ScheduleNextCycle(long now)
    {
        // A cycle includes every surviving recipient and its final action pause.
        // Choose a fresh delay once, after all keys in that cycle were released.
        var survivors = recipients.Where(r => !r.Stopped).ToArray();
        if (!InFlight && repeat is not null && survivors.Length > 0 && survivors.All(r => r.Next == r.Steps.Length))
        {
            int delay = chooseRepeatDelay(repeat);
            if (delay < repeat.MinimumMilliseconds || delay > repeat.MaximumMilliseconds)
                throw new InvalidOperationException("The repeat delay is outside its configured range.");
            long ready = checked(Math.Max(now, survivors.Max(r => r.ReadyAt)) + delay);
            foreach (var recipient in survivors) { recipient.Next = 0; recipient.ReadyAt = ready; }
        }
    }
    internal static int ChooseDelay(RepeatInterval interval) => Random.Shared.Next(interval.MinimumMilliseconds, interval.MaximumMilliseconds + 1);
    internal void Stop(int processId, long now = 0)
    {
        foreach (var recipient in recipients.Where(r => r.Steps[0].ProcessId == processId)) recipient.Stopped = true;
        ScheduleNextCycle(now);
    }
    internal void Clear()
    {
        foreach (var recipient in recipients) recipient.Stopped = true;
        pending = [];
    }
}
