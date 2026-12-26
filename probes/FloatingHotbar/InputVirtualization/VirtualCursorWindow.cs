using System.Runtime.InteropServices;

namespace TeamBar.InputVirtualization;

// Draw-only mirror, owned by its recipient window. It never moves the physical
// cursor, activates a window, receives clicks, or claims the game accepted input.
internal sealed class VirtualCursorWindow : Form
{
    private readonly nint target;
    private readonly int targetPid;
    private readonly long generation;
    private long revision;
    private long epoch, sequence, nextRefresh;
    internal bool Matches(InputSurface surface) => !IsDisposed && !Disposing &&
        target == (nint)surface.Window && targetPid == surface.ProcessId && generation == surface.Generation &&
        (!IsHandleCreated || GetWindow(Handle, 4) == target);
    private Region? clip;
    private Rectangle? clipBounds;
    private readonly RecipientWindow owner;
    private static readonly Point[] Arrow = [new(0,0), new(1,23), new(7,18), new(11,27), new(15,25), new(11,16), new(20,16)];
    internal VirtualCursorWindow(InputSurface surface)
    {
        if (!surface.Valid) throw new ArgumentException("Invalid cursor recipient.");
        target = (nint)surface.Window; targetPid = surface.ProcessId; generation = surface.Generation;
        revision = surface.Revision; owner = new RecipientWindow(target);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        // The layered bitmap is submitted directly. A WinForms TransparencyKey would
        // call SetLayeredWindowAttributes and prevent UpdateLayeredWindow from working.
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(23, 29);
        AccessibleName = "Mirrored mouse position";
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020 | 0x00080000; // noactivate/toolwindow/transparent/layered
            return cp;
        }
    }

    internal bool Present(PointerState state, bool recipientForeground, Rectangle? viewport = null)
    {
        if (IsDisposed || Disposing) return false;
        var surface = state.Surface;
        GetWindowThreadProcessId(target, out uint pid);
        if (!surface.Valid || state.Epoch <= 0 || surface.Window != (long)target || surface.ProcessId != targetPid ||
            surface.Generation != generation || pid != targetPid || !IsWindowVisible(target) || IsIconic(target))
        { Hide(); return false; }
        // An asynchronous stale render must neither resurrect a stopped cursor nor hide a newer one.
        if (state.Epoch < epoch || state.Epoch == epoch && state.Sequence < sequence || surface.Revision < revision) return false;
        bool refresh = epoch != state.Epoch || revision != surface.Revision;
        epoch = state.Epoch; sequence = state.Sequence;
        revision = surface.Revision;
        if (!state.CursorVisible || !state.Position.Valid || recipientForeground) { Hide(); return false; }
        var point = state.DisplayPoint;
        var bounds = new Rectangle(point, ClientSize);
        var visible = Rectangle.Intersect(bounds, surface.Display);
        if (viewport is { } clipTo) visible.Intersect(clipTo);
        visible.Offset(-point.X, -point.Y);
        if (visible.Width <= 0 || visible.Height <= 0) { Hide(); return false; }
        if (clipBounds != visible)
        {
            var old = clip; clip = new Region(visible); Region = clip; old?.Dispose(); clipBounds = visible;
            refresh = true;
        }
        if (Location != point) Location = point;
        if (!Visible || !IsHandleCreated || !IsWindowVisible(Handle))
        {
            if (Visible) Hide();
            Show(owner);
            refresh = true;
        }
        // Windows can leave a layered HWND marked visible after its image is lost.
        // Re-submit at rest too, without re-creating the window on each mouse move.
        long now = Environment.TickCount64;
        if (!refresh && now < nextRefresh) return true;
        nextRefresh = 0;
        if (!IsWindowVisible(Handle) || GetWindow(Handle, 4) != target ||
            !CursorLayer.AlignWithOwner(Handle, target) || !CursorLayer.Draw(Handle, point, ClientSize, Arrow))
        { Hide(); return false; }
        nextRefresh = now + 750;
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084) { m.Result = -1; return; } // HTTRANSPARENT
        if (m.Msg == 0x0021) { m.Result = 3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Region = null; clip?.Dispose(); clip = null; }
        base.Dispose(disposing);
    }

    private sealed class RecipientWindow(nint window) : IWin32Window { public nint Handle => window; }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
}
