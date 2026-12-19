using W = System.Windows;
namespace TeamBar;

internal static class OverlayStackingTests
{
    internal static void Run(Action<bool, string> check)
    {
        var shown = new List<W.Window>();
        T Show<T>(T window, W.Window? owner = null) where T : W.Window
        {
            window.Width = 40; window.Height = 40; window.Left = -3200 + shown.Count * 50; window.Top = -3000;
            window.ShowActivated = false; window.ShowInTaskbar = false; window.Topmost = true;
            if (owner is not null) window.Owner = owner;
            window.Show(); shown.Add(window); return window;
        }
        W.Window Plain(W.Window? owner = null) => Show(new W.Window { WindowStyle = W.WindowStyle.None }, owner);
        W.Interop.HwndSource? connector = null;
        using var active = new System.Windows.Forms.Form { ShowInTaskbar = false, StartPosition = System.Windows.Forms.FormStartPosition.Manual,
            Location = new(-3200, -2900), Size = new(600, 60) };
        try
        {
            var dock = Show(new SpellOverlayWindow(FloatingThemes.Presets[1]));
            var corner = Plain(dock); var badge = Plain(dock); var editor = Plain(dock);
            var hosted = Show(new SpellOverlayWindow(FloatingThemes.Presets[1]), dock); var hostedLock = Plain(hosted);
            var slot = Show(new SpellContainerSlotWindow(FloatingThemes.Presets[1], "Fixture", _ => { }), dock); var picker = Plain(slot);
            var loose = Plain();
            nint Handle(W.Window window) => new W.Interop.WindowInteropHelper(window).Handle;
            connector = new(new W.Interop.HwndSourceParameters("Fixture connector", 20, 20)
                { ParentWindow = Handle(editor), WindowStyle = unchecked((int)0x90000000), ExtendedWindowStyle = 0x08000080, PositionX = -2700, PositionY = -3000 });
            active.Show();
            bool Below(nint window)
            {
                for (nint above = window; (above = GetWindow(above, 3)) != 0;) if (above == active.Handle) return true;
                return false;
            }
            W.Window[] passed = [dock, corner, badge, editor, hosted, hostedLock, slot];
            nint[] family = [.. passed.Select(Handle), Handle(picker), connector.Handle];
            bool OwnedAbove() => family.All(h => GetWindow(h, 4) is var owner && (!family.Contains(owner) || Above(h, owner)));
            bool Above(nint window, nint other)
            {
                for (nint above = other; (above = GetWindow(above, 3)) != 0;) if (above == window) return true;
                return false;
            }
            nint[] Stack()
            {
                var order = new List<nint>();
                for (nint window = GetWindow(Handle(dock), 0); window != 0; window = GetWindow(window, 2)) order.Add(window);
                return [.. family.OrderBy(order.IndexOf)];
            }
            var stacked = Stack();
            bool Unpinned() => passed.All(w => !w.Topmost) && family.All(h => !GameViewStacking.IsTopmost(h) && Below(h)) && OwnedAbove();
            check(family.All(h => GameViewStacking.OverlayRoot(h) == Handle(dock)) && GameViewStacking.OverlayRoot(Handle(loose)) == 0,
                "screen layouts treat every window a dock owns, including pickers and raw connector windows, as part of that overlay");
            GameViewStacking.ActiveWindow = () => active.Handle;
            GameViewStacking.SetOverlayBand(false, passed);
            check(Unpinned() && Stack().SequenceEqual(stacked) && GameViewStacking.IsTopmost(Handle(loose)),
                "unpinning a dock leaves it and every window it owns below the active app in their original order without moving other Team Bar windows");
            GameViewStacking.SetOverlayBand(true, passed);
            check(passed.All(w => w.Topmost) && family.All(GameViewStacking.IsTopmost) && OwnedAbove() && Stack().SequenceEqual(stacked),
                "repinning restores the dock and every window it owns in their original order");
            GameViewStacking.SetOverlayBand(false, dock, badge, hosted, slot);
            GameViewStacking.SetOverlayBand(false, corner, editor);
            GameViewStacking.SetOverlayBand(false, hostedLock);
            check(Unpinned(), "unpinning one owned window later keeps every owner below the active app");
        }
        finally
        {
            GameViewStacking.ActiveWindow = Native.GetForegroundWindow;
            connector?.Dispose();
            foreach (var window in Enumerable.Reverse(shown)) window.Close();
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint command);
}
