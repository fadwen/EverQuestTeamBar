using W = System.Windows;
using C = System.Windows.Controls;
using System.Collections.ObjectModel;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly ObservableCollection<SpellBarContainer> containers = [];
    private readonly C.ListBox containerList = new() { DisplayMemberPath = nameof(SpellBarContainer.Name), MaxHeight = 210, MinHeight = 45, Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new(0) };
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
        W.Automation.AutomationProperties.SetName(button,label);
        button.Click += (_,_)=>Act(action); return button;
    }
    private void InitializeContainers()
    {
        RestoreContainers();
        var sidebar = (C.DockPanel)OverlayList.Parent;
        var top = new C.StackPanel(); C.DockPanel.SetDock(top,C.Dock.Top); sidebar.Children.Insert(0,top);
        top.Children.Add(new C.TextBlock { Text="ACTION DOCKS", FontWeight=W.FontWeights.SemiBold, Margin=new(0,3,0,6) });
        containerList.ItemsSource = containers; top.Children.Add(containerList);
        top.Children.Add(ContainerButton("+ New dock",CreateContainer));
        top.Children.Add(new C.TextBlock { Text="SAVED COLUMNS", FontWeight=W.FontWeights.SemiBold, Margin=new(0,20,0,8) });
        foreach(var button in sidebar.Children.OfType<C.Button>()) button.Content = "+ New column";
        containerList.SelectionChanged += (_,_)=>
        { if(loadingContainers || containerList.SelectedItem is not SpellBarContainer c) return; selectedContainerId=c.Id; ShowContainerEditor(); };
        OverlayList.PreviewMouseLeftButtonDown += (_,_)=>ShowBarEditor();
        containerEditor.Content=containerBody; C.Grid.SetRow(containerEditor,1); C.Grid.SetColumn(containerEditor,2); ((C.Grid)Editor.Parent).Children.Add(containerEditor);
        // Placement belongs to the container, not the saved spell definition.
        ((C.Grid)((C.StackPanel)PlacementChoice.Parent).Parent).Visibility=W.Visibility.Collapsed;
        OverlayEnabled.Content="Enable this column in its dock";
    }
    private void RestoreContainers()
    {
        loadingContainers=true; containers.Clear(); foreach(var c in SpellContainers.From(savedLibrary)) containers.Add(c);
        containerList.SelectedItem=SelectedContainer; loadingContainers=false;
    }
    private void ShowBarEditor() { dockContainerId=null;sharedDockHost=null;containerEditor.Visibility=W.Visibility.Collapsed; Editor.Visibility=W.Visibility.Visible;LoadDockEditor(); }
    private void CreateContainer()
    {
        if(containers.Count>=128) throw new InvalidDataException("Use up to 128 containers.");
        var value=new SpellBarContainer(Guid.NewGuid().ToString("N"),"Dock "+(containers.Count+1),[]);
        containers.Add(value); selectedContainerId=value.Id; containerList.SelectedItem=value; ShowContainerEditor(); Dirty();
    }
    private void ChangeContainer(SpellBarContainer value, bool redraw=false)
    {
        int index=containers.ToList().FindIndex(c=>c.Id==value.Id); if(index<0) return;
        loadingContainers=true; containers[index]=value; containerList.SelectedItem=value; loadingContainers=false;
        Dirty(); if(redraw) ShowContainerEditor();
    }
    private void ShowContainerEditor(bool picker=false)
    {
        if(SelectedContainer is not { } value) return;
        loadingContainers=true;containerList.SelectedItem=value;loadingContainers=false;
        Editor.Visibility=W.Visibility.Collapsed; containerEditor.Visibility=W.Visibility.Visible; containerBody.Children.Clear();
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
        var members=definitions.Where(b=>value.BarIds.Contains(b.Id)).ToArray();
        void Option(string text, bool? state, Action<bool> apply)
        {
            var option=new C.CheckBox { Content=text, IsChecked=state, Margin=new(0,4,18,0) };
            option.Click+=(_,_)=>Act(()=>apply(option.IsChecked==true));
            appearance.Children.Add(option);
        }
        void Bulk(string label,Func<SpellOverlayDefinition,bool> read,Func<SpellOverlayDefinition,bool,SpellOverlayDefinition> write)
        {
            if(members.Length==0) return;
            Option(label,members.All(read)?true:members.Any(read)?null:false,on=>
            {
                loading=true;
                try
                {
                    for(int i=0;i<definitions.Count;i++) if(value.BarIds.Contains(definitions[i].Id))
                    {
                        var updated=write(definitions[i],on);
                        definitions[i]=updated;
                        if(selected?.Id==updated.Id) { selected=updated; OverlayList.SelectedItem=updated; }
                    }
                }
                finally { loading=false; }
                LoadEditor(); Dirty();
            });
        }
        Option("Tighter spacing",value.TightSpacing,on=>ChangeContainer(SelectedContainer! with { TightSpacing=on }));
        Bulk("HP, mana and endurance",b=>b.ShowNameplateResources,(b,on)=>b with { ShowNameplateResources=on });
        Bulk("Show target nameplate",b=>b.ShowTargetNameplate,(b,on)=>b with { ShowTargetNameplate=on });
        containerBody.Children.Add(appearance);
        containerBody.Children.Add(new C.TextBlock { Text="CHARACTER COLUMNS",FontWeight=W.FontWeights.SemiBold,Margin=new(0,24,0,8) });
        foreach(var id in value.BarIds)
        {
            var bar=definitions.Single(b=>b.Id==id); int index=Array.IndexOf(value.BarIds,id);
            var row=new C.DockPanel { Margin=new(0,3,0,3) };
            void Tool(string text,Action action,bool active=true) { var b=ContainerButton(text,action); b.IsEnabled=active; C.DockPanel.SetDock(b,C.Dock.Right); row.Children.Add(b); }
            Tool("Remove",()=>RemoveContainerBar(id)); Tool("→",()=>MoveContainerBar(id,1),index<value.BarIds.Length-1); Tool("←",()=>MoveContainerBar(id,-1),index>0);
            row.Children.Add(ContainerButton(bar.EditorName+" · "+bar.CharacterPersona,()=> { ShowBarEditor(); OverlayList.SelectedItem=definitions.Single(b=>b.Id==id); LoadEditor(); }));
            containerBody.Children.Add(row);
        }
        if(value.BarIds.Length==0) containerBody.Children.Add(new C.TextBlock { Text="This dock is empty. Add an existing column with +.", Margin=new(0,10,0,10) });
        containerBody.Children.Add(ContainerButton("+ Add column",()=>ShowContainerEditor(true)));
        if(picker)
        {
            var choices=definitions.Where(b=>!value.BarIds.Contains(b.Id)).ToArray();
            containerBody.Children.Add(new C.TextBlock { Text="CHOOSE A SAVED COLUMN", Margin=new(0,15,0,6),FontWeight=W.FontWeights.SemiBold });
            foreach(var bar in choices)
            {
                var previous=containers.FirstOrDefault(c=>c.BarIds.Contains(bar.Id));
                containerBody.Children.Add(ContainerButton("+ "+bar.EditorName+" · "+bar.CharacterPersona+(previous is null?"":" · Move from "+previous.Name),()=>AddContainerBar(bar.Id)));
            }
            if(choices.Length==0) containerBody.Children.Add(new C.TextBlock { Text="All saved columns are already here. Create a saved column to add another.", TextWrapping=W.TextWrapping.Wrap });
        }
        containerBody.Children.Add(new C.TextBlock { Text="Removing a column here preserves it in Saved columns. Columns automatically hide when their character or persona is unavailable.",TextWrapping=W.TextWrapping.Wrap,Margin=new(0,20,0,12) });
        containerBody.Children.Add(new C.TextBlock { Text="TEAM STRIP & SIDE GROUPS",FontWeight=W.FontWeights.SemiBold,Margin=new(0,16,0,10) });
        LoadSharedDockEditor(value);
        containerBody.Children.Add(ContainerButton("Remove dock",()=> { if(SelectedContainer is {} c) containers.Remove(c); selectedContainerId=containers.FirstOrDefault()?.Id; if(selectedContainerId is null) ShowBarEditor(); else ShowContainerEditor(); Dirty(); }));
    }
    private void AddContainerBar(string id)
    {
        if(SelectedContainer is not {} c || !definitions.Any(b=>b.Id==id)) return;
        if(c.BarIds.Contains(id)) return;
        foreach(var previous in containers.Where(v=>v.Id!=c.Id && v.BarIds.Contains(id)).ToArray())
        {
            int index=containers.IndexOf(previous); loadingContainers=true;
            containers[index]=previous with { BarIds=previous.BarIds.Where(b=>b!=id).ToArray() }; loadingContainers=false;
        }
        ChangeContainer(c with { BarIds=[..c.BarIds,id] },true);
    }
    private void RemoveContainerBar(string id) { if(SelectedContainer is {} c) ChangeContainer(c with { BarIds=c.BarIds.Where(b=>b!=id).ToArray() },true); }
    private void MoveContainerBar(string id,int offset)
    { if(SelectedContainer is not {} c) return; var ids=c.BarIds.ToArray(); int index=Array.IndexOf(ids,id),next=index+offset;
        if(index<0 || next<0 || next>=ids.Length) return; (ids[index],ids[next])=(ids[next],ids[index]); ChangeContainer(c with { BarIds=ids },true); }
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
        savedBytes=SpellOverlayStore.Save(path,library,savedBytes);savedLibrary=library;
        RestoreContainers(); applied=ActiveBars();generation++;
        foreach(var member in applied.Where(b=>b.ColumnGroup==c.Id)) if(floating.TryGetValue(member.Id,out var window)) window.AcceptColumnLayout(member);
        Status("Container layout saved");return moved;
    }
}
