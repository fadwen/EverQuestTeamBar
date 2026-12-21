using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
namespace TeamBar;

internal sealed record DockColumnLink(string Id, string Title, string Detail)
{
    public string Name => Title + " · " + Detail;
}
internal sealed record SharedGroupsLink(string DockId)
{
    public string Name => "Shared controls";
}

public partial class SpellOverlayManagerWindow
{
    // The tree, saved-column library and preview all navigate the same draft.
    // Resolve by ID because editing and autosave replace the underlying records.
    private bool sharedGroupsSelected;
    private void InitializeNavigation()
    {
        containerList.SelectionChanged += (_, _) =>
        {
            if (!loadingContainers) NavigateTo(containerList.SelectedItem);
        };
        containerList.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is I.Key.Enter or I.Key.Space && containerList.SelectedItem is { } item)
            { NavigateTo(item); e.Handled = true; }
        };
        containerList.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (C.ItemsControl.ContainerFromElement(containerList, e.OriginalSource as W.DependencyObject)
                is C.ListBoxItem { IsSelected: true } row)
            { NavigateTo(row.Content); e.Handled = true; }
        };
        DockInspector.Child = containerEditor;
        containerEditor.Content = containerBody;
        UpdateZoomLabel();
        ActionRows.SizeChanged += (_, _) => UpdateZoomLabel();
        DockFit.SizeChanged += (_, _) => UpdateZoomLabel();
        RefreshNavigation();
    }

    private void NavigateTo(object? item)
    {
        if (item is SpellBarContainer dock) OpenContainerSettings(dock);
        else if (item is DockColumnLink column) SelectPreviewColumn(column.Id);
        else if (item is SharedGroupsLink groups) OpenSharedGroups(groups.DockId);
    }

    private void OpenSharedGroups(string id)
    {
        selectedContainerId = id;
        ShowContainerEditor(shared: true);
        var host = sharedDockHost;
        Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (host is not null && host == sharedDockHost && sharedGroupsSelected)
                host.BringIntoView(new W.Rect(0, 0, host.ActualWidth, Math.Min(host.ActualHeight, containerEditor.ViewportHeight)));
        }));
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
            if (entry.DockGroups is { Length: > 0 }) rows.Add(new SharedGroupsLink(entry.Id));
        }
        bool inDock = dock is not null;
        if (dock?.DockGroups is not { Length: > 0 }) sharedGroupsSelected = false;
        bool focused = containerList.IsKeyboardFocusWithin;
        loadingContainers = true;
        try
        {
            if (!rows.SequenceEqual(containerList.Items.Cast<object>()))
                containerList.ItemsSource = rows;
            if (selected is not null)
                containerList.SelectedItem = rows.OfType<DockColumnLink>().FirstOrDefault(row => row.Id == selected.Id);
            else containerList.SelectedItem = sharedGroupsSelected ? rows.OfType<SharedGroupsLink>().Single() : dock;
        }
        finally { loadingContainers = false; }
        if (focused && !containerList.IsKeyboardFocusWithin && containerList.SelectedItem is { } current)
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
        ColumnCrumb.Text = sharedGroupsSelected ? "›  Shared controls" : selected is null ? "" : (inDock ? "›  " : "") + selected.EditorName;
        ColumnCrumb.ToolTip = ColumnCrumb.Text;
        AddPreviewAction.Visibility = selected is null ? W.Visibility.Collapsed : W.Visibility.Visible;
    }

    private void ToggleColumns_Click(object sender, W.RoutedEventArgs e) => OpenColumnTools(manage: true);
    private void NewDock_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (!LeaveAttached()) return;
        CreateContainer();
        if (containerBody.Children.OfType<C.TextBox>().FirstOrDefault() is { } name)
        {
            name.SelectAll();
            name.Focus();
        }
    });
    private void AddPreviewColumn_Click(object sender, W.RoutedEventArgs e) => OpenColumnTools(manage: false);
    private void DockCrumb_Click(object sender, W.RoutedEventArgs e)
    {
        CloseColumnTools();
        if (SelectedContainer is { } dock) OpenContainerSettings(dock);
        containerEditor.ScrollToHome();
    }

    private void SelectPreviewColumn(string id, bool settings = true)
    {
        CloseAddPicker();
        if (attached?.Pending != true) CloseAttached();
        if (definitions.FirstOrDefault(b => b.Id == id) is not { } bar) return;
        if (settings) { CancelSpellRecording(); ChooseSpellKey.IsOpen = false; expandedBarSettings.Add(id); }
        else expandedBarSettings.Remove(id);
        CloseColumnTools();
        if (selected?.Id != id) OverlayList.SelectedItem = bar;
        else
        {
            ApplyBarSettingsExpansion();
            RefreshNavigation();
        }
        if (settings)
        {
            ColumnScroll.ScrollToTop();
            previewInlineKey = null;
            SelectRule(-1);
            ShowConfigure();
            RefreshActionRows();
        }
    }
}
