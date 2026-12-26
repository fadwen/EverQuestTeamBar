using System.Text;
using TeamBar;

internal static class GroupInviteTests
{
    private static readonly GroupInviteRunner.Timing Fast = new(ClearMs: 60, InputWaitMs: 150, ArrivalMs: 40, RetryMs: 80, JoinMs: 150);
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
        internal int InviteDelay, Delivered = -1;
        // The default covers characters without a usable Invite/Follow key.
        internal Func<DetectedClient, string?> AcceptKey = _ => null;
        internal bool LeaderReadable = true;
       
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
                else if (tap.Key == "Ctrl+I")
                {
                    if (player.Draft.Length != 0) throw new Exception("Pressed the accept key over open chat.");
                    Enter(player, "/invite", "Ctrl+I");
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

        internal Task<string> Run(DetectedClient? sender = null, params DetectedClient[] extra) => GroupInviteRunner.Run(sender ?? Leader,
            [Leader, First, Second, .. extra], Read, c => AcceptKey(c), Send, () => Inviting(), () => Accepting(), default, Guard, Block, count => Delivered = count, Fast);
    }

    internal static async Task Run(Action<bool, string> check)
    {
        check(GroupCommand.FromTrigger("invite-sender") == GroupCommand.Invite && GroupCommand.All.Distinct().Count() == 3 &&
            KeyboardShortcuts.PageChoices.Count(c => c.Id == GroupCommand.Invite.Trigger) == 1, "Invite has its own shortcut.");

        var game = new Game();
        game[game.Leader].Target = Wolf;
        game[game.First].Target = Oak;
        string result = await game.Run();
        check(result == "Invite · 2 of 2 joined Oak." && game.Delivered == 2 &&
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
        check(result.Contains("already in Oak’s group") && game.Commands.Count == 0, "A complete group sends nothing.");
        result = await game.Run(game.First);
        check(result.Contains("already in Elm’s group") && game.Commands.Count == 0,
            "A complete group sends nothing from a member either.");

        game = new Game();
        game.Join(game.Leader, game.First);
        result = await game.Run(game.First);
        check(result.Contains("Oak leads this group") && game.Batches.Count == 0, "Only the leader can invite. Stop before sending any key.");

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
        check(result.Contains("0 of 2") && result.Contains("mapped key held") && game.Batches.Count == 0 && game.Delivered == 0,
            "A held key that appears later in the command stops it before chat opens.");

        game = new Game { Accepts = tap => tap.ProcessId != 1 || tap.TextIndex != 4 };
        result = await game.Run();
        check(result.Contains("0 of 2") && result.Contains("Invites stopped before Elm") && game.Commands.Count == 0 &&
            game[game.Leader].Draft == "/in", "A failed key leaves the command unsent and types nothing after it.");

        game = new Game();
        game.Inviting = () => !game.Commands.Any(c => c.EndsWith("ash"));
        result = await game.Run();
        check(result.Contains("2 of 2"), "Switching characters after the invites does not interrupt the accepts.");
        game = new Game();
        game.Inviting = () => game.Commands.Count == 0;
        bool stopped = false;
        try { await game.Run(); }
        catch (InvalidOperationException) { stopped = true; }
        check(stopped && game.Commands.SequenceEqual(["Oak: /invite elm"]), "Losing focus between invites stops the rest.");

        game = new Game();
        result = await game.Run(null, Game.Client(4, "Fir") with { UserAssigned = true }, Game.Client(5, "Yew") with { ClientChannel = "Beta" });
        check(result.Contains("2 of 2") && result.Contains("Fir · Needs a verified") && result.Contains("Yew · Needs a verified"),
            "Unverified and Beta sessions are skipped with a reason.");

        await TestAcceptKey(check);
        TestMembership(check);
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
