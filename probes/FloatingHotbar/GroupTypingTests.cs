using TeamBar;

internal static class GroupTypingTests
{
    internal static async Task Run(Action<bool, string> check, DetectedClient[] members, GroupSnapshot source,
        GroupSnapshot left, GroupSnapshot right, ObservedTarget leaderTarget, ObservedTarget prior)
    {
        var leader = members[0];
        var first = members[1];
        var second = members[2];
        string PartyKey(DetectedClient _, int slot) => GroupTargetReader.PartyKey([], slot);
        var unbound = new GroupHotbutton.SavedBindings([], []);
        static GroupHotbutton.SavedBindings Bound(string slash) => new(
            ["[Socials]", "Page1Button1Line1=" + slash, "[HotButtons2]", "Page1Button1=E0,@-1,0,0,Go,"],
            ["[KeyMaps]", "KEYMAPPING_HOT2_1_1=1610612756"]);

        // Drive the same prefix guard used in production with a simulated EQ chat field.
        static GroupCommandRunner.CheckChat Chat(DetectedClient client, TypeTextStep text, Func<int, string> draft)
        {
            var guard = new AbilityCommandGuard(client, text);
            return (index, now) =>
            {
                string value = draft(index);
                bool open = value.Length != 0;
                var field = new EqUiChatReader.Snapshot(client, open ? 11UL : 0, false, open,
                    new(11, 0, 0, 100, 20, value)) { ChatFocused = open };
                return guard.Observe(field, index, now);
            };
        }

        foreach (var command in new[] { GroupCommand.Follow, GroupCommand.Assist })
        {
            bool follow = command == GroupCommand.Follow;
            string slash = follow ? "/follow" : "/assist";
            var sent = new List<RoutedTap>();
            var lookups = new List<GroupCommandRunner.LookupLog>();
            int polls = 0, delivered = 0;
            bool lag = true;
            string draft = "";
            GroupSnapshot Read(DetectedClient c)
            {
                if (c == leader) return source;
                if (c == second) return right with { Target = leaderTarget };
                bool selected = sent.Any(t => t.Key == "F3") && ++polls > 1 && !sent.Any(t => t.Key == "Z");
                return left with { Target = selected ? leaderTarget : prior };
            }
            Task<bool> Send(RoutedTap[] batch, long _)
            {
                foreach (var tap in batch.Where(t => t.TextIndex > 0))
                {
                    if (polls < 2) throw new Exception("Started typing before F3 was confirmed.");
                    draft = tap.Key == "Enter" ? "" : draft + tap.Key.ToLowerInvariant();
                }
                sent.AddRange(batch);
                return Task.FromResult(true);
            }
            string result = await GroupCommandRunner.Run(command, leader, members, [], Read, PartyKey, Send,
                () => true, default, _ => "Z", readButtons: c => c == first ? unbound : Bound(slash),
                lookupLog: lookups.Add, deliverySummary: count => delivered = count, chatGuard: (c, text) =>
                {
                    if (c != first || text != new TypeTextStep(slash, true)) throw new Exception("Unexpected typed command.");
                    return Chat(c, text, index =>
                    {
                        if (index != 2 || !lag) return draft;
                        lag = false;
                        return ""; // EQ has not displayed the slash yet.
                    });
                });
            var keys = sent.Where(t => t.ProcessId == first.ProcessId).ToArray();
            var typed = keys.Where(t => t.TextIndex > 0).ToArray();
            check(!lag && delivered == 2 && result.Contains("1 typed") &&
                sent.Where(t => t.ProcessId == second.ProcessId).ToArray() is [{ Key: "Ctrl+Shift+T", TextIndex: 0 }] &&
                lookups.Count(l => l.TypesCommand && l.ProcessId == first.ProcessId && l.Problem == null) == 1 &&
                keys[0].Key == "F3" && keys.Length == typed.Length + (follow ? 2 : 1) &&
                typed.Select(t => t.TextIndex).SequenceEqual(Enumerable.Range(1, slash.Length + 1)) &&
                typed.All(t => t.Modifiers == 0 && t.Scan == InputKeys.Scan(t.Key)) &&
                string.Concat(typed[..^1].Select(t => t.Key)) == slash.ToUpperInvariant() && typed[^1].Key == "Enter" &&
                (!follow || keys[^1].Key == "Z" && !result.Contains("Restore skipped") && !result.Contains("unconfirmed")),
                $"{command.Name} confirms F3, waits for the slash and submits once. The bound peer acts once. Only Follow restores.");
        }

        var bound = Bound("/follow");
        var conflict = bound with { Settings = [.. bound.Settings, "KEYMAPPING_HOT7_5_1=1610612756"] };
        foreach (string mode in new[] { "busy chat", "held W", "conflict", "edited prefix", "lost target", "new binding", "failed send" })
        {
            var sent = new List<RoutedTap>();
            int delivered = -1;
            bool checkedW = false;
            string draft = "";
            GroupSnapshot Read(DetectedClient c) => c == leader ? source : left with
            {
                Target = sent.Count == 0 || mode == "lost target" && draft == "/follow" ? prior : leaderTarget
            };
            string result = await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first], [], Read, PartyKey,
                (batch, _) =>
                {
                    var tap = batch.Single();
                    sent.Add(tap);
                    if (tap.TextIndex > 0) draft += tap.Key.ToLowerInvariant();
                    return Task.FromResult(mode != "failed send" || tap.TextIndex != 3);
                }, () => true, default, _ => "Z",
                readButtons: _ => mode == "conflict" ? conflict : mode == "new binding" && draft == "/follow" ? bound : unbound,
                inputBlock: (_, tap) =>
                {
                    if (mode != "held W" || tap.Key != "W") return null;
                    checkedW = true;
                    return "W held";
                },
                deliverySummary: count => delivered = count,
                chatGuard: (c, text) => Chat(c, text, index =>
                    mode == "busy chat" || mode == "edited prefix" && index == 4 ? "other text" : draft));
            bool stopped = mode switch
            {
                "busy chat" or "conflict" => sent.Count == 0,
                "held W" => checkedW && sent.Count == 0 && result.Contains("W held"),
                "edited prefix" or "failed send" => draft == "/fo" && sent.Count == 4,
                _ => draft == "/follow" && sent.Count == 8
            };
            check(stopped && delivered == 0 && sent.All(t => t.Key is not ("Enter" or "Z")),
                "Guarded Follow never submits, repeats or restores an interrupted command · " + mode);
        }
    }
}
