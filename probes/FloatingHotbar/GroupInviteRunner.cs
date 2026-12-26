namespace TeamBar;

// Clear targets, invite by name, wait a beat, accept, then confirm the group.
// Characters accept with EQ's Invite/Follow key, or type /invite without that key.
// Either one acts on a selected player instead, so nobody accepts with a target.
// Pressed with no target and no invite, both do nothing, so an early try is safe.
internal static class GroupInviteRunner
{
    // Most invites arrive within a second. Retries cover the slower ones without
    // making every invite wait for the worst case. Typing takes longer than a key.
    internal sealed record Timing(int ClearMs = 850, int InputWaitMs = 1000, int ArrivalMs = 1000, int RetryMs = 1000, int JoinMs = 2000,
        int FocusMs = GroupCommandRunner.FocusWaitMs);
    // Ignored is null when invites were sent or there was nothing to do.
    internal sealed record Result(string Status, ShortcutIgnoreReason? Ignored = null);
    private const int GroupSize = 6, ClearAttempts = 2, KeyAccepts = 5, TypedAccepts = 3, FinalReads = 5;
    private const string Command = "/invite";
    private const string Unread = "Group or target reading unavailable.";
    private const string Undelivered = "Sender busy, focus changed or delivery unconfirmed.";
    private const string NewTarget = "Selected a target before accepting. Check EQ chat and accept the invite there.";
    private const string OtherGroup = "Already in another group. Leave it before inviting.";
    private const string Full = "The group is full.";
    private const string NotJoined = "Did not join. Check EQ chat for the reason.";

    private sealed class Typing(DetectedClient client, TypeTextStep text, GroupCommandRunner.CheckChat check, long giveUp)
    {
        internal DetectedClient Client => client;
        internal RoutedTap[] Keys { get; } = text.Expand(GroupCommandRunner.Tap(client, "/")).ToArray();
        internal GroupCommandRunner.CheckChat Check => check;
        internal int Index;
        // Restarted by each acknowledged key. EQ can take a moment to close chat after the last command.
        internal long GiveUp = giveUp;
        internal string? Problem;
        internal bool Finished => Problem != null || Index == Keys.Length;
    }

