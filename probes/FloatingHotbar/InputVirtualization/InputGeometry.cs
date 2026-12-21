namespace TeamBar.InputVirtualization;

// A connection generation distinguishes a restarted process or a reused HWND.
// Revision changes whenever the displayed content rectangle or logical canvas changes.
internal readonly record struct InputSurface(long Window, int ProcessId, long Generation,
    long Revision, Rectangle Display, Size LogicalSize, Point VirtualScreenOrigin)
{
    internal bool Valid => Window != 0 && ProcessId > 0 && Generation > 0 && Revision > 0 &&
        Display.Width is >= 2 and <= 32768 && Display.Height is >= 2 and <= 32768 &&
        LogicalSize.Width is >= 2 and <= 32768 && LogicalSize.Height is >= 2 and <= 32768 &&
        Math.Abs((long)Display.X) <= 1_000_000 && Math.Abs((long)Display.Y) <= 1_000_000 &&
        Math.Abs((long)VirtualScreenOrigin.X) <= 1_000_000 && Math.Abs((long)VirtualScreenOrigin.Y) <= 1_000_000;

    internal bool TryNormalize(Point desktop, bool captured, out NormalizedPoint point)
    {
        point = default;
        if (!Valid || !captured && !Display.Contains(desktop)) return false;
        point = new(Math.Clamp(((double)desktop.X - Display.Left) / (Display.Width - 1), 0, 1),
            Math.Clamp(((double)desktop.Y - Display.Top) / (Display.Height - 1), 0, 1));
        return true;
    }

    internal Point LogicalPoint(NormalizedPoint point) => Project(point, LogicalSize, Point.Empty);
    internal Point DisplayPoint(NormalizedPoint point) => Project(point, Display.Size, Display.Location);
    internal Point ClientToVirtualScreen(Point client) => new(checked(client.X + VirtualScreenOrigin.X), checked(client.Y + VirtualScreenOrigin.Y));
    internal Point VirtualScreenToClient(Point screen) => new(checked(screen.X - VirtualScreenOrigin.X), checked(screen.Y - VirtualScreenOrigin.Y));

    private Point Project(NormalizedPoint point, Size size, Point origin)
    {
        if (!Valid || !point.Valid) throw new ArgumentException("Invalid input geometry or pointer position.");
        return new(origin.X + (int)Math.Round(point.X * (size.Width - 1), MidpointRounding.AwayFromZero),
            origin.Y + (int)Math.Round(point.Y * (size.Height - 1), MidpointRounding.AwayFromZero));
    }
}

internal readonly record struct NormalizedPoint(double X, double Y)
{
    internal bool Valid => double.IsFinite(X) && double.IsFinite(Y) && X is >= 0 and <= 1 && Y is >= 0 and <= 1;
}
