using System.Runtime.InteropServices;
using System.Windows.Interop;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using D = System.Drawing;
namespace TeamBar;

// This tiny owned input window is used when the rest of the display must remain
// WS_EX_TRANSPARENT. HTTRANSPARENT alone cannot pass input to a different process.
internal sealed partial class CharacterFocusBadgeWindow : W.Window
{
    private readonly C.Border hitSurface = new() { Background = new M.SolidColorBrush(M.Color.FromArgb(1, 0, 0, 0)) };
    private readonly Action<int, D.Point> routePointer;
    private readonly Action<bool> hoverPointer;
    private bool sourceReady, ownsLeftPress, hideAfterRelease;
    internal bool InputHealthy => sourceReady;
    internal D.Rectangle ScreenBounds { get; private set; }

    internal CharacterFocusBadgeWindow(SpellOverlayWindow display, Action<int, D.Point> route, Action<bool> hover)
    {
        routePointer = route; hoverPointer = hover;
        Owner = display; Title = "Team Bar · Character focus"; ShowActivated = false; ShowInTaskbar = false; Topmost = TeamBarApplication.OverlayTopmost;
        WindowStyle = W.WindowStyle.None; ResizeMode = W.ResizeMode.NoResize; AllowsTransparency = true;
        Background = M.Brushes.Transparent; Content = hitSurface; Cursor = System.Windows.Input.Cursors.Hand;
        Width = Height = 1; Focusable = false; UseLayoutRounding = true; SnapsToDevicePixels = true;
        hitSurface.MouseEnter += (_, _) =>
        {
            if (ownsLeftPress && !PhysicalLeftButtonDown())
            {
                ownsLeftPress = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
            }
            if (hideAfterRelease && !ownsLeftPress) { Hide(); return; }
            hoverPointer(true);
        };
        hitSurface.MouseLeave += (_, _) =>
        {
            hoverPointer(false);
            if (!IsMouseCaptured)
            {
                ownsLeftPress = false;
                if (hideAfterRelease) Hide();
            }
        };
        PreviewMouseLeftButtonDown += (_, e) => { ReceivePointer(0x201, PointerPosition(e)); e.Handled = true; };
        PreviewMouseLeftButtonUp += (_, e) => { ReceivePointer(0x202, PointerPosition(e)); e.Handled = true; };
        PreviewMouseMove += (_, e) => { if (ownsLeftPress) ReceivePointer(0x200, PointerPosition(e)); };
        LostMouseCapture += (_, _) =>
        {
            ownsLeftPress = false; hoverPointer(false);
            if (hideAfterRelease) Hide();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) return;
            ownsLeftPress = false; hoverPointer(false);
            if (IsMouseCaptured) ReleaseMouseCapture();
        };
        SourceInitialized += (_, _) =>
        {
            nint handle = new WindowInteropHelper(this).Handle;
            long style = ReadStyle(handle, -20).ToInt64();
            WriteStyle(handle, -20, (nint)((style | 0x08000080L) & ~0x20L)); // NOACTIVATE | TOOLWINDOW, with an actual hit surface.
            HwndSource.FromHwnd(handle).AddHook((nint hwnd, int message, nint w, nint l, ref bool handled) =>
            {
                if (message == 0x21) { handled = true; return 3; } // MA_NOACTIVATE
                return 0;
            });
            sourceReady = true;
        };
        Closed += (_, _) => { sourceReady = false; ownsLeftPress = false; };
    }

    private D.Point PointerPosition(System.Windows.Input.MouseEventArgs input)
    {
        var point = PointToScreen(input.GetPosition(this));
        return new((int)Math.Round(point.X), (int)Math.Round(point.Y));
    }

    private void ReceivePointer(int message, D.Point screen, bool captureMouse = true)
    {
        if (message == 0x201)
        {
            if (!IsVisible || hideAfterRelease) return;
            ownsLeftPress = true;
            // Real native mouse input must reach this HWND so Windows can grant
            // foreground eligibility. Do not replace it with a hook-posted message.
            // Background capture can be limited; leaving still cancels the action.
            if (captureMouse) CaptureMouse();
            routePointer(message, screen);
        }
        else if (message == 0x200)
        {
            if (ownsLeftPress) routePointer(message, screen);
        }
        else if (message == 0x202 && ownsLeftPress)
        {
            try { routePointer(message, screen); }
            finally
            {
                ownsLeftPress = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                if (hideAfterRelease) HideWhenIdle();
            }
        }
    }

    internal void HideWhenIdle()
    {
        hideAfterRelease = true;
        hoverPointer(false);
        // Defer only while native capture still owns a physically held button.
        // Background capture is limited: a missed up must never leave a stale
        // badge blocking input after its character context disappears.
        if (ownsLeftPress && IsMouseCaptured && PhysicalLeftButtonDown()) return;
        ownsLeftPress = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        Hide();
    }

    internal void SetHint(string hint, string name)
    {
        if (!Equals(hitSurface.ToolTip, hint)) hitSurface.ToolTip = hint;
        W.Automation.AutomationProperties.SetName(hitSurface, name);
        W.Automation.AutomationProperties.SetHelpText(hitSurface, hint);
    }

    internal void Place(D.Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) { HideWhenIdle(); return; }
        hideAfterRelease = false;
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        if (!IsVisible)
        {
            double dpi = ReadDpi(handle) / 96.0;
            Left = bounds.Left / dpi; Top = bounds.Top / dpi;
            Width = bounds.Width / dpi; Height = bounds.Height / dpi;
            Show();
            if (!TeamBarApplication.OverlayTopmost) GameViewStacking.SetOverlayBand(false, this);
        }
        if (!ReadBounds(handle, out var current) || current.Left != bounds.Left || current.Top != bounds.Top
            || current.Right != bounds.Right || current.Bottom != bounds.Bottom)
            PlaceWindow(handle, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x14); // NOZORDER | NOACTIVATE
        ScreenBounds = bounds;
        SpellOverlayWindow.KeepOwnedSurfaceAboveContainer(this);
    }

    [StructLayout(LayoutKind.Sequential)] private struct NativeBounds { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint ReadStyle(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint WriteStyle(nint window, int index, nint value);
    [DllImport("user32.dll", EntryPoint = "GetWindowRect")] private static extern bool ReadBounds(nint window, out NativeBounds bounds);
    [DllImport("user32.dll", EntryPoint = "GetDpiForWindow")] private static extern uint ReadDpi(nint window);
    [DllImport("user32.dll", EntryPoint = "SetWindowPos")] private static extern bool PlaceWindow(nint window, nint after, int x, int y, int width, int height, uint flags);
    private static bool PhysicalLeftButtonDown() => (ReadKeyState(1) & 0x8000) != 0;
    [DllImport("user32.dll", EntryPoint = "GetAsyncKeyState")] private static extern short ReadKeyState(int key);
}
