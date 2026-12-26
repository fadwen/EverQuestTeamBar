using W = System.Windows;
using I = System.Windows.Input;

namespace TeamBar;

// Both editors navigate the rendered placements, including wrapped icons,
// full-width rows and independently scaled groups. The preview supplies local
// coordinates and the floating windows share screen coordinates.
internal static class ActionNavigation
{
    internal static bool IsArrow(I.KeyEventArgs e) =>
        e.Key is I.Key.Up or I.Key.Down or I.Key.Left or I.Key.Right &&
        I.Keyboard.Modifiers == I.ModifierKeys.None;

    internal static T? Neighbor<T>(I.Key direction, T source, IEnumerable<T> tiles,
        Func<T, W.Rect> bounds, Func<T, bool> sameGroup) where T : W.FrameworkElement
    {
        bool vertical = direction is I.Key.Up or I.Key.Down;
        bool forward = direction is I.Key.Down or I.Key.Right;
        (double Start, double End, double Cross, double Span) Project(W.Rect rect) =>
            vertical ? (rect.Top, rect.Bottom, rect.Left, rect.Width)
                     : (rect.Left, rect.Right, rect.Top, rect.Height);

        var origin = bounds(source);
        if (origin.IsEmpty) return null;
        var from = Project(origin);
        T? next = null;
        var best = (double.PositiveInfinity, double.PositiveInfinity);
        foreach (var tile in tiles)
        {
            if (tile == source || !tile.IsVisible || !tile.IsEnabled) continue;
            var rect = bounds(tile);
            if (rect.IsEmpty) continue;
            var to = Project(rect);
            double gap = forward ? to.Start - from.End : from.Start - to.End;
            if (gap < -0.5) continue;
            double offset = Math.Abs((from.Cross + from.Span / 2) - (to.Cross + to.Span / 2));
            // A shorter next row can end before the current column. Stay in
            // that group for vertical moves, never jump diagonally to a side dock.
            if (offset >= (from.Span + to.Span) / 2 && !(vertical && sameGroup(tile))) continue;
            var score = (gap, offset);
            if (score.CompareTo(best) >= 0) continue;
            best = score;
            next = tile;
        }
        return next;
    }
}