    internal static async Task<Result> Run(DetectedClient sender, DetectedClient[] roster,
        Func<DetectedClient, GroupMembership> capture, Func<DetectedClient, string?> acceptKey, Func<RoutedTap[], long, bool, Task<bool>> send,
        Func<bool> inviting, Func<bool> accepting, CancellationToken token,
        Func<DetectedClient, TypeTextStep, GroupCommandRunner.CheckChat> chatGuard,
        Func<DetectedClient, RoutedTap, string?>? inputBlock = null, Timing? timing = null)
    {
        timing ??= new();
        var issues = new List<string>();
        string leader = sender.Character.Name;
        // Keep one reason per character. Someone who joined anyway is not a problem to report.
        var skipped = new Dictionary<DetectedClient, string>();
        void Skip(DetectedClient client, string reason) => skipped[client] = reason;
        Result Report(string summary, ShortcutIgnoreReason? ignored = null) => new(string.Join(" ", issues.Prepend($"Invite · {summary}")
            .Concat(skipped.Select(s => $"{s.Key.Character.Name} · {s.Value}"))), ignored);

        if (roster.All(c => c.ProcessId == sender.ProcessId))
            return Report("Connect another character in Action Buttons.", ShortcutIgnoreReason.NoReceiver);
        var group = await Task.Run(() => capture(sender), token);
        var pending = new List<DetectedClient>();
        foreach (var client in roster.Where(c => c.ProcessId != sender.ProcessId && !group.Includes(c.Character.Name)))
        {
            if (client.UserAssigned || client.ClientChannel != "Live") Skip(client, "Needs a verified Live session.");
            else if (!client.Character.Name.All(char.IsAsciiLetter)) Skip(client, "This name can’t be typed in an invite.");
            else pending.Add(client);
        }
        if (pending.Count == 0)
            return skipped.Count > 0 ? Report("No one to invite.", ShortcutIgnoreReason.GroupUnavailable)
                : Report($"Everyone connected is already in {leader}’s group.");
        if (group.Leader is { } current && !current.Equals(leader, StringComparison.OrdinalIgnoreCase))
            return Report($"{current} leads this group. Invite from that character or leave the group first.", ShortcutIgnoreReason.GroupUnavailable);
        int free = GroupSize - 1 - group.Others.Length;
        if (free <= 0) return Report(Full, ShortcutIgnoreReason.GroupUnavailable);

        // From here on, everyone in pending is either joined or named in the report.
        // An interruption keeps the results so far, and invited characters can still accept.
        var invited = new Dictionary<DetectedClient, long>();
        var joined = new HashSet<DetectedClient>();
        bool interrupted = false;
        string stoppedBefore = "";
        try
        {
            // A character who can't be invited leaves their place to the next one.
            var ready = new List<DetectedClient>();
            for (int next = 0; next < pending.Count && ready.Count < free;)
            {
                var candidates = pending.Skip(next).Take(free - ready.Count).ToList();
                next += candidates.Count;
                ready.AddRange(await ClearTargets(candidates));
                if (ready.Count == free)
                    foreach (var client in pending.Skip(next)) Skip(client, Full);
            }
            foreach (var client in ready)
            {
                stoppedBefore = $" before {client.Character.Name}";
                // EQ ignores case in names. Lowercase needs no Shift key.
                var command = NewText(sender, $"{Command} {client.Character.Name.ToLowerInvariant()}");
                await Type([command], inviting, starting: true);
                if (command.Problem is not { } problem) { invited[client] = Environment.TickCount64; continue; }
                // An unfinished command can still be in the sender's chat. Never type another one after it.
                issues.Add($"{leader} · Invites stopped{stoppedBefore}. {problem}");
                break;
            }
        }
        catch (Exception error) when (Interruption(error))
        {
            interrupted = true;
            issues.Add($"{leader} · Invites stopped{stoppedBefore}. {Reason(error)}");
        }
        foreach (var client in pending.Where(c => !invited.ContainsKey(c))) skipped.TryAdd(client, "Not invited.");

        await Accept();
        await ConfirmMissing();
        foreach (var client in joined) skipped.Remove(client);
        return Report($"{joined.Count} of {pending.Count} joined {leader}.", invited.Count > 0 ? null
            : interrupted ? ShortcutIgnoreReason.GroupChanged : ShortcutIgnoreReason.GroupUnavailable);

        static bool Interruption(Exception error) => error is OperationCanceledException || GroupCommandRunner.ReadFailure(error);
        static string Reason(Exception error) => error is OperationCanceledException ? "Invite was stopped or ran out of time." : error.Message;

        // Each character accepts on their own schedule and presses again if the
        // invite had not arrived. Nobody waits for a pause that suits the slowest window.
        async Task Accept()
        {
            var waiting = invited.ToDictionary(s => s.Key, s => (Tries: 0, Due: s.Value + timing.ArrivalMs));
            try { await AcceptAll(waiting); }
            catch (Exception error) when (Interruption(error))
            {
                foreach (var client in waiting.Keys) Skip(client, "Did not finish accepting. " + Reason(error));
            }
        }

        async Task AcceptAll(Dictionary<DetectedClient, (int Tries, long Due)> waiting)
        {
            var keys = await Task.Run(() => invited.Keys.ToDictionary(c => c, acceptKey), token);
            while (waiting.Count > 0)
            {
                await Continue(accepting);
                long observed = Environment.TickCount64;
                var due = waiting.Where(w => w.Value.Due <= observed).Select(w => w.Key).ToHashSet();
                var readings = await Task.Run(() => waiting.Keys.Select(c => (Client: c, Joined: Joined(c) == true,
                    Reading: due.Contains(c) && keys[c] != null ? Read(c) : default)).ToArray(), token);
                // Read again after a focus change instead of acting on an old reading.
                if (!accepting()) continue;
                var taps = new List<RoutedTap>();
                var typed = new List<Typing>();
                foreach (var (client, member, (targeted, problem)) in readings)
                {
                    if (member) { joined.Add(client); waiting.Remove(client); continue; }
                    if (!due.Contains(client)) continue;
                    var (tries, dueAt) = waiting[client];
                    string? key = keys[client];
                    if (tries == (key == null ? TypedAccepts : KeyAccepts)) { Skip(client, NotJoined); waiting.Remove(client); continue; }
                    if (key == null) { typed.Add(NewText(client, Command)); continue; }
                    if (targeted) { Skip(client, NewTarget); waiting.Remove(client); continue; }
                    var tap = GroupCommandRunner.Tap(client, key);
                    string? held = problem ?? (inputBlock?.Invoke(client, tap) is { } reason ? $"Accept skipped · {reason}." : null);
                    if (held == null) taps.Add(tap);
                    else if (observed >= dueAt + timing.InputWaitMs) { Skip(client, held); waiting.Remove(client); }
                }
                if (taps.Count > 0)
                {
                    // An undelivered key uses up a try. Pressing it again later is safe.
                    await send(taps.ToArray(), observed, false);
                    foreach (var client in taps.Select(t => invited.Keys.Single(c => c.ProcessId == t.ProcessId)))
                        waiting[client] = (waiting[client].Tries + 1, Environment.TickCount64 + timing.RetryMs);
                }
                if (typed.Count > 0)
                {
                    await Type(typed.ToArray(), accepting, starting: false);
                    foreach (var draft in typed)
                        if (draft.Problem == null) waiting[draft.Client] = (waiting[draft.Client].Tries + 1, Environment.TickCount64 + timing.JoinMs);
                        else { Skip(draft.Client, draft.Problem); waiting.Remove(draft.Client); }
                }
                if (waiting.Count > 0) await Task.Delay(50, token);
            }
        }

        // The last key can succeed after its character stopped being watched. This is a short,
        // read-only look, so it still runs after a timeout.
        async Task ConfirmMissing()
        {
            for (int read = 1; read <= FinalReads && invited.Keys.Except(joined).ToArray() is { Length: > 0 } unread; read++)
            {
                if (read > 1) await Task.Delay(50, CancellationToken.None);
                var readings = await Task.Run(() => unread.Select(c => (Client: c, Joined: Joined(c))).ToArray(), CancellationToken.None);
                foreach (var (client, _) in readings.Where(r => r.Joined == true)) joined.Add(client);
                if (readings.All(r => r.Joined != null)) return;
                if (read < FinalReads) continue;
                foreach (var (client, _) in readings.Where(r => r.Joined == null && skipped.GetValueOrDefault(r.Client) == NotJoined))
                    Skip(client, "Could not confirm the group. " + Unread);
            }
        }

        Typing NewText(DetectedClient client, string text)
        {
            var step = new TypeTextStep(text, true);
            return new(client, step, chatGuard(client, step), Environment.TickCount64 + timing.InputWaitMs);
        }

        // EQ rebuilds the group while someone joins. A failed reading is null, not an answer.
        bool? Joined(DetectedClient client)
        {
            try { return capture(client).Includes(leader); }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return null; }
        }

