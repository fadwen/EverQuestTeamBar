using W=System.Windows;
using C=System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal static void TestContainers(Action<bool,string> check,string output)
    {
        var fixture=SpellOverlayTests.Fixture();
        var bars=new[]{"Alder","Runa","Fellwort"}.Select((name,i)=>fixture.Definition with
        { Id="saved"+i,Name=name+" spells",Character=name,PersonaClass="Shaman",ColumnGroup=i<2?"Team":null,ColumnOrder=i,
            FreePosition=new(80,90),FollowCharacterWindow=false,Scale=ColumnTestScale }).ToArray();
        var legacy=new SpellOverlayLibrary(3,bars);
        var migrated=SpellContainers.From(legacy);
        check(migrated.Length==2 && migrated[0].BarIds.SequenceEqual(["saved0","saved1"])
            && migrated[0].FreePosition==bars[0].FreePosition,"Legacy grouped and separate bars migrate into containers with original order and placement.");
        var library=legacy with { Containers=[new("team","Team",["saved0","saved1"],FreePosition:new(100,100),Scale:ColumnTestScale)] };
        var path=output+".containers.json";SpellOverlayStore.Save(path,library,null);
        check(SpellContainers.Active(SpellOverlayStore.Load(path).Library).Select(b=>b.Id).SequenceEqual(["saved0","saved1"]),
            "Only placed bars display; an unplaced definition stays available in the library.");
        var changed=library with { Overlays=bars.Select(b=>b.Id=="saved0"?b with { Spells=[b.Spells[0] with { ClickKey="Alt+2" }] }:b).ToArray() };
        check(SpellContainers.Active(changed)[0].Spells.Single().ClickKey=="Alt+2","Containers reference saved bars instead of copying spell configurations.");
        var manager=ColumnTestManager(path);
        try
        {
            var frame=new GameFrame("fixture","Fixture",ColumnTestDesktop);
            var active=manager.ActiveBars();var frames=active.ToDictionary(b=>b.Id,_=>(GameFrame?)frame);
            foreach(var bar in active)
            {
                var window=manager.CreateColumnTestOverlay(FloatingThemes.Presets[1]);manager.floating.Add(bar.Id,window);
                window.Render(bar,new("Practice target","Fixture",[]) { TargetHealthPercent=100,CharacterClass="Shaman" });
            }
            manager.PlaceCharacterColumns(active,frames);
            manager.CheckColumnTestBounds(check);
            var moving=manager.floating[active[1].Id];moving.ToggleLayoutLock(false);
            var start=moving.ColumnBounds.Location;check(moving.BeginLayoutEdit(false,start),"A container unlocks for movement through its member bar.");
            moving.UpdateLayoutEdit(new(start.X+30,start.Y+20));moving.EndLayoutEdit(false);
            var saved=SpellOverlayStore.Load(path).Library;
            check(saved.Containers![0].FreePosition==new OverlayDesktopPosition(130,120)
                && System.Text.Json.JsonSerializer.Serialize(saved.Overlays,SpellOverlayStore.Json)==System.Text.Json.JsonSerializer.Serialize(bars,SpellOverlayStore.Json),"Moving the container saves its own position and leaves all saved bar definitions untouched.");
            var pencil=((C.Primitives.UniformGrid)moving.LayoutLock!.Content).Children.OfType<C.Button>()
                .Single(b=>W.Automation.AutomationProperties.GetName(b)=="Edit buttons");
            pencil.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            check(manager.containerSlots.Count==1 && manager.floating.Values.All(w=>w.ContainerEditing),
                "Pencil mode exposes one rightmost Add Spell Bar control and disables casting throughout the container.");
            var middle=manager.containerSlots[("team",null)];
            check(middle.Bounds==manager.floating["saved0"].InnerSlotBounds(3)
                && middle.Bounds.Left>=manager.floating["saved1"].ColumnBounds.Right-1,
                "The single add strip follows the final character inside the shared frame.");
            middle.Add.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            check(middle.Picker is { IsVisible:true } && !manager.IsVisible,"Clicking a sample opens an anchored saved-bar picker without opening Settings.");
            var unchanged=File.ReadAllBytes(path);middle.Picker!.Close();
            check(File.ReadAllBytes(path).SequenceEqual(unchanged),"Closing the floating picker leaves saved configuration unchanged.");
            middle.Add.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            GroupEditorTests.Screenshot((W.FrameworkElement)middle.Content,output+".sample-bar.png");
            GroupEditorTests.Screenshot((W.FrameworkElement)middle.Picker!.Content,output+".bar-picker.png");
            var pick=OverlayTestControls(middle.Picker).OfType<C.Button>().Single(b=>W.Automation.AutomationProperties.GetName(b)=="Select Fellwort spells");
            pick.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            check(SpellOverlayStore.Load(path).Library.Containers![0].BarIds.SequenceEqual(["saved0","saved1","saved2"])
                && manager.definitions.Count==3,"The rightmost picker appends the original saved bar and saves it immediately.");
            bool stale=false;try{manager.InsertFloatingBar("team","saved1","saved2",["saved0","saved1"]);}catch(InvalidDataException){stale=true;}
            check(stale,"A stale insertion picker cannot overwrite a changed container.");
            middle.Add.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));var pending=middle.Picker;
            moving.ToggleButtonEditing();
            check(manager.containerSlots.Count==0 && pending is { IsVisible:false } && manager.floating.Values.All(w=>!w.ContainerEditing),"Done removes all samples and closes the picker for the whole container.");
            moving.ToggleButtonEditing();moving.ToggleLayoutLock(true);
            check(manager.containerSlots.Count==0 && manager.floating.Values.All(w=>!w.ContainerEditing),"Using the layout padlock also exits container insertion mode without leaving samples behind.");
            manager.selectedContainerId="team";manager.RemoveContainerBar("saved2");manager.ShowContainerEditor(true);
            manager.AddContainerBar("saved2");manager.MoveContainerBar("saved2",-1);
            check(manager.SelectedContainer!.BarIds.SequenceEqual(["saved0","saved2","saved1"]),"The plus picker inserts an existing bar and ordering moves its reference.");
            manager.RemoveContainerBar("saved2");
            check(manager.definitions.Count==3 && manager.SelectedContainer.BarIds.Length==2,"Removing a placed bar preserves its spells in the saved library.");
            var before=manager.definitions.ToArray();manager.CreateContainer();manager.AddContainerBar("saved2");
            check(manager.containers.Count==2 && manager.definitions.SequenceEqual(before),"Creating another container reuses the existing bar without duplicating its configuration.");
            manager.AddContainerBar("saved1");
            check(manager.SelectedContainer!.BarIds.Contains("saved1") && !manager.containers.Single(c=>c.Id=="team").BarIds.Contains("saved1"),
                "Selecting a bar from another container moves its placement without changing its definition.");
            var draft=manager.DraftLibrary();SpellOverlayStore.Validate(draft);
            var duplicate=draft with { Containers=[..draft.Containers!,new("duplicate","Duplicate",["saved2"])] };
            bool refused=false;try{SpellOverlayStore.Validate(duplicate);}catch(InvalidDataException){refused=true;}
            check(refused,"Duplicate placements cannot create competing input windows for one bar.");
            manager.OpenOverlaySettings("saved2");
            check(manager.Editor.Visibility==W.Visibility.Visible && manager.selected?.Id=="saved2","Opening a placed bar's settings returns to the original spell editor.");
            manager.RemoveBarReferences("saved2");check(manager.containers.All(c=>!c.BarIds.Contains("saved2")),"Deleting a saved bar removes stale container references.");
            manager.selectedContainerId="team";manager.ShowContainerEditor(true);manager.Show();manager.UpdateLayout();
            check(manager.containerBody.Children[0] is C.Label { Content:"Dock name", Target:C.TextBox },
                "The selected dock starts with its name field without a second page heading.");
            var options=OverlayTestControls(manager.containerBody).OfType<C.CheckBox>().ToArray();
            check(options.Length>=4 && options.All(option=>ReferenceEquals(option.Template, manager.columnTargetNameplateInput.Template)),
                "Generated dock settings use the same checkboxes as Bar Appearance.");
            var mixed=options.Single(option=>option.Content as string=="Show target nameplate");
            mixed.IsChecked=null;
            check(mixed.Template.FindName("Tick",mixed) is C.TextBlock { Text:"−", Visibility:W.Visibility.Visible },
                "Mixed column values show a dash, distinct from unchecked.");
            mixed.IsChecked=true;
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content,output+".containers.png");
        }
        finally{manager.StopOverlays();manager.Close();}
    }
}
