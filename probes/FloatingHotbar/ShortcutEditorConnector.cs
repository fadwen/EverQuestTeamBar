using System.Runtime.InteropServices;
using System.Windows.Interop;
using M = System.Windows.Media;
using W = System.Windows;

namespace TeamBar;

internal sealed class ShortcutEditorConnector : IDisposable
{
    private HwndSource? window;
    private nint ownerHandle;
    private readonly M.DrawingVisual surface = new();
    private (Rectangle Source, Rectangle Editor)? displayed;
    private const int GlowWidth = 10; // Physical pixels, shared with the window-bounds calculation.
    // The dark edge separates the gold from pale terrain. The amber halo is visible on dark backgrounds.
    private static readonly M.Pen[] Strokes = LinkStrokes(1);
    private static readonly M.Pen[] PreviewStrokes = LinkStrokes(.65);
    private static readonly M.Pen[] ActionStrokes =
    [
        Pen(ShortcutEditHighlight.Silver, 7, .16),
        Pen(ShortcutEditHighlight.Silver, 4, .32),
        Pen(ShortcutEditHighlight.Platinum, 1.5)
    ];
    private static M.Pen[] LinkStrokes(double scale) =>
    [
        Pen(ShortcutEditHighlight.Amber, GlowWidth * scale, .32),
        Pen(M.Color.FromRgb(43, 28, 9), 6 * scale, .9),
        Pen(ShortcutEditHighlight.Gold, 4 * scale),
        Pen(ShortcutEditHighlight.Rim, 2 * scale)
    ];
    private bool disposed;

    internal nint Handle => window is { IsDisposed: false } ? window.Handle : 0;

    internal static W.Point[] PathPoints(Rectangle source, Rectangle editor, Rectangle? screen = null)
    {
        if (source.Width <= 0 || source.Height <= 0 || editor.Width <= 0 || editor.Height <= 0 || editor.Contains(source)) return [];
        if (source.Right >= editor.Left && source.Left <= editor.Right &&
            source.Bottom >= editor.Top && source.Top <= editor.Bottom)
            return OutsideElbow(source, editor, screen);

        var start = new W.Point(source.Left + source.Width / 2d, source.Top + source.Height / 2d);
        var end = new W.Point(editor.Left + editor.Width / 2d, editor.Top + editor.Height / 2d);
        var delta = end - start;
        // A zero component naturally yields infinity on that axis.
        double Edge(Rectangle bounds) => Math.Min(bounds.Width / (2 * Math.Abs(delta.X)),
            bounds.Height / (2 * Math.Abs(delta.Y)));
        return [start + delta * Edge(source), end - delta * Edge(editor)];
    }

    private static W.Point[] OutsideElbow(Rectangle source, Rectangle editor, Rectangle? screen)
    {
        W.Point[] best = [];
        double bestLength = double.PositiveInfinity;
        int bestVisible = -1;
        // Consider each pair of parallel outer edges in a coordinate space where "outside" is up.
        Side(source.Left, source.Right, source.Top, editor.Left, editor.Right, editor.Top, (u, v) => new(u, v));
        Side(source.Left, source.Right, -source.Bottom, editor.Left, editor.Right, -editor.Bottom, (u, v) => new(u, -v));
        Side(source.Top, source.Bottom, source.Left, editor.Top, editor.Bottom, editor.Left, (u, v) => new(v, u));
        Side(source.Top, source.Bottom, -source.Right, editor.Top, editor.Bottom, -editor.Right, (u, v) => new(-v, u));
        return best;

        void Side(double sMin, double sMax, double sEdge, double eMin, double eMax, double eEdge, Func<double, double, W.Point> point)
        {
            // At equal depth the editor is in front of the button. Its edge can still be used.
            foreach (var s in Exposed(sMin, sMax, eMin, eMax, sEdge >= eEdge))
            foreach (var e in Exposed(eMin, eMax, sMin, sMax, eEdge > sEdge))
            {
                // Land just inside each exposed edge so its owner is clear, even on a narrow sliver.
                double si = Math.Min(7, (s.Max - s.Min) / 2), ei = Math.Min(7, (e.Max - e.Min) / 2);
                double a = Math.Clamp((e.Min + e.Max) / 2, s.Min + si, s.Max - si);
                double b = Math.Clamp(a, e.Min + ei, e.Max - ei);
                if (a == b) continue;
                double outer = Math.Min(sEdge, eEdge) - 12;
                W.Point bend1 = point(a, outer), bend2 = point(b, outer);
                bool InView(W.Point p) => screen is not { } monitor ||
                    (p.X >= monitor.Left && p.X < monitor.Right && p.Y >= monitor.Top && p.Y < monitor.Bottom);
                int visible = (InView(bend1) ? 1 : 0) + (InView(bend2) ? 1 : 0);
                double length = sEdge - outer + eEdge - outer + Math.Abs(b - a);
                if (visible < bestVisible || (visible == bestVisible && length >= bestLength)) continue;
                bestVisible = visible; bestLength = length;
                best = [point(a, sEdge), bend1, bend2, point(b, eEdge)];
            }
        }
    }

