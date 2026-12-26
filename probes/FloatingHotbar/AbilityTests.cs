using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    internal static void TestMissingCooldowns(Action<bool,string> check, string previewPath)
    {
        var (original, _) = SpellOverlayTests.Fixture();
        var modes = new[] { OverlayButtonView.SpellList, OverlayButtonView.Compact, OverlayButtonView.IconOnly };
        string[] names = ["Slow", "Venom", "Frost"];
        int[] icons = [56, 138, 104];
        var spells = Enumerable.Range(0, 9).Select(i => new SpellWatch(200 + i, names[i % 3],
            IconId: icons[i % 3], ClickKey: $"Alt+{i + 1}") { View = modes[i / 3] }).ToArray();
        var bar = original with { Character = "Fellwort", Width = 380, Spells = spells };
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            SpellTile Tile(int i) => window.rows[(i + 1, spells[i].SpellId, false)];
            void Render(int? seconds, bool show = true)
            {
                var current = bar with { Spells = spells.Select(s => s with { ShowCooldown = show }).ToArray() };
                var rows = current.Spells.Select((s, i) => new WatchedSpellRow(i + 1, s,
                    i % 3 == 0 ? "Active" : "Missing", i % 3 == 0 ? 94000 : null, s.IconId)
                    { Action = new(s.SpellId, s.Name, i + 1, s.ClickKey, "Gem", i % 3 == 1 ? seconds : 0) }).ToArray();
                window.Render(current, new SpellOverlayState("a forest spider", "", rows)
                    { CharacterClass = "Shaman", CharacterHealthPercent = 96, CharacterEndurancePercent = 86,
                        CharacterManaPercent = 77, TargetHealthPercent = 68 });
            }
            Render(23);
            int[] waiting = [1, 4, 7];
            var tiles = waiting.Select(Tile).ToArray();
            check(tiles.All(t => Colored(t.Border.Background, CooldownBackground) && Colored(t.Border.BorderBrush, CooldownBorder))
                && tiles.Take(2).All(t => t.Time.Text == "On cooldown\n0:23" && !t.Detail.Text.Contains("CD "))
                && Tile(7).Time.Text == "23s" && Tile(7).Border.ToolTip?.ToString()?.EndsWith("On cooldown · 0:23") == true,
                "Missing effects use one neutral cooldown countdown in List, Compact and Icon views.");
            check(waiting.All(i => !window.CanClickSpell(spells[i])) && Tile(0).Time.Text == "1:34"
                && Colored(Tile(6).Border.Background, AppliedBackground), "Cooldowns block clicks without hiding active effects.");
            var content = (W.FrameworkElement)window.Content;
            content.Measure(new(window.Width, double.PositiveInfinity));
            content.Arrange(new W.Rect(0, 0, window.Width, content.DesiredSize.Height));
            content.UpdateLayout();
            SavePreview(content, previewPath);
            Render(0);
            check(tiles.SequenceEqual(waiting.Select(Tile)) && waiting.All(i => window.CanClickSpell(spells[i]))
                && tiles.All(t => Colored(t.Border.Background, MissingBackground) && t.ReadyMark.Visibility == W.Visibility.Visible)
                && Tile(1).Time.Text == "Missing" && Tile(4).Time.Text == "Missing" && Tile(7).Time.Visibility == W.Visibility.Collapsed,
                "Expiry restores red Missing, the check and the same clickable surface.");
            Render(8);
            Render(null);
            check(Tile(1).Time.Text == "Missing" && Tile(1).ReadyMark.Visibility == W.Visibility.Collapsed
                && Colored(Tile(7).Border.BorderBrush, MissingBorder), "Unknown timers clear the stale cooldown without claiming readiness.");
            Render(8, false);
            check(Tile(1).Time.Text == "Missing" && Colored(Tile(4).Border.Background, MissingBackground)
                && !window.CanClickSpell(spells[1]), "Hiding cooldowns affects only display.");

            bar = bar with { Width = 260 };
            Render(13);
            check(Tile(4).Time.Text == "CD\n0:13" && Colored(Tile(4).Border.BorderBrush, CooldownBorder),
                "Narrow Compact cells abbreviate the cooldown without splitting a word.");

            var parent = spells[1] with { Target = SpellTargetKind.Player };
            var child = parent with { SpellId = 800, Name = "Secondary effect" };
            var group = new WatchedSpellRow(1, parent, "Group", null, parent.IconId,
                [new(1, child, "Missing", null, null), new(1, child with { SpellId = 801 }, "Active", 35000, null)])
                { Action = new(parent.SpellId, parent.Name, 2, parent.ClickKey, "Gem", 15) };
            window.Render(bar with { Spells = [parent] }, new("Friendly player", "", [group]));
            check(window.rows[(1, parent.SpellId, false)].Time.Text == "On cooldown\n0:15" &&
                window.rows[(1, 800, true)].Time.Text == "On cooldown\n0:15" && window.rows[(1, 801, true)].Time.Text == "0:35",
                "Missing player effects share the parent cooldown while active children retain their duration.");
        }
        finally { window.Close(); }
    }

    private static void TestOwnedLanguidBite(Action<bool,string> check)
    {
        // A profile fixture with two owned rank keys. Both use the same rank scan as the AA picker.
        const int manager = 0x10000, table = 0x10300, buckets = 0x10400;
        var memory = new byte[0x11000];
        var list = new byte[24];
        void Number(int offset, int value) => BitConverter.GetBytes(value).CopyTo(memory, offset);
        void Pointer(int offset, int value) => BitConverter.GetBytes((ulong)value).CopyTo(memory, offset);
        Pointer(manager + 0x248, table);
        Pointer(table, buckets);
        Number(table + 8, 5);
        void Rank(int slot, int key, int name, bool activated)
        {
            int node = 0x10500 + slot * 32, data = 0x10600 + slot * 0x100;
            BitConverter.GetBytes(key).CopyTo(list, slot * 12);
            Pointer(buckets + 8 * (key % 5), node);
            Number(node, key);
            Pointer(node + 8, data);
            Number(data + 16, name);
            if (!activated) return;
            Number(data + 32, key);
            Number(data + 128, 60);
            Number(data + 0x68, 1);
            Pointer(data + 0x70, 0x10900);
            Number(0x10900, 7);
        }
        Rank(0, 42, 6706, false);
        Rank(1, 43, 6281, true);
        var reader = new AbilityReader((address, count) => memory.AsSpan(checked((int)address), count).ToArray(),
            0, new(0, 0, 0, new("Fixture", 10, 130)), 0);
        var names = new Dictionary<int,string> { [6706] = "Languid Bite", [6281] = "Turgur's Swarm" };
        AbilityReader.OwnedRanks Read() => reader.ReadRanks(manager, list, names);
        check(Read() is { HasLanguidBite: true, Activated: [{ Activation: 43, Group: 7 }] },
            "An owned passive with no activation or reuse data is detected separately from the slow AA.");
        Rank(0, 42, 6706, true);
        foreach (var label in new[] { "Languid Bite: Enabled", "Languid Bite: Disabled", "lANGUID bITE: Future state" })
        {
            names[6706] = label;
            check(Read() is { HasLanguidBite: true, Activated: [{ Activation: 43 }] },
                "A colon-suffixed Languid Bite rank is ownership evidence only, even when it has a timer.");
        }
        foreach (var label in new[] { "Languid Bite Bleed XXVIII", "Greater Languid Bite", "Languid Bites: Enabled" })
        {
            names[6706] = label;
            check(!Read().HasLanguidBite, "Unrelated AA names cannot prove ownership of Languid Bite.");
        }
        names[6706] = "Languid Bite: Enabled";
        Array.Clear(list, 0, 12);
        check(!Read().HasLanguidBite && !new AbilitySnapshot([]).HasLanguidBite,
            "An installed AA name without a matching owned rank cannot enable a passive timer.");
    }

    internal static void TestAbilities(Action<bool,string> check)
    {
        ClickyInventoryTests.Run();
        AbilityCommandTests.Run(check);
        TestOwnedLanguidBite(check);
        var timers = new byte[400];
        BitConverter.GetBytes(1_798_076_464u).CopyTo(timers, 7 * 4);
        var chest = new ClickyItem(70886, "Test breastplate", 624, 6394, 300, 7, 1_798_076_464u);
        const long sampleTime = 1_798_076_178;
        var item = AbilityReader.ItemActions([chest], timers, sampleTime).Single();
        check(item.IsItem && item.Seconds == 286 && item.Countdown == "4:46" &&
            AbilityReader.ItemActions([chest], timers, sampleTime + 286).Single().Seconds == 0 &&
            AbilityReader.ItemActions([chest with { LastCastTime = 0 }], timers, sampleTime).Single().Seconds == 286 &&
            AbilityReader.ItemActions([chest with { RecastType = -1 }], timers, sampleTime).Single().Seconds == 286 &&
            AbilityReader.ItemActions([chest with { RecastType = 100 }], timers, sampleTime).Single().Seconds == null &&
            AbilityReader.ItemActions([chest with { LastCastTime = uint.MaxValue }], timers, sampleTime).Single().Seconds == null &&
            AbilityReader.AASeconds(1_798_076_167,720,0,sampleTime) == 709,
            "Item timers are expiry times, including shared groups. AA timers are activation times. Invalid data stays unknown.");
        var independent = chest with { RecastType = -1 };
        check(AbilityReader.ItemActions([independent, independent with { LastCastTime = 0 }], timers, sampleTime).Single().Seconds is null &&
            AbilityReader.ItemActions([independent, independent with { LastCastTime = 0 }], timers, sampleTime + 300).Single().Seconds == 0 &&
            ButtonCooldown.IconText(null) == "?" && ButtonCooldown.IconText(0) == "" && ButtonCooldown.IconText(286) == "4m" &&
            ButtonCooldown.IconText(45) == "45s" && ButtonCooldown.IconText(3650) == "1h",
            "Conflicting personal item timers never appear ready. Saved buttons distinguish unavailable, ready and cooling.");
        check(AbilityReader.GemSeconds(1931770,1935424,1912690,0,0) == 4 &&
            AbilityReader.GemSeconds(1936347,1935424,1912690,0,0) == 0 &&
            AbilityReader.GemSeconds(100,200,2300,0,0) == 3 &&
            AbilityReader.GemSeconds(100,200,2300,1010,1000) == 10 &&
            AbilityReader.GemSeconds(uint.MaxValue-300,200,0,0,0) == 1,
            "Gem, global and shared timers use the longest delay and handle clock wrap and expiry.");
        check(AbilityReader.AASeconds(1000,244800,61200,1000) == 183600 &&
            AbilityReader.AASeconds(1000,244800,61200,184600) == 0 &&
            AbilityReader.AASeconds(uint.MaxValue,244800,61200,200000) == 0 &&
            AbilityReader.AASeconds(1000,100,101,1000) is null &&
            AbilityReader.AASeconds(2000,100,0,1000) is null,
            "AA cooldown includes reuse reductions, unset timers, expiry and invalid input.");
        var gem = new AbilityAction(100,"Sample spell",5,null,"",192);
        var ability = new AbilityAction(486,"Sample AA",0,null,"",52000);
        AbilityAction Map(AbilityAction source, string[] character, params string[] keys) =>
            new AbilityKeys(new(character, ["[KeyMaps]", .. keys])).Bind(source);
        var auto = Map(gem, []);
        check(auto.Key == "Alt+5" && Map(gem with { Gem = 15 }, []).Key is null &&
            Map(gem, ["[KeyMaps]", "KEYMAPPING_CAST5_1=0"], "KEYMAPPING_CAST5_1=30").Key is null &&
            Map(gem, [], "KEYMAPPING_HOT1_2_1=268435462").Key is null &&
            Map(gem, ["[KeyMaps]", "KEYMAPPING_CAST5_1=30"], "KEYMAPPING_CAST5_1=31").Key == "A" &&
            Map(gem, [], "KEYMAPPING_CAST5_1=0","KEYMAPPING_CAST5_2=31").Key == "S",
            "Saved persona, alternate, unbound, inferred and conflicting gem shortcuts resolve safely.");
        string[] defaults = ["1","2","3","4","5","6","7","8","9","0","-","=","[","]"];
        for (int i = 0; i < defaults.Length; i++)
            check(Map(gem with { Gem = i + 1 }, []).Key == "Alt+" + defaults[i],
                $"Unsaved default for gem {i + 1} resolves, including punctuation keys.");
        var lastGem = gem with { Gem = 14 };
        check(Map(lastGem, [], "KEYMAPPING_CAST14_1=268435483").Key == "Alt+]" &&
            Map(lastGem, [], "KEYMAPPING_CAST14_1=0", "KEYMAPPING_CAST14_2=268435483").Key == "Alt+]" &&
            Map(lastGem, ["[KeyMaps]", "KEYMAPPING_CAST14_1=30"], "KEYMAPPING_CAST14_1=268435483").Key == "A" &&
            Map(lastGem, [], "KEYMAPPING_CAST14_1=0").Key is null &&
            Map(lastGem, [], "KEYMAPPING_HOT1_1_1=268435483").Key is null &&
            Map(lastGem, [], "KEYMAPPING_CAST14_1=268435483", "KEYMAPPING_HOT1_1_1=268435483").Key is null,
            "Alt+] supports primary and alternate saves while respecting persona overrides, unbinding and conflicts.");
        string[] slots = ["[HotButtons3]","Page1Button8=E606,@-1,0,0,,"];
        const string binding = "KEYMAPPING_HOT3_8_1=30";
        check(Map(ability, slots, "KEYMAPPING_HOT3_8_1=268435483").Key is null &&
            Map(ability, slots, "KEYMAPPING_HOT3_8_1=268435483", "KEYMAPPING_CAST14_1=0").Key == "Alt+]",
            "AA bindings cannot silently shadow the implicit Alt+] gem shortcut; explicitly clearing it allows reuse.");
        var aa = Map(ability, slots,binding);
        check(aa.Key == "A" && Map(ability, [.. slots,"Page2Button8=E122,@-1,0,0,,"],binding).Key is null &&
            Map(ability, slots,binding,"KEYMAPPING_HOT4_8_1=30").Key is null &&
            Map(ability, ["[HotButtons3]","Page1Button8=E606,@-1,0,0,Social,"],binding).Key is null,
            "Direct AA keys require a unique binding and exclude socials and ambiguous pages.");
        static AbilityKeys OnPage(string[] placements, byte before, byte after)
        {
            byte[] first = new byte[11], second = new byte[11];
            first[2] = before;
            second[2] = after;
            return new(new GroupHotbutton.SavedBindings(placements, ["[KeyMaps]", binding])
                { Pages = HotbarPages.FromReadings(first, second) });
        }
        string[] shared = [.. slots, "Page2Button8=E122,@-1,0,0,,"];
        var firstPage = OnPage(shared, 0, 0);
        var secondPage = OnPage(shared, 1, 1);
        var otherAA = ability with { Id = 2 };
        var itemPage = OnPage(["[HotButtons3]", "Page1Button8=U0,A624,instance,70886,,Test", "Page2Button8=E606,@-1,0,0,,"], 0, 0);
        var bound = itemPage.Bind(item);
        var linked = new AbilitySnapshot([bound, ability with { Id = chest.Id }, gem with { Id = chest.Id }]);
        var itemWatch = new SpellWatch(chest.Id, chest.Name, SpellTargetKind.Item) { AutoKey = true };
        check(bound.Key == "A" && itemPage.Bind(ability).Key == null &&
            Map(item, ["[HotButtons3]", "Page1Button8=M0,A624,instance,70886,,Test"], binding).Key == "A" &&
            Map(item, ["[HotButtons3]", "Page1Button8=E42,A624,instance,70886,Social,"], binding).Key == null &&
            linked.Find(itemWatch,null) == bound && linked.Find(itemWatch with { Target = SpellTargetKind.Cooldown },null)?.IsSpell == true &&
            linked.Find(itemWatch with { Target = SpellTargetKind.AlternateAbility },null)?.IsAA == true,
            "Item links use the active page. Item, AA and memorized spell identities remain independent for the same ID.");
        check(firstPage.Bind(ability) == aa && firstPage.Bind(otherAA).Key is null &&
            secondPage.Bind(aa) is { Key: null, Seconds: 52000 } &&
            secondPage.Bind(otherAA) is { Key: "A", Binding: "Hotbar 3 · page 2 · button 8" },
            "When a hotbar slot changes page, only the active AA receives the shortcut and cooldown data stays available.");
        check(OnPage(slots, 1, 1).Bind(ability).Key is null && OnPage(slots, 0, 1).Bind(ability).Key is null &&
            OnPage(slots, 10, 10).Bind(ability).Key is null && OnPage(slots, 0, 1).Bind(gem) == auto,
            "An inactive, changing or invalid page blocks even a unique AA placement without affecting spell gems.");
        check(OnPage([.. slots, "Page1Button8=E122,@-1,0,0,,"], 0, 0).Bind(ability).Key is null &&
            OnPage([.. slots, "Page2Button8=E606,@-1,0,0,Social,"], 1, 1).Bind(ability).Key is null,
            "Selecting a page cannot resolve duplicate slot definitions or reinterpret a social as a direct AA.");

        var records = new Dictionary<int,LocalSpellRecord>
        {
            [100] = new(100,"Source",1,5,5,10,1,true,[new(1,470,100,20,100,0), new(2,374,10,22,100,0)]),
            [101] = new(101,"Effect",10,5,6,20,1,true,[]),
            [102] = new(102,"Effect Rk. II",10,5,6,20,5,true,[]),
            [103] = new(103,"Chance",10,5,7,22,1,true,[])
        };
        var catalog = new SpellOverlayCatalog(new(new Dictionary<int,string>(),null,null,records));
        var snapshot = new AbilitySnapshot([auto,aa]);
        check(snapshot.Find(new(102,"Effect"),catalog) == auto && snapshot.Find(new(103,"Chance"),catalog) is null
            && new AbilitySnapshot([auto,auto with { Gem = 6 }]).Find(new(102,"Effect"),catalog) is null &&
            new AbilitySnapshot([auto with { Id = 101 }]).Find(new(102,"Effect"),catalog)?.Id == 101,
            "Cast source follows ranks and guaranteed effects, excluding chance effects and ambiguous sources.");
        var watch = new SpellWatch(102,"Effect", Alias: "Custom label") { AutoKey = true };
        var gemHint = snapshot.EditorHint(watch, catalog);
        check(gemHint.Contains("Automatic · Spell gem 5 · Alt + 5") && gemHint.Contains("inferred default")
            && gemHint.Contains("Triggered by " + auto.Name) && watch.ClickKey is null,
            "Automatic feedback identifies the spell gem and source of a tracked secondary effect without storing the inferred key.");
        var rankHint = new AbilitySnapshot([auto with { Id = 101, Name = "Effect" }]).EditorHint(watch, catalog);
        check(rankHint.Contains("Memorized rank · Effect") && !rankHint.Contains("Triggered by"),
            "The editor distinguishes other memorized ranks from secondary effects.");
        var manualHint = snapshot.EditorHint(watch with { AutoKey = false, ClickKey = "Ctrl+K" }, catalog);
        var displayHint = snapshot.EditorHint(watch with { AutoKey = false }, catalog);
        check(manualHint.StartsWith("Manual · Ctrl + K") && !manualHint.Contains("Alt + 5")
            && displayHint.StartsWith("Display only") && !displayHint.Contains("Alt + 5"),
            "A matching gem cannot override a manual or display-only selection in the editor.");
        var ambiguousHint = new AbilitySnapshot([auto,auto with { Gem = 6 }]).EditorHint(watch, catalog);
        var noCast = snapshot.EditorHint(watch with { SpellId = 103 }, catalog);
        var unavailable = new AbilitySnapshot([], "Ability data unavailable.").EditorHint(watch, catalog);
        check(ambiguousHint.Contains("Multiple spell gems") && noCast.Contains("No matching memorized spell")
            && unavailable.Contains("Ability data unavailable") && new[] { ambiguousHint, noCast, unavailable }
                .All(s => s.Contains("Record") && s.Contains("Choose a key") && !s.Contains("Alt + 5")),
            "Ambiguous, unmatched and unavailable automatic sources explain the problem and offer both manual paths.");
        var aaWatch = new SpellWatch(486, "Sample AA", SpellTargetKind.AlternateAbility) { AutoKey = true };
        var partialRead = new AbilitySnapshot([auto], "AA list unavailable.");
        check(partialRead.EditorHint(aaWatch, catalog).Contains("AA list unavailable")
            && partialRead.EditorHint(watch with { SpellId = 103 }, catalog) == noCast,
            "A failed AA read does not hide the reason an unrelated spell could not be detected.");
        var aaUnavailable = new AbilitySnapshot([Map(ability, slots, binding, "KEYMAPPING_HOT4_8_1=30")]).EditorHint(aaWatch, catalog);
        check(snapshot.EditorHint(aaWatch, catalog).Contains("Hotbar 3 · page 1 · button 8 · A")
            && aaUnavailable.Contains("No unique saved AA shortcut") && aaUnavailable.Contains("Choose a key"),
            "The editor shows AA location and shortcut when available, and a reason for unbound or conflicting keys.");

        var (definition,capture) = SpellOverlayTests.Fixture();
        capture = capture with { Target = null, Buffs = null };
        var rule = aaWatch;
        definition = definition with { Spells = [rule,new(100,"Spell",SpellTargetKind.Cooldown),new(102,"Effect")] };
        var state = SpellOverlayRules.Evaluate(definition,capture);
        check(state.Rows.Length == 2 && state.Rows.All(r => r.Rule.TimerOnly) && definition.HasClickMappings,
            "Cooldowns stay visible without a selected target while target effects are hidden.");
        var request = new SpellClickRequest("tap",OverlayId:definition.Id,SpellId:486,Target:rule.Target,Key:aa.Key,
            ProcessId:capture.ProcessId,Started:capture.ProcessStartedUtcTicks,Class:capture.CharacterClass,
            ZoneId:capture.Zone.Id,AbilitySource:aa.Identity);
        var client = new DetectedClient(capture.ProcessId,capture.ProcessStartedUtcTicks,1,0,new(capture.CharacterName,10,130));
        var itemRequest = request with { SpellId = itemWatch.SpellId, Target = itemWatch.Target, Key = bound.Key, AbilitySource = bound.Identity };
        check(SpellOverlayClickRules.CheckSend(itemWatch, bound, itemRequest) == SpellSendCheck.Cooling &&
            SpellOverlayClickRules.CheckSend(itemWatch, bound with { Seconds = 0 }, itemRequest) == SpellSendCheck.Allowed &&
            SpellOverlayClickRules.CheckSend(itemWatch, null, itemRequest) == SpellSendCheck.Changed &&
            SpellOverlayRules.Evaluate(definition with { Spells = [itemWatch] }, capture).Rows.Single().Rule == itemWatch,
            "Direct items remain visible without a target and reject cooling or vanished auto bindings.");
        RoutedTap Resolve(AbilityAction? result) => SpellOverlayClickRules.Resolve(new(1,[definition]),request,[client],(_,_)=>capture,(_,_)=>result);
        var ready = aa with { Seconds = 0 };
        var tap = Resolve(ready);
        check(tap.Key == "A", "Automatic clicks independently resolve and validate the saved source.");
        var movedPage = OnPage([.. slots, "Page2Button8=E606,@-1,0,0,,"], 1, 1).Bind(ready);
        check(movedPage.Key == ready.Key && SpellOverlayClickRules.CheckSend(rule, movedPage, request) == SpellSendCheck.Changed &&
            SpellOverlayClickRules.CheckSend(rule, secondPage.Bind(ready), request) == SpellSendCheck.Changed,
            "Changing pages after a click cancels the prior AA request even if both pages use the same key.");
        check(SpellOverlayClickRules.CheckSend(rule,aa,request)==SpellSendCheck.Cooling &&
            SpellOverlayClickRules.CheckSend(rule,ready,request)==SpellSendCheck.Allowed &&
            SpellOverlayClickRules.CheckSend(rule,aa with { Seconds=null },request)==SpellSendCheck.Allowed,
            "Only a positive timer blocks a matching shortcut.");
        var manual = rule with { AutoKey=false, ClickKey="5", ShowCooldown=false };
        var manualRequest = request with { Key="5" };
        bool blocked=false;
        try { SpellOverlayClickRules.Resolve(new(1,[definition with { Spells=[manual] }]),manualRequest,[client],(_,_)=>capture,(_,_)=>aa); }
        catch(InvalidDataException error) { blocked=error.Message.Contains("cooldown"); }
        check(blocked && SpellOverlayClickRules.CheckSend(manual,ready,manualRequest)==SpellSendCheck.Allowed,
            "A hidden timer protects recorded shortcuts and still permits a ready manual override.");
        var single=new ScheduledTapSequence([tap]);
        single.SkipCoolingSpell(100);
        var repeat=new ScheduledTapSequence([tap with { RepeatInterval=new(1000,1000) }]);
        repeat.SkipCoolingSpell(100);
        check(!single.InFlight && single.Count==0 && !repeat.InFlight && !repeat.Due(1099).Any() && repeat.Due(1100).Count()==1,
            "A cooling click is discarded. A cooling repeat skips its cycle without an in-flight tap or catch-up burst.");
        foreach (var changed in new[] { null, aa, ready with { Key = "S" }, ready with { Id = 487 }, ready with { Binding = "Moved" } })
        {
            bool rejected = false;
            try { Resolve(changed); } catch (InvalidDataException) { rejected = true; }
            check(rejected,"A changed, missing or moved ability cannot reuse a stale key.");
        }
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            var active = state with { Rows = state.Rows.Select(r => r with { Action = snapshot.Find(r.Rule,catalog) }).ToArray() };
            window.Render(definition,active);
            var first = window.rows[(1,486,false)];
            check(first.Time.Text == "14h 26m" && first.Icon.Opacity < 1 && window.clickRows.First().Parent.ClickKey == "A" &&
                rule.ClickKey is null && window.rows[(2,100,false)].Time.Text == "3:12",
                "The rendered bar shows both timers without persisting detected keys.");
            var button=window.clickRows.First().Parent;
            check(!window.CanClickSpell(button), "The overlay ignores clicks and holds on a cooling AA.");
            window.SetRepeatingAction(RepeatActionKeys.Spell(definition.Id,rule.SpellId,rule.Target));
            check(window.CanClickSpell(button),"A cooling AA can still stop its repeat.");
            window.SetRepeatingAction(null);
            window.Render(definition,active with { Rows = [active.Rows[0] with { Action = ready },active.Rows[1]] });
            check(first.Time.Text == "" && first.ReadyMark.Visibility == W.Visibility.Visible && first.Icon.Opacity == 1 && window.CanClickSpell(button),
                "Ready restores the existing hit target when the cooldown expires.");
            window.pressedSpell=(first.Border,default,request,0,button.AllowRepeat);
            window.Render(definition,active);
            check(window.pressedSpell is null && first.ReadyMark.Visibility == W.Visibility.Collapsed, "Cooldown starting during a press cancels the gesture.");
            window.Render(definition,state);
            check(window.rows[(1,486,false)].Time.Text == "Unknown" && window.clickRows.First().Parent.ClickKey is null,
                "Loss of live data clears the timer and detected key.");
            check(window.rows[(1,486,false)].ReadyMark.Visibility == W.Visibility.Collapsed,
                "Unknown reuse time never shows a ready check.");

            var compact = rule with { View = OverlayButtonView.Compact, Alias = "Ice" };
            var targetRule = compact with { SpellId = 100, Target = SpellTargetKind.Npc, Alias = "A very long spell alias" };
            var icon = compact with { SpellId = 101, View = OverlayButtonView.IconOnly };
            var hidden = compact with { SpellId = 102, ShowCooldown = false };
            var unnamed = compact with { SpellId = 103, ShowCompactName = false };
            var display = definition with { Spells = [compact, targetRule, icon, hidden, unnamed] };
            window.Render(display, state with { Rows = display.Spells.Select((spell, i) =>
                new WatchedSpellRow(i + 1, spell, "Active", 45000, null) { Action = ready }).ToArray() });
            var shortTile = window.rows[(1,486,false)];
            var longTile = window.rows[(2,100,false)];
            var unnamedTile = window.rows[(5,103,false)];
            foreach (var tile in new[] { shortTile, longTile, unnamedTile })
            {
                tile.Border.Measure(new(94, double.PositiveInfinity));
                tile.Border.Arrange(new(0, 0, 94, tile.Border.DesiredSize.Height));
                tile.Border.UpdateLayout();
                var mark = tile.ReadyMark;
                // Fixtures may have no artwork. The placeholder and loaded image share the same 28px frame.
                var frame = (C.Grid)tile.Icon.Parent;
                var corner = mark.TranslatePoint(new(mark.ActualWidth, 0), frame);
                check(mark.Visibility == W.Visibility.Visible && mark.ActualWidth > 0
                    && frame.ActualWidth == tile.Icon.Width && Math.Abs(corner.X - frame.ActualWidth) < 1 && Math.Abs(corner.Y) < 1,
                    $"Compact check stays at the upper right of the icon ({corner}, frame {frame.ActualWidth}x{frame.ActualHeight}, mark {mark.Visibility}).");
                var name = (C.TextBlock)((C.StackPanel)tile.Time.Parent).Children[1];
                if (tile != unnamedTile)
                {
                    var label = name.TranslatePoint(new(0, name.ActualHeight / 2), frame);
                    check(label.X >= frame.ActualWidth && label.Y >= 0 && label.Y <= frame.ActualHeight
                        && name.ActualWidth > 0, "The compact label sits beside the icon.");
                }
                else check(name.Visibility == W.Visibility.Collapsed, "An optional hidden label leaves the icon intact.");
            }
            check(shortTile.Time.Visibility == W.Visibility.Collapsed && longTile.Time.Text == "0:45"
                && longTile.Time.Visibility == W.Visibility.Visible, "Compact labels keep target duration but omit an empty reuse line.");
            check(window.rows[(3,101,false)].ReadyMark.Visibility == W.Visibility.Visible &&
                window.rows[(4,102,false)].ReadyMark.Visibility == W.Visibility.Collapsed,
                "Icon-only actions show the check and disabling cooldown display hides it.");
        }
        finally { window.Close(); }
    }
}