        async Task<List<DetectedClient>> ClearTargets(List<DetectedClient> clients)
        {
            var ready = new List<DetectedClient>();
            // Confirming an Escape and waiting for input have separate limits,
            // so the second Escape can wait for a held key like the first.
            var waiting = clients.ToDictionary(c => c, _ => (Sent: 0, Confirm: 0L, GiveUp: Environment.TickCount64 + timing.InputWaitMs));
            while (waiting.Count > 0)
            {
                await Continue(inviting);
                long observed = Environment.TickCount64;
                var readings = await Task.Run(() => waiting.Keys.Select(c => (Client: c, Reading: Read(c))).ToArray(), token);
                if (!inviting()) continue;
                var taps = new List<RoutedTap>();
                foreach (var (client, (targeted, problem)) in readings)
                {
                    var (count, confirm, giveUp) = waiting[client];
                    long now = Environment.TickCount64;
                    bool late = now >= giveUp;
                    if (problem == null && !targeted) { ready.Add(client); waiting.Remove(client); }
                    else if (problem != null)
                    {
                        if (!late && problem != OtherGroup) continue;
                        Skip(client, problem);
                        waiting.Remove(client);
                    }
                    else if (now < confirm) continue; // Wait for EQ to show the last Escape.
                    else if (count >= ClearAttempts)
                    {
                        Skip(client, "Target could not be cleared. Not invited.");
                        waiting.Remove(client);
                    }
                    else
                    {
                        var tap = GroupCommandRunner.Tap(client, "Escape");
                        if (inputBlock?.Invoke(client, tap) is not { } reason) taps.Add(tap);
                        else if (late) { Skip(client, $"Not invited · {reason}."); waiting.Remove(client); }
                    }
                }
                if (taps.Count > 0)
                {
                    bool sent = await send(taps.ToArray(), observed, true);
                    foreach (var client in taps.Select(t => clients.Single(c => c.ProcessId == t.ProcessId)))
                    {
                        long shown = Environment.TickCount64 + timing.ClearMs;
                        if (sent) waiting[client] = (waiting[client].Sent + 1, shown, shown + timing.InputWaitMs);
                        else { Skip(client, Undelivered); waiting.Remove(client); }
                    }
                }
                if (waiting.Count > 0) await Task.Delay(50, token);
            }
            // Keep the order of the character list, not the order targets cleared.
            return clients.Where(ready.Contains).ToList();
        }

