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
    private SpellBarContainer? SelectedContainer => containers.FirstOrDefault(c=>c.Id==selectedContainerId);
    private SpellOverlayLibrary DraftLibrary() => ActionDocks.Compose(savedLibrary,new(3,definitions.ToArray()) { Containers = containers.ToArray() });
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
        containers.Clear();
        foreach (var c in SpellContainers.From(savedLibrary)) containers.Add(c);
        if (initialized && !loading)
        {
            if (containerEditor.Visibility == W.Visibility.Visible && SelectedContainer is not null) ShowContainerEditor(sharedGroupsSelected);
            else { ShowBarEditor(); RefreshActionRows(); }
        }
    }
    private void ShowBarEditor()
    {
        CloseAddPicker();
        CloseColumnTools();
        sharedGroupsSelected = false;
        dockContainerId = null;
        sharedDockHost = null;
        DockInspector.Visibility = containerEditor.Visibility = W.Visibility.Collapsed;
        Editor.Visibility = W.Visibility.Visible;
        selectedContainerId = containers.FirstOrDefault(c => c.BarIds.Contains(selected?.Id ?? ""))?.Id;
        RefreshNavigation();
    }
    private void OpenContainerSettings(SpellBarContainer value)
    {
        if (!LeaveAttached()) return;
        CloseAddPicker();
        CloseColumnTools();
        if (selectedContainerId == value.Id && containerEditor.Visibility == W.Visibility.Visible && !sharedGroupsSelected)
        {
            containerEditor.ScrollToHome();
            return;
        }
        selectedContainerId = value.Id;
        ShowContainerEditor();
    }
    private void CreateContainer()
    {
        if(containers.Count>=128) throw new InvalidDataException("Use up to 128 containers.");
        string name = containers.Count == 0 ? FirstDockName.Text.Trim() : "";
        if (name.Length == 0) name = "Dock " + (containers.Count + 1);
        var value=new SpellBarContainer(Guid.NewGuid().ToString("N"),name,[]);
        FirstDockName.Text = "Dock 1";
        containers.Add(value); selectedContainerId=value.Id; ShowContainerEditor(); Dirty();
    }
    private void ChangeContainer(SpellBarContainer value, bool redraw=false)
    {
        int index=containers.ToList().FindIndex(c=>c.Id==value.Id); if(index<0) return;
        containers[index] = value;
        Dirty();
        if (redraw) ShowContainerEditor();
        else RefreshActionRows();
    }
    private void ShowContainerEditor(bool shared = false)
    {
        if(SelectedContainer is not { } value) return;
        CloseAddPicker();
        if (attached?.Pending != true) CloseAttached();
        sharedGroupsSelected = shared;
        CloseColumnTools();
        catalogRequest++;
        CancelSpellRecording();
        ChooseSpellKey.IsOpen = false;
        SelectRule(-1);
        loading = true;
        selected = null;
        OverlayList.SelectedItem = null;
        loading = false;
        ResetPickerForBar();
        Editor.IsEnabled = false;
        Editor.Visibility = W.Visibility.Collapsed;
        DockInspector.Visibility = containerEditor.Visibility = W.Visibility.Visible;
        containerBody.Children.Clear();
        containerEditor.ScrollToHome();
        var name=new C.TextBox { Text=value.Name, MaxLength=60 }; W.Automation.AutomationProperties.SetName(name,"Dock name");
        name.TextChanged+=(_,_)=> { if(SelectedContainer is {} c && !string.IsNullOrWhiteSpace(name.Text)) ChangeContainer(c with { Name=name.Text.Trim() }); };
        var nameLabel=new C.Label { Content="Dock name",Target=name };nameLabel.SetResourceReference(C.Control.ForegroundProperty,"Text");
        containerBody.Children.Add(nameLabel); containerBody.Children.Add(name);
        var enabled=new C.CheckBox { Content="Show this dock", IsChecked=value.Enabled, Margin=new(0,14,0,14) };
        enabled.Checked+=(_,_)=> { if(SelectedContainer is {} c) ChangeContainer(c with { Enabled=true }); };
        enabled.Unchecked+=(_,_)=> { if(SelectedContainer is {} c) ChangeContainer(c with { Enabled=false }); }; containerBody.Children.Add(enabled);
        var placement=new C.ComboBox { ItemsSource=new[]{"Free placement", "Follow first active bar's character"}, SelectedIndex=value.FollowCharacterWindow?1:0,MinHeight=34 };
        placement.SelectionChanged+=(_,_)=> { if(SelectedContainer is {} c) ChangeContainer(c with { FollowCharacterWindow=placement.SelectedIndex==1 }); };
        W.Automation.AutomationProperties.SetName(placement,"Dock placement"); containerBody.Children.Add(placement);
        var appearance=new C.WrapPanel { Margin=new(0,12,0,0) };

        void Option(string text, bool? state, Action<bool> apply)
        {
            var option=new C.CheckBox { Content=text, IsChecked=state, Margin=new(0,4,18,0) };
            option.Click+=(_,_)=>Act(()=>apply(option.IsChecked==true));
            appearance.Children.Add(option);
        }
        Option("Tighter spacing",value.TightSpacing,on=>ChangeContainer(SelectedContainer! with { TightSpacing=on }));
        Option("HP, mana and endurance",value.ShowNameplateResources,on=>ChangeContainer(SelectedContainer! with { ShowNameplateResources=on }));
        Option("Show target nameplate",value.ShowTargetNameplate,on=>ChangeContainer(SelectedContainer! with { ShowTargetNameplate=on }));
        containerBody.Children.Add(new C.TextBlock { Text="DOCK DEFAULTS",FontWeight=W.FontWeights.SemiBold,Margin=new(0,18,0,0) });
        containerBody.Children.Add(appearance);
        appearance.ToolTip = "Columns with their own nameplate settings keep them.";
        containerBody.Children.Add(new C.TextBlock { Text="SHARED CONTROLS",FontWeight=W.FontWeights.SemiBold,Margin=new(0,16,0,10) });
        LoadSharedDockEditor(value);
        containerBody.Children.Add(new C.Expander
        {
            Header = "Dock actions", Margin = new(0, 14, 0, 4),
            Foreground = Foreground, Content = ContainerButton("Remove dock…", RemoveSelectedDock)
        });
    }
    private void RemoveSelectedDock()
    {
        if (SelectedContainer is not { } dock || !ConfirmGroupDeletion((W.Window?)settingsOwner ?? this,
            new("Remove dock?", dock.Name, "This removes the dock and its shared groups. Its columns and saved buttons stay in your library.", "remove"))
            || SelectedContainer?.Id != dock.Id) return;
        containers.Remove(SelectedContainer);
        selectedContainerId = containers.FirstOrDefault()?.Id;
        if (selectedContainerId is not null) ShowContainerEditor();
        else
        {
            ShowBarEditor();
            if (definitions.Count > 0) OverlayList.SelectedIndex = 0;
            else LoadEditor();
        }
        Dirty();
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
