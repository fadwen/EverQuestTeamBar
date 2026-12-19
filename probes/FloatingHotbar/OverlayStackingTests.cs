using W = System.Windows;
namespace TeamBar;

internal static class OverlayStackingTests
{
    internal static void Run(Action<bool, string> check)
    {
        var shown = new List<W.Window>();
        W.Window Show(W.Window? owner = null)
        {
            var window = new W.Window { Width = 40, Height = 40, Left = -3000 + shown.Count * 50, Top = -3000, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = W.WindowStyle.None, Topmost = true };
            if (owner is not null) window.Owner = owner;
            window.Show(); shown.Add(window); return window;
        }
        using var active = new System.Windows.Forms.Form { ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual,
            Location = new(-3000, -2900), Size = new(120, 60) };
        try
        {
            var dock = new SpellOverlayWindow(FloatingThemes.Presets[1]) { Width = 40, Height = 40, Left = -3100, Top = -3000, ShowActivated = false, Topmost = true };
            dock.Show(); shown.Add(dock);
            var corner = Show(dock); var badge = Show(dock);
            var hosted = new SpellOverlayWindow(FloatingThemes.Presets[1]) { Width = 40, Height = 40, Left = -2800, Top = -3000, ShowActivated = false, Topmost = true, Owner = dock };
            hosted.Show(); shown.Add(hosted);
            var hostedLock = Show(hosted);
            active.Show();
            nint Handle(W.Window window) => new W.Interop.WindowInteropHelper(window).Handle;
            bool Below(W.Window window)
            {
                for (nint above = Handle(window); (above = GetWindow(above, 3)) != 0;) if (above == active.Handle) return true;
                return false;
            }
            bool Unpinned(params W.Window[] windows) => windows.All(w => !w.Topmost && !GameViewStacking.IsTopmost(Handle(w)) && Below(w));
            GameViewStacking.ActiveWindow = () => active.Handle;
            W.Window[] all = [dock, corner, badge, hosted, hostedLock];
            GameViewStacking.SetOverlayBand(false, all);
            check(Unpinned(all), "unpinning a dock with owned windows leaves the dock and each owned window below the active app");
            GameViewStacking.SetOverlayBand(true, all);
            check(all.All(w => w.Topmost && GameViewStacking.IsTopmost(Handle(w))), "repinning restores the dock and its owned windows");
            GameViewStacking.SetOverlayBand(false, dock, badge, hosted);
            GameViewStacking.SetOverlayBand(false, corner);
            GameViewStacking.SetOverlayBand(false, hostedLock);
            check(Unpinned(all), "unpinning one owned window later keeps every owner below the active app");
        }
        finally
        {
            GameViewStacking.ActiveWindow = Native.GetForegroundWindow;
            foreach (var window in Enumerable.Reverse(shown)) window.Close();
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
}
