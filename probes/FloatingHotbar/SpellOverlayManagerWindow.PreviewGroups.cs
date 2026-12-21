using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private W.FrameworkElement WrapPreviewGroups(SpellBarContainer dock, W.FrameworkElement center, Action selectShared)
    {
        var groups = (dock.DockGroups ?? []).Where(g => g.Side != SpellDockSide.Inline && g.ButtonIds.Length > 0).ToArray();
        if (groups.Length == 0) return center;

        var grid = new C.Grid();
        for (int i = 0; i < 3; i++)
        {
            grid.ColumnDefinitions.Add(new() { Width = W.GridLength.Auto });
            grid.RowDefinitions.Add(new() { Height = W.GridLength.Auto });
        }
        C.Grid.SetRow(center, 1);
        C.Grid.SetColumn(center, 1);
        grid.Children.Add(center);
        foreach (var side in groups.GroupBy(g => g.Side))
        {
            var stack = new C.StackPanel { HorizontalAlignment = W.HorizontalAlignment.Left, VerticalAlignment = W.VerticalAlignment.Top };
            C.Grid.SetColumn(stack, side.Key == SpellDockSide.Left ? 0 : side.Key == SpellDockSide.Right ? 2 : 1);
            C.Grid.SetRow(stack, side.Key == SpellDockSide.Top ? 0 : side.Key == SpellDockSide.Bottom ? 2 : 1);
            grid.Children.Add(stack);
            foreach (var group in side)
            {
                var panel = PreviewSharedGroup(group.CompactColumns(), dock);
                panel.Click += (_, e) =>
                {
                    e.Handled = true;
                    if (!panel.IsEnabled || !panel.IsDescendantOf(ActionRows) || !LeaveAttached()) return;
                    dockSelection = group.Id;
                    selectShared();
                    FocusPreview(W.Automation.AutomationProperties.GetAutomationId(panel));
                };
                stack.Children.Add(panel);
            }
        }
        return grid;
    }

    private C.Button PreviewSharedGroup(SpellDockGroup group, SpellBarContainer dock)
    {
        string groupId = $"shared:{dock.Id}:{group.Id}";
        bool current = sharedGroupsSelected && dockSelection == group.Id;
        var content = new C.StackPanel();
        if (!string.IsNullOrWhiteSpace(group.Name))
            content.Children.Add(new C.TextBlock
            {
                Text = group.Name, FontSize = 11, Foreground = PreviewBrush(previewTheme.Accent),
                TextWrapping = W.TextWrapping.NoWrap, TextTrimming = W.TextTrimming.CharacterEllipsis, Margin = new(3, 3, 3, 8)
            });

        // Preserve intentionally vacant rows. Sample all configured buttons, even for offline personas.
        var cells = new C.Grid();
        for (int i = 0; i < group.Columns; i++) cells.ColumnDefinitions.Add(new());
        foreach (var placement in group.PositionedLayout)
        {
            int row = placement.Row!.Value;
            while (cells.RowDefinitions.Count <= row) cells.RowDefinitions.Add(new() { Height = W.GridLength.Auto, MinHeight = 48 });
            var saved = savedDockButtons.FirstOrDefault(b => b.Value.Id == placement.ButtonId)?.Value;
            var cell = new C.Border
            {
                Background = PreviewBrush(previewTheme.Button), BorderBrush = PreviewBrush(previewTheme.ButtonBorder),
                BorderThickness = new(1), CornerRadius = new(5), Padding = new(8), Margin = new(3), MinHeight = 42,
                Child = SpellOverlayWindow.DockButtonFace(saved?.Label ?? "Missing button", saved?.Icon,
                    EqIconArtwork.Shared, PreviewBrush(previewTheme.Text), previewTheme)
            };
            DescribeSample(cell, null, saved, saved?.ManagementName ?? "Missing button");
            W.FrameworkElement slot = cell;
            if (saved != null)
            {
                var edit = new C.Button { Content = cell, Padding = new(0), BorderThickness = new(0),
                    Background = M.Brushes.Transparent, HorizontalContentAlignment = W.HorizontalAlignment.Stretch,
                    ToolTip = cell.ToolTip };
                string id = groupId + ":" + saved.Id;
                RegisterPreviewControl(edit, id, current && attached is { SharedDock: true } open &&
                    open.Group.Id == group.Id && open.Source.Value.Id == saved.Id);
                W.Automation.AutomationProperties.SetName(edit, "Edit shared action " + saved.ManagementName);
                edit.ToolTip += "\nEnter to edit · Delete to remove from " + group.EditorName;
                cell.ToolTip = null;
                W.Automation.AutomationProperties.SetHelpText(edit, edit.ToolTip.ToString());
                edit.Click += (_, e) =>
                {
                    e.Handled = true;
                    if (!edit.IsEnabled || !edit.IsDescendantOf(ActionRows) || SelectedContainer?.Id != dock.Id || !LeaveAttached()) return;
                    dockSelection = group.Id;
                    OpenSharedGroups(dock.Id);
                    Act(() => OpenAttached(group, saved.Id));
                    RefreshActionRows();
                    FocusPreview(id);
                };
                edit.PreviewKeyDown += (_, e) =>
                {
                    if (!IsPreviewDelete(edit, e)) return;
                    Act(() => RemoveFromPreview(id, () =>
                    {
                        if (SelectedContainer?.Id != dock.Id) return;
                        dockSelection = group.Id;
                        OpenSharedGroups(dock.Id);
                        if (SelectedDock is not { } active || active.Id != group.Id || !active.ButtonIds.Contains(saved.Id)) return;
                        // Match the group editor's placement-only removal, including sparse rows.
                        MoveDockGroup(active.WithLayout(ButtonColumns.Remove(active.Layout, saved.Id, keepRows: active.Columns > 1)));
                        FillDockOrder();
                    }));
                };
                slot = edit;
            }
            C.Grid.SetRow(slot, row);
            C.Grid.SetColumn(slot, placement.Column);
            cells.Children.Add(slot);
        }
        content.Children.Add(cells);

        // As in RenderDockGroups, the shared group's scale is independent of the outer dock scale.
        var panel = new C.Button
        {
            Content = content, Width = group.Columns * 112, Padding = new(0), HorizontalContentAlignment = W.HorizontalAlignment.Stretch,
            Background = PreviewBrush(previewTheme.Bar), ToolTip = "Edit shared group · " + group.EditorName,
            LayoutTransform = new M.ScaleTransform(group.Scale / dock.Scale, group.Scale / dock.Scale),
            Margin = group.Side switch
            {
                SpellDockSide.Left => new(0, 0, 8, 8), SpellDockSide.Right => new(8, 0, 0, 8),
                SpellDockSide.Top => new(0, 0, 0, 8), _ => new(0, 8, 0, 0)
            }
        };
        panel.Resources["Line"] = PreviewBrush(current ? previewTheme.Accent : previewTheme.BarBorder);
        panel.Resources["Accent"] = PreviewBrush(previewTheme.Accent);
        RegisterPreviewControl(panel, groupId, current && attached == null);
        W.Automation.AutomationProperties.SetName(panel, "Edit shared group " + group.EditorName);
        return panel;
    }
}
