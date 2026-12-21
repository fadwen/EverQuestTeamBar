using W = System.Windows;
using C = System.Windows.Controls;
using P = System.Windows.Controls.Primitives;
using I = System.Windows.Input;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestPreviewColumnEdges(Action<bool, string> check)
    {
        UpdateLayout();
        var dock = SelectedContainer!;
        var bar = definitions.Single(b => b.Id == dock.BarIds[1]);
        var widths = definitions.ToDictionary(b => b.Id, b => b.Width);
        C.Border Frame() => OverlayTestControls(ActionRows).OfType<C.Border>()
            .Single(f => f.Tag is SpellOverlayDefinition b && b.Id == bar.Id);
        P.Thumb Edge(bool left) => OverlayTestControls(Frame()).OfType<P.Thumb>()
            .Single(e => e.HorizontalAlignment == (left ? W.HorizontalAlignment.Left : W.HorizontalAlignment.Right));
        int Width() => definitions.Single(b => b.Id == bar.Id).Width;
        void Drag(bool fromLeft, double delta, bool cancel = false)
        {
            int initial = Width();
            var edge = Edge(fromLeft);
            edge.RaiseEvent(new P.DragStartedEventArgs(0, 0) { RoutedEvent = P.Thumb.DragStartedEvent });
            foreach (double distance in new[] { delta / 2, delta })
                edge.RaiseEvent(new P.DragDeltaEventArgs(distance, 0) { RoutedEvent = P.Thumb.DragDeltaEvent });
            check(initial == Width(), "A column drag previews width without changing the underlying definition until release.");
            edge.RaiseEvent(new P.DragCompletedEventArgs(delta, 0, cancel) { RoutedEvent = P.Thumb.DragCompletedEvent });
            UpdateLayout();
        }
        var frame = Frame();
        var left = Edge(true); var right = Edge(false);
        bool Hits(P.Thumb edge) => frame.InputHitTest(edge.TranslatePoint(
            new(edge.ActualWidth / 2, edge.ActualHeight / 2), frame)) is W.UIElement hit &&
            (hit == edge || hit.IsDescendantOf(edge));
        check(left.IsVisible && right.IsVisible && left.Focusable && right.Focusable &&
            Hits(left) && Hits(right) &&
            Math.Abs(left.TranslatePoint(new(0, 0), frame).X) <= 1 &&
            Math.Abs(right.TranslatePoint(new(right.ActualWidth, 0), frame).X - frame.ActualWidth) <= 1,
            "Both resize controls sit on the column edges at the fitted preview scale.");
        check(OverlayTestControls(frame).OfType<C.Button>()
            .Any(b => W.Automation.AutomationProperties.GetName(b) == "Remove from this dock · " + bar.EditorName),
            "Each preview header exposes a named, non-destructive removal command.");
        check(PreviewColumnDestination(0, 2, true) == 2 && PreviewColumnDestination(2, 0, false) == 0 &&
            PreviewColumnDestination(0, 1, false) == 0 && PreviewColumnDestination(1, 1, true) == 1,
            "Header drop slots resolve in both directions, including no-op drops next to the source.");
        Drag(true, -70, cancel: true);
        check(Width() == bar.Width, "Cancelling a preview resize retains the original column width.");
        Drag(true, -52);
        check(Width() == bar.Width + 52 && definitions.Where(b => b.Id != bar.Id).All(b => b.Width == widths[b.Id]),
            "Dragging the left edge outward widens only the intended column.");
        Drag(false, -52);
        check(Width() == bar.Width && ResizedColumnWidth(bar.Width, 999, true) == 260 &&
            ResizedColumnWidth(bar.Width, 999, false) == 700, "The preview uses the same width limits as live columns.");
        void Nudge(int direction)
        {
            var current = Frame();
            ResizeWithKeyboard(current, (SpellOverlayDefinition)current.Tag, false, direction, I.ModifierKeys.Shift);
            UpdateLayout();
        }
        Nudge(1);
        check(Width() == bar.Width + 1, "Shift and an arrow allow a one-unit keyboard width adjustment.");
        Nudge(-1);
        check(definitions.All(b => b.Width == widths[b.Id]) && SelectedContainer!.BarIds.SequenceEqual(dock.BarIds),
            "Keyboard resizing can restore the exact widths without changing column order.");
    }
}
