using PageAttempt = TeamBar.HotbarSequence.PageAttempt;

// A user-requested sequence. Each recipient has an independent action pause;
// one acknowledged batch is in flight at a time and no keys remain held during pauses.
internal sealed class ScheduledTapSequence
{
    private enum Participation { Active, Suspended, Stopped }
    private sealed class Recipient(RoutedTap[] steps)
    {
        internal readonly RoutedTap[] Original = steps;
        internal RoutedTap[] Steps = steps;
        internal int Next;
        internal long ReadyAt;
        internal PageAttempt? PreparedPage, SentPage;
        internal readonly bool UsesHotbar = steps.Any(t => t.PageStep != null || t.ButtonStep != null);
        internal readonly bool SwitchesPages = steps.Any(t => t.PageStep != null);
        internal bool Queued;
        internal bool PageInProgress => SwitchesPages && Active && Next < Steps.Length && (Next > 0 || SentPage != null);
        internal bool Typing => Active && Next < Steps.Length && Steps[Next].TextIndex > 1;
        internal bool Reserved => PageInProgress || Typing;
        internal Participation State;
        internal bool Active => State == Participation.Active;
        internal bool StopAfterReturn;
        internal bool Restoring => Steps[^1].ReturnPageKey != null &&
            (Next == Steps.Length || Steps[Next].ReturnPageKey != null);
        internal void ResetCycle(long ready)
        {
            Steps = Original;
            Next = 0;
            ReadyAt = ready;
            StopAfterReturn = false;
            PreparedPage = SentPage = null;
        }
    }
    private readonly Recipient[] recipients;
    private readonly RepeatInterval? repeat;
    private readonly Func<RepeatInterval, int> chooseRepeatDelay;
    private Recipient[] pending = [];
    // Only a newly scheduled cycle can accept a returning recipient. A key retry
    // or provisional group selection can also have Next == 0 mid-cycle.
    private long? nextCycleAt;
    internal bool HasSuspendedRecipients => recipients.Any(r => r.State == Participation.Suspended);
    internal ScheduledTapSequence() { recipients = []; chooseRepeatDelay = ChooseDelay; }
    internal ScheduledTapSequence(RoutedTap[] taps, Func<RepeatInterval, int>? chooseRepeatDelay = null)
    {
        recipients = TapSequence.Recipients(taps).Select(steps => new Recipient(steps)).ToArray();
        repeat = taps[0].RepeatInterval;
        ActionSequenceSettings.ValidateRepeatInterval(repeat);
        if (taps.Any(t => t.RepeatInterval != repeat)) throw new InvalidDataException("A button needs one shared repeat interval.");
        this.chooseRepeatDelay = chooseRepeatDelay ?? ChooseDelay;
    }
    internal int Count => recipients.Where(r => r.Active).Select(r => r.Steps.Length - r.Next).DefaultIfEmpty().Max();
    internal bool InFlight => pending.Length > 0;
    internal bool OnlyReturnsUndelivered(IReadOnlyDictionary<int, int>? results = null) => InFlight &&
        pending.All(r => r.Steps[r.Next - 1].ReturnPageKey != null ||
            (results != null && results.TryGetValue(r.Steps[0].ProcessId, out int code) && code == 1));
    // Holding the Assist leader must not move a configured pause, drop a
    // step, or allow an overdue key to slip through a slow target read.
    internal int? AwaitingAssist { get; set; }
    private long DueAt(Recipient r) => r.Queued || r.Steps[0].ProcessId == AwaitingAssist ? long.MaxValue : r.ReadyAt;
    internal bool HasReservations => recipients.Any(r => r.Reserved);
    internal IEnumerable<int> ReservedRecipients => recipients.Where(r => r.Reserved).Select(r => r.Steps[0].ProcessId);
    internal IEnumerable<int> ActivePages => recipients.Where(r => r.PageInProgress).Select(r => r.Steps[0].ProcessId);
    internal IEnumerable<int> Unstarted => recipients.Where(r => r.Active && r.Next == 0 && r.SentPage == null)
        .Select(r => r.Steps[0].ProcessId);
    // Keep page switches together and prevent another command from landing
    // between typed characters. Other recipients can still advance.
    internal void AssignTurns(HashSet<int> occupied, bool drainingGroup)
    {
        foreach (var r in recipients)
        {
            if (!r.Active || r.Next >= r.Steps.Length) continue;
            int pid = r.Steps[0].ProcessId;
            r.Queued = !r.Reserved && (drainingGroup || occupied.Contains(pid));
            if (!r.Queued) occupied.Add(pid);
        }
    }
    internal long NextReadyAt => recipients.Where(r => r.Active && r.Next < r.Steps.Length)
        .Select(DueAt).DefaultIfEmpty(nextCycleAt ?? long.MaxValue).Min();
    internal IEnumerable<RoutedTap> ActiveRecipients => recipients.Where(r => r.Active &&
        (repeat is not null || r.Next < r.Steps.Length || pending.Contains(r))).Select(r => r.Steps[0]);
    internal IEnumerable<RoutedTap> Due(long now) => recipients
        .Where(r => r.Active && r.Next < r.Steps.Length && DueAt(r) <= now).Select(r => r.Steps[r.Next]);

