using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;
namespace TeamBar;

internal sealed record DockColumnLink(string Id, string Title, string Detail)
{
    public string Name => Title + " · " + Detail;
}
internal sealed record SharedGroupsLink(string DockId, SpellDockSide Side)
{
    public string Name => SpellDockGroup.EdgeLabel(Side);
}
internal enum DockSection { Header, Parts }

public partial class SpellOverlayManagerWindow
{
    // Only the active dock contributes children. Group those rows for one
    // continuous frame while retaining a single list selection and tab stop.
    private sealed class NavigationGroups(string? expandedId) : System.ComponentModel.GroupDescription
    {
        public override object GroupNameFromItem(object item, int level, System.Globalization.CultureInfo culture) => item switch
        {
            SpellBarContainer dock when dock.Id == expandedId => DockSection.Header,
            SpellBarContainer dock => dock.Id,
            _ => DockSection.Parts
        };
    }

    // The tree, saved-column library and preview all navigate the same draft.
    // Resolve by ID because editing and autosave replace the underlying records.
    private static readonly SpellDockSide[] DockEdges =
        [SpellDockSide.Left, SpellDockSide.Top, SpellDockSide.Right, SpellDockSide.Bottom];
    private SpellDockSide? selectedEdge;
    private bool sharedGroupsSelected => selectedEdge.HasValue;
    private static bool HasButtonsOn(SpellBarContainer dock, SpellDockSide side) =>
        dock.DockGroups?.Any(g => g.Side == side && g.ButtonIds.Length > 0) == true;
    private bool dockSettingsExpanded;
    public static M.Geometry DockGearGeometry { get; } =
        (M.Geometry)M.Geometry.Parse(SpellOverlayLockWindow.SettingsShape).GetAsFrozen();

    private void UpdateDockSettingsPanel()
    {
        DockSettingsToggle.Visibility = sharedGroupsSelected ? W.Visibility.Collapsed : W.Visibility.Visible;
        DockInspectorBody.Visibility = !sharedGroupsSelected && dockSettingsExpanded ? W.Visibility.Visible : W.Visibility.Collapsed;
    }

    private void DockSettingsToggle_Click(object sender, W.RoutedEventArgs e)
    {
        if (sharedGroupsSelected || SelectedContainer is not { BarIds.Length: > 0 }) return;
        dockSettingsExpanded = !dockSettingsExpanded;
        UpdateDockSettingsPanel();
    }

