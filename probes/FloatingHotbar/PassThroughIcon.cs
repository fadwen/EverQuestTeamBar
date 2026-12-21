using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TeamBar;

// One nonactivating overlay per connected character. The icon edits membership
// even when sharing is paused, without changing the global keyboard switches.
internal sealed class PassThroughIcon : Form
{
    internal enum State { Excluded, Paused, Ready, Sending, Receiving }
    internal const int HoldMs = 600, LockMs = 3000, FlashMs = 650;
    private readonly ToolTip tip = new() { ShowAlways = true, InitialDelay = 350 };
    private readonly System.Windows.Forms.Timer tracking = new() { Interval = 16 };
    private readonly Action<DetectedClient> toggle;
    private readonly string positionsFile;
    private readonly Action<string> report;
    internal DetectedClient Client { get; }
    private CharacterPositions? positions;
    private readonly Action? refreshOwner;
    private GameFrame? frame;
    private nint surface;
    private Rectangle[] covers = [];
    private Rectangle? placement;
    private Point start, origin, lastPointer;
    private long downAt, unlockUntil, flashUntil;
    private bool pressed, moved, held;
    private State flash;
    private State state;
    internal bool Movable => unlockUntil != 0;
    internal State Display => state;

    internal PassThroughIcon(DetectedClient client, string positionsFile, Action<DetectedClient> toggle, Action<string> report, Action? refreshOwner = null)
    {
        Client = client;
        this.positionsFile = positionsFile;
        this.toggle = toggle;
        this.report = report;
        this.refreshOwner = refreshOwner;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(18, 29, 38);
        Text = "Team Bar · Keyboard · " + client.Character.Name;
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
        try { positions = AnchorPositions.Find(AnchorPositions.Load(positionsFile), client.Character.Name); }
        catch (Exception error) when (StorageFailure(error)) { report(error.Message); }
        tracking.Tick += (_, _) =>
        {
            // A NOACTIVATE window can lose capture outside its bounds while EQ
            // owns the foreground. Track a held pointer until physical release.
            if ((GetAsyncKeyState(1) & 0x8000) != 0) MovePress(MousePosition, Environment.TickCount64);
            else EndPress(MousePosition, Environment.TickCount64);
        };
        UpdateHint();
    }