        // Escape would discard a draft and an accept key could type into it, so check chat before either one.
        (bool Targeted, string? Problem) Read(DetectedClient client)
        {
            try
            {
                var result = chatGuard(client, new(Command, true))(1, Environment.TickCount64);
                if (result != AbilityCommandGuard.Result.Allow) return (false, AbilityCommandGuard.Message(result));
                var reading = capture(client);
                return (reading.Target != null, reading.Others.Length > 0 && !reading.Includes(leader) ? OtherGroup : null);
            }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return (false, Unread); }
        }

        // Each character types independently. No key is ever sent twice, and an
        // interrupted command is left in chat without pressing Enter.
        async Task Type(Typing[] drafts, Func<bool> active, bool starting)
        {
            while (drafts.Any(d => !d.Finished))
            {
                await Continue(active);
                long observed = Environment.TickCount64;
                var open = drafts.Where(d => !d.Finished).ToArray();
                var checks = await Task.Run(() => open.Select(d => (Draft: d, Check: Check(d))).ToArray(), token);
                if (!active()) continue;
                var batch = new List<Typing>();
                foreach (var (draft, (allowed, problem)) in checks)
                {
                    if (draft.Problem != null) continue;
                    string? reason = problem;
                    if (allowed)
                    {
                        string? held = inputBlock == null ? null : draft.Index == 0
                            ? GroupCommandRunner.BlockedText(draft.Client, draft.Keys, inputBlock)
                            : inputBlock(draft.Client, draft.Keys[draft.Index]);
                        if (held == null) { batch.Add(draft); continue; }
                        reason = $"Command skipped · {held}.";
                    }
                    if (Environment.TickCount64 >= draft.GiveUp) draft.Problem = reason ?? Unread;
                }
                if (batch.Count > 0)
                {
                    bool sent = await send(batch.Select(d => d.Keys[d.Index]).ToArray(), observed, starting);
                    foreach (var draft in batch)
                    {
                        if (!sent) { draft.Problem = Undelivered; continue; }
                        draft.Index++;
                        draft.GiveUp = Environment.TickCount64 + timing.InputWaitMs;
                    }
                }
                if (drafts.Any(d => !d.Finished)) await Task.Delay(12, token);
            }
        }

        (bool Allowed, string? Problem) Check(Typing draft)
        {
            // Accepting with a target selected could invite that player.
            bool accept = draft.Client.ProcessId != sender.ProcessId;
            if (accept && (draft.Index == 0 || draft.Index == draft.Keys.Length - 1))
                try
                {
                    if (capture(draft.Client).Target != null)
                    {
                        draft.Problem = NewTarget;
                        return (false, null);
                    }
                }
                catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return (false, Unread); }
            var result = draft.Check(draft.Index + 1, Environment.TickCount64);
            if (result == AbilityCommandGuard.Result.Allow) return (true, null);
            string problem = AbilityCommandGuard.Message(result);
            // Only a chat that has not closed yet, or a key EQ has not shown yet, can still become ready.
            if (result is not AbilityCommandGuard.Result.Wait && (result != AbilityCommandGuard.Result.Busy || draft.Index > 0))
                draft.Problem = problem;
            return (false, problem);
        }

        async Task Continue(Func<bool> active)
        {
            token.ThrowIfCancellationRequested();
            if (!await GroupCommandRunner.FocusSettled(active, Environment.TickCount64 + timing.FocusMs, token))
                throw new InvalidOperationException("Focus, connection or settings changed.");
        }
    }
}
