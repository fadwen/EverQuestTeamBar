using C=System.Windows.Controls;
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
            buttons[0]=buttons[0] with { Value=buttons[0].Value with { TrackedEffect=new(100,"Sample slow") } };
            window.SetDockButtons(buttons,SpellDockTests.Clients());
            var state=SpellOverlayRules.Evaluate(bar,capture);
            state.Tracked.Add(100,state.Rows[0]);
            window.Render(bar,state);
            var grid=(C.Grid)window.body.Children[0];
            check(grid.Children.Count==4 && ReferenceEquals(grid.Children[0],window.dockRows[0].Border)
                && ReferenceEquals(grid.Children[1],window.rows[(1,100,false)].Border)
                && window.trackedLabels.Single().Label.Text=="1:34",
                "A saved sequence and spell share one compact row with the tracked effect timer.");
            window.Render(bar,SpellOverlayRules.Evaluate(bar,capture with { Target=null }));
            check(window.rows.Count==0 && window.trackedLabels.Single().Label.Text=="—" && window.dockRows.All(r=>r.Border.Parent!=null),
                "Target loss clears timers and preserves sequence buttons.");
            window.Render(bar,state);
            check(window.dockRows.Count==2 && window.rows.Count==2 && window.trackedLabels.Count==1,
                "Target return does not duplicate actions or hit targets.");
        }
        finally { window.Close(); }
    }
}
