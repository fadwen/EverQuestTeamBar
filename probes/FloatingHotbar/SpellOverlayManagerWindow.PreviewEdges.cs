using W = System.Windows;
using C = System.Windows.Controls;
using P = System.Windows.Controls.Primitives;
using D = System.Windows.Documents;
using I = System.Windows.Input;
using M = System.Windows.Media;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private C.ControlTemplate? previewEdgeTemplate;
    private sealed record PreviewColumnDrag(C.Border Source, string Id);

    private void WireColumnEdges(C.Border frame, C.Button nameplate, SpellOverlayDefinition bar, SpellBarContainer dock)
    {
        var body = (C.StackPanel)frame.Child;
        int row = body.Children.IndexOf(nameplate);
        var header = new C.DockPanel { Margin = nameplate.Margin };
        body.Children.RemoveAt(row);
        nameplate.Margin = new(0);
        // DockPanel lays out the right-hand × first. Tab through this header
        // in reading order without moving it ahead of previous columns.
        I.KeyboardNavigation.SetTabNavigation(header, I.KeyboardNavigationMode.Local);
        nameplate.TabIndex = 0;
        var remove = new C.Button
        {
            Content = "×", TabIndex = 1, Padding = new(0), FontSize = 18, Width = 28, Margin = new(5, 0, 0, 0),
            ToolTip = "Remove from this dock · Keep the saved column and its actions",
            Background = PreviewBrush(previewTheme.Button), Foreground = PreviewBrush(previewTheme.Text)
        };
        W.Automation.AutomationProperties.SetName(remove, "Remove from this dock · " + bar.EditorName);
        RegisterPreviewControl(remove, "remove:" + bar.Id);
        void Remove() => Act(() => RemoveFromPreview(ColumnControl(bar.Id), () => RemoveContainerBar(bar.Id)));
        remove.Click += (_, e) =>
        {
            e.Handled = true;
            if (frame.IsDescendantOf(ActionRows)) Remove();
        };
        C.DockPanel.SetDock(remove, C.Dock.Right);
        header.Children.Add(remove);
        header.Children.Add(nameplate);
        body.Children.Insert(row, header);
        if (dock.BarIds.Length > 1) WireColumnReorder(frame, nameplate, bar, dock);

        // Keep the grips in the frame padding, clear of action tiles and the nameplate.
        frame.Child = null;
        var grid = new C.Grid();
        grid.Children.Add(body);
        frame.Child = grid;
        var left = PreviewColumnEdge(frame, bar, true);
        var right = PreviewColumnEdge(frame, bar, false);
        grid.Children.Add(left);
        grid.Children.Add(right);
        var hint = "Enter to edit · Delete to remove from this dock\nCtrl + Left/Right to resize · Hold Shift for fine adjustment";
        if (dock.BarIds.Length > 1) hint += "\nDrag or use Alt + Left/Right to move this column";
        nameplate.ToolTip = bar.EditorName + "\n" + hint;
        W.Automation.AutomationProperties.SetHelpText(nameplate, hint);
        nameplate.PreviewKeyDown += (_, e) =>
        {
            if (IsPreviewDelete(nameplate, e)) { Remove(); return; }
            var key = e.Key == I.Key.System ? e.SystemKey : e.Key;
            if (key is not (I.Key.Left or I.Key.Right)) return;
            var modifiers = I.Keyboard.Modifiers;
            int direction = key == I.Key.Left ? -1 : 1;
            if (modifiers == I.ModifierKeys.Alt)
            {
                int destination = Array.IndexOf(dock.BarIds, bar.Id) + direction;
                if (destination >= 0 && destination < dock.BarIds.Length)
                    EditPreviewColumn(frame, bar.Id, null, () => ReorderDockColumn(bar.Id, destination));
            }
            else if ((modifiers & ~I.ModifierKeys.Shift) == I.ModifierKeys.Control)
                ResizeWithKeyboard(frame, bar, null, direction, modifiers);
            else return;
            e.Handled = true;
        };
    }

    private static string EdgeControl(string id, bool left) => (left ? "left:" : "right:") + id;

    private void EditPreviewColumn(C.Border frame, string id, bool? left, Action edit)
    {
        if (!frame.IsEnabled || !frame.IsDescendantOf(ActionRows)) return;
        Act(edit);
        FocusPreview(left.HasValue ? EdgeControl(id, left.Value) : ColumnControl(id));
    }

    private void ResizeWithKeyboard(C.Border frame, SpellOverlayDefinition bar, bool? left, int direction, I.ModifierKeys modifiers)
    {
        int step = (modifiers & I.ModifierKeys.Shift) == 0 ? 10 : 1;
        int width = ResizedColumnWidth(bar.Width, direction * step, left == true);
        if (width != bar.Width) EditPreviewColumn(frame, bar.Id, left, () => CommitColumnWidth(bar.Id, width));
    }

    private sealed class ColumnWidthCue(C.Border frame, M.Brush brush, bool left) : D.Adorner(frame)
    {
        internal int Delta;
        protected override void OnRender(M.DrawingContext context)
        {
            double x = left ? -Delta : AdornedElement.RenderSize.Width + Delta;
            context.DrawLine(new(brush, 3), new(x, 0), new(x, AdornedElement.RenderSize.Height));
        }
    }

    private P.Thumb PreviewColumnEdge(C.Border frame, SpellOverlayDefinition bar, bool left)
    {
        var edge = new P.Thumb
        {
            Width = 7, Margin = new(-7, -6, -7, -6), HorizontalAlignment = left ? W.HorizontalAlignment.Left : W.HorizontalAlignment.Right,
            Cursor = I.Cursors.SizeWE, Focusable = true, Foreground = PreviewBrush(previewTheme.Accent),
            Template = previewEdgeTemplate ??= SpellOverlayWindow.ColumnEdgeTemplate(),
            ToolTip = "Drag or press Left/Right to move this edge · Shift for fine adjustment · Esc cancels a drag"
        };
        W.Automation.AutomationProperties.SetName(edge, "Resize " + bar.EditorName + " from " + (left ? "left" : "right") + " border");
        RegisterPreviewControl(edge, EdgeControl(bar.Id, left));
        W.Automation.AutomationProperties.SetHelpText(edge, (string)edge.ToolTip);
        ColumnWidthCue? cue = null;
        D.AdornerLayer? layer = null;
        edge.DragStarted += (_, e) =>
        {
            edge.Focus();
            cue = new(frame, edge.Foreground, left) { IsHitTestVisible = false };
            layer = D.AdornerLayer.GetAdornerLayer(frame);
            layer?.Add(cue);
            e.Handled = true;
        };
        edge.DragDelta += (_, e) =>
        {
            if (cue is null) return;
            // Thumb reports the displacement from its press point in local units, already corrected
            // for the Viewbox, dock scale and monitor DPI. Keep the grip stationary until release.
            int width = ResizedColumnWidth(bar.Width, e.HorizontalChange, left);
            cue.Delta = width - bar.Width;
            cue.InvalidateVisual();
            PreviewZoomStatus.Text = $"Width · {width}";
            e.Handled = true;
        };
        edge.DragCompleted += (_, e) =>
        {
            if (cue is null) return;
            int delta = cue.Delta;
            layer?.Remove(cue);
            layer = null;
            cue = null;
            UpdateZoomLabel();
            if (!e.Canceled && delta != 0 && frame.IsDescendantOf(ActionRows))
                EditPreviewColumn(frame, bar.Id, left, () => CommitColumnWidth(bar.Id, bar.Width + delta));
            e.Handled = true;
        };
        edge.PreviewKeyDown += (_, e) =>
        {
            if (edge.IsDragging && e.Key == I.Key.Escape) { edge.CancelDrag(); e.Handled = true; }
            if (edge.IsDragging || e.Key is not (I.Key.Left or I.Key.Right) || (I.Keyboard.Modifiers & ~I.ModifierKeys.Shift) != 0) return;
            ResizeWithKeyboard(frame, bar, left, e.Key == I.Key.Left ? -1 : 1, I.Keyboard.Modifiers);
            e.Handled = true;
        };
        return edge;
    }

    private static int PreviewColumnDestination(int source, int target, bool after)
    {
        int slot = after ? target + 1 : target;
        return slot > source ? slot - 1 : slot;
    }

    private void WireColumnReorder(C.Border frame, C.Button nameplate, SpellOverlayDefinition bar, SpellBarContainer dock)
    {
        var face = new C.DockPanel();
        face.Children.Add(new C.TextBlock { Text = "⠿", Margin = new(5, 0, 0, 0), FontSize = 16,
            Foreground = PreviewBrush(previewTheme.Accent), VerticalAlignment = W.VerticalAlignment.Center });
        var plate = (W.UIElement)nameplate.Content;
        nameplate.Content = null;
        face.Children.Add(plate);
        nameplate.Content = face;
        W.Point? press = null;
        nameplate.PreviewMouseLeftButtonDown += (_, e) => press = e.GetPosition(ActionScroll);
        nameplate.LostMouseCapture += (_, _) => press = null;
        nameplate.PreviewMouseMove += (_, e) =>
        {
            if (press is not { } start || !nameplate.IsMouseCaptured || e.LeftButton != I.MouseButtonState.Pressed) return;
            var delta = e.GetPosition(ActionScroll) - start;
            if (Math.Abs(delta.X) < W.SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < W.SystemParameters.MinimumVerticalDragDistance) return;
            nameplate.ReleaseMouseCapture();
            e.Handled = true;
            var data = new W.DataObject(typeof(PreviewColumnDrag), new PreviewColumnDrag(frame, bar.Id));
            try { W.DragDrop.DoDragDrop(nameplate, data, W.DragDropEffects.Move); }
            finally { ClearDropLine(); }
        };
        frame.AllowDrop = true;
        void Drag(W.DragEventArgs e, bool drop)
        {
            if (e.Data.GetData(typeof(PreviewColumnDrag)) is not PreviewColumnDrag drag) return;
            ClearDropLine();
            e.Handled = true;
            e.Effects = W.DragDropEffects.None;
            if (!drag.Source.IsDescendantOf(ActionRows) || !frame.IsDescendantOf(ActionRows) ||
                SelectedContainer is not { } current || current.Id != dock.Id || !current.BarIds.SequenceEqual(dock.BarIds)) return;
            int source = Array.IndexOf(dock.BarIds, drag.Id);
            int target = Array.IndexOf(dock.BarIds, bar.Id);
            if (source < 0 || target < 0) return;
            bool after = e.GetPosition(frame).X >= frame.ActualWidth / 2;
            int destination = PreviewColumnDestination(source, target, after);
            e.Effects = W.DragDropEffects.Move;
            if (drop)
            {
                if (destination != source) EditPreviewColumn(frame, drag.Id, null, () => ReorderDockColumn(drag.Id, destination));
                return;
            }
            if (destination != source)
            {
                dropLine = new(frame, after, PreviewBrush(previewTheme.Accent), true) { IsHitTestVisible = false };
                D.AdornerLayer.GetAdornerLayer(frame)?.Add(dropLine);
            }
            if (Environment.TickCount64 - lastDragScroll < 75) return;
            lastDragScroll = Environment.TickCount64;
            double x = e.GetPosition(ActionScroll).X;
            if (x < 28) ActionScroll.ScrollToHorizontalOffset(ActionScroll.HorizontalOffset - 20);
            else if (x > ActionScroll.ActualWidth - 28) ActionScroll.ScrollToHorizontalOffset(ActionScroll.HorizontalOffset + 20);
        }
        // Tunnel column drops before the individual action tiles see them.
        frame.PreviewDragOver += (_, e) => Drag(e, false);
        frame.PreviewDragLeave += (_, _) => ClearDropLine();
        frame.PreviewDrop += (_, e) => Drag(e, true);
    }
}
