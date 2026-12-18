using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<SavedButton[]> ReadDockButtons = SpellDockRules.LoadButtons;
    private SavedButton[] savedDockButtons = [];
    private string? dockLibraryError, dockSelection;
    private bool loadingDock;
    private int dockReadGeneration;
    private C.ComboBox? dockGroupsChoice, dockSideChoice;
    private EditableTitle? dockTitle;
    private ButtonColumnsEditor? dockOrder;
    internal Func<W.Window, DeleteRequest, bool> ConfirmGroupDeletion = DeleteConfirmation.Ask;
    internal Func<W.Window, string, SavedButton[], IEnumerable<string>, string?> ChooseDockButton = SavedButtonPicker.Choose;
    private string? dockContainerId;
    private C.StackPanel? sharedDockHost;
    private C.StackPanel DockHost=>dockContainerId is null?DockEditorHost:sharedDockHost!;
    private SpellDockGroup[] DockContextGroups=>dockContainerId is {} id?containers.FirstOrDefault(c=>c.Id==id)?.DockGroups ?? []:selected?.DockGroups ?? [];
    private string? DockContextId=>dockContainerId ?? selected?.Id;
    private SpellDockGroup? SelectedDock => DockContextGroups.FirstOrDefault(g => g.Id == dockSelection);
    private void ReplaceDockContext(SpellDockGroup[] groups)
    {
        if(dockContainerId is {} id && containers.FirstOrDefault(c=>c.Id==id) is {} container) ChangeContainer(container with { DockGroups=groups });
        else if(selected is {} bar) Replace(bar with { DockGroups=groups });
    }
    private void LoadSharedDockEditor(SpellBarContainer container)
    {
        dockContainerId=container.Id;sharedDockHost=new();containerBody.Children.Add(sharedDockHost);LoadDockEditor();
    }
    private async Task RefreshDockLibrary()
    {
        if (review) return;
        int revision = ++dockReadGeneration;
        try
        {
            var buttons = await Task.Run(ReadDockButtons);
            if (revision == dockReadGeneration)
            {
                bool changed=savedDockButtons.Length!=buttons.Length || savedDockButtons.Zip(buttons)
                    .Any(p=>!ReferenceEquals(p.First,p.Second) && !p.First.Bytes.SequenceEqual(p.Second.Bytes));
                savedDockButtons = buttons; dockLibraryError = null;
                if(changed) RefreshActionRows();
            }
        }
        catch (InputSettingsPendingException) { /* Keep the roster while an atomic save is being published. */ }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        { if (revision == dockReadGeneration) { savedDockButtons = []; dockLibraryError = e.Message; RefreshActionRows(); } }
    }
    private void LoadDockEditor()
    {
        if (DockHost is null) return;
        RefreshActionRows();
        loadingDock = true; DockHost.Children.Clear();
        var groups = DockContextGroups;
        dockSelection = groups.FirstOrDefault(g => g.Id == dockSelection)?.Id ?? groups.FirstOrDefault()?.Id;
        C.TextBlock Hint(string text) { var t = new C.TextBlock { Text = text, TextWrapping = W.TextWrapping.Wrap, Margin = new(0, 4, 0, 9) }; t.SetResourceReference(W.FrameworkElement.StyleProperty, "Hint"); return t; }
        C.Button Button(string text, Action action) { var b = new C.Button { Content = text, Padding = new(9, 6, 9, 6), Margin = new(0, 0, 6, 0) }; b.Click += (_, _) => action(); return b; }
        var tools = new C.StackPanel { Orientation = C.Orientation.Horizontal, Margin = new(0, 0, 0, 10) };
        tools.Children.Add(Button("+ Group", () => Act(() =>
        {
            if (DockContextId is null) return;
            var group = new SpellDockGroup(Guid.NewGuid().ToString("N"), "Button group", dockContainerId is not null || !containers.Any(c=>c.BarIds.Contains(selected?.Id ?? "")) ? (dockContainerId is null ? SpellDockSide.Bottom : SpellDockSide.Top) : SpellDockSide.Inline, []);
            dockSelection = group.Id; ReplaceDockContext([.. DockContextGroups, group]); LoadDockEditor();
        })));
        tools.Children.Add(Button("Manage saved buttons", () => { if (review) Status("Preview only"); else TeamBarApplication.Current?.ShowStandaloneLibrary(); }));
        DockHost.Children.Add(tools);
        dockGroupsChoice = new C.ComboBox { ItemsSource = groups, DisplayMemberPath = nameof(SpellDockGroup.EditorName), SelectedItem = SelectedDock, MinHeight = 34 };
        dockGroupsChoice.SelectionChanged += (_, _) => { if (loadingDock) return; dockSelection = (dockGroupsChoice.SelectedItem as SpellDockGroup)?.Id; LoadDockEditor(); };
        var groupPicker = new C.DockPanel();
        var deleteGroup = Button("×", () =>
        {
            if (DockContextId is null || SelectedDock is not { } group) return;
            string overlayId = DockContextId!;
            if (!ConfirmGroupDeletion((W.Window?)settingsOwner ?? this, new("Delete docked group?", group.EditorName, "This removes the group from this character column. Its saved buttons remain in your library and in other groups."))) return;
            if (DockContextId != overlayId) return;
            ReplaceDockContext(DockContextGroups.Where(g => g.Id != group.Id).ToArray()); LoadDockEditor();
        });
        deleteGroup.FontSize = 21; deleteGroup.ToolTip = "Delete this docked group…"; deleteGroup.IsEnabled = SelectedDock is not null;
        W.Automation.AutomationProperties.SetName(deleteGroup, "Delete selected docked group");
        C.DockPanel.SetDock(deleteGroup, C.Dock.Right); groupPicker.Children.Add(deleteGroup); groupPicker.Children.Add(dockGroupsChoice);
        DockHost.Children.Add(groupPicker);
        if (SelectedDock is not { } current) { DockHost.Children.Add(Hint("Add a group, then use + Button inside a column.")); loadingDock = false; return; }
        dockTitle = new(current.Name, "docked group", 20, allowEmpty: true) { HorizontalAlignment = W.HorizontalAlignment.Left, Margin = new(0, 16, 0, 12) };
        dockTitle.Changed += value => { if (!loadingDock && SelectedDock is { } group) UpdateDock(group with { Name = value }); };
        DockHost.Children.Add(dockTitle);
        var edge = new C.StackPanel { Orientation = C.Orientation.Horizontal, Margin = new(0, 0, 0, 18) };
        edge.Children.Add(new C.TextBlock { Text = "Dock edge", VerticalAlignment = W.VerticalAlignment.Center, Margin = new(0, 0, 12, 0) });
        dockSideChoice = new C.ComboBox { ItemsSource = dockContainerId is not null ? Enum.GetValues<SpellDockSide>().Where(s=>s!=SpellDockSide.Inline).ToArray()
            : savedLibrary.Containers?.Any(c=>c.BarIds.Contains(selected?.Id ?? ""))==true ? new[]{SpellDockSide.Inline} : Enum.GetValues<SpellDockSide>(), SelectedItem = current.Side, MinHeight = 32, MinWidth = 120 };
        W.Automation.AutomationProperties.SetName(dockSideChoice, "Dock edge");
        dockSideChoice.SelectionChanged += (_, _) => { if (!loadingDock && SelectedDock is { } group && dockSideChoice.SelectedItem is SpellDockSide side) UpdateDock(group with { Side = side }); };
        edge.Children.Add(dockSideChoice); DockHost.Children.Add(edge);
        if (current.Side == SpellDockSide.Inline) DockHost.Children.Add(Hint("Set the view and final order in Action buttons. Compact buttons fit three per row."));
        dockOrder = new ButtonColumnsEditor { PreserveRowAlignment = true };
        dockOrder.Changed += entries => { if (SelectedDock is { } group) UpdateDock(group.WithLayout(entries)); };
        dockOrder.ColumnAdded += AddDockColumn;
        dockOrder.ColumnRenamed += (column, name) =>
        {
            if (SelectedDock is not { } group) return;
            var names = ButtonColumns.Names(group.ColumnNames, group.Columns); names[column] = name; UpdateDock(group with { ColumnNames = names });
        };
        dockOrder.EmptyColumnRemoved += column =>
        {
            if (SelectedDock is not { } group || group.Columns <= 1) return;
            UpdateDock(group.WithLayout(ButtonColumns.RemoveEmpty(group.Layout, column)) with { Columns = group.Columns - 1,
                ColumnNames = ButtonColumns.Names(group.ColumnNames, group.Columns).Where((_, i) => i != column).ToArray() }); FillDockOrder();
        };
        dockOrder.EditRequested += id =>
        {
            FlushAutoSave();
            if (settingsOwner is not null) settingsOwner.ShowStandaloneLibrary(id);
            else if (!review) TeamBarApplication.Current?.ShowStandaloneLibrary(id);
        };
        dockOrder.AddRequested += AddSavedDockButton;
        DockHost.Children.Add(dockOrder); FillDockOrder();
        loadingDock = false;
    }
    private void AddDockColumn()
    {
        if (SelectedDock is not { } group || group.Columns >= ButtonColumns.MaxColumns) return;
        UpdateDock(group.WithLayout(group.Layout) with
        {
            Columns = group.Columns + 1,
            ColumnNames = ButtonColumns.Names(group.ColumnNames, group.Columns + 1)
        });
        FillDockOrder();
    }
    private void AddSavedDockButton(int column) => Act(() =>
    {
        if (SelectedDock is not { } original || column < 0 || column >= original.Columns) return;
        string overlayId = DockContextId!;
        if (!review) { savedDockButtons = ReadDockButtons(); dockLibraryError = null; }
        if (dockLibraryError is not null) throw new IOException(dockLibraryError);
        string? id = ChooseDockButton((W.Window?)settingsOwner ?? this, ButtonColumns.Names(original.ColumnNames, original.Columns)[column], savedDockButtons, original.ButtonIds);
        if (id is null || DockContextId != overlayId || SelectedDock is not { } group || !group.HasSameColumnLayout(original)
            || group.ButtonIds.Contains(id) || !savedDockButtons.Any(b => b.Value.Id == id)) return;
        UpdateDock(group.WithLayout(ButtonColumns.Insert(group.Layout, new(id, column), null))); FillDockOrder();
    });
    private void UpdateDock(SpellDockGroup group)
    {
        if (DockContextId is null) return;
        ReplaceDockContext(DockContextGroups.Select(g => g.Id == group.Id ? group : g).ToArray());
        RefreshActionRows();
        RefreshDockChoices();
    }
    private void RefreshDockChoices(string? renamedGroupId = null)
    {
        if (dockGroupsChoice is null) return;
        bool wasLoading = loadingDock; loadingDock = true;
        try
        {
            dockGroupsChoice.ItemsSource = DockContextGroups; dockGroupsChoice.SelectedItem = SelectedDock;
            if (renamedGroupId is not null && SelectedDock is { } current && current.Id == renamedGroupId && dockTitle is not null)
                dockTitle.Editor.Text = current.Name;
        }
        finally { loadingDock = wasLoading; }
    }
    private void FillDockOrder()
    {
        if (dockOrder is not null && SelectedDock is { } group)
            dockOrder.SetLayout(group.Layout, group.Columns, id => savedDockButtons.FirstOrDefault(b => b.Value.Id == id)?.Value.ManagementName ?? "Missing button", group.ColumnNames);
    }
}
