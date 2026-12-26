using W = System.Windows;

namespace TeamBar;

internal static class DockLinkRoute
{
    // All bounds use the same layout coordinates, after zoom and scrolling.
    internal static W.Point[] Find(W.Rect source, W.Rect target, double gutterX, W.Rect viewport,
        IReadOnlyList<W.Rect> obstacles)
    {
        var visible = W.Rect.Intersect(target, viewport);
        if (source.Width <= 0 || source.Height <= 0 || visible.Width < 4 || visible.Height < 4 ||
            source.Right > gutterX || gutterX > viewport.Left) return [];
        var start = new W.Point(source.Right, source.Top + source.Height / 2);
        var bend = new W.Point(gutterX, start.Y);
        var blockers = new List<W.Rect>(obstacles.Count);
        foreach (var obstacle in obstacles)
        {
            var clipped = W.Rect.Intersect(obstacle, viewport);
            if (clipped.Width <= 0 || clipped.Height <= 0) continue;
            clipped.Inflate(3, 3);
            blockers.Add(clipped);
        }

        // Prefer the middle of the left edge. Slip above or below left-side
        // controls when they occupy only part of that edge.
        if (visible.Left == target.Left && Opening(visible.Top, visible.Bottom,
                blockers.Where(b => b.Left < target.Left).Select(b => (b.Top, b.Bottom))) is double y)
            return [start, bend, new(gutterX, y), new(target.Left, y)];

        // Cross above the scrollable area to reach later columns. If a header
        // or shared panel blocks the drop, try an inside gap near the frame.
        double topLane = viewport.Top - 6;
        foreach (double lane in new[] { topLane, target.Top - 4, target.Bottom + 8, viewport.Bottom - 4 })
        {
            if (lane != topLane && (lane < viewport.Top || lane > viewport.Bottom - 3)) continue;
            double edge = lane < target.Top ? target.Top : target.Bottom;
            if (edge < viewport.Top || edge > viewport.Bottom || Math.Abs(lane - edge) < 3 ||
                lane >= target.Top && lane <= target.Bottom) continue;
            // A blocker on the crossbar rules out every landing beyond it.
            var blocked = blockers.Where(b => b.Bottom > Math.Min(edge, lane) && b.Top < Math.Max(edge, lane))
                .Select(b => (b.Left, b.Top < lane && lane < b.Bottom ? viewport.Right : b.Right));
            if (Opening(visible.Left, visible.Right, blocked) is double x)
                return [start, bend, new(gutterX, lane), new(x, lane), new(x, edge)];
        }

        // A group stacked on the right can have the dock on its left and other
        // groups both above and below it. Use the gap beside the stack.
        double gap = target.Left - 4, middle = visible.Top + visible.Height / 2;
        if (gap >= viewport.Left)
        {
            var drop = new W.Rect(gap, topLane, 0, middle - topLane);
            var turn = new W.Rect(gap, middle, target.Left - gap, 0);
            if (!blockers.Any(b => b.IntersectsWith(drop) || b.IntersectsWith(turn)))
                return [start, bend, new(gutterX, topLane), new(gap, topLane), new(gap, middle), new(target.Left, middle)];
        }
        return [];
    }

    // Follow the column or shared group's edge until there is a clear
    // horizontal lane past the other columns, dock header and shared buttons.
    internal static W.Point[] FindAction(W.Rect tile, W.Rect frame, W.Rect editor,
        W.Rect viewport, W.Rect scroll, W.Rect addColumn, double scale, W.Thickness margin,
        IReadOnlyList<W.Rect> obstacles)
    {
        var visible = W.Rect.Intersect(tile, viewport);
        if (visible.Width < 4 || visible.Height < 4 || editor.Width < 4 || editor.Height < 4 ||
            editor.Left <= scroll.Right || scale <= 0) return [];

        double x = Math.Min(frame.Right - 3 * scale, viewport.Right);
        double y = visible.Top + visible.Height / 2;
        var points = new List<W.Point>();
        // Compact and icon rows can have actions on the right. Follow the
        // middle of the inter-row gap at the actual zoom instead of crossing them.
        if (tile.Right + (margin.Right + 8) * scale < frame.Right)
        {
            double gap = margin.Bottom * scale / 2;
            bool below = tile.Bottom + gap <= viewport.Bottom;
            y = below ? tile.Bottom + gap : tile.Top - gap;
            if (y < viewport.Top) return [];
            double center = visible.Left + visible.Width / 2;
            points.Add(new(center, below ? tile.Bottom : tile.Top));
            points.Add(new(center, y));
        }
        else points.Add(new(visible.Right, y));

        double top = viewport.Top - 6, bottom = viewport.Bottom + 4;
        var blocked = new List<(double Start, double End)>();
        foreach (var obstacle in obstacles)
        {
            var b = W.Rect.Intersect(obstacle, viewport);
            if (b.Width <= 0 || b.Height <= 0 || b.Right <= x) continue;
            b.Inflate(1.5 * scale, 1.5 * scale);
            if (b.Left > x) blocked.Add((b.Top, b.Bottom));
            else if (b.Bottom <= y) top = Math.Max(top, b.Bottom);
            else if (b.Top >= y) bottom = Math.Min(bottom, b.Top);
            else return [];
        }
        if (Opening(top, bottom, blocked, y) is not double lane) return [];
        if (lane != y)
        {
            points.Add(new(x, y));
            points.Add(new(x, lane));
        }

        // Cross the scrollbar directly. Only the Add column control needs
        // a bend, in the gap between the scroll viewer and the button.
        if (!addColumn.IsEmpty && lane > addColumn.Top - 2 && lane < addColumn.Bottom + 2)
        {
            double gutter = scroll.Right + 4;
            points.Add(new(gutter, lane));
            lane = lane < (addColumn.Top + addColumn.Bottom) / 2 ? addColumn.Top - 5 : addColumn.Bottom + 4;
            points.Add(new(gutter, lane));
        }
        points.Add(new(editor.Left, lane));
        return points.ToArray();
    }

    // Pick the nearest clear point to the preferred position, allowing room for rounded corners.
    private static double? Opening(double from, double to, IEnumerable<(double Start, double End)> blocked,
        double? preferred = null)
    {
        double middle = preferred ?? (from + to) / 2, cursor = from;
        double? best = null;
        foreach (var (start, end) in blocked.OrderBy(b => b.Start).Append((to, to)))
        {
            double limit = Math.Min(start, to);
            if (limit > cursor)
            {
                double inset = Math.Min(8, (limit - cursor) / 3);
                double point = Math.Clamp(middle, cursor + inset, limit - inset);
                if (best == null || Math.Abs(point - middle) < Math.Abs(best.Value - middle)) best = point;
            }
            cursor = Math.Max(cursor, end);
            if (cursor >= to) break;
        }
        return best;
    }
}
