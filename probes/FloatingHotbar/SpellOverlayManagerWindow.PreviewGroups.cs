using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private W.FrameworkElement WrapPreviewGroups(SpellBarContainer dock, W.FrameworkElement center)
    {
        var groups = (dock.DockGroups ?? []).Where(g => g.ButtonIds.Length > 0).ToLookup(g => g.Side);
        var grid = new C.Grid();
        for (int i = 0; i < 3; i++)
        {
            grid.ColumnDefinitions.Add(new() { Width = W.GridLength.Auto });
            grid.RowDefinitions.Add(new() { Height = W.GridLength.Auto });
        }
        C.Grid.SetRow(center, 1);
        C.Grid.SetColumn(center, 1);
        grid.Children.Add(center);
        foreach (var side in DockEdges)
        {
            void Place(W.FrameworkElement element)
            {
                C.Grid.SetColumn(element, side == SpellDockSide.Left ? 0 : side == SpellDockSide.Right ? 2 : 1);
                C.Grid.SetRow(element, side == SpellDockSide.Top ? 0 : side == SpellDockSide.Bottom ? 2 : 1);
                grid.Children.Add(element);
            }
            if (!groups.Contains(side))
            {
                var add = PreviewAddButton($"Add shared controls on the {side.ToString().ToLowerInvariant()}",
                    $"add-shared:{dock.Id}:{side}", true, () => AddSharedAction(dock.Id, side));
                add.Margin = side is SpellDockSide.Left or SpellDockSide.Right ? new(5, 0, 5, 0) : new(0, 5, 0, 5);
                add.LayoutTransform = previewAddScale;
                // Route across the empty part of the strip, clear of the plus itself.
                var glyph = new C.TextBlock { Text = "+", Foreground = add.Foreground, FontSize = add.FontSize };
                add.Content = glyph;
                DockLink.Obstacles.Add(glyph);
                Place(add);
                continue;
            }
            var stack = new C.StackPanel { HorizontalAlignment = W.HorizontalAlignment.Left, VerticalAlignment = W.VerticalAlignment.Top };
            Place(stack);
            // Turn past the widest group so the line clears its neighbors on this edge.
            if (selectedEdge == side) DockLink.ActionFrame = stack;
            foreach (var group in groups[side])
            {
                // Keep saved column indices so the preview can fill gaps.
                var panel = PreviewSharedGroup(group, dock);
                panel.Click += (_, e) =>
                {
                    e.Handled = true;
                    if (!panel.IsEnabled || !panel.IsDescendantOf(ActionRows) || !LeaveAttached()) return;
                    OpenSharedGroups(dock.Id, group.Side, group.Id);
                    FocusPreview(W.Automation.AutomationProperties.GetAutomationId(panel));
                };
                stack.Children.Add(panel);
            }
        }
        return grid;
    }

    private void AddSharedAction(string dockId, SpellDockSide side, SpellDockGroup? group = null,
        int column = 0, bool newColumn = false, int? row = null)
    {
        if (SelectedContainer is not { BarIds.Length: > 0 } dock || dock.Id != dockId) return;
        var groups = dock.DockGroups ?? [];
        var current = group == null ? groups.FirstOrDefault(g => g.Side == side) : groups.FirstOrDefault(g => g.Id == group.Id);
        if (group != null && !SameColumnLayout(current, group))
            throw new InvalidOperationException("This group changed. Choose the row or column again.");
        OpenSharedGroups(dockId, side, current?.Id, adding: true);
        if (selectedEdge != side || dockContainerId != dockId) return;
        OpenActionPicker(null, null, dockId, side, group?.Id, null, column, newColumn, row);
    }

    private C.Button PreviewSharedGroup(SpellDockGroup group, SpellBarContainer dock)
    {
        string groupId = $"shared:{dock.Id}:{group.Id}";
        bool current = selectedEdge == group.Side && dockSelection == group.Id;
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
        var placements = group.PositionedLayout;
        foreach (var placement in placements)
        {
            int row = placement.Row!.Value;
            while (cells.RowDefinitions.Count <= row) cells.RowDefinitions.Add(new() { Height = W.GridLength.Auto, MinHeight = 48 });
            var saved = savedDockButtons.FirstOrDefault(b => b.Value.Id == placement.ButtonId)?.Value;
            var cell = new C.Border
            {
                Background = PreviewBrush(previewTheme.Button), BorderBrush = PreviewBrush(previewTheme.ButtonBorder),
                BorderThickness = new(1), CornerRadius = new(5), Padding = new(8), Margin = new(3), MinHeight = 42
            };
            cell.Child = SpellOverlayWindow.SavedFace(cell, previewTheme, saved?.Label ?? "Missing button", saved?.Icon,
                saved?.Cooldown, OverlayButtonView.Compact, PreviewBrush(previewTheme.Text), PreviewReuse, shared: true);
            DescribeSample(cell, null, saved, saved?.ManagementName ?? "Missing button");
            W.FrameworkElement slot = cell;
            if (saved != null || dockLibraryError == null)
            {
                var edit = new C.Button { Content = cell, Padding = new(0), BorderThickness = new(0),
                    Background = M.Brushes.Transparent, HorizontalContentAlignment = W.HorizontalAlignment.Stretch,
                    ToolTip = cell.ToolTip };
                string id = groupId + ":" + placement.ButtonId;
                bool editing = current && attached is { SharedDock: true } open && open.OwnerId == dock.Id &&
                    open.Group.Id == group.Id && open.Source.Value.Id == placement.ButtonId;
                RegisterPreviewControl(edit, id, editing);
                if (editing) DockLink.ActionTarget = cell;
                var edge = SpellDockGroup.EdgeLabel(group.Side);
                W.Automation.AutomationProperties.SetName(edit, saved == null ? "Missing button on " + edge : "Edit shared action " + saved.ManagementName);
                edit.ToolTip += (saved == null ? "\n" : "\nEnter to edit · Arrows to select · ") + "Delete to remove from " + edge;
                cell.ToolTip = null;
                W.Automation.AutomationProperties.SetHelpText(edit, edit.ToolTip.ToString());
                void Edit()
                {
                    if (!edit.IsEnabled || !edit.IsDescendantOf(ActionRows) || SelectedContainer?.Id != dock.Id || !LeaveAttached()) return;
                    OpenSharedGroups(dock.Id, group.Side, group.Id);
                    if (saved != null) Act(() => OpenAttached(group, saved.Id));
                    FocusPreview(id);
                }
                if (saved != null) RegisterPreviewAction(edit, group, Edit);
                edit.Click += (_, e) =>
                {
                    e.Handled = true;
                    Edit();
                };
                edit.PreviewKeyDown += (_, e) =>
                {
                    if (!IsPreviewDelete(edit, e)) return;
                    Act(() => RemoveFromPreview(id, () =>
                    {
                        if (SelectedContainer?.Id != dock.Id) return;
                        OpenSharedGroups(dock.Id, group.Side, group.Id);
                        if (SelectedDock is not { } active || active.Id != group.Id || !active.ButtonIds.Contains(placement.ButtonId)) return;
                        // A missing saved button must still be removable from the preview.
                        MoveDockGroup(active.WithLayout(ButtonColumns.Remove(active.Layout, placement.ButtonId, keepRows: active.Columns > 1)));
                        ShowContainerEditor(group.Side);
                    }));
                };
                slot = edit;
            }
            C.Grid.SetRow(slot, row);
            C.Grid.SetColumn(slot, placement.Column);
            cells.Children.Add(slot);
        }
        double extra = SpellOverlayWindow.GroupAddColumnWidth(group);
        SpellOverlayWindow.AddGroupControls(cells, group, placements, extra, (name, column, newColumn, row) =>
            PreviewAddButton(name, $"add-shared:{dock.Id}:{group.Id}:{column}:{row}", false,
                () => AddSharedAction(dock.Id, group.Side, group, column, newColumn, row)));
        content.Children.Add(cells);

        // As in RenderDockGroups, the shared group's scale is independent of the outer dock scale.
        var panel = new C.Button
        {
            Content = content, Width = group.Columns * 112 + extra, Padding = new(0), HorizontalContentAlignment = W.HorizontalAlignment.Stretch,
            Background = PreviewBrush(previewTheme.Bar), ToolTip = "Select " + SpellDockGroup.EdgeLabel(group.Side),
            LayoutTransform = new M.ScaleTransform(group.Scale / dock.Scale, group.Scale / dock.Scale),
            Margin = group.Side switch
            {
                SpellDockSide.Left => new(0, 0, 8, 8), SpellDockSide.Right => new(8, 0, 0, 8),
                SpellDockSide.Top => new(0, 0, 0, 8), _ => new(0, 8, 0, 0)
            }
        };
        if (selectedEdge == group.Side) DockLink.AddTarget(panel, active: current);
        else DockLink.Obstacles.Add(panel);
        panel.Resources["Line"] = PreviewBrush(previewTheme.BarBorder);
        panel.Resources["Accent"] = PreviewBrush(previewTheme.Accent);
        RegisterPreviewControl(panel, groupId, current && attached == null);
        W.Automation.AutomationProperties.SetName(panel, $"Select {SpellDockGroup.EdgeLabel(group.Side)} · {group.EditorName}");
        return panel;
    }
}
