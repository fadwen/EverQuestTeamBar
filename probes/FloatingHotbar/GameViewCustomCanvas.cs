using System.Globalization;
using I = System.Windows.Input;
using M = System.Windows.Media;
using W = System.Windows;

namespace TeamBar;

// A view onto the draft's monitor-local pixels. All drawing, hit testing and
// drag deltas share the same transform. Preview never touches a live HWND.
public sealed class GameViewCustomCanvas : W.FrameworkElement
{
    private int width, height, grid;
    private Rectangle[] slots = [];
    private string[] labels = [];
    private int[] colorIds = [], order = [];
    private bool preview, snap, hideTitleBars;
    internal event Action<int>? Selected;
    internal event Action<int, Rectangle, bool>? Changed;

    public GameViewCustomCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        W.Automation.AutomationProperties.SetName(this, "Custom monitor layout");
    }

    internal void Present(int width, int height, Rectangle[] slots, string[] labels, int[] colorIds,
        int[] order, bool preview, bool snap, int grid, bool hideTitleBars)
    {
        if (this.preview != preview || this.width != width || this.height != height || this.slots.Length != slots.Length)
        {
            drag = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        this.width = width;
        this.height = height;
        this.slots = slots;
        this.labels = labels;
        this.colorIds = colorIds;
        this.order = order;
        this.preview = preview;
        this.snap = snap;
        this.grid = Math.Max(1, grid);
        this.hideTitleBars = hideTitleBars;
        InvalidateVisual();
    }

    internal W.Rect Board
    {
        get
        {
            if (width <= 0 || height <= 0 || ActualWidth <= 66 || ActualHeight <= 54) return W.Rect.Empty;
            double scale = Math.Min((ActualWidth - 66) / width, (ActualHeight - 54) / height);
            double w = width * scale, h = height * scale;
            return new((ActualWidth - w) / 2 + 10, (ActualHeight - h) / 2 + 3, w, h);
        }
    }

    internal W.Rect Bounds(int index)
    {
        var b = Board;
        if (b.IsEmpty) return W.Rect.Empty;
        var r = slots[index];
        double scale = b.Width / width;
        return new(b.X + r.X * scale, b.Y + r.Y * scale, r.Width * scale, r.Height * scale);
    }

    [Flags]
    private enum Edge
    {
        Move = 0, Left = 1, Right = 2, Top = 4, Bottom = 8,
        TopLeft = Top | Left, TopRight = Top | Right, BottomLeft = Bottom | Left, BottomRight = Bottom | Right
    }

    private sealed record Drag(int Index, Edge Edge, W.Point Start, Rectangle Original, double Scale)
    {
        internal Rectangle Last = Original;
        internal bool Moved;
    }
    private Drag? drag;

    private (int Index, Edge Edge) Hit(W.Point p)
    {
        for (int n = order.Length - 1; n >= 0; n--)
        {
            int i = order[n];
            var r = Bounds(i);
            if (r.IsEmpty) continue;
            // Prioritize the small handles of the selected slot, even if its
            // edge coincides with the screen edge or another underlying slot.
            if (!preview && n == order.Length - 1 && W.Rect.Inflate(r, 6, 6).Contains(p))
            {
                double x = Math.Min(6, r.Width / 4);
                double y = Math.Min(6, r.Height / 4);
                var horizontal = p.X <= r.Left + x ? Edge.Left : p.X >= r.Right - x ? Edge.Right : Edge.Move;
                var vertical = p.Y <= r.Top + y ? Edge.Top : p.Y >= r.Bottom - y ? Edge.Bottom : Edge.Move;
                return (i, horizontal | vertical);
            }
            if (r.Contains(p)) return (i, Edge.Move);
        }
        return (-1, Edge.Move);
    }

    private void UpdateCursor(W.Point p)
    {
        var hit = Hit(p);
        Cursor = drag == null && hit.Index < 0 ? I.Cursors.Arrow : preview ? I.Cursors.Hand :
            (drag?.Edge ?? hit.Edge) switch
            {
                Edge.Left or Edge.Right => I.Cursors.SizeWE,
                Edge.Top or Edge.Bottom => I.Cursors.SizeNS,
                Edge.TopLeft or Edge.BottomRight => I.Cursors.SizeNWSE,
                Edge.TopRight or Edge.BottomLeft => I.Cursors.SizeNESW,
                _ => I.Cursors.SizeAll
            };
    }

    internal bool BeginDrag(W.Point p)
    {
        var (index, edge) = Hit(p);
        if (index < 0) return false;
        if (!preview) drag = new(index, edge, p, slots[index], Board.Width / width);
        Selected?.Invoke(index);
        return true;
    }

    internal void MoveDrag(W.Point p, bool free = false)
    {
        if (drag is not { } d) return;
        var delta = p - d.Start;
        if (!d.Moved && Math.Abs(delta.X) < W.SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < W.SystemParameters.MinimumVerticalDragDistance) return;
        d.Moved = true;
        var r = d.Original;
        double dx = delta.X / d.Scale, dy = delta.Y / d.Scale;
        int step = snap && !free ? grid : 1;
        int Position(int origin, double change, int min, int max)
        {
            // Allow exact edge alignment on monitors whose last grid cell
            // is only partial. Preserve an untouched, manually tuned axis.
            if (Math.Abs(change) < .5) return origin;
            double value = origin + change;
            if (value <= min) return min;
            if (value >= max) return max;
            return Math.Clamp((int)(Math.Round(value / step, MidpointRounding.AwayFromZero) * step), min, max);
        }

        if (d.Edge == Edge.Move)
        {
            r.X = Position(r.X, dx, 0, width - r.Width);
            r.Y = Position(r.Y, dy, 0, height - r.Height);
        }
        else
        {
            int w = Math.Min(320, r.Width), h = Math.Min(240, r.Height);
            r = Rectangle.FromLTRB(
                d.Edge.HasFlag(Edge.Left) ? Position(r.Left, dx, 0, r.Right - w) : r.Left,
                d.Edge.HasFlag(Edge.Top) ? Position(r.Top, dy, 0, r.Bottom - h) : r.Top,
                d.Edge.HasFlag(Edge.Right) ? Position(r.Right, dx, r.Left + w, width) : r.Right,
                d.Edge.HasFlag(Edge.Bottom) ? Position(r.Bottom, dy, r.Top + h, height) : r.Bottom);
        }
        if (d.Last == r) return;
        d.Last = r;
        Changed?.Invoke(d.Index, r, false);
    }

    internal void EndDrag(W.Point p, bool free = false)
    {
        MoveDrag(p, free);
        FinishDrag(false);
    }

    private void FinishDrag(bool cancel)
    {
        var prior = drag;
        drag = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (prior is { Moved: true }) Changed?.Invoke(prior.Index, cancel ? prior.Original : prior.Last, true);
    }

    private static bool FreeMove => (I.Keyboard.Modifiers & I.ModifierKeys.Alt) != 0;

    protected override void OnMouseLeftButtonDown(I.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        var p = e.GetPosition(this);
        if (!BeginDrag(p)) return;
        if (drag != null && !CaptureMouse()) FinishDrag(true);
        UpdateCursor(p);
        e.Handled = true;
    }

    protected override void OnMouseMove(I.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (drag != null && e.LeftButton == I.MouseButtonState.Pressed) MoveDrag(p, FreeMove);
        UpdateCursor(p);
    }

    protected override void OnMouseLeftButtonUp(I.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (drag == null) return;
        var p = e.GetPosition(this);
        EndDrag(p, FreeMove);
        UpdateCursor(p);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(I.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (drag != null) FinishDrag(true);
    }

    protected override void OnPreviewKeyDown(I.KeyEventArgs e)
    {
        if (drag != null && e.Key == I.Key.Escape)
        {
            FinishDrag(true);
            e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }

    // Palette shared by the numbered canvas and side-list badges.
    internal static M.Color ColorFor(int id, bool light = false) => (id % 6) switch
    {
        0 => light ? M.Color.FromRgb(50, 99, 161) : M.Color.FromRgb(140, 186, 255),
        1 => light ? M.Color.FromRgb(23, 107, 90) : M.Color.FromRgb(121, 222, 199),
        2 => light ? M.Color.FromRgb(149, 91, 16) : M.Color.FromRgb(236, 188, 121),
        3 => light ? M.Color.FromRgb(113, 78, 167) : M.Color.FromRgb(192, 165, 252),
        4 => light ? M.Color.FromRgb(165, 65, 82) : M.Color.FromRgb(244, 167, 179),
        _ => light ? M.Color.FromRgb(26, 103, 129) : M.Color.FromRgb(146, 208, 230)
    };

    private static M.SolidColorBrush Fill(M.Color color, byte alpha = 255) =>
        new(M.Color.FromArgb(alpha, color.R, color.G, color.B));
    private static M.Color Rgb(int hex) => M.Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
    private static readonly M.Typeface Normal = new("Segoe UI");
    private static readonly M.Typeface Medium = new(new M.FontFamily("Segoe UI"), W.FontStyles.Normal, W.FontWeights.SemiBold, W.FontStretches.Normal);
    private M.FormattedText Text(string text, double size, M.Brush ink, bool strong = false) =>
        new(text, CultureInfo.CurrentUICulture, W.FlowDirection.LeftToRight, strong ? Medium : Normal,
            size, ink, M.VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(M.DrawingContext dc)
    {
        base.OnRender(dc);
        var b = Board;
        bool light = TryFindResource("Surface") is M.SolidColorBrush surface && surface.Color.R > 150;
        dc.DrawRectangle(Fill(Rgb(light ? 0xeaf0f3 : 0x0d151d)), null, new W.Rect(RenderSize));
        if (b.IsEmpty) return;
        dc.DrawRectangle(Fill(Rgb(light ? 0xf8fafb : 0x16232d)), new(Fill(Rgb(0x637987)), 1), b);
        if (!preview)
        {
            double interval = grid * b.Width / width;
            while (interval < 5) interval *= 2;
            var minor = new M.Pen(Fill(Rgb(light ? 0x264357 : 0x90b2c8), 25), 1);
            var major = new M.Pen(Fill(Rgb(light ? 0x264357 : 0x90b2c8), 47), 1);
            for (int i = 1; i * interval < b.Width; i++)
                dc.DrawLine(i % 4 == 0 ? major : minor, new(b.Left + i * interval, b.Top), new(b.Left + i * interval, b.Bottom));
            for (int i = 1; i * interval < b.Height; i++)
                dc.DrawLine(i % 4 == 0 ? major : minor, new(b.Left, b.Top + i * interval), new(b.Right, b.Top + i * interval));
        }
        var ink = Fill(Rgb(light ? 0x425e75 : 0xa8bdcd));
        int divisions = b.Width > 320 && b.Height > 125 ? 4 : 2;
        for (int i = 0; i <= divisions; i++)
        {
            double x = b.Left + i * b.Width / divisions, y = b.Top + i * b.Height / divisions;
            var horizontal = Text(((long)i * width / divisions).ToString(), 11, ink);
            var vertical = Text(((long)i * height / divisions).ToString(), 11, ink);
            dc.DrawText(horizontal, new(x - horizontal.Width / 2, b.Top - horizontal.Height - 9));
            dc.DrawText(vertical, new(b.Left - vertical.Width - 8, y - vertical.Height / 2));
            dc.DrawLine(new(ink, 1), new(x, b.Top - 5), new(x, b.Top - 1));
        }
        foreach (int i in order) DrawSlot(dc, i, Bounds(i), light);
    }

    private void DrawSlot(M.DrawingContext dc, int index, W.Rect r, bool light)
    {
        bool selected = index == order[^1];
        var color = ColorFor(colorIds[index], light && !preview);
        var text = Fill(Rgb(light && !preview ? 0x162e3d : 0xeff6fa));
        var stroke = new M.Pen(Fill(color, selected ? (byte)255 : (byte)190), selected ? 2 : 1);
        var name = string.IsNullOrWhiteSpace(labels[index]) ? $"Window {index + 1}" : labels[index];
        dc.PushClip(new M.RectangleGeometry(r, 4, 4));
        if (preview) DrawPreview(dc, r, colorIds[index]);
        else
        {
            dc.DrawRoundedRectangle(Fill(color, selected ? (byte)47 : (byte)34), null, r, 4, 4);
            if (r.Width > 92 && r.Height > 64)
                for (int i = 0; i < 6; i++)
                    dc.DrawEllipse(stroke.Brush, null, new(r.Left + 12 + i % 2 * 6, r.Top + 12 + i / 2 * 5), 1.45, 1.45);
        }
        bool caption = preview && !hideTitleBars;
        double badge = Math.Min(22, Math.Max(10, Math.Min(r.Width, r.Height) - 8));
        double centre = r.X + r.Width / 2;
        var title = Text(name, preview ? 13 : r.Width >= 220 ? 17 : 14, text, true);
        bool showName = r.Width > 102 && r.Height >= 32;
        if (showName)
        {
            title.MaxLineCount = 1;
            title.MaxTextWidth = Math.Max(1, r.Width - badge - 48);
            title.Trimming = W.TextTrimming.CharacterEllipsis;
        }
        double labelWidth = badge + (showName ? title.Width + 7 : 0);
        bool dimensions = !preview && r.Width >= 122 && r.Height >= 78;
        double y = r.Y + (r.Height - badge) / 2 - (dimensions ? 10 : 0);
        if (!preview && !selected && !PlaceLabel(index, r,
            dimensions ? Math.Max(labelWidth, 104) : labelWidth, badge + (dimensions ? 20 : 0), ref centre, ref y))
        {
            dc.Pop();
            dc.DrawRoundedRectangle(null, stroke, r, 4, 4);
            return;
        }
        double x = centre - labelWidth / 2;
        if (preview && r.Height >= 48 && r.Width >= 50)
        {
            x = caption || centre < ActualWidth / 2 ? r.Left + 14 : r.Right - labelWidth - 14;
            y = r.Top + (caption ? 4 : 14);
            var background = caption ? new W.Rect(r.Left, r.Top, r.Width, 30) :
                new W.Rect(x - 6, y - 4, labelWidth + 12, badge + 8);
            dc.DrawRoundedRectangle(Fill(Rgb(0x0c1924), 240), null, background, 4, 4);
            if (caption && r.Width > 110) dc.DrawText(Text("×", 15, text), new(r.Right - 19, r.Top + 4));
        }
        var badgeInk = selected ? Fill(Rgb(light && !preview ? 0xffffff : 0x0d1e25)) : Fill(color);
        dc.DrawRoundedRectangle(Fill(color, selected ? (byte)255 : (byte)36), new(Fill(color, 155), 1),
            new(x, y, badge, badge), 5, 5);
        var number = Text((index + 1).ToString(), 12, badgeInk, true);
        dc.DrawText(number, new(x + (badge - number.Width) / 2, y + (badge - number.Height) / 2));
        if (showName) dc.DrawText(title, new(x + badge + 7, y + (badge - title.Height) / 2));
        if (dimensions)
        {
            var rect = slots[index];
            var size = Text($"{rect.Width} × {rect.Height}", 12, text);
            dc.DrawText(size, new(centre - size.Width / 2, y + badge + 3));
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, stroke, r, 4, 4);
        if (preview || !selected) return;
        var outline = new M.Pen(Fill(Rgb(light ? 0xffffff : 0x0b1c24)), 1);
        for (int row = 0; row <= 2; row++)
            for (int col = 0; col <= 2; col++)
            {
                if (row == 1 && col == 1 || row == 1 && r.Height < 28 || col == 1 && r.Width < 28) continue;
                dc.DrawRoundedRectangle(stroke.Brush, outline, new(r.X + col * r.Width / 2 - 4.5, r.Y + row * r.Height / 2 - 4.5, 9, 9), 2, 2);
            }
    }

    // The grid is translucent. Keep lower labels in uncovered portions of
    // their slots so stacked windows never print names on top of one another.
    private bool PlaceLabel(int index, W.Rect slot, double w, double h, ref double centre, ref double top)
    {
        int first = Array.IndexOf(order, index) + 1;
        double dx = Math.Max(0, (slot.Width - w) / 2 - 10);
        double dy = Math.Max(0, (slot.Height - h) / 2 - 10);
        ReadOnlySpan<(int X, int Y)> anchors = [(0, 0), (0, 1), (-1, 0), (1, 0), (0, -1),
            (1, 1), (-1, 1), (1, -1), (-1, -1)];
        foreach (var (x, y) in anchors)
        {
            var area = new W.Rect(centre + x * dx - w / 2 - 6, top + y * dy - 6, w + 12, h + 12);
            if (x == -1 && y == -1 && slot.Width > 92 && slot.Height > 64) continue; // Drag grip
            int i = first;
            while (i < order.Length && !area.IntersectsWith(Bounds(order[i]))) i++;
            if (i < order.Length) continue;
            centre += x * dx;
            top += y * dy;
            return true;
        }
        return false;
    }

    // Illustrative scenery keeps obscured areas obvious in Preview. Build the
    // three vector drawings on demand and reuse them as focus changes.
    private readonly M.DrawingGroup?[] scenes = new M.DrawingGroup?[3];
    private static readonly int[] Swatches = [0xea9b51, 0x6bb6b6, 0x9785e7, 0x91c476, 0xf0c375, 0x679ccc, 0xda837b, 0x9d86dd];

    private void DrawPreview(M.DrawingContext dc, W.Rect r, int colorId)
    {
        int scene = colorId % scenes.Length;
        double scale = Math.Max(r.Width / 800, r.Height / 500);
        dc.PushTransform(new M.MatrixTransform(scale, 0, 0, scale,
            r.X + (r.Width - scale * 800) / 2, r.Y + (r.Height - scale * 500) / 2));
        dc.DrawDrawing(scenes[scene] ??= Landscape(scene));
        dc.Pop();

        if (r.Width < 132 || r.Height < 85) return;
        double size = Math.Clamp(r.Width * .04, 9, 18);
        double w = Swatches.Length * (size + 2) + 6;
        double x = r.X + (r.Width - w) / 2, y = r.Bottom - size - 17;
        var outline = new M.Pen(Fill(Rgb(0xe7c887), 135), 1);
        dc.DrawRoundedRectangle(Fill(Rgb(0x0c1621), 232), outline, new(x, y, w, size + 8), 4, 4);
        foreach (int swatch in Swatches)
        {
            var icon = new M.RadialGradientBrush(Rgb(swatch), Rgb(0x172332));
            dc.DrawRoundedRectangle(icon, outline, new(x + 4, y + 4, size, size), 2, 2);
            x += size + 2;
        }
    }

    private static M.DrawingGroup Landscape(int id)
    {
        int[] palette = id switch
        {
            0 => [0x142e49, 0x769bb4, 0xf1c68a, 0x677b8a, 0x36546b, 0x1d364a, 0x102635],
            1 => [0x173849, 0x5bada9, 0xefce96, 0x477e86, 0x23535e, 0x183e46, 0x0e292d],
            _ => [0x2a2d52, 0xa97180, 0xf4bf87, 0x8e6576, 0x5c4764, 0x40334f, 0x241d34]
        };
        var drawing = new M.DrawingGroup();
        var rand = new Random(71 + id);
        using (var dc = drawing.Open())
        {
            var sky = new M.LinearGradientBrush { EndPoint = new(0, 1) };
            sky.GradientStops.Add(new(Rgb(palette[0]), 0));
            sky.GradientStops.Add(new(Rgb(palette[1]), .47));
            sky.GradientStops.Add(new(Rgb(palette[2]), .73));
            dc.DrawRectangle(sky, null, new(0, 0, 800, 500));
            var stars = Fill(Rgb(0xe2f3fe), 175);
            for (int i = 0; i < 62; i++)
            {
                double radius = .45 + rand.NextDouble();
                dc.DrawEllipse(stars, null, new(rand.Next(800), rand.Next(146)), radius, radius);
            }
            W.Point sun = new(450 + id * 48, 159);
            dc.DrawEllipse(Fill(Rgb(0xfceec6), 40), null, sun, 47, 47);
            dc.DrawEllipse(Fill(Rgb(0xffebbd), 240), null, sun, 35, 35);
            for (int j = 0; j < 3; j++)
            {
                var mountains = new M.StreamGeometry();
                using (var path = mountains.Open())
                {
                    path.BeginFigure(new(0, 400), true, true);
                    for (int x = 0; x <= 816; x += 24)
                    {
                        double y = 170 + j * 53 + 59 * Math.Sin(x * .008 + id * .31 + j * .54) - rand.Next(32);
                        path.LineTo(new(x, y), true, false);
                    }
                    path.LineTo(new(816, 400), true, false);
                }
                dc.DrawGeometry(Fill(Rgb(palette[j + 3])), null, mountains);
            }
            var water = new M.LinearGradientBrush(Rgb(palette[1]), Rgb(palette[0]), 90);
            dc.DrawRectangle(water, null, new(0, 336, 800, 164));
            var glint = new M.Pen(Fill(Rgb(0xf4e4c2), 55), 1.6);
            for (int i = 0; i < 68; i++)
            {
                int x = rand.Next(220, 560), y = rand.Next(336, 481);
                dc.DrawLine(glint, new(x, y), new(x + rand.Next(5, 32), y));
            }
            dc.PushTransform(new M.TranslateTransform(245 + id * 68, 326));
            var silhouette = Fill(Rgb(palette[6]));
            var castle = M.Geometry.Parse("M-80 10L-69 -34L-38 -40V-114L-47 -122L-24 -194L-2 -122L-9 -114V-83L14 -78V-140L7 -149L21 -181L36 -149L31 -140V-65H42V-87L53 -110L65 -87V-19L94 10Z");
            dc.DrawGeometry(silhouette, null, castle);
            var lit = Fill(Rgb(0xffdaa0), 212);
            for (int i = 0; i < 4; i++)
            {
                dc.DrawRectangle(lit, null, new(-26, -109 + i * 19, 4, 8));
                dc.DrawRectangle(lit, null, new(20, -135 + i * 19, 4, 8));
            }
            dc.Pop();
            var pine = M.Geometry.Parse("M0 -100L-12 -63H-7L-20 -37H-12L-26 -7H-3V12H3V-7H26L12 -37H20L7 -63H12Z");
            var bank = M.Geometry.Parse("M0 0L328 100L0 276Z");
            for (int side = 0; side < 2; side++)
                for (int layer = 0; layer < 2; layer++)
                {
                    var ink = layer == 0 ? Fill(Rgb(palette[5])) : silhouette;
                    dc.PushTransform(new M.MatrixTransform(side == 0 ? 1 : -1, 0, 0, 1, side * 800, 275 + 88 * layer));
                    dc.DrawGeometry(ink, null, bank);
                    for (int x = 0; x < 305; x += rand.Next(8, 20))
                    {
                        double scale = .16 + (310 - x) * (.001 + rand.NextDouble() * .003);
                        dc.PushTransform(new M.MatrixTransform(scale, 0, 0, scale, x, .31 * x + rand.Next(7)));
                        dc.DrawGeometry(ink, null, pine);
                        dc.Pop();
                    }
                    dc.Pop();
                }
        }
        drawing.Freeze();
        return drawing;
    }
}
