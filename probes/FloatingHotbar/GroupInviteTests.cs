using System.Text;
using TeamBar;

internal static class GroupInviteTests
{
    private static readonly GroupInviteRunner.Timing Fast = new(ClearMs: 60, InputWaitMs: 150, ArrivalMs: 40, RetryMs: 80, JoinMs: 150, FocusMs: 150);
    private static readonly ObservedTarget Wolf = new(90, "a wolf", 10, 1, "NPC"), Oak = new(23, "Oak", 130, 0, "Player");

    // A small stand-in for EQ. /invite without a name accepts a waiting invite,
    // but invites the selected player instead when there is a target.
    private sealed class Game
    {
        internal sealed class Player(string name)
        {
            internal string Name => name;
            internal string Draft = "";
            internal ObservedTarget? Target;
            internal List<Player> Group = [];
            internal Player? InvitedBy;
            internal int Escapes, StubbornEscapes, LostAccepts;
            internal long InviteArrives;
        }

        internal readonly DetectedClient Leader = Client(1, "Oak"), First = Client(2, "Elm"), Second = Client(3, "Ash");
        internal readonly Dictionary<int, Player> Players;
        internal readonly List<string> Commands = [];
        internal readonly List<RoutedTap[]> Batches = [];
        internal int InviteDelay;
        internal ShortcutIgnoreReason? Ignored;
        internal CancellationToken Token;
        // The default covers characters without a usable Invite/Follow key.
        internal Func<DetectedClient, string?> AcceptKey = _ => null;
        internal bool LeaderReadable = true;
        internal Func<DetectedClient, bool> ReadFails = _ => false;

        internal Func<DetectedClient, RoutedTap, string?>? Block;
        internal Action<RoutedTap[]>? BeforeSend;
        internal Func<RoutedTap, bool> Accepts = _ => true;
        internal Func<bool> Inviting = () => true, Accepting = () => true;

        internal Game() => Players = new[] { Leader, First, Second }.ToDictionary(c => c.ProcessId, c => new Player(c.Character.Name));

        internal static DetectedClient Client(int pid, string name) => new(pid, pid, pid, 0, new(name, 2, 130));
        internal Player this[DetectedClient client] => Players[client.ProcessId];

        internal void Join(params DetectedClient[] clients)
        {
            var group = clients.Select(c => this[c]).ToList();
            foreach (var player in group) player.Group = group;
        }

        internal GroupMembership Read(DetectedClient client)
        {
            if (ReadFails(client)) throw new InvalidDataException("Changed while reading.");
            var player = this[client];
            return new(player.Name, player.Group.Where(p => p != player).Select(p => p.Name).ToArray(),
                LeaderReadable && player.Group.Count > 0 ? player.Group[0].Name : null, player.Target);
        }

        internal Task<bool> Send(RoutedTap[] taps, long observed, bool starting)
        {
            BeforeSend?.Invoke(taps);
            Batches.Add(taps);
            if (!taps.All(Accepts)) return Task.FromResult(false);
            foreach (var tap in taps)
            {
                var player = Players[tap.ProcessId];
                if (tap.Key == "Escape")
                {
                    if (++player.Escapes > player.StubbornEscapes) player.Target = null;
                }
                else if (tap.Key == "Ctrl+I" || tap.TextIndex == 0 && tap.Key == "Y" && player.Draft.Length == 0)
                {
                    if (player.Draft.Length != 0) throw new Exception("Pressed the accept key over open chat.");
                    Enter(player, "/invite", tap.Key);
                }
                else if (tap.Key != "Enter") player.Draft += tap.Key == "Space" ? " " : tap.Key.ToLowerInvariant();
                else
                {
                    Enter(player, player.Draft);
                    player.Draft = "";
                }
            }
            return Task.FromResult(true);
        }

        private void Enter(Player player, string command, string? key = null)
        {
            Commands.Add($"{player.Name}: {key ?? command}");
            string name = command.Length > 8 ? command[8..] : "";
            if (name.Length == 0 && player.Target == null)
            {
                if (player.InvitedBy is not { } by || Environment.TickCount64 < player.InviteArrives || player.LostAccepts-- > 0) return;
                if (by.Group.Count == 0) by.Group = [by];
                by.Group.Add(player);
                player.Group = by.Group;
                player.InvitedBy = null;
                return;
            }
            if (name.Length == 0) name = player.Target!.Name;
            if (Players.Values.SingleOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } invited) return;
            invited.InvitedBy = player;
            invited.InviteArrives = Environment.TickCount64 + InviteDelay;
        }

