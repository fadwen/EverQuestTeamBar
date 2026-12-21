namespace TeamBar;

internal static class KeySharingTests
{
    internal static void Run(Action<bool, string> check)
    {
        KeyboardShortcutListener.TestGestures(check);
        var sharing = new KeySharing();
        check(!sharing.Bindings().Any() && sharing.Keys.SequenceEqual("1 2 3 4 5 6 7 8 9 0 - =".Split(' ')),
            "Number row defaults are opt-in.");
        sharing = sharing with { Enabled = true };
        DetectedClient[] roster = Enumerable.Range(1, 3).Select(i => new DetectedClient(i, i, i * 10, 0,
            new("Character" + i, i, 100))).ToArray();
        foreach (var client in roster)
            foreach (string key in sharing.Keys)
            {
                var result = sharing.Plan(roster, client.Window, key);
                check(result.Taps.Length == 2 && result.Taps.Select(t => t.ProcessId).Distinct().Count() == 2 &&
                    result.Taps.All(t => t.ProcessId != client.ProcessId && t.Scan == InputKeys.Scan(key) && t.Modifiers == 0),
                    "Exactly one background tap for " + key + " from " + client.Character.Name);
            }
        var all = sharing with { Mode = KeySharingMode.All, Keys = [] };
        var allBindings = all.Bindings().ToArray();
        check(all.HasKeys && allBindings.Length == InputKeys.Names.Length * 8 &&
            allBindings.Select(b => SpellOverlayKey.Parse(b.Chord)).Distinct().Count() == allBindings.Length &&
            all.Plan(roster, 10, "Ctrl+Shift+Alt+NumpadEnter").Taps is
                [{ Modifiers: 7, Scan: 0x9c }, { Modifiers: 7, Scan: 0x9c }],
            "All covers every supported scan and modifier combination once, even with an empty white list.");
        var except = all with { Mode = KeySharingMode.AllExceptBlacklist, Blacklist = ["F", "alt + shift + 1"] };
        check(except.Bindings().Count() == allBindings.Length - 2 &&
            !except.Bindings().Any(b => b.Chord is "F" or "Shift+Alt+1") &&
            except.Plan(roster, 10, "Shift+Alt+1").Taps.Length == 0 &&
            except.Plan(roster, 10, "Shift+F").Taps.Length == 2,
            "The blacklist matches exact combinations and normalizes modifier order.");
        check(!(all with { Mode = KeySharingMode.WhiteListOnly }).HasKeys &&
            !(except with { Blacklist = allBindings.Select(b => b.Chord).ToArray() }).HasKeys &&
            !(all with { Enabled = false }).Bindings().Any(), "An empty allow list, full blacklist and global pause are respected.");
        try { KeySharing.Validate(all with { Blacklist = ["Ctrl+G", "ctrl+g"] }); check(false, "Duplicate exclusion accepted."); }
        catch (InvalidDataException) { check(true, "Duplicate exclusions are rejected."); }
        var filtered = sharing.WithIncluded("character3", false) with { Keys = ["Shift+Alt+1"] };
        var joined = filtered.WithIncluded("CHARACTER3", true);
        check(joined.Plan(roster, 30, "Shift+Alt+1").Taps.Length == 2 &&
            joined.Plan(roster, 10, "Shift+Alt+1").Taps.Any(t => t.ProcessId == 3),
            "Rejoining restores both sending and receiving without changing the shared key list.");
        check(filtered.Plan(roster, 10, "Shift+Alt+1").Taps is [{ ProcessId: 2, Modifiers: 5, Scan: 2 }],
            "Modifier and recipient selection are preserved.");
        check(filtered.Plan(roster, 30, "Shift+Alt+1").Taps.Length == 0 &&
            sharing.Plan(roster, 999, "1").Taps.Length == 0 &&
            (all with { Enabled = false }).Plan(roster, 10, "/").Taps.Length == 0 &&
            all.Plan([roster[0] with { UserAssigned = true }, roster[1]], 10, "R").Taps.Length == 0,
            "Disabled, excluded, foreign and unverified senders never broadcast.");
        var mixed = new[] { roster[0], roster[1], roster[1], roster[2] with { UserAssigned = true } };
        var white = sharing with { Keys = ["/", "R", "Enter"] };
        var blocked = except with { Blacklist = ["/", "R", "Enter"] };
        foreach (string key in white.Keys)
        {
            check(white.Plan(roster, 10, key).Taps.Length == 2 && all.Plan(mixed, 10, key).Taps is [{ ProcessId: 2 }] &&
                blocked.Plan(roster, 10, key).Taps.Length == 0 && all.Plan(roster, 10, key).Status == "Pass-through · Character2, Character3",
                "Only the key filter and verified membership determine recipients for " + key);
        }
        check(blocked.Plan(roster, 10, "Shift+R").Taps.Length == 2 && white.Plan(roster, 10, "Shift+R").Taps.Length == 0,
            "Exact modifier filtering also applies to keys that can open chat.");
        var trigger = new ShortcutBinding("button:run:example", "1");
        var forward = sharing.Bindings().First();
        check(KeySharing.Select([forward, trigger], _ => true) == trigger && KeySharing.Select([trigger, forward], _ => true) == trigger &&
            KeySharing.Select([forward, trigger], b => b != trigger) == forward, "Eligible triggers win regardless of ordering.");
        string action = KeyboardShortcuts.SwitchTo("CHARACTER1");
        var otherPersona = roster[0] with { Character = new("Character1", 9, 101) };
        check(KeySharing.FindCharacter(roster, action) == roster[0] && KeySharing.FindCharacter([otherPersona], action) == otherPersona &&
            KeySharing.FindCharacter([.. roster, otherPersona], action) == null &&
            KeySharing.FindCharacter([roster[0] with { UserAssigned = true }], action) == null, "Switching follows the name across personas and rejects ambiguous or unverified windows.");
        try { KeySharing.Validate(sharing with { Keys = ["Shift+Alt+1", "alt+shift+1"] }); check(false, "Duplicate key accepted."); }
        catch (InvalidDataException) { check(true, "Duplicate key shares are rejected after normalizing modifiers."); }
    }
}

