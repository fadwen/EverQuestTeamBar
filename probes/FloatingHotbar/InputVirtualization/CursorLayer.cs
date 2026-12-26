using System.Runtime.InteropServices;

namespace TeamBar.InputVirtualization;

// Only the arrow moves. Never activate, reposition or pin the game.
internal static class CursorLayer
{
    private const uint KeepPosition = 0x01 | 0x02 | 0x10 | 0x0200; // NOSIZE | NOMOVE | NOACTIVATE | NOOWNERZORDER
    private static bool Pinned(nint window) => (GetWindowLongW(window, -20) & 8) != 0;

    internal static bool AlignWithOwner(nint cursor, nint owner)
    {
        // Pinning a foreign owner does not always bring its popup into the same band.
        bool pinned = Pinned(owner);
        if (Pinned(cursor) != pinned && !SetWindowPos(cursor, pinned ? -1 : -2, 0, 0, 0, 0, KeepPosition)) return false;
        // Leave existing controls above the arrow alone when the order is already correct.
        nint previous = GetWindow(owner, 3); // GW_HWNDPREV
        if (previous == cursor) return true;
        nint above = previous;
        for (int i = 0; i < 128 && above != 0; i++)
        {
            if (above == cursor) return true;
            above = GetWindow(above, 3);
        }
        nint after = previous != 0 && Pinned(previous) == pinned ? previous : pinned ? -1 : 0;
        return SetWindowPos(cursor, after, 0, 0, 0, 0, KeepPosition);
    }

    internal static bool Draw(nint window, Point position, Size size, Point[] arrow)
    {
        using var image = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(image))
        using (var fill = new SolidBrush(Color.FromArgb(119, 219, 202)))
        using (var outline = new Pen(Color.FromArgb(15, 24, 30), 2))
        {
            graphics.Clear(Color.Magenta);
            graphics.FillPolygon(fill, arrow);
            graphics.DrawPolygon(outline, arrow);
        }
        nint dc = CreateCompatibleDC(0);
        if (dc == 0) return false;
        nint bitmap = 0, previous = 0;
        try
        {
            bitmap = image.GetHbitmap();
            previous = SelectObject(dc, bitmap);
            if (previous == 0 || previous == -1) return false;
            Point origin = Point.Empty;
            return UpdateLayeredWindow(window, 0, ref position, ref size, dc, ref origin, 0xff00ff, 0, 1); // ULW_COLORKEY
        }
        finally
        {
            if (previous != 0 && previous != -1) SelectObject(dc, previous);
            if (bitmap != 0) DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint window, nint screen, ref Point location,
        ref Size size, nint memory, ref Point origin, uint colorKey, nint blend, uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint source);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
}
