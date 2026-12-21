using W=System.Windows;
using C=System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal static void TestContainers(Action<bool,string> check,string output)
    {
        DockColumnCopyTests.Run(check, output);
        TestWholeDockPreview(check, output);
        TestActionUndo(check, output);
        TestPreviewFocus(check, output);
        TestFirstDock(check, output);
        TestActionPicker(check, output);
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
            manager.selectedContainerId="team";manager.RemoveContainerBar("saved2");manager.ShowContainerEditor();
            manager.Show(); manager.UpdateLayout();
            var navigationBytes=File.ReadAllBytes(path);
            manager.ShowBarEditor(); manager.OverlayList.SelectedItem=manager.definitions[0]; manager.UpdateLayout();
            check(manager.containerList.SelectedItem is DockColumnLink { Id:"saved0" },"Opening a placed column highlights only its nested row.");
            manager.containerList.SelectedItem=manager.SelectedContainer;
            check(manager.containers.Count==1 && manager.containerEditor.Visibility==W.Visibility.Visible && manager.Editor.Visibility==W.Visibility.Collapsed,
                "Clicking the already-selected single dock returns from a saved column to dock settings.");
            manager.SelectPreviewColumn("saved0"); manager.containerList.Focus();
            manager.loadingContainers=true;manager.containerList.SelectedItem=manager.SelectedContainer;manager.loadingContainers=false;
            manager.containerList.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                W.PresentationSource.FromVisual(manager),0,System.Windows.Input.Key.Enter) { RoutedEvent=W.UIElement.PreviewKeyDownEvent });
            check(manager.containerEditor.Visibility==W.Visibility.Visible && File.ReadAllBytes(path).SequenceEqual(navigationBytes),
                "Keyboard activation also returns to dock settings without changing the saved configuration.");
            manager.PlaceColumn(manager.SelectedContainer!,manager.definitions.Single(b => b.Id == "saved2"),null,false);manager.MoveContainerBar("saved2",-1);
            check(manager.SelectedContainer!.BarIds.SequenceEqual(["saved0","saved2","saved1"]),"The plus picker inserts an existing bar and ordering moves its reference.");
            manager.RemoveContainerBar("saved2");
            check(manager.definitions.Count==3 && manager.SelectedContainer.BarIds.Length==2,"Removing a placed bar preserves its spells in the saved library.");
            var before=manager.definitions.ToArray();manager.CreateContainer();manager.PlaceColumn(manager.SelectedContainer!,manager.definitions.Single(b => b.Id == "saved2"),null,false);
            check(manager.containers.Count==2 && manager.definitions.SequenceEqual(before),"Creating another container reuses the existing bar without duplicating its configuration.");
            manager.PlaceColumn(manager.SelectedContainer!,manager.definitions.Single(b => b.Id == "saved1"),manager.containers.Single(c=>c.Id=="team"),false);
            check(manager.SelectedContainer!.BarIds.Contains("saved1") && !manager.containers.Single(c=>c.Id=="team").BarIds.Contains("saved1"),
                "Selecting a bar from another container moves its placement without changing its definition.");
            var draft=manager.DraftLibrary();SpellOverlayStore.Validate(draft);
            var duplicate=draft with { Containers=[..draft.Containers!,new("duplicate","Duplicate",["saved2"])] };
            bool refused=false;try{SpellOverlayStore.Validate(duplicate);}catch(InvalidDataException){refused=true;}
            check(refused,"Duplicate placements cannot create competing input windows for one bar.");
            manager.OpenOverlaySettings("saved2");
            check(manager.Editor.Visibility==W.Visibility.Visible && manager.selected?.Id=="saved2","Opening a placed bar's settings returns to the original spell editor.");
            manager.RemoveBarReferences("saved2");check(manager.containers.All(c=>!c.BarIds.Contains("saved2")),"Deleting a saved bar removes stale container references.");
            manager.selectedContainerId="team";manager.ShowContainerEditor();manager.Show();manager.UpdateLayout();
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

    private static void TestWholeDockPreview(Action<bool,string> check, string output)
    {
        var path = output + ".workspace.json";
        var members = new[] { ("Alder", "Berserker"), ("Runa", "Shadowknight"), ("Fellwort", "Shaman") };
        var spells = new[]
        {
            new[] { "Frenzy", "Volley", "Battle Cry", "War Cry" },
            new[] { "Harmshield", "Terror", "Darkness", "Spear of Pain" },
            new[] { "Slow", "Malo", "Venom", "Breath of Pustim" }
        };
        var bars = members.Select((m, i) => new SpellOverlayDefinition("bar" + i, m.Item2 + " Bar", m.Item1,
            [
                new(110, spells[i][0], SpellTargetKind.Cooldown, IconId:56, ClickKey:"Alt+1") { View=OverlayButtonView.Compact },
                new(111, spells[i][1], IconId:104, ClickKey:"Alt+2") { View=OverlayButtonView.Compact },
                new(112, spells[i][2], IconId:138, ClickKey:"Alt+3") { View=OverlayButtonView.Compact },
                new(113, spells[i][3], SpellTargetKind.Either, IconId:131, ClickKey:"Alt+4"),
                new(114, "Recovery", SpellTargetKind.AlternateAbility, IconId:129, ClickKey:"Alt+5"),
                new(115, "Aid", SpellTargetKind.Player, IconId:46, ClickKey:"Alt+6")
            ], Width: 280 + i * 40, PersonaClass: m.Item2,
            DockGroups: i==1 ? [new("quick","Quick",SpellDockSide.Inline,["heal"])] : [])).ToArray();
        var dock = new SpellBarContainer("party", "Party", ["bar2","bar0","bar1"]) { DockGroups = SpellDockTests.Groups() };
        var library = new SpellOverlayLibrary(3,bars) { Containers=[dock] };
        var bytes = SpellOverlayStore.Save(path,library,null);
        var before = ActionDocks.Migrate(path,library,bytes).Item2!;
        var manager = ColumnTestManager(path);
        try
        {
            manager.Width = 1480;
            manager.savedDockButtons = SpellDockTests.Buttons();
            manager.RefreshDockButtonViews();
            manager.Show(); manager.UpdateLayout();
            manager.TestColumnAvailability(check, bars);
            var controls = OverlayTestControls(manager.ActionRows);
            C.Button Button(string name) => OverlayTestControls(manager.ActionRows).OfType<C.Button>()
                .Single(b => W.Automation.AutomationProperties.GetName(b) == name);
            void Hit(C.Button button) => button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            var frames = controls.OfType<C.Border>().Where(b => b.Tag is SpellOverlayDefinition).ToArray();
            check(manager.DockInspector.IsVisible && manager.selected is null && manager.OverlayList.SelectedItem is null
                && frames.Select(b=>b.Width).SequenceEqual(new double[]{330,250,290})
                && manager.columnTiles.Keys.SequenceEqual(dock.BarIds) && manager.previewTiles.Count==0,
                "A saved dock opens in placement order with its three independent widths and no selected action.");
            check(Button("Edit shared group Support").IsVisible && Button("Edit shared group Quick actions").IsVisible,
                "Shared groups appear once around the whole dock.");
            var groupLabels = OverlayTestControls(manager.DockInspector).OfType<C.TextBlock>().Select(t => t.Text).ToList();
            check(groupLabels.Contains("All invis") && groupLabels.Contains("Assist") && !groupLabels.Contains("Missing button"),
                "Saved button names refresh in the shared inspector and the preview together.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-dock.png");
            manager.TestDisplayStates(check,output);
            DeleteRequest? removal = null;
            manager.ConfirmGroupDeletion = (_, request) => { removal = request; return false; };
            manager.RemoveSelectedDock();
            check(removal?.Name == dock.Name && manager.SelectedContainer?.Id == dock.Id && !manager.dirty,
                "Cancelling dock removal leaves the preview and draft intact.");
            manager.containerList.SelectedItem = manager.containerList.Items.OfType<DockColumnLink>().Single(r => r.Id == "bar2");
            check(manager.selected?.Id == "bar2" && manager.BarSettingsPanel.IsVisible && manager.previewSelection is null,
                "Choosing the first nested row opens that character with no unintended action selected.");
            Hit(manager.DockCrumb);
            check(manager.selected is null && manager.OverlayList.SelectedItem is null && manager.SelectedContainer?.Id == "party",
                "The dock breadcrumb clears the library selection and returns to the original dock.");
            manager.PreviewAlways.IsChecked = true;
            check(manager.columnTiles.Values.All(tiles=>tiles.Count(t=>t.Tag is DockAction { Ability.TimerOnly:true }) == 2)
                && manager.columnTiles.Values.Sum(tiles=>tiles.Count)==7 && manager.selected is null,
                "Always visible keeps cooldown spells, AAs and inline buttons across every column without entering the editor.");
            Hit(Button("Edit column Alder"));
            check(manager.BarSettingsPanel.IsVisible && manager.selected?.Id=="bar0" && manager.previewSelection is null
                && manager.columnTiles.Count==3 && manager.PreviewAlways.IsChecked==true, "Nameplates select columns without changing preview filters.");
            manager.PreviewPlayer.IsChecked=true;
            check(manager.previewSelection is null && manager.selected?.Id=="bar0",
                "Changing the preview filter leaves a nameplate-only selection on the character.");
            var tile = manager.columnTiles["bar1"].Single(t=>t.Tag is DockAction { Ability.SpellId:115 });
            tile.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                W.PresentationSource.FromVisual(manager),0,System.Windows.Input.Key.Enter) { RoutedEvent=W.UIElement.KeyDownEvent });
            manager.UpdateLayout();
            check(manager.selected?.Id=="bar1" && manager.CurrentRuleIndex==5 && manager.PreviewPlayer.IsChecked==true
                && manager.columnTiles.Count==3 && manager.RecordSpellKey.IsVisible && !manager.BarSettingsPanel.IsVisible,
                "Activating an action in a different column edits its owner and keeps the whole dock visible.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-action.png");
            // An empty connected-client roster is a real offline result. Render
            // that status even though this review fixture never starts a sender.
            manager.PresentActionDiagnosis();
            string diagnosis = manager.SpellDiagnosis.Text;
            manager.SampleCondition.SelectedIndex = (int)DockSample.Cooldown;
            manager.UpdateLayout();
            check(manager.SpellDiagnosis.IsVisible && diagnosis.Contains("offline") &&
                manager.SpellDiagnosis.Text == diagnosis && manager.CurrentRuleIndex == 5 && !manager.dirty,
                "A sample cooldown leaves the selected spell's actual offline diagnosis visible and unchanged.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content,output + ".diagnosis.png");
            manager.SampleCondition.SelectedIndex = (int)DockSample.Normal;
            Hit(manager.PreviewZoom); manager.UpdateLayout();
            check(manager.ActionScroll.ScrollableWidth>0 && manager.CurrentRuleIndex==5, "Actual size allows scrolling without switching actions.");
            Hit(manager.PreviewZoom); manager.UpdateLayout();
            check(manager.ActionScroll.ScrollableWidth==0, "Fit to width restores the whole dock.");
            var sequenceTile = manager.columnTiles["bar1"].Single(t => t.Tag is DockAction { Placement.ButtonId: "heal" });
            sequenceTile.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                W.PresentationSource.FromVisual(manager),0,System.Windows.Input.Key.Enter) { RoutedEvent=W.UIElement.KeyDownEvent });
            manager.UpdateLayout();
            manager.PresentActionDiagnosis();
            manager.UpdateLayout();
            check(manager.ButtonDiagnosis.IsVisible && manager.ButtonDiagnosis.Text.Contains("offline"),
                "A placed sequence reports the owner connection separately from preview conditions.");
            var fields = manager.attached!.Fields;
            check(manager.AttachedInspector.IsVisible && manager.selected?.Id == "bar1" && manager.CurrentRuleIndex == -1 &&
                fields is { Behavior: ButtonSequenceEditor, Repeat: ActionRepeatFields, Guard: ActionGuardFields,
                    Tracking: TrackedEffectFields, SizeChoice: not null, Advanced: C.Expander } &&
                manager.previewSelection?.Placement?.ButtonId == "heal" && manager.PreviewPlayer.IsChecked == true,
                "A sequence opens beside the full dock with the character, target view, local size and shared action sections intact.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".sequence.png");
            manager.SetCatalog(new(new Dictionary<int,string> { [117] = "Fixture shield" }, "inspector-fixture", null));
            check(manager.attached?.Fields == fields && manager.previewSelection?.Placement?.ButtonId == "heal",
                "Finishing the selected character’s catalog read preserves the attached action inspector.");
            var effect = (TrackedEffectFields)fields.Tracking!;
            ((C.Expander)effect.Children[0]).IsExpanded = true;
            manager.UpdateLayout();
            var search = OverlayTestControls(effect).OfType<C.TextBox>().Single();
            search.Text = "shield";
            manager.UpdateLayout();
            Hit(OverlayTestControls(effect).OfType<C.Button>().Single(b => Equals(b.Content, "Fixture shield · 117")));
            check(fields.Capture().TrackedEffect?.SpellId == 117, "Picking a tracked effect updates the sequence draft.");
            Hit(OverlayTestControls(effect).OfType<C.Button>().Single(b => Equals(b.Content, "Clear effect")));
            check(fields.Capture().TrackedEffect == null, "Clear effect removes tracking without clearing the keys.");
            var repeat = (ActionRepeatFields)fields.Repeat!;
            fields.LabelField.Text = "Rescue";
            repeat.Minimum.Text = "0";
            Hit(manager.AttachedSave);
            check(manager.AttachedError.Visibility == W.Visibility.Visible && manager.attached?.Fields == fields &&
                !manager.PreviewPane.IsEnabled && !manager.AttachedRemove.IsEnabled,
                "An invalid repeat stays in the inspector and cannot partially save or remove a placement.");
            repeat.Minimum.Text = "1";
            var guard = (ActionGuardFields)fields.Guard!;
            guard.Requirement.SelectedIndex = 1;
            guard.Stop.IsChecked = true;
            fields.SizeChoice!.SelectedIndex = (int)OverlayButtonView.SpellList;
            var edited = fields.Capture();
            check(edited.Label == "Rescue" && edited.StopOnTargetChange && edited.Rules.Length == 2 &&
                fields.ViewChange(OverlayButtonView.Compact) == OverlayButtonView.SpellList && edited.View == OverlayButtonView.Compact,
                "The same sequence draft preserves recipients and separates placement size from the shared default.");
            manager.CancelAttached_Click(manager, new());
            check(manager.attached == null && manager.PreviewPane.IsEnabled && manager.BarSettingsPanel.IsVisible &&
                manager.savedDockButtons.Single(b => b.Value.Id == "heal").Value.Label == "Quick heal",
                "Cancel closes the draft and returns to its character without changing the saved button.");
            manager.UpdateLayout();
            Hit(Button("Edit shared action Quick heal"));
            manager.UpdateLayout();
            check(manager.attached?.Fields is { Behavior: ButtonSequenceEditor, SizeChoice: null, Tracking: null } &&
                manager.sharedGroupsSelected && manager.SelectedDock?.Id == "emergency",
                "An outer shared action opens the same editor without a column size or target tracker.");
            Hit(manager.AttachedSave);
            check(manager.attached == null && manager.sharedGroupsSelected && manager.SelectedDock?.Id == "emergency",
                "Done returns a shared action to the selected group.");
            Hit(Button("Edit shared group Quick actions"));
            check(manager.SelectedDock?.Id=="emergency" && manager.selected is null && manager.Editor.Visibility==W.Visibility.Collapsed
                && manager.containerList.SelectedItem is SharedGroupsLink,
                "Clicking a shared group returns to its dock inspector.");
            Hit(manager.DockCrumb);
            check(Equals(manager.containerList.SelectedItem, manager.SelectedContainer) && manager.OverlayList.SelectedItem is null,
                "A shared group and the parent dock never compete for the selection.");
            manager.Width = manager.MinWidth; manager.Height = manager.MinHeight;
            manager.PreviewNpc.IsChecked = true;
            Hit(manager.DockCrumb); manager.UpdateLayout();
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-small.png");
            check(!manager.dirty && before.SequenceEqual(File.ReadAllBytes(path)) && manager.floating.Count==0,
                "Preview navigation, zoom and filters leave saved settings and live overlays untouched.");
            manager.TestPreviewColumnEdges(check);
            manager.Width = 1480; manager.Height = 900;
            manager.detected = SpellDockTests.Clients();
            manager.RefreshColumnAvailability();
            manager.SelectPreviewColumn("bar2");
            manager.UpdateLayout();
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".column.png");
            manager.OpenColumnTools(manage: false); manager.UpdateLayout();
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".new-column.png");
            manager.TestColumnWorkflow(check, output);
        }
        finally { manager.Close(); }
    }
}