        // Use the production prefix guard against the simulated chat field.
        private GroupCommandRunner.CheckChat Guard(DetectedClient client, TypeTextStep text)
        {
            var guard = new AbilityCommandGuard(client, text);
            return (index, now) =>
            {
                string value = this[client].Draft;
                bool open = value.Length != 0;
                return guard.Observe(new EqUiChatReader.Snapshot(client, open ? 11UL : 0, false, open,
                    new(11, 0, 0, 100, 20, value)) { ChatFocused = open }, index, now);
            };
        }

        internal Task<string> Run(DetectedClient? sender = null, params DetectedClient[] extra) => RunWith(sender ?? Leader, [Leader, First, Second, .. extra]);

        internal async Task<string> RunWith(DetectedClient sender, params DetectedClient[] roster)
        {
            var result = await GroupInviteRunner.Run(sender, roster, Read, c => AcceptKey(c), Send, () => Inviting(), () => Accepting(), Token, Guard, Block, Fast);
            Ignored = result.Ignored;
            return result.Status;
        }

        internal DetectedClient Add(int pid, string name)
        {
            Players.Add(pid, new(name));
            return Client(pid, name);
        }
    }

    internal static async Task Run(Action<bool, string> check)
    {
        check(GroupCommand.FromTrigger("invite-sender") == GroupCommand.Invite && GroupCommand.All.Distinct().Count() == 3 &&
            KeyboardShortcuts.PageChoices.Count(c => c.Id == GroupCommand.Invite.Trigger) == 1, "Invite has its own shortcut.");

        var game = new Game();
        game[game.Leader].Target = Wolf;
        game[game.First].Target = Oak;
        string result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && game.Ignored == null &&
            game.Commands.Take(2).SequenceEqual(["Oak: /invite elm", "Oak: /invite ash"]) &&
            game.Commands.Skip(2).Order().SequenceEqual(["Ash: /invite", "Elm: /invite"]),
            "The active character invites by name and each other character accepts once · " + result);
        check(game[game.Leader].Target == Wolf && game[game.Leader].Escapes == 0 && game[game.First].Escapes == 1 && game[game.Second].Escapes == 0,
            "Only a character with a target presses Escape. The inviter keeps their target.");
        int firstLetter = game.Batches.FindIndex(b => b.Any(t => t.TextIndex > 0));
        check(game.Batches.FindIndex(b => b.Any(t => t.Key == "Escape")) < firstLetter, "Targets clear before anyone types.");

        game = new Game();
        result = await game.Run(game.Second);
        check(result == "Invite · 2 of 2 joined Ash." && game.Commands[0] == "Ash: /invite oak",
            "The same command works from whichever character is active.");

        game = new Game();
        game.Join(game.Leader, game.First);
        result = await game.Run();
        check(result == "Invite · 1 of 1 joined Oak." && game.Commands.SequenceEqual(["Oak: /invite ash", "Ash: /invite"]),
            "Characters already in the group are left alone.");
        game.Commands.Clear();
        result = await game.Run();
        check(result.Contains("already in Oak’s group") && game.Commands.Count == 0 && game.Ignored == null,
            "A complete group sends nothing and is not an ignored shortcut.");
        result = await game.Run(game.First);
        check(result.Contains("already in Elm’s group") && game.Commands.Count == 0,
            "A complete group sends nothing from a member either.");

        game = new Game();
        game.Join(game.Leader, game.First);
        result = await game.Run(game.First);
        check(result.Contains("Oak leads this group") && game.Batches.Count == 0 && game.Ignored == ShortcutIgnoreReason.GroupUnavailable, "Only the leader can invite. Stop before sending any key.");

        game = new Game();
        game.Join(game.First, game.Second);
        result = await game.Run();
        check(result.Contains("0 of 2") && result.Contains("Elm · Already in another group") && game.Batches.Count == 0,
            "Characters in another group are reported and never removed from it.");

        game = new Game { InviteDelay = 400 };
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && game.Commands.Count(c => c == "Ash: /invite") > 1,
            "An accept that arrives before the invite is retried · " + result);

        game = new Game();
        game[game.Second].LostAccepts = 99;
        result = await game.Run();
        check(result.Contains("1 of 2 joined Oak.") && result.Contains("Ash · Did not join") && !result.Contains("Elm") &&
            game.Commands.Count(c => c == "Ash: /invite") == 3 && game.Commands.Count(c => c == "Elm: /invite") == 1,
            "Stop after three accepts and name only the character who is missing · " + result);

        game = new Game();
        game[game.First].Target = Oak;
        game[game.First].StubbornEscapes = 99;
        result = await game.Run();
        check(result.Contains("1 of 2") && result.Contains("Elm · Target could not be cleared") && game[game.First].Escapes == 2 &&
            !game.Commands.Any(c => c.StartsWith("Elm") || c.EndsWith("elm")), "A character whose target stays selected is not invited and never types /invite.");

        game = new Game();
        game[game.First].Target = Oak;
        game[game.First].StubbornEscapes = 1;
        result = await game.Run();
        check(result.Contains("2 of 2") && game[game.First].Escapes == 2, "A first Escape that only closes a window is followed by one more.");

        game = new Game();
        game.BeforeSend = taps =>
        {
            if (taps.Any(t => t.ProcessId == game.First.ProcessId && t.TextIndex == 7)) game[game.First].Target = Oak;
        };
        result = await game.Run();
        check(result.Contains("1 of 2") && result.Contains("Elm · Selected a target") && game[game.First].Draft == "/invite" &&
            game[game.Leader].InvitedBy == null, "Selecting a target while accepting stops before Enter instead of inviting that player.");

        game = new Game();
        game[game.First].Target = Oak;
        game[game.First].Draft = "hello";
        result = await game.Run();
        check(result.Contains("1 of 2") && result.Contains("Elm · Command skipped") && game[game.First] is { Draft: "hello", Escapes: 0 },
            "A character with a draft keeps it. Escape is never pressed over open chat.");

        game = new Game { Block = (c, tap) => c.ProcessId == 1 && tap.Key == "V" ? "mapped key held" : null };
        result = await game.Run();
        check(result.Contains("0 of 2") && result.Contains("mapped key held") && game.Batches.Count == 0 && game.Ignored == ShortcutIgnoreReason.GroupUnavailable,
            "A held key that appears later in the command stops it before chat opens.");

        game = new Game { Accepts = tap => tap.ProcessId != 1 || tap.TextIndex != 4 };
        result = await game.Run();
        check(result.Contains("0 of 2") && result.Contains("Invites stopped before Elm") && result.Contains("Elm · Not invited.") &&
            result.Contains("Ash · Not invited.") && game.Commands.Count == 0 &&
            game[game.Leader].Draft == "/in", "A failed key leaves the command unsent and types nothing after it.");

        game = new Game();
        game.Inviting = () => !game.Commands.Any(c => c.EndsWith("ash"));
        result = await game.Run();
        check(result.Contains("2 of 2"), "Switching characters after the invites does not interrupt the accepts.");
        game = new Game();
        game.Inviting = () => game.Commands.Count == 0;
        result = await game.Run();
        check(result.StartsWith("Invite · 1 of 2 joined Oak. Oak · Invites stopped before Ash.") && result.EndsWith("Ash · Not invited.") &&
            game.Commands.SequenceEqual(["Oak: /invite elm", "Elm: /invite"]) && game.Ignored == null,
            "Losing focus between invites stops the rest, and the character already invited still accepts · " + result);
        game = new Game { Inviting = () => false };
        result = await game.Run();
        check(result.Contains("0 of 2") && result.Contains("Elm · Not invited.") && result.Contains("Ash · Not invited.") &&
            game.Batches.Count == 0 && game.Ignored == ShortcutIgnoreReason.GroupChanged, "Losing focus first invites nobody and names everyone · " + result);

        game = new Game();
        result = await game.Run(null, Game.Client(4, "Fir") with { UserAssigned = true }, Game.Client(5, "Yew") with { ClientChannel = "Beta" });
        check(result.Contains("2 of 2") && result.Contains("Fir · Needs a verified") && result.Contains("Yew · Needs a verified"),
            "Unverified and Beta sessions are skipped with a reason.");

        game = new Game();
        result = await game.RunWith(game.Leader, game.Leader);
        check(result.Contains("Connect another character") && game.Ignored == ShortcutIgnoreReason.NoReceiver, "A lone character is asked to connect another one.");

        int blocked = 0;
        game = new Game();
        game[game.First].Target = Oak;
        game[game.First].StubbornEscapes = 1;
        game.Block = (c, tap) => tap.Key == "Escape" && game[game.First].Escapes == 1 && blocked++ == 0 ? "mapped key held" : null;
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && blocked > 1 && game[game.First].Escapes == 2, "The second Escape waits for a briefly held key like the first · " + result);

        await TestSlots(check);
        await TestAcceptKey(check);
        await TestAcceptInterruptions(check);
        TestMembership(check);
    }

    private static async Task TestSlots(Action<bool, string> check)
    {
        // Oak already leads four others, so one place is free for Elm or Ash.
        static (Game Game, DetectedClient[] Roster) Nearly()
        {
            var game = new Game();
            var members = new[] { "Fir", "Yew", "Bay", "Fig" }.Select((name, i) => game.Add(10 + i, name)).ToArray();
            game.Join([game.Leader, .. members]);
            return (game, [game.Leader, game.First, game.Second, .. members]);
        }
        var (game, roster) = Nearly();
        game[game.Second].Target = Oak;
        string result = await game.RunWith(game.Leader, roster);
        check(result == "Invite · 1 of 2 joined Oak. Ash · The group is full." && game.Commands.SequenceEqual(["Oak: /invite elm", "Elm: /invite"]) &&
            game[game.Second].Escapes == 0, "Only as many characters as fit are cleared and invited. The rest are named · " + result);

        (game, roster) = Nearly();
        game[game.First].Target = Oak;
        game[game.First].StubbornEscapes = 99;
        result = await game.RunWith(game.Leader, roster);
        check(result.Contains("1 of 2") && result.Contains("Elm · Target could not be cleared") && game[game.Second].Group.Count == 6,
            "A character who can't be invited leaves the free place to the next one · " + result);
    }

    private static async Task TestAcceptInterruptions(Action<bool, string> check)
    {
        // Draft stays open after both invites are out.
        foreach (string key in new[] { "Ctrl+I", "Y" })
        {
            var chat = new Game { AcceptKey = _ => key };
            chat.BeforeSend = _ => { if (chat.Commands.Count >= 1) chat[chat.Second].Draft = "hello"; };
            string typed = await chat.Run();
            check(typed.Contains("1 of 2") && typed.Contains("Ash · Command skipped · close EQ chat") && chat[chat.Second].Draft == "hello" &&
                !chat.Commands.Any(c => c.StartsWith("Ash")), $"{key} is never pressed over a draft started after the invite · " + typed);
        }
        var game = new Game { AcceptKey = _ => "Ctrl+I" };
        int reads = 0;
        game.BeforeSend = _ => { if (game.Commands.Count == 1) game[game.Second].Draft = "hello"; };
        game.ReadFails = c =>
        {
            if (c == game.Second && game.Commands.Count >= 2 && ++reads == 4) game[game.Second].Draft = "";
            return false;
        };
        string result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && reads >= 4 && game.Commands.Count(c => c == "Ash: Ctrl+I") == 1,
            "A chat that closes in time only delays the accept and uses no try · " + result);

        foreach (string? key in new[] { "Ctrl+I", null })
        {
            game = new Game { AcceptKey = _ => key };
            int blips = 0;
            game.Accepting = () => ++blips is not (1 or 2 or 6);
            result = await game.Run();
            check(result == "Invite · 2 of 2 joined Oak." && blips > 6, "A brief loss of focus while switching windows does not stop the accepts · " + result);
        }

        game = new Game { AcceptKey = _ => "Ctrl+I" };
        game[game.Second].LostAccepts = 99;
        game.Accepting = () => game[game.First].Group.Count == 0;
        result = await game.Run();
        check(result == "Invite · 1 of 2 joined Oak. Ash · Did not finish accepting. Focus, connection or settings changed." && game.Ignored == null,
            "Losing focus after one character joined keeps that result and names the other · " + result);

        using (var timeout = new CancellationTokenSource())
        {
            game = new Game { AcceptKey = _ => "Ctrl+I", Token = timeout.Token };
            game[game.Second].LostAccepts = 99;
            game.BeforeSend = _ => { if (game[game.First].Group.Count > 0) timeout.Cancel(); };
            result = await game.Run();
            check(result == "Invite · 1 of 2 joined Oak. Ash · Did not finish accepting. Invite was stopped or ran out of time.",
                "Running out of time keeps the results so far · " + result);
        }

        game = new Game { AcceptKey = _ => "Ctrl+I" };
        int failures = 0;
        game.ReadFails = c => c == game.Second && game[game.Second].Group.Count > 0 && failures++ == 0;
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && failures > 1, "One failed read right after joining is read again, not reported as missing · " + result);

        // Once a character is confirmed, a later failed read can't undo it.
        game = new Game { AcceptKey = _ => "Ctrl+I" };
        int seen = 0;
        game.ReadFails = c => c == game.First && game[game.First].Group.Count > 0 && ++seen > 1;
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak.", "A character who was seen joining stays joined · " + result);

        game = new Game { AcceptKey = _ => "Ctrl+I" };
        game.ReadFails = c => c == game.Second && game.Commands.Count >= 2;
        result = await game.Run();
        check(result.Contains("1 of 2 joined Oak. Ash · Group or target reading unavailable.") && !game.Commands.Contains("Ash: Ctrl+I"),
            "A character who can't be read is named and never presses a key · " + result);
    }

    private static async Task TestAcceptKey(Action<bool, string> check)
    {
        var game = new Game { AcceptKey = _ => "Ctrl+I" };
        game[game.First].Target = Oak;
        string result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && game.Commands.Take(2).SequenceEqual(["Oak: /invite elm", "Oak: /invite ash"]) &&
            game.Commands.Skip(2).Order().SequenceEqual(["Ash: Ctrl+I", "Elm: Ctrl+I"]) &&
            game.Batches.SelectMany(b => b).All(t => t.ProcessId == 1 || t.TextIndex == 0),
            "Characters accept with one key press and type nothing · " + result);

        game = new Game { AcceptKey = c => c.ProcessId == 2 ? "Ctrl+I" : null };
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && game.Commands.Contains("Elm: Ctrl+I") && game.Commands.Contains("Ash: /invite"),
            "A character without a usable key types /invite while the others press theirs.");

        game = new Game { AcceptKey = _ => "Ctrl+I", InviteDelay = 150 };
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && game.Commands.Count(c => c == "Ash: Ctrl+I") > 1,
            "A key pressed before the invite arrives is pressed again · " + result);

        game = new Game { AcceptKey = _ => "Ctrl+I" };
        game[game.Second].LostAccepts = 99;
        result = await game.Run();
        check(result.Contains("1 of 2 joined Oak. Ash · Did not join") && game.Commands.Count(c => c == "Ash: Ctrl+I") == 5 &&
            game.Commands.Count(c => c == "Elm: Ctrl+I") == 1, "Key presses are limited and stop once a character joins · " + result);

        game = new Game { AcceptKey = _ => "Ctrl+I" };
        game.BeforeSend = _ => { if (game.Commands.Any(c => c.EndsWith("ash"))) game.BeforeSend = null; else game[game.Second].Target = Oak; };
        result = await game.Run();
        check(result.Contains("1 of 2") && result.Contains("Ash · Selected a target") && !game.Commands.Contains("Ash: Ctrl+I") &&
            game[game.Leader].InvitedBy == null, "The key is never pressed with a target, because it would invite or follow that player · " + result);

        int refused = 0;
        game = new Game { AcceptKey = _ => "Ctrl+I", Accepts = tap => tap.Key != "Ctrl+I" || ++refused > 2 };
        result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && refused > 2, "An undelivered key press is tried again · " + result);

        game = new Game { AcceptKey = _ => "Ctrl+I", Block = (c, tap) => c.ProcessId == 3 && tap.Key == "Ctrl+I" ? "modifier held" : null };
        result = await game.Run();
        check(result.Contains("1 of 2") && result.Contains("Ash · Accept skipped · modifier held.") && !game.Commands.Contains("Ash: Ctrl+I"),
            "Input held on the receiving window is never combined with the key.");

        static string? Key(string[] settings, params string[] persona) =>
            new GroupHotbutton.SavedBindings(["[KeyMaps]", .. persona], ["[KeyMaps]", .. settings]).InviteKey();
        const string name = "KEYMAPPING_INVITE_FOLLOW_";
        check(Key([]) == "Ctrl+I" && Key([name + "1=268435491"]) == "Alt+H" && Key([name + "1=268435491"], name + "1=1610612757") == "Ctrl+Shift+Y",
            "The invite key defaults to Ctrl+I and follows EQ and persona changes.");
        check(Key([name + "1=0"]) == null && Key([name + "1=0", name + "2=268435491"]) == "Alt+H" && Key([], "KEYMAPPING_HOT4_1_1=536870935") == null &&
            new GroupHotbutton.SavedBindings([], [], "Unreadable.").InviteKey() == null,
            "A cleared key, a key shared with a hotbutton or unreadable settings fall back to typing.");
    }

    private static void TestMembership(Action<bool, string> check)
    {
        const ulong image = 0x140000000, group = 0x200000000, self = 0x200001000;
        var layout = TargetMemoryLayout.Legacy;
        var memory = new Dictionary<ulong, byte>();
        void Write(ulong address, byte[] value) { for (int i = 0; i < value.Length; i++) memory[address + (ulong)i] = value[i]; }
        void U64(ulong address, ulong value) => Write(address, BitConverter.GetBytes(value));
        ulong Spawn(int i) => self + (ulong)i * 0x10000 + 0x1000;
        ulong Member(int i) => self + (ulong)i * 0x10000;
        string[] names = ["Oak", "Elm", "Ash"];
        for (int i = 0; i < names.Length; i++)
        {
            ulong text = Member(i) + 0x800;
            U64(Member(i), image + 0x94a9d0);
            U64(Member(i) + 8, text);
            Write(text + 8, BitConverter.GetBytes(names[i].Length));
            Write(text + 0x18, Encoding.ASCII.GetBytes(names[i] + "\0"));
            if (i == 2) continue; // Ash is in another zone.
            U64(Member(i) + 0x58, Spawn(i));
            U64(Spawn(i), image + layout.SpawnVtable);
            Write(Spawn(i) + layout.DisplayName, Encoding.ASCII.GetBytes(names[i] + "\0"));
            Write(Spawn(i) + layout.SpawnId, BitConverter.GetBytes(23 + i));
        }
        var state = new TargetState(new("Oak", 2, 130), new(5, "forest", "Forest"), Wolf);
        GroupMembership Read(ulong address = group) => GroupTargetReader.DecodeMembership(new((start, count) =>
            Enumerable.Range(0, count).Select(i => memory.GetValueOrDefault(start + (ulong)i)).ToArray(), image), layout, address, Spawn(0), state);
        void Rows(params ulong[] rows) { for (int i = 0; i < 7; i++) U64(group + 8 + (ulong)i * 8, i < rows.Length ? rows[i] : 0); }

        check(Read(0) is { Name: "Oak", Others: [], Leader: null } solo && solo.Target == Wolf, "A solo character reads as an empty group.");
        Rows();
        check(Read() is { Others: [], Leader: null }, "An empty group object also reads as solo.");
        Rows(Member(0), Member(1), Member(2), 0, 0, 0, Member(1));
        var members = Read();
        check(members is { Name: "Oak", Others: ["Elm", "Ash"], Leader: "Elm" } && members.Includes("ash") && !members.Includes("Fir"),
            "Membership includes a character in another zone and names the leader.");
        Rows(Member(0), Member(1), 0, 0, 0, 0, Member(2));
        check(Read() is { Others: ["Elm"], Leader: null }, "A leader who is not in the group is left unknown.");
        U64(Member(1), image);
        bool rejected = false;
        try { Read(); }
        catch (InvalidDataException) { rejected = true; }
        check(rejected, "An unrecognized member is a failed reading, never a solo character.");
    }
}
