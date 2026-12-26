namespace TeamBar;

// Clear targets, invite by name, wait a beat, accept, then confirm the group.
// An accept with nothing pending invites the selected player instead, so no
// character types /invite without a name while they have a target.
internal static class GroupInviteRunner
{
    // Most invites arrive within a second. Retries cover the slower ones without
    // making every invite wait for the worst case.
    internal sealed record Timing(int ClearMs = 850, int InputWaitMs = 1000, int ArrivalMs = 1000, int JoinMs = 2000);
    private const int ClearAttempts = 2, AcceptAttempts = 3;
    internal const string Accept = "/invite";
    private const string Unread = "Group or target reading unavailable.";
    private const string OtherGroup = "Already in another group. Leave it before inviting.";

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

    internal static async Task<string> Run(DetectedClient sender, DetectedClient[] roster,
        Func<DetectedClient, GroupMembership> capture, Func<RoutedTap[], long, bool, Task<bool>> send,
        Func<bool> inviting, Func<bool> accepting, CancellationToken token,
        Func<DetectedClient, TypeTextStep, GroupCommandRunner.CheckChat> chatGuard,
        Func<DetectedClient, RoutedTap, string?>? inputBlock = null, Action<int>? deliverySummary = null, Timing? timing = null)
    {
        timing ??= new();
        var issues = new List<string>();
        string leader = sender.Character.Name;
        // Keep one reason per character. Someone who joined anyway is not a problem to report.
        var skipped = new Dictionary<DetectedClient, string>();
        void Skip(DetectedClient client, string reason) => skipped[client] = reason;
        string Report(string summary) => string.Join(" ", issues.Prepend($"Invite · {summary}")
            .Concat(skipped.Select(s => $"{s.Key.Character.Name} · {s.Value}")));

        var group = await Task.Run(() => capture(sender), token);
        var pending = new List<DetectedClient>();
        foreach (var client in roster.Where(c => c.ProcessId != sender.ProcessId && !group.Includes(c.Character.Name)))
        {
            if (client.UserAssigned || client.ClientChannel != "Live") Skip(client, "Needs a verified Live session.");
            else if (!client.Character.Name.All(char.IsAsciiLetter)) Skip(client, "This name can’t be typed in an invite.");
            else pending.Add(client);
        }
        if (pending.Count == 0)
            return Report(skipped.Count > 0 ? "No one to invite." : $"Everyone connected is already in {leader}’s group.");
        if (group.Leader is { } current && !current.Equals(leader, StringComparison.OrdinalIgnoreCase))
            return Report($"{current} leads this group. Invite from that character or leave the group first.");
        if (group.Others.Length >= 5) return Report("The group is full.");
        int wanted = pending.Count;

        pending = await ClearTargets(pending);
        var invited = new List<DetectedClient>();
        foreach (var client in pending)
        {
            // EQ ignores case in names. Lowercase needs no Shift key.
            var command = NewText(sender, $"{Accept} {client.Character.Name.ToLowerInvariant()}");
            await Type([command], inviting, starting: true);
            if (command.Problem is not { } problem) { invited.Add(client); continue; }
            // An unfinished command can still be in the sender's chat. Never type another one after it.
            issues.Add($"{leader} · Invites stopped before {client.Character.Name}. {problem}");
            break;
        }
        deliverySummary?.Invoke(invited.Count);

        pending = [.. invited];
        for (int attempt = 0; pending.Count > 0 && attempt < AcceptAttempts; attempt++)
        {
            if (attempt == 0) await Task.Delay(timing.ArrivalMs, token);
            pending = await Task.Run(() => pending.Where(c => !Joined(c)).ToList(), token);
            var accepts = pending.Select(c => NewText(c, Accept)).ToArray();
            await Type(accepts, accepting, starting: false);
            foreach (var failed in accepts.Where(a => a.Problem != null))
            {
                Skip(failed.Client, failed.Problem!);
                pending.Remove(failed.Client);
            }
            long until = Environment.TickCount64 + timing.JoinMs;
            while (pending.Count > 0 && Environment.TickCount64 < until)
            {
                await Task.Delay(100, token);
                pending = await Task.Run(() => pending.Where(c => !Joined(c)).ToList(), token);
            }
        }
        foreach (var client in pending) Skip(client, "Did not join. Check EQ chat for the reason.");
        var joined = await Task.Run(() => invited.Where(Joined).ToArray(), token);
        foreach (var client in joined) skipped.Remove(client);
        return Report($"{joined.Length} of {wanted} joined {leader}.");

        Typing NewText(DetectedClient client, string text)
        {
            var step = new TypeTextStep(text, true);
            return new(client, step, chatGuard(client, step), Environment.TickCount64 + timing.InputWaitMs);
        }

        // EQ rebuilds the group while someone joins. A failed reading is not an answer.
        bool Joined(DetectedClient client)
        {
            try { return capture(client).Includes(leader); }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return false; }
        }

        async Task<List<DetectedClient>> ClearTargets(List<DetectedClient> clients)
        {
            var ready = new List<DetectedClient>();
            var waiting = clients.ToDictionary(c => c, _ => (Sent: 0, Deadline: Environment.TickCount64 + timing.InputWaitMs));
            while (waiting.Count > 0)
            {
                Continue(inviting);
                long observed = Environment.TickCount64;
                var readings = await Task.Run(() => waiting.Keys.Select(c => (Client: c, Reading: Read(c))).ToArray(), token);
                Continue(inviting);
                var taps = new List<RoutedTap>();
                foreach (var (client, (targeted, problem)) in readings)
                {
                    var (count, deadline) = waiting[client];
                    bool late = Environment.TickCount64 >= deadline;
                    if (problem == null && !targeted) { ready.Add(client); waiting.Remove(client); }
                    else if (problem != null)
                    {
                        if (!late && problem != OtherGroup) continue;
                        Skip(client, problem);
                        waiting.Remove(client);
                    }
                    else if (count > 0 && !late) continue; // Wait for EQ to show the last Escape.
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
                        if (sent) waiting[client] = (waiting[client].Sent + 1, Environment.TickCount64 + timing.ClearMs);
                        else { Skip(client, "Sender busy, focus changed or delivery unconfirmed."); waiting.Remove(client); }
                    }
                }
                if (waiting.Count > 0) await Task.Delay(50, token);
            }
            // Keep the order of the character list, not the order targets cleared.
            return clients.Where(ready.Contains).ToList();
        }

        // Escape would also discard a draft, so check chat before clearing a target.
        (bool Targeted, string? Problem) Read(DetectedClient client)
        {
            try
            {
                var result = chatGuard(client, new(Accept, true))(1, Environment.TickCount64);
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
                Continue(active);
                long observed = Environment.TickCount64;
                var open = drafts.Where(d => !d.Finished).ToArray();
                var checks = await Task.Run(() => open.Select(d => (Draft: d, Check: Check(d))).ToArray(), token);
                Continue(active);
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
                        if (!sent) { draft.Problem = "Sender busy, focus changed or delivery unconfirmed."; continue; }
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
                        draft.Problem = "Selected a target before accepting. Check EQ chat and accept the invite there.";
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

        void Continue(Func<bool> active)
        {
            token.ThrowIfCancellationRequested();
            if (!active()) throw new InvalidOperationException("Focus, connection or settings changed.");
        }
    }
}