internal sealed partial class KeyboardShortcutListener
{
    internal static void TestGestures(Action<bool, string> check)
    {
        List<string> fired = [];
        List<string> transitions = [];
        int resets = 0;
        var follow = new ShortcutBinding("follow-sender", "Shift+F");
        var swap = new ShortcutBinding(KeyboardShortcuts.SwitchTo("Elm"), "Shift+Alt+1");
        var sharing = new KeySharing { Enabled = true };
        Func<Task<ShortcutFocus>> permits = () => Task.FromResult(ShortcutFocus.Game);
        using var listener = new KeyboardShortcutListener(System.Windows.Threading.Dispatcher.CurrentDispatcher,
            (binding, window) => window == 7 && (!KeyboardShortcuts.IsForward(binding.Action) || sharing.Enabled),
            b => fired.Add(b.Action), (_, _) => permits(), (b, focus) => sharing.AllowsShortcut(b, focus),
            (binding, _, down) =>
            {
                transitions.Add(binding.Chord + (down ? "+" : "-"));
                if (down) fired.Add(binding.Action);
            }, () => resets++, () => { }, mask => transitions.Add("mods" + mask))
            { bindings = Index([follow, swap, new(KeyboardShortcuts.Forward + "1", "1")]) };
        void Key(string key, int modifiers, uint flags, int foreground = 7) =>
            listener.Observe(new KeyEvent { Scan = (uint)InputKeys.Scan(key), Flags = flags }, foreground, modifiers, _ => false);
        Key("F", 1, 0); Key("F", 1, 0); Key("F", 1, 0x80);
        listener.DispatchReleased(7, 1);
        check(fired.Count == 0, "A held modifier never leaks into a Follow key.");
        listener.DispatchReleased(7, 0);
        check(fired.SequenceEqual([follow.Action]), "Shift+F is observed once even for existing shortcuts that used to swallow the key.");
        Key("F", 1, 0x10); Key("F", 1, 0x90);
        Key("F", 1, 0, 8); Key("F", 1, 0x80, 8);
        Key("F", 1, 0); Key("F", 1, 0x80, 8);
        Key("1", 4, 0); Key("1", 4, 0x80);
        listener.DispatchReleased(7, 0);
        check(fired.Count == 1, "Injected keys, foreign windows, changed focus and other modifiers are ignored.");
        Key("1", 5, 0); Key("1", 5, 0x80);
        Key("1", 0, 0); Key("1", 0, 0x80);
        listener.DispatchReleased(7, 0); listener.DispatchReleased(7, 0);
        check(fired.SequenceEqual([follow.Action, swap.Action, KeyboardShortcuts.Forward + "1"]),
            "Two quick releases preserve order and Shift+Alt+1 does not also forward 1.");

        fired.Clear();
        permits = () => Task.FromResult(ShortcutFocus.Chat);
        Key("F", 1, 0); Key("F", 1, 0x80);
        permits = () => Task.FromResult(ShortcutFocus.Game);
        listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "Shift+F typed into chat cannot start Follow after chat closes.");
        Key("F", 1, 0); Key("F", 1, 0x80);
        listener.DispatchReleased(7, 1);
        permits = () => Task.FromResult(ShortcutFocus.Chat);
        listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "Opening chat while Shift is held also cancels Follow.");

        var delayed = new TaskCompletionSource<ShortcutFocus>();
        permits = () => delayed.Task;
        Key("F", 1, 0); Key("F", 1, 0x80);
        listener.DispatchReleased(7, 0);
        Key("Enter", 0, 0); Key("Enter", 0, 0x80);
        delayed.SetResult(ShortcutFocus.Game);
        listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "Sending chat before a focus check finishes discards the pending shortcut.");
        permits = () => Task.FromResult(ShortcutFocus.Chat);
        listener.bindings = Index([follow, swap, new(KeyboardShortcuts.Forward + "1", "1"),
            new(GroupCommand.Assist.Trigger, "A"), new("button:run:sample", "R"), new("button:repeat:sample", "T"),
            new(KeyboardShortcuts.Master, "M"), new(KeyboardShortcuts.Buttons, "B"), new(KeyboardShortcuts.Sharing, "S"),
            new(KeyboardShortcuts.Overlays, "O")]);
        foreach (var (scan, mods) in listener.bindings.Keys)
        {
            var key = KeyboardShortcuts.KeysByScan[scan];
            Key(key, mods, 0); Key(key, mods, 0x80); listener.DispatchReleased(7, 0);
        }
        check(fired.SequenceEqual([KeyboardShortcuts.Forward + "1"]), "Chat pauses commands but still forwards allowed keys.");
        fired.Clear();
        void Tap(string name)
        {
            Key(name, 0, 0); Key(name, 0, 0x80); listener.DispatchReleased(7, 0);
        }
        sharing = sharing with { AllowToggleInChat = true, Enabled = false };
        Tap("S"); Tap("1"); Tap("M");
        check(fired.SequenceEqual([KeyboardShortcuts.Sharing]), "Only the opted-in toggle can enable pass-through during chat.");
        var priorBindings=listener.bindings;
        fired.Clear();
        listener.bindings=Index(PassThroughSettings.Triggers([
            new(KeyboardShortcuts.MouseSharing,"S"),new(KeyboardShortcuts.Sharing,"S")]));
        Key("S",0,0);Key("S",0,0);Key("S",0,0x80);listener.DispatchReleased(7,0);
        check(fired.SequenceEqual([KeyboardShortcuts.Sharing]),"A held shared toggle produces one command, not two competing toggles.");
        Tap("S");
        check(fired.SequenceEqual([KeyboardShortcuts.Sharing,KeyboardShortcuts.Sharing]),"The next shared-key press produces one new toggle.");
        fired.Clear();
        listener.bindings=Index([new(KeyboardShortcuts.MouseSharing,"S")]);
        Tap("S");
        check(fired.SequenceEqual([KeyboardShortcuts.MouseSharing]),"A mouse-only shortcut works with the common chat permission.");
        listener.bindings=priorBindings;
        fired.Clear();
        sharing = sharing with { AllowToggleInChat = false, Enabled = true };
        Tap("S"); Tap("1"); Tap("A");
        check(fired.SequenceEqual([KeyboardShortcuts.Forward + "1"]), "Pass-through does not authorize toggles or Assist.");
        fired.Clear();
        permits = () => Task.FromResult(ShortcutFocus.Blocked);
        Tap("S"); Tap("A");
        check(fired.Count == 0, "Unknown focus cannot authorize commands.");
        permits = () => Task.FromResult(ShortcutFocus.Loading);
        Tap("A"); Tap("R"); Tap("T"); Tap("O"); Tap("M"); Tap("S");
        check(fired.SequenceEqual([KeyboardShortcuts.Sharing]), "Loading allows local sharing switches but no game commands.");
        fired.Clear();
        listener.bindings = Index([new(KeyboardShortcuts.MouseSharing, "S"), new(KeyboardShortcuts.Forward + "S", "S")]);
        Tap("S");
        check(fired.SequenceEqual([KeyboardShortcuts.MouseSharing]), "Mouse toggling during zoning never forwards its chord.");
        fired.Clear();
        listener.bindings = Index(PassThroughSettings.Triggers([
            new(KeyboardShortcuts.MouseSharing, "S"), new(KeyboardShortcuts.Sharing, "S")]));
        Key("S", 0, 0); Key("S", 0, 0x80);
        permits = () => Task.FromResult(ShortcutFocus.Game);
        listener.DispatchReleased(7, 0);
        Key("S", 0, 0); Key("S", 0, 0x80);
        permits = () => Task.FromResult(ShortcutFocus.Loading);
        listener.DispatchReleased(7, 0);
        check(fired.SequenceEqual([KeyboardShortcuts.Sharing, KeyboardShortcuts.Sharing]),
            "A linked pass-through chord toggles once across each zone transition.");
        fired.Clear();
        Key("S", 0, 0); Key("S", 0, 0x80);
        permits = () => Task.FromResult(ShortcutFocus.Chat);
        listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "Zoning into a chat edit cannot bypass the chat toggle preference.");
        listener.bindings = priorBindings;
        permits = () => Task.FromCanceled<ShortcutFocus>(new CancellationToken(true));
        Key("F", 1, 0); Key("F", 1, 0x80); listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "A cancelled focus check cannot authorize a shortcut.");
        permits = () => Task.FromResult(ShortcutFocus.Game);
        Key("F", 1, 0); Key("F", 1, 0x80);
        var releaseCheck = new TaskCompletionSource<ShortcutFocus>();
        permits = () => releaseCheck.Task;
        listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "A shortcut waits for the second focus check without blocking.");
        releaseCheck.SetResult(ShortcutFocus.Chat);
        listener.DispatchReleased(7, 0);
        check(fired.Count == 0, "A late chat focus result discards the release.");
        permits = () => Task.FromResult(ShortcutFocus.Game);
        Key("F", 1, 0); Key("F", 1, 0x80); listener.DispatchReleased(7, 0);
        check(fired.SequenceEqual([follow.Action]), "A fresh Shift+F works normally after chat closes.");

        fired.Clear();
        sharing = sharing with { Mode = KeySharingMode.All, AllowToggleInChat = false };
        listener.bindings = Index([follow, new(KeyboardShortcuts.Sharing, "S"), .. sharing.Bindings()]);
        permits = () => Task.FromResult(ShortcutFocus.Chat);
        Key("F", 1, 0); Key("A", 0, 0); Key("A", 0, 0x80);
        listener.DispatchReleased(7, 0);
        check(fired.SequenceEqual([KeyboardShortcuts.Forward + "Shift+F", KeyboardShortcuts.Forward + "A"]),
            "Overlapping chat letters start in order without waiting for the earlier release.");
        Key("F", 1, 0x80);
        listener.DispatchReleased(7, 0); listener.DispatchReleased(7, 0);
        Tap("S"); Tap("T"); Tap("Space"); Tap("1"); Tap("1"); Tap("Backspace");
        Key("1", 1, 0); Key("1", 1, 0x80); listener.DispatchReleased(7, 0);
        string[] typed = ["Shift+F", "A", "S", "T", "Space", "1", "1", "Backspace", "Shift+1"];
        check(fired.SequenceEqual(typed.Select(key => KeyboardShortcuts.Forward + key)),
            "All preserves key-down order, repeated letters and punctuation without firing gameplay shortcuts in chat.");
        fired.Clear();
        sharing = sharing with { AllowToggleInChat = true };
        Tap("S");
        check(fired.SequenceEqual([KeyboardShortcuts.Sharing]), "An enabled chat toggle wins over forwarding its own key.");
        fired.Clear();
        permits = () => throw new InvalidOperationException("A shared tap must never consult chat focus.");
        foreach (string key in new[] { "1", "R", "/", "Enter", "Escape" })
        {
            transitions.Clear();
            Key(key, 0, 0); listener.DispatchReleased(7, 0);
            Key(key, 0, 0); listener.DispatchReleased(7, 0);
            check(transitions.SequenceEqual([key + "+"]), "Physical hold sends one down without auto-repeat for " + key);
            Key(key, 0, 0x80); listener.DispatchReleased(7, 0);
            check(transitions.SequenceEqual([key + "+", key + "-"]), "Physical release sends one up for " + key);
        }
        transitions.Clear();
        Key("1", 0, 0); Key("1", 0, 0x80); Key("1", 0, 0); Key("1", 0, 0x80);
        listener.DispatchReleased(7, 0);
        check(transitions.SequenceEqual(["1+", "1-", "1+", "1-"]), "Two quick taps between ticks stay distinct.");
        transitions.Clear();
        Key("1", 1, 0); listener.DispatchReleased(7, 1);
        listener.DispatchReleased(7, 0);
        Key("1", 0, 0x80); listener.DispatchReleased(7, 0);
        check(transitions.SequenceEqual(["Shift+1+", "mods0", "Shift+1-"]),
            "Releasing a modifier first does not release or duplicate the held main key.");
        transitions.Clear();
        Key("W", 0, 0); listener.DispatchReleased(7, 0);
        Key("A", 0, 0); Tap("1"); Key("W", 0, 0x80); Key("A", 0, 0x80);
        listener.DispatchReleased(7, 0);
        check(transitions.SequenceEqual(["W+", "A+", "1+", "1-", "W-", "A-"]),
            "Independent movement holds and an intervening tap preserve physical order.");
        transitions.Clear();
        Key("/", 0, 0); Key("R", 0, 0); Key("R", 0, 0x80); Key("/", 0, 0x80);
        Tap("Enter"); Tap("Escape");
        check(transitions.SequenceEqual(["/+", "R+", "R-", "/-", "Enter+", "Enter-", "Escape+", "Escape-"]),
            "Chat boundaries retain transitions without querying chat focus.");
        transitions.Clear();
        Key("R", 0, 0); listener.DispatchReleased(7, 0); listener.DispatchReleased(8, 0);
        Key("R", 0, 0x80, 8); listener.DispatchReleased(7, 0);
        check(resets == 1 && transitions.SequenceEqual(["R+"]), "Focus change clears all shared holds without replay.");
        transitions.Clear();
        Key("T", 0, 0); listener.DispatchReleased(7, 0); listener.ResetSharing();
        Key("T", 0, 0x80); listener.DispatchReleased(7, 0);
        check(resets == 2 && transitions.SequenceEqual(["T+"]), "Reconfiguration releases holds without forwarding an orphan up.");
        fired.Clear();
        permits = () => Task.FromResult(ShortcutFocus.Game);
        Key("F", 1, 0); Key("F", 1, 0x80); listener.DispatchReleased(7, 0);
        check(fired.SequenceEqual([follow.Action]), "Outside chat the same key still runs Follow exactly once.");
    }
}