    internal IEnumerable<(RoutedTap[] Steps, int Index, PageAttempt? SentPage)> HotbarChecks(long now) =>
        recipients.Where(r => r.Active && r.UsesHotbar && r.Next < r.Steps.Length && DueAt(r) <= now)
            .Select(r => (r.Steps, r.Next, r.SentPage));

    // A higher priority action can preempt preparation. Start the confirmation
    // window and count a retry only after the native key has been released.
    internal void PreparePage(int pid, PageAttempt attempt) =>
        recipients.Single(r => r.Steps[0].ProcessId == pid).PreparedPage = attempt;

    internal void PrepareRoute(int pid, RoutedTap[] route) =>
        recipients.Single(r => r.Steps[0].ProcessId == pid).Steps = route;

    internal bool Restoring(int pid) => recipients.Any(r => r.Steps[0].ProcessId == pid && r.Restoring);

    internal bool StartingCycle(int pid) => recipients.Any(r => r.Steps[0].ProcessId == pid && r.Next == 0);
    internal const int ChatRefreshMilliseconds = 16;
    // Nothing was published. Leave the step index and any acknowledged page
    // switch intact, and re-resolve the actual shortcut at the next poll.
    internal void WaitForInput(int pid, long now, bool awaitingChat = false)
    {
        var recipient = recipients.Single(r => r.Steps[0].ProcessId == pid);
        recipient.PreparedPage = null;
        if (recipient.Next == 0 && recipient.SentPage == null) recipient.Steps = recipient.Original;
        // Do not make every other recipient of a repeat wait for a held
        // key. Keep page transactions in place so a return step cannot be lost.
        if (repeat != null && !recipient.UsesHotbar && !recipient.Typing && recipients.Any(r => r != recipient && r.Active))
            SkipCycle(pid, now);
        else recipient.ReadyAt = now + (awaitingChat && recipient.Typing ? ChatRefreshMilliseconds : 70);
    }
    internal bool Selecting(int pid) => recipients.Any(r => r.Steps[0].ProcessId == pid &&
        r.Next < r.Steps.Length && r.Steps[r.Next].TargetMember is not null);

    // Only a fresh read confirming the requested player or hotbar page
    // completes the action and starts its pause.
    internal void ObserveSelection(int pid, long now, bool confirmed)
    {
        var recipient = recipients.Single(r => r.Steps[0].ProcessId == pid);
        nextCycleAt = null;
        if (confirmed) recipient.PreparedPage = recipient.SentPage = null;
        recipient.ReadyAt = now + (confirmed ? Math.Max(1, recipient.Steps[recipient.Next++].PauseAfterMilliseconds) : 60);
        if (recipient.StopAfterReturn && recipient.Next == recipient.Steps.Length)
            recipient.State = Participation.Stopped;
        ScheduleNextCycle(now);
    }

    // A failed target check or blocked action must not bypass the return
    // requested by the user. Keep only pages actually reached, and let normal
    // live page, binding, identity and input checks authorize the return.
    // Explicit cancellation and disconnects never enter this path.
    internal bool TryFinishPages(int pid, long now, bool stopAfter)
    {
        var r = recipients.Single(r => r.Steps[0].ProcessId == pid);
        if (!r.Active || r.Restoring || r.Steps[^1].ReturnPageKey == null || pending.Contains(r)) return false;
        int count = r.Next + (r.SentPage != null ? 1 : 0);
        var performed = r.Steps[..count];
        var returns = r.Steps.Skip(r.Original.Length)
            .Where(t => performed.Any(s => s.PageStep?.Bar == t.PageStep!.Bar)).ToArray();
        if (returns.Length == 0) return false;
        r.Steps = [.. performed, .. returns];
        r.Next = count;
        r.PreparedPage = r.SentPage = null;
        r.StopAfterReturn = stopAfter;
        r.ReadyAt = now + 100;
        return true;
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
        nextCycleAt = null;
        recipient.PreparedPage = recipient.SentPage = null;
        recipient.Next = recipient.Steps.Length;
        ScheduleNextCycle(now);
    }

