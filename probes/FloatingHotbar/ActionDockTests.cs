using C=System.Windows.Controls;
using W=System.Windows;
using System.Text.Json;
namespace TeamBar;
internal static class ActionDockTests
{
    internal static void Run(Action<bool,string> check,string output)
    {
        var path=output+".actions.json";
        var (original,capture)=SpellOverlayTests.Fixture();
        var ability=original.Spells[0] with { ClickKey="Alt+1",RepeatInterval=new(1700,2800),View=OverlayButtonView.Compact };
        var bar=original with { PersonaClass="Shaman",Spells=[ability,original.Spells[1]],
            DockGroups=[new("actions","Actions",SpellDockSide.Inline,["invis","assist"],Columns:2)] };
        var other=bar with { Id="second",Character="Another",Spells=[ability],DockGroups=[] };
        var legacy=new SpellOverlayLibrary(3,[bar,other]) { Containers=[new("primary","Primary",[bar.Id,other.Id]) { DockGroups=SpellDockTests.Groups() }] };
        var before=SpellOverlayStore.Save(path,legacy,null);
        bool rejected=false;
        try { ActionDocks.Migrate(path,legacy,[0]); } catch(IOException) { rejected=true; }
        check(rejected && before.SequenceEqual(File.ReadAllBytes(path)),"A stale action migration cannot overwrite newer settings.");
        var (library,bytes)=ActionDocks.Migrate(path,legacy,before);
        var loaded=SpellOverlayStore.Load(path);
        check(loaded.Library.ActionButtons is { Length:3 } actions && actions.Select(a=>a.ActionId).Distinct().Count()==3,
            "Identical watches remain independent after migration.");
        var repeat=ActionDocks.Migrate(path,loaded.Library,loaded.Bytes);
        var backup=Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(path))!,Path.GetFileName(path)+".before-action-docks-*.json").Single();
        check(before.SequenceEqual(File.ReadAllBytes(backup)) && bytes!.SequenceEqual(repeat.Bytes!),"Backup matches original and migration is idempotent.");
        check(JsonSerializer.Serialize(library.Containers)==JsonSerializer.Serialize(SpellContainers.Normalize(legacy).Containers) &&
            library.Overlays[0].Spells[0] with { ActionId=null } == ability,"Migration preserves toolbar, recipient, shortcut, view and repeat settings.");
        bar=loaded.Library.Overlays[0];
        var first=bar.Spells[0];
        other=other with { Spells=[first with { View=OverlayButtonView.IconOnly }] };
        var changed=bar with { Spells=[first with { Alias="Updated",ShowCooldown=false },bar.Spells[1]] };
        var synced=ActionDocks.Sync(other,changed);
        var composed=ActionDocks.Compose(library,library with { Overlays=[changed,synced] });
        SpellOverlayStore.Validate(composed);
        check(synced.Spells[0] is { View:OverlayButtonView.IconOnly, Alias:"Updated",ShowCooldown:false } &&
            composed.ActionButtons!.Length==3,"Linked actions update together, retain local views and keep removed actions available.");
        rejected=false;
        try { SpellOverlayStore.Validate(composed with { Overlays=[changed,other] }); } catch(InvalidDataException) { rejected=true; }
        check(rejected,"Inconsistent linked copies cannot be saved.");
        var item=ActionDocks.Items(bar).Single(x=>x.Placement?.ButtonId=="invis");
        var moved=ActionDocks.Move(ActionDocks.SetView(bar,item,OverlayButtonView.Compact),item.Key,0);
        check(ActionDocks.Items(moved)[0].Key==item.Key && moved.Spells.SequenceEqual(bar.Spells) &&
            moved.DockGroups![0].Layout[0].View==OverlayButtonView.Compact,"Mixed order leaves sender priorities and button identities intact.");
        var mixed = bar with { Spells = [first, new(911, "Player", SpellTargetKind.Player), bar.Spells[1],
            new(912, "Always", SpellTargetKind.Cooldown), new(913, "Both", SpellTargetKind.Either)], DockGroups = null };
        var all = ActionDocks.Items(mixed);
        check(all.Where(a => a.VisibleFor(SpellTargetKind.Cooldown)).Single().Ability?.SpellId == 912,
            "Always visible excludes spells that still require either an NPC or a player.");
        var reordered = ActionDocks.MoveVisible(mixed, SpellTargetKind.Npc, all[3].Key, 1);
        check(ActionDocks.Items(reordered).Select(a => a.Key).SequenceEqual(new[] {all[0].Key, all[3].Key, all[2].Key, all[1].Key, all[4].Key})
            && ActionDocks.Items(reordered).Where(a => a.VisibleFor(SpellTargetKind.Player)).Select(a => a.Ability!.SpellId).SequenceEqual(new[] {912,911,913})
            && ReferenceEquals(reordered.Spells, mixed.Spells), "Filtered moves keep hidden slots and input rules intact, including shared and always visible spells.");
        var saved=SpellOverlayStore.Save(path,ActionDocks.Compose(library,library with {Overlays=[moved,library.Overlays[1]]}),bytes);
        var roundtrip=SpellOverlayStore.Load(path);
        check(saved.SequenceEqual(roundtrip.Bytes!) && ActionDocks.Items(roundtrip.Library.Overlays[0])[0].Key==item.Key,
            "Local action placement and mixed order survive reload.");
        var (group,target,catalog)=SpellOverlayTests.GroupFixture();
        var filtered=group with { Spells=[group.Spells[0] with { HiddenEffects=[67165] }] };
        check(SpellOverlayRules.Evaluate(filtered,target,catalog:catalog).Rows.Single() is { Applied:true, Children.Length:1 },
            "Only selected triggered effects count toward status.");
        SpellOverlayWindow.TestActionPacking(check,moved,capture);
        SpellOverlayWindow.TestReuseLayout(check,output+".reuse.png");
        SpellOverlayManagerWindow.TestActionEditor(check,path);
    }
}
internal sealed partial class SpellOverlayWindow
{
    internal static void TestActionPacking(Action<bool,string> check,SpellOverlayDefinition bar,TargetCapture capture)
    {
        var window=new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            var buttons=SpellDockTests.Buttons();
            var timer = new ButtonCooldown("Fellwort", SpellTargetKind.Item, 70886, "Chestguard");
            buttons[0]=buttons[0] with { Value=buttons[0].Value with { TrackedEffect=new(100,"Sample slow"), Cooldown=timer } };
            window.SetDockButtons(buttons,SpellDockTests.Clients(), timers: new() { [timer] = 286 });
            var state=SpellOverlayRules.Evaluate(bar,capture);
            state.Tracked.Add(100,state.Rows[0]);
            window.Render(bar,state);
            var grid=(C.Grid)window.body.Children[0];
            check(grid.Children.Count==4 && ReferenceEquals(grid.Children[0],window.dockRows[0].Border)
                && ReferenceEquals(grid.Children[1],window.rows[(1,100,false)].Border)
                && window.trackedLabels.Single().Label.Text=="1:34",
                "A saved sequence and spell share one compact row with the tracked effect timer.");
            var reuse = window.reuseTiles.Values.Single().Tile;
            check(reuse.Time.Text == "4:46", "Saved buttons display item reuse alongside the tracked effect.");
            window.SetDockButtons(buttons,SpellDockTests.Clients(), timers: new() { [timer] = 0 });
            window.Render(bar,SpellOverlayRules.Evaluate(bar,capture with { Target=null }));
            check(reuse.ReadyMark.Visibility == W.Visibility.Visible && reuse.Time.Visibility == W.Visibility.Collapsed
                && ReferenceEquals(reuse, window.reuseTiles.Values.Single().Tile),
                "Reuse timers keep updating without a target and do not rebuild captured controls.");
            check(window.rows.Count==0 && window.trackedLabels.Single().Label.Text=="—" && window.dockRows.All(r=>r.Border.Parent!=null),
                "Target loss clears timers and preserves sequence buttons.");
            window.SetDockButtons(buttons,SpellDockTests.Clients());
            window.Render(bar,state);
            check(reuse.Time.Text == "Unknown" && reuse.ReadyMark.Visibility == W.Visibility.Collapsed,
                "Missing readings clear a saved timer instead of showing false readiness.");
            check(window.dockRows.Count==2 && window.rows.Count==2 && window.trackedLabels.Count==1,
                "Target return does not duplicate actions or hit targets.");
        }
        finally { window.Close(); }
    }

    internal static void TestReuseLayout(Action<bool,string> check, string output)
    {
        var item = new ButtonCooldown("Fellwort", SpellTargetKind.Item, 70886, "Chestguard");
        var aa = new ButtonCooldown("Fellwort", SpellTargetKind.AlternateAbility, 747, "Visage of Decay");
        var buttons = SpellDockTests.Buttons()[..2];
        buttons[0] = buttons[0] with { Value = buttons[0].Value with { Label = "Epic", Icon = "eq:item:584", Cooldown = item } };
        buttons[1] = buttons[1] with { Value = buttons[1].Value with { Label = "Visage", Icon = "eq:spell:131", Cooldown = aa } };
        var spell = new SpellWatch(100, "Roar", SpellTargetKind.Cooldown, IconId: 104);
        var window = new SpellOverlayWindow(FloatingThemes.ForAppTheme(AppearanceTheme.Dark)) { clickMessage = "Cooldown preview" };
        try
        {
            foreach (var view in Enum.GetValues<OverlayButtonView>())
            {
                var rule = spell with { View = view };
                var group = new SpellDockGroup("sample", "", SpellDockSide.Inline, ["invis","assist"]);
                group = group.WithLayout(group.Layout.Select(p => p with { View = view }).ToArray());
                var bar = new SpellOverlayDefinition("sample", "Primary Setup", "Fellwort", [rule], Width: 334,
                    DockGroups: [group]) { ActionOrder = ["b:sample:invis", "b:sample:assist", "a:0"] };
                var state = new SpellOverlayState("No target", "", [
                    new WatchedSpellRow(1, rule, "Cooldown", null, rule.IconId) { Action = new(100, "Roar", 1, "Alt+1", "Gem", 19) }
                ]) { TargetDisplay = SpellTargetDisplay.None, CharacterClass = "Shaman", CharacterHealthPercent = 94,
                    CharacterEndurancePercent = 86, CharacterManaPercent = 97 };
                window.SetDockButtons(buttons, SpellDockTests.Clients(), timers: new() { [item] = 77, [aa] = 286 });
                window.Render(bar, state);
                var content = (W.FrameworkElement)window.Content;
                content.Measure(new(window.Width, double.PositiveInfinity));
                content.Arrange(new W.Rect(0, 0, window.Width, content.DesiredSize.Height));
                content.UpdateLayout();
                var reference = window.rows.Values.Single();
                var saved = window.dockRows.Select(x => window.reuseTiles[x.Border].Tile).ToArray();
                bool iconOnly = view == OverlayButtonView.IconOnly;
                check(saved.Length == 2 && saved[0].Time.Text == (iconOnly ? "1m" : "1:17") &&
                    saved[1].Time.Text == (iconOnly ? "4m" : "4:46") && saved[0].Name.Text == "Epic" &&
                    saved.All(t => t.View == view && t.Icon.Opacity == reference.Icon.Opacity &&
                        Colored(t.Time.Foreground, ButtonCooldown.CountdownColor) && t.Time.FontSize == reference.Time.FontSize &&
                        t.Border.DesiredSize.Height == reference.Border.DesiredSize.Height &&
                        t.Time.TranslatePoint(new(), t.Border).Y == reference.Time.TranslatePoint(new(), reference.Border).Y),
                    $"Saved item and AA reuse match spell timers in {view} without an extra row. " +
                    string.Join(" / ", saved.Append(reference).Select(t =>
                        $"{t.Name.Text} {t.Time.Text} height {t.Border.DesiredSize.Height}, timer Y {t.Time.TranslatePoint(new(), t.Border).Y}")));
                if (view == OverlayButtonView.Compact)
                {
                    check(saved.All(t => t.Time.TranslatePoint(new(), t.Border).X > t.Icon.TranslatePoint(new(), t.Border).X &&
                        t.Time.TranslatePoint(new(), t.Border).Y < t.Name.TranslatePoint(new(), t.Border).Y),
                        "The compact timer sits above the name beside the icon.");
                    SavePreview(content, output);
                }
                window.SetDockButtons(buttons, SpellDockTests.Clients(), timers: new() { [item] = 0, [aa] = null });
                window.Render(bar, state);
                check(saved[0].ReadyMark.Visibility == W.Visibility.Visible && saved[0].Time.Visibility == W.Visibility.Collapsed &&
                    saved[0].Icon.Opacity == 1 && saved[1].Time.Text == (iconOnly ? "?" : "Unknown") &&
                    saved[1].ReadyMark.Visibility == W.Visibility.Collapsed, $"Ready and unavailable reuse update in place in {view}.");
            }
        }
        finally { window.Close(); }
    }
}
