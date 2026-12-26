namespace TeamBar;

// Clear targets, invite by name, wait a beat, accept, then confirm the group.
// Characters accept with EQ's Invite/Follow key, or type /invite without that key.
// Either one acts on a selected player instead, so nobody accepts with a target.
// Pressed with no target and no invite, both do nothing, so an early try is safe.
internal static class GroupInviteRunner
{
    // Most invites arrive within a second. Retries cover the slower ones without
    // making every invite wait for the worst case. Typing takes longer than a key.
    internal sealed record Timing(int ClearMs = 850, int InputWaitMs = 1000, int ArrivalMs = 1000, int RetryMs = 1000, int JoinMs = 2000);
    private const int ClearAttempts = 2, KeyAccepts = 5, TypedAccepts = 3;
    private const string Command = "/invite";
    private const string Unread = "Group or target reading unavailable.";
    private const string Undelivered = "Sender busy, focus changed or delivery unconfirmed.";
    private const string NewTarget = "Selected a target before accepting. Check EQ chat and accept the invite there.";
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
        Func<DetectedClient, GroupMembership> capture, Func<DetectedClient, string?> acceptKey, Func<RoutedTap[], long, bool, Task<bool>> send,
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
        var invited = new Dictionary<DetectedClient, long>();
        foreach (var client in pending)
        {
            // EQ ignores case in names. Lowercase needs no Shift key.
            var command = NewText(sender, $"{Command} {client.Character.Name.ToLowerInvariant()}");
            await Type([command], inviting, starting: true);
            if (command.Problem is not { } problem) { invited[client] = Environment.TickCount64; continue; }
            // An unfinished command can still be in the sender's chat. Never type another one after it.
            issues.Add($"{leader} · Invites stopped before {client.Character.Name}. {problem}");
            break;
        }
        deliverySummary?.Invoke(invited.Count);

        foreach (var client in await Accept(invited)) Skip(client, "Did not join. Check EQ chat for the reason.");
        var joined = await Task.Run(() => invited.Keys.Where(Joined).ToArray(), token);
        foreach (var client in joined) skipped.Remove(client);
        return Report($"{joined.Length} of {wanted} joined {leader}.");

        // Each character accepts on their own schedule and presses again if the
        // invite had not arrived. Nobody waits for a pause that suits the slowest window.
        async Task<List<DetectedClient>> Accept(Dictionary<DetectedClient, long> sentAt)
        {
            var keys = await Task.Run(() => sentAt.Keys.ToDictionary(c => c, acceptKey), token);
            var waiting = sentAt.ToDictionary(s => s.Key, s => (Tries: 0, Due: s.Value + timing.ArrivalMs));
            var missing = new List<DetectedClient>();
            while (waiting.Count > 0)
            {
                Continue(accepting);
                long observed = Environment.TickCount64;
                var due = waiting.Where(w => w.Value.Due <= observed).Select(w => w.Key).ToHashSet();
                var readings = await Task.Run(() => waiting.Keys.Select(c => (Client: c, Joined: Joined(c),
                    Target: due.Contains(c) && keys[c] != null ? Targeted(c) : false)).ToArray(), token);
                Continue(accepting);
                var taps = new List<RoutedTap>();
                var typed = new List<Typing>();
                foreach (var (client, joined, target) in readings)
                {
                    if (joined) { waiting.Remove(client); continue; }
                    if (!due.Contains(client)) continue;
                    var (tries, dueAt) = waiting[client];
                    string? key = keys[client];
                    if (tries == (key == null ? TypedAccepts : KeyAccepts)) { missing.Add(client); waiting.Remove(client); continue; }
                    if (key == null) { typed.Add(NewText(client, Command)); continue; }
                    if (target == true) { Skip(client, NewTarget); waiting.Remove(client); continue; }
                    var tap = GroupCommandRunner.Tap(client, key);
                    string? held = target == null ? Unread : inputBlock?.Invoke(client, tap) is { } reason ? $"Accept skipped · {reason}." : null;
                    if (held == null) taps.Add(tap);
                    else if (observed >= dueAt + timing.InputWaitMs) { Skip(client, held); waiting.Remove(client); }
                }
                if (taps.Count > 0)
                {
                    // An undelivered key uses up a try. Pressing it again later is safe.
                    await send(taps.ToArray(), observed, false);
                    foreach (var client in taps.Select(t => sentAt.Keys.Single(c => c.ProcessId == t.ProcessId)))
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
            return missing;
        }

        // Null means the reading failed.
        bool? Targeted(DetectedClient client)
        {
            try { return capture(client).Target != null; }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return null; }
        }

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
                        else { Skip(client, Undelivered); waiting.Remove(client); }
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

        void Continue(Func<bool> active)
        {
            token.ThrowIfCancellationRequested();
            if (!active()) throw new InvalidOperationException("Focus, connection or settings changed.");
        }
    }
}