    internal RoutedTap[] TakeReady(long now, Dictionary<int,RoutedTap>? selections = null)
    {
        if (InFlight) throw new InvalidOperationException("Wait for release acknowledgement before the next action.");
        pending = recipients.Where(r => r.Active && r.Next < r.Steps.Length && DueAt(r) <= now).ToArray();
        if (pending.Length > 0) nextCycleAt = null;
        return pending.Select(r =>
        {
            var step = r.Steps[r.Next++];
            return step.RequiresConfirmation || step.ButtonStep != null ? selections![step.ProcessId] : step;
        }).ToArray();
    }
    private static void Released(Recipient recipient, long now)
    {
        var step = recipient.Steps[recipient.Next - 1];
        if (!step.RequiresConfirmation) recipient.ReadyAt = checked(now +
            Math.Max(recipient.Restoring ? 100 : 0, step.PauseAfterMilliseconds));
        else
        {
            if (step.PageStep != null && recipient.Active)
            {
                recipient.SentPage = recipient.PreparedPage! with { Deadline = now + 1100 };
                recipient.PreparedPage = null;
            }
            recipient.Next--;
            recipient.ReadyAt = now + 100;
        }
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
    internal bool DeferUndelivered(long now, IReadOnlyDictionary<int, int> results, bool finishManual = false)
    {
        if ((repeat is null && !finishManual) || pending.Length == 0 || results.Count != pending.Length
            || pending.Any(r => !results.TryGetValue(r.Steps[0].ProcessId, out int result) || result is not (1 or 2 or 3))
            || !results.Values.Any(result => result is 2 or 3)) return false;
        foreach (var recipient in pending)
        {
            // A return is idempotent. Put a rejected return through the same
            // live confirmation and single retry as a lost page key.
            if (results[recipient.Steps[0].ProcessId] == 1 || recipient.Steps[recipient.Next - 1].ReturnPageKey != null)
                Released(recipient, now);
            else if (repeat is null)
                recipient.State = Participation.Stopped;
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
        pending.ToDictionary(r => r.Steps[0].ProcessId, _ => 2), finishManual: OnlyReturnsUndelivered());

    // Only the controller's explicit pre-key rejection proves that no member
    // of the batch acted. Never rewind an acknowledged or ambiguous result.
    internal bool DeferHeldPageInput(long now, bool groupStep)
    {
        if (!InFlight || !groupStep && !pending.Any(r => r.SwitchesPages) ||
            pending.Any(r => !r.Active || r.Steps[r.Next - 1].TargetMember != null)) return false;
        foreach (var r in pending)
        {
            r.Next--;
            WaitForInput(r.Steps[0].ProcessId, now);
        }
        pending = [];
        return true;
    }
    private void ScheduleNextCycle(long now)
    {
        // A cycle includes every surviving recipient and its final action pause.
        // Choose a fresh delay once, after all keys in that cycle were released.
        if (InFlight || repeat is null || nextCycleAt.HasValue) return;
        var survivors = recipients.Where(r => r.Active).ToArray();
        if (survivors.Any(r => r.Next < r.Steps.Length) || survivors.Length == 0 && !HasSuspendedRecipients) return;
        int delay = chooseRepeatDelay(repeat);
        if (delay < repeat.MinimumMilliseconds || delay > repeat.MaximumMilliseconds)
            throw new InvalidOperationException("The repeat delay is outside its configured range.");
        long ready = checked(Math.Max(now, survivors.Select(r => r.ReadyAt).DefaultIfEmpty(now).Max()) + delay);
        nextCycleAt = ready;
        foreach (var recipient in survivors) recipient.ResetCycle(ready);
    }

    internal void Suspend(int processId, long now)
    {
        if (repeat is null) { Stop(processId, now); return; }
        var recipient = recipients.Single(r => r.Steps[0].ProcessId == processId);
        if (!recipient.Active) return;
        // Preserve Next until any pending key has been acknowledged.
        recipient.PreparedPage = recipient.SentPage = null;
        recipient.State = Participation.Suspended;
        ScheduleNextCycle(now);
    }

    internal int[] RejoinAvailable(long now, Func<int, bool> available)
    {
        if (nextCycleAt is not long due || now < due || InFlight || !HasSuspendedRecipients) return [];
        var returning = recipients.Where(r => r.State == Participation.Suspended && available(r.Steps[0].ProcessId)).ToArray();
        foreach (var recipient in returning)
        {
            recipient.ResetCycle(due);
            recipient.State = Participation.Active;
        }
        if (returning.Length == 0 && !recipients.Any(r => r.Active))
        {
            // No one can act this cycle. Wait another normal interval, without
            // queuing any missed steps or spinning on an expired deadline.
            nextCycleAt = null;
            ScheduleNextCycle(now);
        }
        return returning.Select(r => r.Steps[0].ProcessId).ToArray();
    }
    internal static int ChooseDelay(RepeatInterval interval) => Random.Shared.Next(interval.MinimumMilliseconds, interval.MaximumMilliseconds + 1);
    internal void Stop(int processId, long now = 0)
    {
        foreach (var recipient in recipients.Where(r => r.Steps[0].ProcessId == processId)) recipient.State = Participation.Stopped;
        ScheduleNextCycle(now);
    }
    internal void StopAll()
    {
        nextCycleAt = null;
        foreach (var recipient in recipients) recipient.State = Participation.Stopped;
    }
    internal void Clear()
    {
        StopAll();
        pending = [];
    }
}