    // Parts of a boundary from which the connecting stroke can travel outward without crossing the other surface.
    private static IEnumerable<(double Min, double Max)> Exposed(double min, double max, double otherMin, double otherMax, bool obstructed)
    {
        if (!obstructed) { yield return (min, max); yield break; }
        if (min < otherMin) yield return (min, Math.Min(max, otherMin));
        if (max > otherMax) yield return (Math.Max(min, otherMax), max);
    }

    internal void Show(W.Window owner, Rectangle source, Rectangle editor)
    {
        if (disposed) return;
        var handle = new WindowInteropHelper(owner).Handle;
        if (handle == 0) { Hide(); return; }
        if (ownerHandle == handle && Handle != 0 && displayed == (source, editor)) return;
        var points = PathPoints(source, editor, System.Windows.Forms.Screen.FromRectangle(source).Bounds);
        if (points.Length == 0) { Hide(); return; }

        const int padding = GlowWidth / 2 + 1;
        int x = (int)Math.Floor(points.Min(p => p.X)) - padding;
        int y = (int)Math.Floor(points.Min(p => p.Y)) - padding;
        int width = (int)Math.Ceiling(points.Max(p => p.X)) + padding - x;
        int height = (int)Math.Ceiling(points.Max(p => p.Y)) + padding - y;
        if (window is null || window.IsDisposed || ownerHandle != handle)
        {
            window?.Dispose();
            var options = new HwndSourceParameters("Team Bar shortcut connector", width, height)
            {
                ParentWindow = handle,
                WindowStyle = unchecked((int)0x80000000), // Owned WS_POPUP, initially hidden.
                ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, // NOACTIVATE | TOOLWINDOW | TRANSPARENT.
                UsesPerPixelTransparency = true,
                TreatAsInputRoot = false,
                HwndSourceHook = ClickThrough,
                PositionX = x,
                PositionY = y
            };
            ownerHandle = handle;
            window = new(options);
            window.SizeToContent = W.SizeToContent.Manual;
            window.CompositionTarget.BackgroundColor = M.Colors.Transparent;
            window.RootVisual = surface;
            // Layout is already expressed in device pixels. Applying the monitor's
            // suggested resized rectangle would move the line away from its endpoints.
            window.DpiChanged += (_, e) => e.Handled = true;
        }

        const uint showWithoutActivation = 0x40 | 0x10 | 0x04 | 0x0200; // SHOWWINDOW | NOACTIVATE | NOZORDER | NOOWNERZORDER.
        if (!SetWindowPos(window.Handle, 0, x, y, width, height, showWithoutActivation)) { Hide(); return; }
        var fromPixels = window.CompositionTarget.TransformFromDevice;
        if (surface.Transform?.Value != fromPixels) surface.Transform = new M.MatrixTransform(fromPixels);
        var origin = new W.Vector(x, y);
        using (var drawing = surface.RenderOpen()) DrawLinks(drawing, [points], Strokes, origin);
        displayed = (source, editor);
    }

    internal static void DrawPreviewLinks(M.DrawingContext drawing, W.Point[][] routes, W.Point[] action)
    {
        DrawLinks(drawing, routes, PreviewStrokes);
        if (action.Length != 0) DrawLinks(drawing, [action], ActionStrokes);
    }

    private static void DrawLinks(M.DrawingContext drawing, W.Point[][] routes, M.Pen[] strokes, W.Vector origin = default)
    {
        if (routes.Length == 0) return;
        // Stroke all branches together so a shared segment has one continuous gold rim.
        var path = new M.StreamGeometry();
        using (var geometry = path.Open())
        {
            foreach (var points in routes)
            {
                if (points.Length < 2) continue;
                geometry.BeginFigure(points[0] - origin, isFilled: false, isClosed: false);
                for (int i = 1; i < points.Length; i++) geometry.LineTo(points[i] - origin, isStroked: true, isSmoothJoin: false);
            }
        }
        path.Freeze();
        foreach (var stroke in strokes) drawing.DrawGeometry(null, stroke, path);
    }

    private static M.Pen Pen(M.Color color, double width, double opacity = 1)
    {
        var pen = new M.Pen(new M.SolidColorBrush(color) { Opacity = opacity }, width) { LineJoin = M.PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static nint ClickThrough(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != 0x84) return 0; // WM_NCHITTEST
        handled = true;
        return -1; // HTTRANSPARENT
    }

    internal void Hide()
    {
        if (displayed is not null && Handle != 0) ShowWindow(Handle, 0); // SW_HIDE
        displayed = null;
    }

    public void Dispose()
    {
        disposed = true;
        window?.Dispose();
        window = null;
        displayed = null;
    }

    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