    private void DockSettingsGear_Click(object sender, W.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is C.Button { DataContext: SpellBarContainer row } &&
            containers.FirstOrDefault(d => d.Id == row.Id) is { BarIds.Length: > 0 } dock)
            OpenContainerSettings(dock);
    }

    private void ColumnSettingsGear_Click(object sender, W.RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not C.Button { DataContext: DockColumnLink column } ||
            SelectedContainer?.BarIds.Contains(column.Id) != true) return;
        SelectPreviewColumn(column.Id);
        DockLink.Target?.BringIntoView();
    }

    private static bool FromSettingsGear(object source)
    {
        for (var node = source as W.DependencyObject; node is M.Visual && node is not C.ListBoxItem;
            node = M.VisualTreeHelper.GetParent(node))
            if (node is C.Button { Name: "DockSettingsGear" or "ColumnSettingsGear" }) return true;
        return false;
    }

    private void InitializeNavigation()
    {
        DockLink.LayoutUpdated += (_, _) =>
        {
            if (!DockLink.IsVisible) return;
            DockLink.Update(containerList, DockNavigation, PreviewPane, ActionScroll, AddPreviewColumn, ActionInspector);
        };
        containerList.SelectionChanged += (_, _) =>
        {
            if (!loadingContainers) NavigateTo(containerList.SelectedItem);
        };
        var remove = new C.MenuItem { Header = "Remove dock…", InputGestureText = "Delete" };
        remove.Click += (_, _) =>
        {
            if (remove.Tag is string id) Act(() => RemoveDock(id));
        };
        containerList.ContextMenu = new C.ContextMenu { Items = { remove } };
        containerList.ContextMenuOpening += (_, e) =>
        {
            // Only a dock row owns this menu. A right-click on a child must never remove its parent.
            var item = e.CursorLeft < 0 && e.CursorTop < 0 ? containerList.SelectedItem :
                (C.ItemsControl.ContainerFromElement(containerList, e.OriginalSource as W.DependencyObject) as C.ListBoxItem)?.Content;
            remove.Tag = (item as SpellBarContainer)?.Id;
            if (remove.Tag is null) e.Handled = true;
        };
        containerList.PreviewKeyDown += (_, e) =>
        {
            if (FromSettingsGear(e.OriginalSource)) return;
            if (e.Key is I.Key.Enter or I.Key.Space && containerList.SelectedItem is { } item)
            { NavigateTo(item); e.Handled = true; }
            if (e.Key == I.Key.Delete && !e.IsRepeat && I.Keyboard.Modifiers == I.ModifierKeys.None &&
                containerList.SelectedItem is SpellBarContainer dock)
            { e.Handled = true; Act(() => RemoveDock(dock.Id)); }
        };
        containerList.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (FromSettingsGear(e.OriginalSource)) return;
            if (C.ItemsControl.ContainerFromElement(containerList, e.OriginalSource as W.DependencyObject)
                is C.ListBoxItem { IsSelected: true } row)
            { NavigateTo(row.Content); e.Handled = true; }
        };
        DockInspectorBody.Child = containerEditor;
        containerEditor.Content = containerBody;
        UpdateZoomLabel();
        ActionRows.SizeChanged += (_, _) => UpdateZoomLabel();
        DockFit.SizeChanged += (_, _) => UpdateZoomLabel();
        RefreshNavigation();
    }

    private W.FrameworkElement? ActionInspector => AddInspector.IsVisible || ColumnTools.IsVisible ? null
        : AttachedInspector.IsVisible ? AttachedInspector
        : AbilityPanel.SelectedSpellSettings.IsVisible ? SpellWorkspace : null;

    private void NavigateTo(object? item)
    {
        if (item is SpellBarContainer dock) OpenContainerSettings(dock, expand: false);
        else if (item is DockColumnLink column) SelectPreviewColumn(column.Id, ColumnView.Preview);
        else if (item is SharedGroupsLink groups) OpenSharedGroups(groups.DockId, groups.Side);
        else return;
        // Reveal an offscreen frame on explicit navigation only. Subsequent
        // scrolling, polling and preview rebuilds must not pull it back.
        DockLink.Target?.BringIntoView();
    }

    private void OpenSharedGroups(string id, SpellDockSide side, string? groupId = null, bool adding = false)
    {
        if (!containers.Any(c => c.Id == id && c.BarIds.Length > 0) || !LeaveAttached()) return;
        selectedContainerId = id;
        dockSelection = groupId;
        ShowContainerEditor(side, adding);
    }

    private void RefreshNavigation()
    {
        var dock = SelectedContainer;
        var rows = new List<object>();
        foreach (var entry in containers)
        {
            rows.Add(entry);
            if (entry.Id != dock?.Id) continue;
            foreach (string id in entry.BarIds)
                if (definitions.FirstOrDefault(b => b.Id == id) is { } bar)
                {
                    int count = ActionDocks.Items(bar).Length;
                    var detail = !string.IsNullOrWhiteSpace(bar.Name) ? bar.Name : count == 1 ? "1 action" : $"{count} actions";
                    rows.Add(new DockColumnLink(id, bar.CharacterPersona, detail));
                }
            if (entry.BarIds.Length > 0)
                foreach (var side in DockEdges)
                    if (HasButtonsOn(entry, side)) rows.Add(new SharedGroupsLink(entry.Id, side));
        }
        bool inDock = dock is not null && dock != pendingDock;
        if (dock is not { BarIds.Length: > 0 }) selectedEdge = null;
        var edgeRow = rows.OfType<SharedGroupsLink>().FirstOrDefault(row => row.Side == selectedEdge);
        bool focused = containerList.IsKeyboardFocusWithin;
        var previousSelection = containerList.SelectedItem;
        bool rebuild = !rows.SequenceEqual(containerList.Items.Cast<object>());
        loadingContainers = true;
        try
        {
            if (rebuild)
            {
                var groups = new NavigationGroups(rows.Count > containers.Count ? dock?.Id : null);
                containerList.ItemsSource = new W.Data.ListCollectionView(rows) { GroupDescriptions = { groups } };
            }
            if (selected is not null)
                containerList.SelectedItem = rows.OfType<DockColumnLink>().FirstOrDefault(row => row.Id == selected.Id);
            else containerList.SelectedItem = edgeRow is not null ? edgeRow : inDock ? dock : null;
        }
        finally { loadingContainers = false; }
        if (!focused && containerList.SelectedItem is { } active && !Equals(previousSelection, active))
            containerList.ScrollIntoView(active);
        // A regroup can return focus to the list itself while replacing the focused row.
        if (focused && (rebuild || !containerList.IsKeyboardFocusWithin) && containerList.SelectedItem is { } current)
        {
            containerList.ScrollIntoView(current);
            containerList.UpdateLayout();
            if (containerList.ItemContainerGenerator.ContainerFromItem(current) is C.ListBoxItem row) row.Focus();
        }
        UpdateUndoPanel();
        UpdateColumnCommands();
        DockCrumb.Visibility = inDock ? W.Visibility.Visible : W.Visibility.Collapsed;
        DockCrumb.Content = dock?.Name;
        DockCrumb.ToolTip = "Dock settings · " + dock?.Name;
        ColumnCrumb.Text = selectedEdge is { } edge ? "›  " + SpellDockGroup.EdgeLabel(edge) : selected is null ? "" : (inDock ? "›  " : "") + selected.EditorName;
        ColumnCrumb.ToolTip = ColumnCrumb.Text;
    }

    private void ToggleColumns_Click(object sender, W.RoutedEventArgs e) => OpenColumnTools(manage: true);
    private void NewDock_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (!LeaveAttached()) return;
        CloseColumnTools();
        if (SelectedContainer is not null || selected is not null) CreateContainer();
        if (setupChoices.Values.FirstOrDefault() is { } first) first.Focus();
        else SetupName.Focus();
    });
    private void AddPreviewColumn_Click(object sender, W.RoutedEventArgs e) => OpenColumnTools(manage: false);
    private void DockCrumb_Click(object sender, W.RoutedEventArgs e)
    {
        CloseColumnTools();
        if (SelectedContainer is { } dock) OpenContainerSettings(dock);
        containerEditor.ScrollToHome();
    }

    private void SelectPreviewColumn(string id, ColumnView view = ColumnView.Settings)
    {
        if (definitions.FirstOrDefault(b => b.Id == id) is not { } bar || !LeaveAttached()) return;
        CloseAddPicker();
        columnView = view;
        if (view != ColumnView.Actions) { CancelSpellRecording(); AbilityPanel.ChooseSpellKey.IsOpen = false; }
        CloseColumnTools();
        if (selected?.Id != id) OverlayList.SelectedItem = bar;
        else
        {
            ApplyBarSettingsExpansion();
            RefreshNavigation();
        }
        if (view != ColumnView.Actions)
        {
            ColumnScroll.ScrollToTop();
            previewInlineKey = null;
            SelectRule(-1);
            ShowConfigure();
            RefreshActionRows();
        }
    }
}
