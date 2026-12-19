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

    internal static void TestAbilities(Action<bool,string> check)
    {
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
        check(auto.Key == "Alt+5" && Map(gem with { Gem = 12 }, []).Key is null &&
            Map(gem, ["[KeyMaps]", "KEYMAPPING_CAST5_1=0"], "KEYMAPPING_CAST5_1=30").Key is null &&
            Map(gem, [], "KEYMAPPING_HOT1_2_1=268435462").Key is null &&
            Map(gem, ["[KeyMaps]", "KEYMAPPING_CAST5_1=30"], "KEYMAPPING_CAST5_1=31").Key == "A" &&
            Map(gem, [], "KEYMAPPING_CAST5_1=0","KEYMAPPING_CAST5_2=31").Key == "S",
            "Saved persona, alternate, unbound, inferred and conflicting gem shortcuts resolve safely.");
        string[] slots = ["[HotButtons3]","Page1Button8=E606,@-1,0,0,,"];
        const string binding = "KEYMAPPING_HOT3_8_1=30";
        var aa = Map(ability, slots,binding);
        check(aa.Key == "A" && Map(ability, [.. slots,"Page2Button8=E122,@-1,0,0,,"],binding).Key is null &&
            Map(ability, slots,binding,"KEYMAPPING_HOT4_8_1=30").Key is null &&
            Map(ability, ["[HotButtons3]","Page1Button8=E606,@-1,0,0,Social,"],binding).Key is null,
            "Direct AA keys require a unique binding and exclude socials and ambiguous pages.");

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

        var (definition,capture) = SpellOverlayTests.Fixture();
        capture = capture with { Target = null, Buffs = null };
        var rule = new SpellWatch(486,"Sample AA",SpellTargetKind.AlternateAbility) { AutoKey = true };
        definition = definition with { Spells = [rule,new(100,"Spell",SpellTargetKind.Cooldown),new(102,"Effect")] };
        var state = SpellOverlayRules.Evaluate(definition,capture);
        check(state.Rows.Length == 2 && state.Rows.All(r => r.Rule.TimerOnly) && definition.HasClickMappings,
            "Cooldowns stay visible without a selected target while target effects are hidden.");
        var request = new SpellClickRequest("tap",OverlayId:definition.Id,SpellId:486,Target:rule.Target,Key:aa.Key,
            ProcessId:capture.ProcessId,Started:capture.ProcessStartedUtcTicks,Class:capture.CharacterClass,
            ZoneId:capture.Zone.Id,AbilitySource:aa.Identity);
        var client = new DetectedClient(capture.ProcessId,capture.ProcessStartedUtcTicks,1,0,new(capture.CharacterName,10,130));
        RoutedTap Resolve(AbilityAction? result) => SpellOverlayClickRules.Resolve(new(1,[definition]),request,[client],(_,_)=>capture,(_,_)=>result);
        var ready = aa with { Seconds = 0 };
        var tap = Resolve(ready);
        check(tap.Key == "A", "Automatic clicks independently resolve and validate the saved source.");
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
            window.pressedSpell=(first.Border,default,request,0);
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
