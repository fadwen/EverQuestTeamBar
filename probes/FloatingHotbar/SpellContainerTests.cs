using W=System.Windows;
using C=System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal static void TestContainers(Action<bool,string> check,string output)
    {
        DockColumnCopyTests.Run(check, output);
        TestWholeDockPreview(check, output);
        TestDockSettingsGear(check, output);
        TestDockNavigation(check, output);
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
            manager.OpenContainerSettings(manager.containers.Single(c => c.Id == "team"));
            manager.Show(); manager.UpdateLayout();
            var settings = OverlayTestControls(manager.containerBody).ToArray();
            check(manager.containerBody.Children[0] is C.TextBlock { Text: "Dock Settings" }
                && settings.OfType<C.Label>().Any(label => label is { Content: "Dock name", Target: C.TextBox })
                && settings.OfType<C.ComboBox>().Single().Items.Contains("Free placement")
                && !settings.OfType<C.Button>().Any(b => b.Content is "+ Group" or "Manage saved buttons" or "Remove dock…")
                && manager.dockContainerId == null,
                "Dock Settings presents the name and placement without shared editing or removal commands.");
            var options=settings.OfType<C.CheckBox>().ToArray();
            check(options.Length == 4 && options.All(option=>ReferenceEquals(option.Template, manager.columnTargetNameplateInput.Template))
                && options.Any(option => W.Automation.AutomationProperties.GetName(option) == "Show this dock when matching characters or personas are found"),
                "Dock Settings includes the matching-persona visibility toggle and three appearance options with the standard checkboxes.");
            var mixed=options.Single(option=>option.Content as string=="Show target nameplate");
            mixed.IsChecked=null;
            check(mixed.Template.FindName("Tick",mixed) is C.TextBlock { Text:"−", Visibility:W.Visibility.Visible },
                "Mixed column values show a dash, distinct from unchecked.");
            mixed.IsChecked=true;
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content,output+".containers.png");
        }
        finally{manager.StopOverlays();manager.Close();}
    }

    private static void TestDockSettingsGear(Action<bool,string> check, string output)
    {
        var path = output + ".dock-settings.json";
        var saved = SpellOverlayStore.Save(path, new SpellOverlayLibrary(3,
            [new("one", "Support", "Fellwort", [], PersonaClass: "Shaman"),
             new("two", "Tank", "Runa", [], PersonaClass: "Shadowknight")])
            { ActionButtons = [], Containers = [new("party", "Party", ["one"]), new("tank", "Tank dock", ["two"])] }, null);
        var manager = ColumnTestManager(path);
        try
        {
            manager.Show();
            manager.UpdateLayout();
            var list = manager.containerList;
            C.Button Gear(string id) => OverlayTestControls(list).OfType<C.Button>()
                .Single(b => b is { Name: "DockSettingsGear", IsVisible: true, DataContext: SpellBarContainer dock } && dock.Id == id);
            void Hit(C.Button button)
            {
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));
                manager.UpdateLayout();
            }
            bool Expanded(string name) => manager.DockSettingsToggle.IsVisible && manager.DockInspectorBody.IsVisible &&
                manager.containerBody.Children.OfType<C.TextBox>().Single().Text == name &&
                list.SelectedItem is SpellBarContainer dock && dock.Name == name;
            Hit(Gear("tank"));
            check(Expanded("Tank dock") && manager.columnTiles.Keys.SequenceEqual(["two"]),
                "The sidebar gear selects and expands a different dock in one click.");
            Hit(manager.DockSettingsToggle);
            void ActivateGear(C.Button gear)
            {
                var key = new W.Input.KeyEventArgs(W.Input.Keyboard.PrimaryDevice, W.PresentationSource.FromVisual(gear),
                    0, W.Input.Key.Space) { RoutedEvent = W.UIElement.PreviewKeyDownEvent };
                gear.RaiseEvent(key);
                check(!key.Handled, $"The selected row leaves Space available to {gear.Name}.");
                Hit(gear);
            }
            ActivateGear(Gear("tank"));
            check(Expanded("Tank dock"), "The current dock’s gear reopens its folded settings.");
            list.SelectedItem = manager.containers[0];
            manager.UpdateLayout();
            check(!manager.DockInspectorBody.IsVisible && manager.DockSettingsToggle.IsVisible &&
                manager.SelectedContainer?.Id == "party", "Selecting a dock name opens the wider preview.");
            list.SelectedItem = list.Items.OfType<DockColumnLink>().Single();
            manager.UpdateLayout();
            check(manager.Editor.IsVisible && !manager.DockSettingsToggle.IsVisible && manager.BarSettingsToggle.IsVisible &&
                manager.Editor.ActualWidth == 36 && !manager.BarSettingsPanel.IsVisible && !manager.SpellWorkspace.IsVisible,
                "Selecting a character with no actions replaces the dock strip with the column strip.");
            ActivateGear(ColumnGear(list, "one"));
            check(manager.selected?.Id == "one" && manager.BarSettingsPanel.IsVisible && manager.Editor.ActualWidth >= 360 &&
                !manager.SpellWorkspace.IsVisible, "The selected character’s gear opens its full settings.");
            Hit(Gear("party"));
            check(Expanded("Party") && manager.selected == null && !manager.dirty && File.ReadAllBytes(path).SequenceEqual(saved),
                "A gear opens settings from a character without changing either saved dock.");
        }
        finally { manager.Close(); }
    }

    private static C.Button ColumnGear(C.ListBox list, string id) => OverlayTestControls(list).OfType<C.Button>()
        .Single(b => b is { Name: "ColumnSettingsGear", IsVisible: true, DataContext: DockColumnLink column } && column.Id == id);

    private static void TestDockNavigation(Action<bool,string> check, string output)
    {
        var middleGroup = DockLinkRoute.Find(new(0, 60, 100, 36), new(500, 88, 112, 48), 110, new(120, 30, 500, 300),
            [new(170, 32, 322, 275), new(500, 32, 112, 48), new(500, 144, 112, 48)]);
        check(middleGroup.Length >= 4 && middleGroup[^1].X == 500 && middleGroup[^1].Y is > 88 and < 136,
            "A connector can reach the middle of a stack on the right without crossing the other groups.");
        W.Point[] ActionLine(W.Rect button) => DockLinkRoute.FindAction(button, new(100, 50, 200, 240),
            new(680, 10, 370, 500), new(90, 40, 510, 400), new(90, 40, 510, 400), new(610, 40, 30, 400),
            .75, new(0, 0, 5, 6), [new(304, 50, 210, 205)]);
        var compact = ActionLine(new(110, 105, 58, 36));
        check(compact.Length >= 5 && compact[0].Y == 141 && compact[1].Y is > 141 and < 146 &&
            compact[^1].X == 680 && compact[^1].Y is < 40 or > 440 &&
            compact.Zip(compact.Skip(1)).All(pair => pair.First.X == pair.Second.X || pair.First.Y == pair.Second.Y),
            "The platinum line uses the row gap past compact neighbors and bends around other columns and the Add column rail.");
        check(ActionLine(new(110, 500, 58, 36)).Length == 0,
            "Scrolling the selected action out of view clears the connector.");
        var crossing = DockLinkRoute.FindAction(new(110, 260, 180, 36), new(100, 50, 200, 400),
            new(680, 10, 370, 500), new(90, 40, 493, 400), new(90, 40, 510, 400), new(610, 40, 30, 202),
            1, new(0, 0, 5, 6), []);
        check(crossing.Length == 2 && crossing[0] == new W.Point(290, 278) && crossing[1] == new W.Point(680, 278),
            "The platinum link crosses a visible vertical scrollbar in a straight line.");
        string path = output + ".navigation.json";
        var bar = SpellOverlayTests.Fixture().Definition with
            { Id = "first", Character = "Stonebriar", PersonaClass = "Shaman", Name = "Shaman Bar" };
        var dock = new SpellBarContainer("primary", "Primary Setup", [bar.Id])
        {
            DockGroups = [new("top", "", SpellDockSide.Top, ["cure"]),
                new("left", "", SpellDockSide.Left, ["invis", "assist"]),
                new("extra", "Second group", SpellDockSide.Left, ["heal"]),
                new("vacant", "", SpellDockSide.Bottom, [])]
        };
        SpellOverlayStore.Save(path, new SpellOverlayLibrary(3, [bar])
            { Containers = [dock, new("other", "Dock 2", [])] }, null);
        var manager = ColumnTestManager(path);
        try
        {
            manager.SetSettingsTheme(AppearanceTheme.Dark);
            manager.OpenContainerSettings(manager.containers[0]);
            manager.savedDockButtons = SpellDockTests.Buttons();
            manager.RefreshDockButtonViews();
            manager.Width = 1450;
            manager.Height = 760;
            manager.Show();
            var list = manager.containerList;
            C.Border[] Panels()
            {
                manager.UpdateLayout();
                return OverlayTestControls(list).OfType<C.Border>()
                    .Where(b => b.Name == "DockParts" && b.BorderThickness.Left > 0).ToArray();
            }
            var panel = Panels().Single();
            C.ListBoxItem Row(int index) => (C.ListBoxItem)list.ItemContainerGenerator.ContainerFromItem(list.Items[index]);
            check(OverlayTestControls(panel).OfType<C.ListBoxItem>().Select(row => row.Content).ToArray()
                    is [DockColumnLink { Id: "first" }, SharedGroupsLink { Name: "Left Dock" }, SharedGroupsLink { Name: "Top Dock" }] &&
                    list.Items.Cast<object>().ToArray() is [SpellBarContainer, DockColumnLink, SharedGroupsLink, SharedGroupsLink, SpellBarContainer],
                "Only occupied edges have rows, in location order with one row for both left groups.");
            void Down(int index)
            {
                Row(index).Focus();
                Row(index).RaiseEvent(new W.Input.KeyEventArgs(W.Input.Keyboard.PrimaryDevice,
                    W.PresentationSource.FromVisual(list), 0, W.Input.Key.Down) { RoutedEvent = W.Input.Keyboard.KeyDownEvent });
                manager.UpdateLayout();
            }
            void Preview(string name, int count = 1)
            {
                manager.UpdateLayout();
                GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".navigation-" + name + ".png", true);
                var layer = manager.DockLink;
                check(!layer.IsHitTestVisible && layer.Targets.Count == count && layer.Routes.Length == count &&
                    layer.Routes.All(route => route.Length >= 4 && route[0] == layer.Routes[0][0]) &&
                    layer.Children.OfType<C.Border>().Count(r => r.IsVisible && OverlayButtonEditorTests.ShowsFavoriteGold(r)) == count + 1,
                    $"One gold sidebar outline connects to all {count} targets for {name} without intercepting input.");
                W.Rect Bounds(W.FrameworkElement element) => element.TransformToVisual(layer).TransformBounds(new W.Rect(element.RenderSize));
                for (int i = 0; i < count; i++)
                {
                    var route = layer.Routes[i];
                    var target = layer.Targets[i];
                    check(Bounds(target).Contains(route[^1]), $"The {name} branch {i + 1} reaches its own preview outline.");
                    foreach (var obstacle in layer.Obstacles.Concat(layer.Targets.Where(other => other != target)))
                    {
                        var area = Bounds(obstacle);
                        area.Inflate(2, 2);
                        check(route.Zip(route.Skip(1), (a,b) => new W.Rect(a,b)).All(s => !s.IntersectsWith(area)),
                            $"The {name} branch {i + 1} clears the preview’s {obstacle.GetType().Name}.");
                    }
                }
            }
            Preview("dock");
            Down(0);
            check(list.SelectedIndex == 1 && manager.selected?.Id == bar.Id && Panels().Single() == panel &&
                manager.BarSettingsToggle.IsVisible && !manager.BarSettingsPanel.IsVisible,
                $"Down selects a column and preserves its dock group (index {list.SelectedIndex}, column {manager.selected?.Id}).");
            manager.SetSettingsTheme(AppearanceTheme.Light);
            Preview("column");
            Down(1);
            check(manager.selectedEdge == SpellDockSide.Left && manager.ColumnCrumb.Text == "›  Left Dock" &&
                Panels().Single() == panel && manager.DockLink.Targets.Contains(manager.previewControls["shared:primary:extra"]),
                "Left Dock keeps the parent frame and selects every group on the left.");
            Preview("shared", 2);
            manager.SetSettingsTheme(AppearanceTheme.Dark);
            void CheckSharedLink(string key)
            {
                manager.UpdateLayout(); // The button is inside a freshly rebuilt group template.
                manager.previewControls[key].RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
                manager.UpdateLayout();
                GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + "." + key.Replace(':', '-') + ".png");
                check(manager.AttachedInspector.IsVisible && manager.DockLink.ActionRoute.Length >= 2 &&
                    manager.DockLink.ActionTarget == ((C.Button)manager.previewControls[key]).Content,
                    $"The platinum link follows the selected shared placement {key} " +
                    $"(editor {manager.AttachedInspector.IsVisible}, route {manager.DockLink.ActionRoute.Length}, {manager.StatusLabel.Text}).");
                manager.DoneAttached_Click(manager, new());
                manager.UpdateLayout();
                check(manager.DockLink.ActionRoute.Length == 0, "Done clears the shared action link.");
            }
            CheckSharedLink("shared:primary:left:invis");
            CheckSharedLink("shared:primary:extra:heal");
            CheckSharedLink("shared:primary:top:cure");
            manager.previewControls["shared:primary:top"].RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            manager.UpdateLayout();
            check(manager.SelectedDock?.Id == "top" && list.SelectedItem is SharedGroupsLink { Name: "Top Dock" } &&
                manager.DockLink.Target == manager.previewControls["shared:primary:top"] &&
                !manager.DockLink.Targets.Contains(manager.previewControls["shared:primary:left"]),
                "Clicking the top group selects Top Dock alone.");
            Preview("shared-top");
            Down(3);
            check(manager.SelectedContainer?.Id == "other" && Panels().Length == 0 && list.Items.Count == 2 && Row(1).IsKeyboardFocused,
                $"Switching to an empty dock keeps keyboard focus and removes the previous group (dock {manager.SelectedContainer?.Id}, index {list.SelectedIndex}, panels {Panels().Length}, focus {W.Input.Keyboard.FocusedElement}).");
            check(manager.FirstDockInspector.IsVisible && manager.FirstDockInspector.ActualWidth >= 360 &&
                !manager.DockSettingsToggle.IsVisible &&
                !OverlayTestControls(Row(1)).OfType<C.Button>().Any(b => b is { Name: "DockSettingsGear", IsVisible: true }),
                "An empty dock keeps the full character picker and offers no settings gear yet.");
            check(manager.DockLink.Targets.Count == 0 && manager.DockLink.Routes.Length == 0 &&
                manager.DockLink.Children.OfType<C.Border>().All(b => !b.IsVisible),
                "An empty dock clears all shared outlines and connections.");
            Row(1).RaiseEvent(new W.Input.KeyEventArgs(W.Input.Keyboard.PrimaryDevice,
                W.PresentationSource.FromVisual(list), 0, W.Input.Key.Up) { RoutedEvent = W.Input.Keyboard.KeyDownEvent });
            check(manager.SelectedContainer?.Id == "primary" && Panels().Length == 1 && Row(0).IsKeyboardFocused,
                "Up returns to the original dock and restores the nested group.");
            check(manager.DockLink.Routes is [{ Length: >= 4 }] &&
                manager.DockLink.Children.OfType<C.Border>().Count(r => r.IsVisible) == 2,
                "Returning to dock settings restores one connector and hides all extra shared outlines.");
        }
        finally { manager.Close(); }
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
            check(Button("Select Bottom Dock · Support").IsVisible && Button("Select Right Dock · Quick actions").IsVisible,
                "Shared groups appear once around the whole dock.");
            double wide = manager.PreviewPane.ActualWidth;
            check(manager.DockSettingsToggle.IsVisible && manager.DockInspectorBody.Visibility == W.Visibility.Collapsed &&
                manager.DockInspector.ActualWidth < 50 && manager.DockLink.Routes is [{ Length: >= 4 }],
                "A saved dock initially shows only the settings strip and keeps the preview connected.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-collapsed.png");
            Hit(manager.AddPreviewColumn);
            manager.UpdateLayout();
            check(manager.ColumnTools.IsVisible && manager.ColumnTools.ActualWidth >= 360 && manager.PreviewPane.ActualWidth < wide - 300,
                "Adding a column from a folded dock opens a full-width picker.");
            Hit(manager.CloseColumnToolsButton);
            manager.UpdateLayout();
            check(manager.DockSettingsToggle.IsVisible && !manager.DockInspectorBody.IsVisible &&
                Math.Abs(manager.PreviewPane.ActualWidth - wide) < 1, "Closing the picker restores the wider preview.");
            Hit(manager.DockSettingsToggle);
            manager.UpdateLayout();
            check(manager.DockInspectorBody.IsVisible && manager.PreviewPane.ActualWidth < wide - 300 &&
                manager.DockLink.Routes is [{ Length: >= 4 }], "Expanding the arrow makes room for settings and reroutes the gold connector.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-dock.png");
            Hit(manager.DockSettingsToggle);
            manager.UpdateLayout();
            check(!manager.DockInspectorBody.IsVisible && Math.Abs(manager.PreviewPane.ActualWidth - wide) < 1 &&
                !manager.dirty && File.ReadAllBytes(path).SequenceEqual(before),
                "Folding the panel reclaims the settings width without saving a layout change.");
            var edges = manager.containerList.Items.OfType<SharedGroupsLink>().ToArray();
            check(edges is [{ Name: "Right Dock" }, { Name: "Bottom Dock" }], "Edge names follow position regardless of group titles.");
            manager.containerList.SelectedItem = edges[1];
            manager.UpdateLayout();
            bool FullPreview() => !manager.DockInspector.IsVisible && !manager.Editor.IsVisible &&
                manager.containerBody.Children.Count == 0 && manager.PreviewPane.ActualWidth >= wide + 47;
            check(FullPreview() && manager.selectedEdge == SpellDockSide.Bottom && manager.dockContainerId == dock.Id &&
                manager.SelectedDock?.Id == "support" && manager.DockLink.Targets.Count == 1,
                "Selecting Bottom Dock uses the entire preview without leaving a settings panel or a strip.");
            check(Button("Edit shared action All invis").IsVisible && Button("Edit shared action Assist").IsVisible,
                "The preview still exposes the saved buttons for editing.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-shared.png");
            Hit(Button("Edit shared action Assist"));
            manager.UpdateLayout();
            check(manager.DockLink.ActionTarget == Button("Edit shared action Assist").Content &&
                manager.DockLink.ActionRoute.Length >= 2, "A hotkey in a multi-column Bottom Dock links to its settings.");
            manager.DoneAttached_Click(manager, new());
            manager.UpdateLayout();
            Hit(manager.AddPreviewColumn);
            manager.UpdateLayout();
            check(manager.ColumnTools.IsVisible && manager.PreviewPane.ActualWidth < wide - 300,
                "The column picker can still borrow space from the edge preview.");
            Hit(manager.CloseColumnToolsButton);
            manager.UpdateLayout();
            check(FullPreview(), "Closing the column picker restores the full preview.");
            Hit(manager.DockCrumb);
            manager.UpdateLayout();
            check(manager.DockInspectorBody.IsVisible && !manager.sharedGroupsSelected && manager.dockContainerId == null &&
                manager.containerBody.Children[0] is C.TextBlock { Text: "Dock Settings" },
                "Returning to Dock Settings clears the shared editor context.");
            manager.TestDisplayStates(check);
            DeleteRequest? removal = null;
            manager.ConfirmGroupDeletion = (_, request) => { removal = request; return false; };
            check(manager.containerList.ContextMenu?.Items.OfType<C.MenuItem>().Single() is
                { Header: "Remove dock…", InputGestureText: "Delete" },
                "The dock sidebar exposes the removal command and its keyboard shortcut.");
            manager.RemoveSelectedDock();
            check(removal?.Name == dock.Name && manager.SelectedContainer?.Id == dock.Id && !manager.dirty,
                "Cancelling dock removal leaves the preview and draft intact.");
            bool FoldedColumn()
            {
                manager.UpdateLayout();
                return manager.selected?.Id == "bar2" && manager.Editor.IsVisible && manager.Editor.ActualWidth == 36 &&
                    Math.Abs(manager.PreviewPane.ActualWidth - wide) < 1 && manager.BarSettingsToggle.IsVisible &&
                    W.Automation.AutomationProperties.GetName(manager.BarSettingsToggle) == "Expand Column Settings" &&
                    !manager.BarSettingsPanel.IsVisible && !manager.SpellWorkspace.IsVisible &&
                    manager.CurrentRuleIndex == -1 && manager.previewSelection is null;
            }
            manager.containerList.SelectedItem = manager.containerList.Items.OfType<DockColumnLink>().Single(r => r.Id == "bar2");
            check(FoldedColumn() && manager.DockLink.Target is C.Border { Tag: SpellOverlayDefinition { Id: "bar2" } },
                "Choosing a nested row highlights the column in the wide preview without selecting an action.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".column-collapsed.png");
            Hit(manager.BarSettingsToggle);
            manager.UpdateLayout();
            check(manager.BarSettingsPanel.IsVisible && manager.Editor.ActualWidth >= 360 && manager.PreviewPane.ActualWidth < wide - 300 &&
                W.Automation.AutomationProperties.GetName(manager.BarSettingsToggle) == "Collapse Column Settings" &&
                !manager.SpellWorkspace.IsVisible && manager.previewSelection is null,
                "The column arrow expands the character settings without selecting a spell.");
            Hit(manager.BarSettingsToggle);
            check(FoldedColumn(), "Folding a populated column reclaims the settings width without opening its first action.");
            manager.PreviewPlayer.IsChecked = true;
            check(FoldedColumn() && manager.PreviewPlayer.IsChecked == true,
                "Changing preview filters keeps the selected column folded.");
            Hit(ColumnGear(manager.containerList, "bar1"));
            manager.UpdateLayout();
            check(manager.selected?.Id == "bar1" && manager.containerList.SelectedItem is DockColumnLink { Id: "bar1" } &&
                manager.BarSettingsPanel.IsVisible && manager.Editor.ActualWidth >= 360 && !manager.SpellWorkspace.IsVisible &&
                manager.previewSelection is null && !manager.dirty && File.ReadAllBytes(path).SequenceEqual(before),
                "A different column’s gear selects it and opens its settings in one click without changing the saved dock.");
            Hit(manager.DockCrumb);
            check(manager.selected is null && manager.OverlayList.SelectedItem is null && manager.SelectedContainer?.Id == "party",
                "The dock breadcrumb clears the library selection and returns to the original dock.");
            manager.PreviewAlways.IsChecked = true;
            check(manager.columnTiles.Values.All(tiles=>tiles.Count(t=>t.Tag is DockAction { Ability.TimerOnly:true }) == 2)
                && manager.columnTiles.Values.Sum(tiles=>tiles.Count)==7 && manager.selected is null,
                "Always visible keeps cooldown spells, AAs and inline buttons across every column without entering the editor.");
            Hit(Button("Edit column Alder"));
            manager.UpdateLayout();
            check(manager.DockLink.Target is C.Border { Tag: SpellOverlayDefinition { Id: "bar0" } } &&
                manager.DockLink.Routes is [{ Length: >= 4 }], "The middle column links to its sidebar entry across a multi-column dock.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".middle-column.png");
            check(manager.DockLink.ActionRoute.Length == 0, "Column settings have no action connector.");
            check(manager.BarSettingsPanel.IsVisible && manager.BarSettingsToggle.IsVisible && manager.Editor.ActualWidth >= 360 &&
                manager.selected?.Id=="bar0" && manager.previewSelection is null
                && manager.columnTiles.Count==3 && manager.PreviewAlways.IsChecked==true, "Nameplates select columns without changing preview filters.");
            manager.PreviewPlayer.IsChecked=true;
            check(manager.previewSelection is null && manager.selected?.Id=="bar0",
                "Changing the preview filter leaves a nameplate-only selection on the character.");
            var tile = manager.columnTiles["bar1"].Single(t=>t.Tag is DockAction { Ability.SpellId:115 });
            tile.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                W.PresentationSource.FromVisual(manager),0,System.Windows.Input.Key.Enter) { RoutedEvent=W.UIElement.KeyDownEvent });
            manager.UpdateLayout();
            check(manager.selected?.Id=="bar1" && manager.CurrentRuleIndex==5 && manager.PreviewPlayer.IsChecked==true
                && manager.columnTiles.Count==3 && manager.AbilityPanel.SendSpellKey.IsVisible && manager.SpellWorkspace.IsVisible
                && manager.Editor.ActualWidth >= 360 && !manager.BarSettingsPanel.IsVisible && !manager.BarSettingsToggle.IsVisible,
                "Activating an action in a different column edits its owner and keeps the whole dock visible.");
            check(manager.DockLink.ActionTarget?.Tag is DockAction { Ability.SpellId: 115 }
                && manager.DockLink.ActionRoute.Length >= 2 && manager.DockLink.Routes.Length == 1,
                "Keyboard selection links the button to its settings and keeps the column linked to the sidebar.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".whole-action.png");
            // An empty connected-client roster is a real offline result. Render
            // that status even though this review fixture never starts a sender.
            manager.PresentActionDiagnosis();
            string diagnosis = manager.AbilityPanel.SpellDiagnosis.Text;
            manager.RefreshActionRows();
            manager.UpdateLayout();
            check(manager.AbilityPanel.SpellDiagnosis.IsVisible && diagnosis.Contains("offline") &&
                manager.AbilityPanel.SpellDiagnosis.Text == diagnosis && manager.CurrentRuleIndex == 5 && !manager.dirty,
                "Refreshing the preview leaves the selected spell's actual offline diagnosis visible and unchanged.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content,output + ".diagnosis.png");
            Hit(manager.PreviewZoom); manager.UpdateLayout();
            check(manager.ActionScroll.ScrollableWidth>0 && manager.CurrentRuleIndex==5, "Actual size allows scrolling without switching actions.");
            manager.ActionScroll.ScrollToRightEnd();
            manager.UpdateLayout();
            check(manager.DockLink.Routes is [{ Length: >= 4 }] && manager.DockLink.Target is C.Border { Tag: SpellOverlayDefinition { Id: "bar1" } },
                "The selection stays attached to the last column after zoom and horizontal scrolling.");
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
            check(manager.DockLink.ActionTarget == manager.columnTiles["bar1"].Single(t => t.Tag is DockAction { Placement.ButtonId: "heal" }) &&
                manager.DockLink.ActionRoute.Length >= 2 && manager.ActionInspector == manager.AttachedInspector &&
                C.Panel.GetZIndex(manager.DockLink) >= C.Panel.GetZIndex(manager.AttachedInspector),
                "The selected hotkey and its editor are linked above the panel even when the same button also appears on a dock edge.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".sequence.png");
            manager.SetCatalog(new(new Dictionary<int,string> { [117] = "Fixture shield" }, "inspector-fixture", null));
            check(manager.attached?.Fields == fields && manager.previewSelection?.Placement?.ButtonId == "heal",
                "Finishing the selected character’s catalog read preserves the attached action inspector.");
            manager.UpdateLayout();
            check(manager.DockLink.ActionRoute.Length >= 2, "The inline hotkey link survives a preview rebuild.");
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
            repeat.AllowRepeat.IsChecked = false;
            check(repeat.Timing.Visibility == W.Visibility.Collapsed && !fields.Capture().AllowRepeat,
                "The dock inspector can disable long press without changing the sequence.");
            repeat.AllowRepeat.IsChecked = true;
            check(repeat.Timing.Visibility == W.Visibility.Visible && fields.Capture().AllowRepeat,
                "The dock inspector reveals timing when long press is enabled.");
            fields.LabelField.Text = "Rescue";
            check(manager.PreviewPane.IsEnabled && manager.DockNavigation.IsEnabled && !manager.AttachedDiscard.IsVisible,
                "Normal edits keep navigation available without showing a discard command.");
            void CheckPendingSidebar(string sample)
            {
                manager.UpdateLayout();
                var sidebar = manager.DockNavigation;
                var list = manager.containerList;
                check(!list.IsEnabled && manager.attached is { Pending: true } && manager.AttachedDiscard.IsVisible,
                    "An invalid edit locks dock navigation and offers to discard only unsaved changes.");
                // Sample the empty portion of the list itself. The Windows
                // template can paint it white even when Background is transparent.
                var file = output + ".pending-" + sample + ".png";
                GroupEditorTests.Screenshot(sidebar, file, clipToBounds: true);
                var point = list.TranslatePoint(new W.Point(list.ActualWidth / 2, list.ActualHeight - 6), sidebar);
                using var image = new System.Drawing.Bitmap(file);
                var color = image.GetPixel((int)point.X, (int)point.Y);
                var expected = ((W.Media.SolidColorBrush)sidebar.Background).Color;
                check(color.R == expected.R && color.G == expected.G && color.B == expected.B,
                    $"The {sample} dock list keeps the sidebar background during an edit (rendered {color.Name}, expected {expected}).");
            }
            repeat.Minimum.Text = "0";
            check(!manager.FlushAutoSave(), "Incomplete timing prevents autosave.");
            manager.SetSettingsTheme(AppearanceTheme.Dark);
            CheckPendingSidebar("column-dark");
            manager.SetSettingsTheme(AppearanceTheme.Light);
            CheckPendingSidebar("column-light");
            manager.SetSettingsTheme(AppearanceTheme.Dark);
            Hit(manager.AttachedDone);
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
            Hit(manager.AttachedDone);
            check(manager.attached == null && manager.DockNavigation.IsEnabled && manager.PreviewPane.IsEnabled && manager.BarSettingsPanel.IsVisible &&
                manager.savedDockButtons.Single(b => b.Value.Id == "heal").Value.Label == "Quick heal",
                "Done returns to its character without writing the review fixture.");
            manager.UpdateLayout();
            Hit(Button("Edit shared action Quick heal"));
            manager.UpdateLayout();
            check(manager.attached?.Fields is { Behavior: ButtonSequenceEditor, SizeChoice: null, Tracking: null } &&
                manager.sharedGroupsSelected && manager.SelectedDock?.Id == "emergency",
                "An outer shared action opens the same editor without a column size or target tracker.");
            check(manager.DockLink.Targets.Count == 1 && manager.DockLink.Target == manager.previewControls["shared:party:emergency"] &&
                manager.AttachedInspector.IsVisible && manager.PreviewPane.ActualWidth < wide - 300 &&
                manager.containerList.SelectedItem is SharedGroupsLink { Name: "Right Dock" },
                "Editing a right-side button highlights only Right Dock and makes room for the action editor.");
            check(manager.DockLink.ActionTarget == Button("Edit shared action Quick heal").Content &&
                manager.DockLink.ActionRoute.Length >= 2, "Selecting the same hotkey in Right Dock moves the platinum link.");
            GroupEditorTests.Screenshot((W.FrameworkElement)manager.Content, output + ".shared-hotkey.png");
            manager.attached!.Fields.LabelField.Text = "Shared heal";
            ((ActionRepeatFields)manager.attached.Fields.Repeat!).Minimum.Text = "0";
            check(!manager.FlushAutoSave(), "Invalid shared timing prevents autosave.");
            CheckPendingSidebar("shared-dark");
            Hit(manager.AttachedDiscard);
            manager.UpdateLayout();
            check(manager.attached == null && manager.DockNavigation.IsEnabled && FullPreview() &&
                manager.SelectedDock?.Id == "emergency" && manager.DockLink.ActionRoute.Length == 0,
                "Discarding incomplete changes restores navigation and returns to the full preview for Right Dock.");
            Hit(Button("Select Right Dock · Quick actions"));
            check(manager.SelectedDock?.Id=="emergency" && manager.selected is null && manager.Editor.Visibility==W.Visibility.Collapsed
                && manager.containerList.SelectedItem is SharedGroupsLink { Name: "Right Dock" } && !manager.DockInspector.IsVisible,
                "Clicking a group selects its edge without opening settings.");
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
