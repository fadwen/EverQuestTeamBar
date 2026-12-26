using W = System.Windows;
using C = System.Windows.Controls;
using System.Collections.ObjectModel;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly ObservableCollection<SpellBarContainer> containers = [];
    private readonly C.StackPanel containerBody = new();
    private readonly C.ScrollViewer containerEditor = new() { VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto, Visibility = W.Visibility.Collapsed };
    private string? selectedContainerId;
    private bool loadingContainers;
    // A draft is a picker destination, but is never part of DraftLibrary or live overlays.
    private SpellBarContainer? pendingDock;
    private string? previousDockId;
    private SpellBarContainer? SelectedContainer => pendingDock is { } draft && draft.Id == selectedContainerId
        ? draft : containers.FirstOrDefault(c=>c.Id==selectedContainerId);
    private SpellOverlayLibrary DraftLibrary() => ActionDocks.Compose(savedLibrary, new(3, definitions.ToArray())
    {
        Containers = containers.ToArray(), DockSetups = UnfinishedDocks()
    });
    private SpellOverlayDefinition[] ActiveBars() => SpellContainers.Active(savedLibrary);
    private C.Button ContainerButton(string label, Action action)
    {
        var button = new C.Button { Content = label, Padding = new(10,7,10,7), Margin = new(0,3,6,3) };
        button.ContentTemplate = (W.DataTemplate)FindResource("TrimmedButtonLabel");
        button.ToolTip = label;
        W.Automation.AutomationProperties.SetName(button,label);
        button.Click += (_,_)=>Act(action); return button;
    }
    private void InitializeContainers()
    {
        RestoreContainers();
        InitializeNavigation();
    }
    private void RestoreContainers()
    {
        RestoreDockSetups();
        containers.Clear();
        foreach (var c in SpellContainers.From(savedLibrary)) containers.Add(c);
        if (initialized && !loading)
        {
            if (containerEditor.Visibility == W.Visibility.Visible && SelectedContainer is not null) ShowContainerEditor(selectedEdge);
            else { ShowBarEditor(); RefreshActionRows(); }
        }
    }
    private void ShowBarEditor()
    {
        CloseAddPicker();
        CloseColumnTools();
        selectedEdge = null;
        dockContainerId = null;
        DockInspector.Visibility = containerEditor.Visibility = W.Visibility.Collapsed;
        Editor.Visibility = W.Visibility.Visible;
        selectedContainerId = containers.FirstOrDefault(c => c.BarIds.Contains(selected?.Id ?? ""))?.Id;
        RefreshNavigation();
    }
    private void OpenContainerSettings(SpellBarContainer value, bool expand = true)
    {
        if (!LeaveAttached()) return;
        CloseAddPicker();
        CloseColumnTools();
        dockSettingsExpanded = expand;
        if (selectedContainerId == value.Id && containerEditor.Visibility == W.Visibility.Visible && !sharedGroupsSelected)
        {
            UpdateDockSettingsPanel();
            containerEditor.ScrollToHome();
            return;
        }
        selectedContainerId = value.Id;
        ShowContainerEditor();
    }
    private SpellBarContainer NewEmptyDock()
    {
        if (containers.Count >= 128) throw new InvalidDataException("Use up to 128 docks.");
        int number = containers.Count + 1;
        while (containers.Any(d => d.Name.Equals("Dock " + number, StringComparison.OrdinalIgnoreCase))) number++;
        return new(Guid.NewGuid().ToString("N"), "Dock " + number, []);
    }
    private void CreateContainer()
    {
        if (pendingDock is not null && pendingDock.Id == selectedContainerId) return;
        previousDockId = selectedContainerId;
        pendingDock = NewEmptyDock();
        selectedContainerId = pendingDock.Id;
        ShowContainerEditor();
    }
    private void ChangeContainer(SpellBarContainer value, bool redraw=false)
    {
        if (pendingDock?.Id == value.Id && selectedContainerId == value.Id && value.BarIds.Length > 0)
        {
            containers.Add(value);
            pendingDock = null;
        }
        else
        {
            int index=containers.ToList().FindIndex(c=>c.Id==value.Id);
            if(index<0) return;
            containers[index] = value;
        }
        Dirty();
        if (redraw) ShowContainerEditor();
        else RefreshActionRows();
    }
    private void ShowContainerEditor(SpellDockSide? edge = null, bool adding = false)
    {
        if(SelectedContainer is not { } value) return;
        CloseAddPicker();
        if (attached?.Pending != true) CloseAttached();
        // A free edge only needs a selection while placing its first button.
        selectedEdge = edge is { } side && value.BarIds.Length > 0 && (adding || HasButtonsOn(value, side)) ? side : null;
        if (edge != null && selectedEdge == null) dockSettingsExpanded = false;
        UpdateDockSettingsPanel();
        CloseColumnTools();
        catalogRequest++;
        CancelSpellRecording();
        AbilityPanel.ChooseSpellKey.IsOpen = false;
        SelectRule(-1);
        loading = true;
        selected = null;
        OverlayList.SelectedItem = null;
        loading = false;
        ResetPickerForBar();
        Editor.IsEnabled = false;
        Editor.Visibility = W.Visibility.Collapsed;
        // The shared preview still owns the dock's groups, without a settings panel.
        containerEditor.Visibility = W.Visibility.Visible;
        DockInspector.Visibility = sharedGroupsSelected || value.BarIds.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        containerBody.Children.Clear();
        containerEditor.ScrollToHome();
        dockContainerId = sharedGroupsSelected ? value.Id : null;
        dockOrder = null;
        dockGroupsChoice = dockSideChoice = null;
        dockTitle = null;
        if (sharedGroupsSelected)
        {
            RefreshDockSelection();
            return;
        }
        if (value.BarIds.Length > 0)
        {
            containerBody.Children.Add(new C.TextBlock
            {
                Text = "Dock Settings", FontSize = 19, FontWeight = W.FontWeights.SemiBold, Margin = new(0, 0, 0, 16)
            });
            BuildDockSettings(value);
        }
        RefreshActionRows();
    }

    private void BuildDockSettings(SpellBarContainer value)
    {
        // Each edit replaces the current dock. Read the latest version so later fields retain earlier edits.
        void Update(Func<SpellBarContainer, SpellBarContainer> apply)
        {
            if (SelectedContainer is { } current && current.Id == value.Id) ChangeContainer(apply(current));
        }
        void Field(string caption, C.Control input)
        {
            var label = new C.Label { Content = caption, Target = input, Padding = new(0, 14, 0, 6) };
            label.SetResourceReference(C.Control.ForegroundProperty, "Text");
            W.Automation.AutomationProperties.SetName(input, caption);
            containerBody.Children.Add(label);
            containerBody.Children.Add(input);
        }
        const string show = "Show this dock when matching characters or personas are found";
        var enabled = new C.CheckBox
        {
            IsChecked = value.Enabled,
            Content = new C.TextBlock { Text = show, TextWrapping = W.TextWrapping.Wrap, MaxWidth = 285 }
        };
        W.Automation.AutomationProperties.SetName(enabled, show);
        enabled.Checked += (_, _) => Update(c => c with { Enabled = true });
        enabled.Unchecked += (_, _) => Update(c => c with { Enabled = false });
        containerBody.Children.Add(enabled);

        var placement = new C.ComboBox
        {
            ItemsSource = new[] { "Free placement", "Follow first active bar's character" },
            SelectedIndex = value.FollowCharacterWindow ? 1 : 0, MinHeight = 34
        };
        placement.SelectionChanged += (_, _) => Update(c => c with { FollowCharacterWindow = placement.SelectedIndex == 1 });
        Field("Dock placement", placement);
        var name = new C.TextBox { Text = value.Name, MaxLength = 60 };
        name.TextChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(name.Text)) Update(c => c with { Name = name.Text.Trim() });
        };
        Field("Dock name", name);

        var defaults = new C.StackPanel { Margin = new(0, 16, 0, 0), ToolTip = "Columns with their own nameplate settings keep them." };
        void Option(string text, bool state, Func<SpellBarContainer, bool, SpellBarContainer> apply)
        {
            var option = new C.CheckBox { Content = text, IsChecked = state, Margin = new(0, 6, 0, 6) };
            option.Click += (_, _) => Act(() => Update(c => apply(c, option.IsChecked == true)));
            defaults.Children.Add(option);
        }
        Option("Tighter spacing", value.TightSpacing, (c, on) => c with { TightSpacing = on });
        Option("HP, mana and endurance", value.ShowNameplateResources, (c, on) => c with { ShowNameplateResources = on });
        Option("Show target nameplate", value.ShowTargetNameplate, (c, on) => c with { ShowTargetNameplate = on });
        containerBody.Children.Add(defaults);
    }
    private void RemoveSelectedDock() => RemoveDock(selectedContainerId);
    private void RemoveDock(string? id)
    {
        if (containers.FirstOrDefault(c => c.Id == id) is not { } dock || !LeaveAttached() ||
            !ConfirmGroupDeletion((W.Window?)settingsOwner ?? this,
            new("Remove dock?", dock.Name, "This removes the dock and its shared groups. Its columns and saved buttons stay in your library.", "remove"))
            || !containers.Remove(dock)) return;
        if (selectedContainerId == id) ReturnToDock(null);
        else RefreshNavigation();
        Dirty();
    }
    private void ReturnToDock(string? preferredId)
    {
        selectedContainerId = (containers.FirstOrDefault(d => d.Id == preferredId) ?? containers.FirstOrDefault())?.Id;
        if (selectedContainerId is not null) ShowContainerEditor();
        else
        {
            ShowBarEditor();
            if (definitions.Count > 0) OverlayList.SelectedIndex = 0;
            else LoadEditor();
        }
    }
    private void RemoveBarReferences(string id)
    { foreach(var c in containers.Where(c=>c.BarIds.Contains(id)).ToArray()) ChangeContainer(c with { BarIds=c.BarIds.Where(b=>b!=id).ToArray() }); }
    private SpellOverlayDefinition SaveContainerPlacement(SpellOverlayDefinition original, SpellOverlayLayoutChange change)
    {
        if(!FlushAutoSave()) throw new IOException("Finish saving container settings first.");
        var c=savedLibrary.Containers!.Single(c=>c.BarIds.Contains(original.Id));
        var bar=savedLibrary.Overlays.Single(b=>b.Id==original.Id);
        var projection=SpellContainers.Project(bar,c,Array.IndexOf(c.BarIds,bar.Id));
        if(c.Locked && (change.Scale is not null || change.Position is not null || change.FreePosition is not null)) throw new InvalidDataException("Unlock the container before moving it.");
        if(change.Position is not null || change.FreePosition is not null)
        {
            var point=floating[bar.Id].ColumnBounds.Location; var offset=columnOffsets.GetValueOrDefault(bar.Id); point.Offset(-offset.X,-offset.Y);
            change=c.FollowCharacterWindow && change.Frame is {} frame
                ? change with { Position=SpellOverlayLayout.Position(point,columnSizes.GetValueOrDefault(bar.Id,floating[bar.Id].ColumnBounds.Size),frame) }
                : change with { FreePosition=new(point.X,point.Y) };
        }
        var moved=change.Apply(projection);
        var updated=c with { Scale=moved.Scale,Locked=moved.Locked,FreePosition=moved.FreePosition,X=moved.X,Y=moved.Y,Screens=moved.Screens };
        var library=savedLibrary with { Containers=savedLibrary.Containers!.Select(v=>v.Id==c.Id?updated:v).ToArray() };
        PersistLibrary(library, savedBytes);
        RestoreContainers(); applied=ActiveBars();generation++;
        foreach(var member in applied.Where(b=>b.ColumnGroup==c.Id)) if(floating.TryGetValue(member.Id,out var window)) window.AcceptColumnLayout(member);
        return moved;
    }
}