    private static bool StorageFailure(Exception e) => GroupCommandRunner.ReadFailure(e) || e is System.Text.Json.JsonException;
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000080; return p; } // NOACTIVATE | TOOLWINDOW
    }
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x21) { message.Result = 3; return; } // WM_MOUSEACTIVATE / MA_NOACTIVATE
        base.WndProc(ref message);
    }

    internal void Flash(bool sender, long now)
    {
        flash = sender ? State.Sending : State.Receiving;
        flashUntil = now + FlashMs;
    }

    internal void UpdateState(bool included, bool enabled, long now)
    {
        if (!included || !enabled) flashUntil = 0;
        var next = !included ? State.Excluded : !enabled ? State.Paused :
            now < flashUntil ? flash : State.Ready;
        bool relock = Movable && !pressed && now >= unlockUntil;
        if (relock) unlockUntil = 0;
        if (state == next && !relock) return;
        state = next;
        UpdateHint();
    }

    private void UpdateHint()
    {
        Cursor = Movable ? Cursors.SizeAll : Cursors.Hand;
        string status = state switch
        {
            State.Excluded => "Excluded", State.Paused => "Included · pass-through paused",
            State.Sending => "Sent input", State.Receiving => "Received input", _ => "Included"
        };
        AccessibleName = Client.Character.Name + " · " + status;
        tip.SetToolTip(this, AccessibleName + "\nClick to " + (state == State.Excluded ? "include" : "exclude") +
            (Movable ? " · Drag to move" : " · Hold to move"));
        Invalidate();
    }

    internal bool Place(GameFrame next, nint owner = 0, Rectangle[]? covered = null)
    {
        covered ??= [];
        if (frame == next && surface == owner && covers.AsSpan().SequenceEqual(covered) &&
            (placement == null || Bounds == placement)) return placement != null;
        CancelPress();
        frame = next;
        surface = owner;
        covers = covered;
        if (!IsHandleCreated) { Location = next.Area.Location; _ = Handle; }
        int dpi = DeviceDpi;
        PlaceAt(dpi);
        if (dpi != DeviceDpi) PlaceAt(DeviceDpi);
        return placement != null && Bounds == placement;

        void PlaceAt(int scale)
        {
            int Pixels(int n) => (int)Math.Round(n * scale / 96.0);
            var size = new Size(Pixels(42), Pixels(28));
            var point = positions is null
                ? new Point(next.Area.Right - size.Width - Pixels(10), next.Area.Top + Pixels(10))
                : AnchorPositions.Resolve(positions, size, next);
            placement = Fit(next.Area, size, point, covers);
            if (placement is { } bounds) Bounds = bounds;
        }
    }

    // The nearest free position is either the requested point or flush against
    // one or more occluding edges. Temporary overlap never changes the saved anchor.
    internal static Rectangle? Fit(Rectangle area, Size size, Point point, Rectangle[] covers)
    {
        if (area.Width < size.Width || area.Height < size.Height) return null;
        int x = Math.Clamp(point.X, area.Left, area.Right - size.Width);
        int y = Math.Clamp(point.Y, area.Top, area.Bottom - size.Height);
        var target = new Rectangle(new(x, y), size);
        if (!covers.Any(target.IntersectsWith)) return target;
        if (covers.Any(c => c.Contains(area))) return null;

        var xs = new HashSet<int> { x };
        var ys = new HashSet<int> { y };
        foreach (var cover in covers)
        {
            xs.Add(cover.Left - size.Width);
            xs.Add(cover.Right);
            ys.Add(cover.Top - size.Height);
            ys.Add(cover.Bottom);
        }
        Rectangle? nearest = null;
        long best = long.MaxValue;
        foreach (int left in xs)
        foreach (int top in ys)
        {
            long dx = left - x, dy = top - y;
            long distance = dx * dx + dy * dy;
            var candidate = new Rectangle(left, top, size.Width, size.Height);
            if (distance >= best || !area.Contains(candidate) || covers.Any(candidate.IntersectsWith)) continue;
            nearest = candidate;
            best = distance;
        }
        return nearest;
    }

    internal void Present(bool visible, bool pinned)
    {
        if (!visible)
        {
            CancelPress();
            if (Visible) Hide();
            return;
        }
        if (!Visible) Show();
        if (GameViewStacking.IsTopmost(Handle) != pinned) GameViewStacking.SetBand(Handle, pinned);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || frame == null) return;
        BeginPress(PointToScreen(e.Location), Environment.TickCount64);
        if (!pressed) return;
        Capture = true;
        tracking.Start();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) EndPress(PointToScreen(e.Location), Environment.TickCount64);
        base.OnMouseUp(e);
    }

    internal void BeginPress(Point point, long now)
    {
        refreshOwner?.Invoke();
        if (IsDisposed || !Visible || placement == null || !Bounds.Contains(point)) return;
        if (Movable && now >= unlockUntil) { unlockUntil = 0; UpdateHint(); }
        pressed = true;
        held = moved = false;
        start = lastPointer = point;
        origin = Location;
        downAt = now;
    }

    internal void MovePress(Point point, long now, bool releasing = false)
    {
        if (!pressed) return;
        // The normal roster timer handles a stationary hold. Recheck any move
        // and the final release even if they fall between roster ticks.
        if (releasing || point != lastPointer) refreshOwner?.Invoke();
        lastPointer = point;
        if (!pressed || IsDisposed || frame == null) return;
        if (!held && now - downAt >= HoldMs)
        {
            held = true;
            unlockUntil = now + LockMs;
            UpdateHint();
        }
        if (!Movable) return;
        int dx = point.X - start.X, dy = point.Y - start.Y;
        if (!moved && Math.Abs(dx) < 3 && Math.Abs(dy) < 3) return;
        if (Fit(frame.Area, Size, origin + new Size(dx, dy), covers) is not { } position || Bounds == position) return;
        moved = true;
        placement = position;
        Bounds = position;
        unlockUntil = now + LockMs;
    }

    internal void EndPress(Point point, long now)
    {
        if (!pressed) return;
        MovePress(point, now, releasing: true);
        if (!pressed || IsDisposed) return;
        ReleasePress();
        if (Bounds != placement) return;
        if (moved && frame != null)
        {
            try { positions = AnchorPositions.Remember(positionsFile, Client.Character.Name, frame, Location, Size); }
            catch (Exception error) when (StorageFailure(error))
            { Location = origin; placement = Bounds; report("Could not save keyboard position · " + error.Message); }
        }
        else if (!held && Bounds.Contains(point)) toggle(Client);
    }

    private void ReleasePress()
    {
        pressed = false;
        tracking.Stop();
        if (Capture) Capture = false;
    }

    private void CancelPress()
    {
        if (pressed) { ReleasePress(); Location = origin; placement = Bounds; }
        if (Movable) { unlockUntil = 0; UpdateHint(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.ScaleTransform(ClientSize.Width / 42f, ClientSize.Height / 28f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var ink = state switch
        {
            State.Excluded => Color.FromArgb(133, 144, 154),
            State.Paused => Color.FromArgb(202, 174, 115),
            State.Sending => Color.FromArgb(255, 220, 103),
            State.Receiving => Color.FromArgb(109, 206, 255),
            _ => Color.FromArgb(120, 220, 201)
        };
        using var border = new Pen(Movable ? Color.White : Color.FromArgb(130, ink), 1.4f);
        if (Movable) border.DashStyle = DashStyle.Dash;
        g.DrawRectangle(border, 1, 1, 40, 26);
        using var stroke = new Pen(ink, 1.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var fill = new SolidBrush(ink);
        g.DrawRectangle(stroke, 5, 7, 23, 14);
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < 5; col++) g.FillRectangle(fill, 8 + col * 3.8f, 9.5f + row * 3.5f, 2, 2);
        g.DrawLine(stroke, 11, 18, 22, 18);
        if (state is State.Sending or State.Receiving)
        {
            int direction = state == State.Sending ? -1 : 1;
            g.DrawLine(stroke, 35, 8, 35, 20);
            g.DrawLines(stroke, new Point[] { new(32, 14 + 2 * direction), new(35, 14 + 6 * direction), new(38, 14 + 2 * direction) });
        }
        else if (state == State.Excluded)
        {
            g.DrawLine(stroke, 33, 12, 37, 16);
            g.DrawLine(stroke, 33, 16, 37, 12);
        }
        else if (state == State.Paused)
        {
            g.DrawLine(stroke, 33, 11, 33, 17);
            g.DrawLine(stroke, 37, 11, 37, 17);
        }
        else g.FillEllipse(fill, 32, 11, 6, 6);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tracking.Dispose(); tip.Dispose(); }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
}
