namespace TeamBar;

internal static partial class GameViewConditionalPlacementTests
{
    // Real z-order, a simulated foreground HWND and no activation or pointer input.
    private static void TestCustomOverlap(Point origin, Action<bool, string> check)
    {
        var display = new GameViewScreen("Fixture", GameViewKind.Custom, 3)
        {
            Custom = new(720, 360, [new(0, 0, 320, 210), new(140, 60, 320, 210), new(500, 0, 180, 120)])
        };
        var layout = new GameViewLayout("Overlap", display.Kind, display.Monitor, false, ["One", "Two", "Three"])
            { Screens = [display], AlwaysOnTop = true, AvoidTaskbar = true, MatchMasterResolution = false };
        var slots = GameViewGeometry.Slots(display, new(origin, new Size(720, 360)));
        static PlacementFixture Open(Rectangle bounds, bool pinned = false)
        {
            var form = new PlacementFixture { StartPosition = FormStartPosition.Manual, AutoScaleMode = AutoScaleMode.None,
                FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = pinned, Bounds = bounds };
            form.Show();
            return form;
        }
        static bool Above(nint higher, nint lower)
        {
            var order = GameViewStacking.WindowOrder();
            int index = order.IndexOf(higher);
            return index >= 0 && index < order.IndexOf(lower);
        }
        using var left = Open(slots[0]);
        using var right = Open(slots[1]);
        using var separate = Open(slots[2]);
        using var overlay = Open(new(slots[0].Location, new Size(100, 40)));
        using var taskbar = Open(new(slots[1].Right - 100, slots[1].Bottom - 25, 100, 25), true);
        PlacementFixture[] games = [left, right, separate];
        int pid = Environment.ProcessId;
        var seats = games.Select((g, i) => new GameViewStacking.Seat(g.Handle, pid, g.Handle, slots[i])).ToArray();
        var sources = games.Select(g => (g.Handle, pid)).ToArray();
        nint focus = left.Handle;
        nint realForeground = Native.GetForegroundWindow();
        var placements = new GameViewPlacements(false);
        using var stacking = new GameViewStacking(placements, h => h == overlay.Handle, () => [taskbar.Handle], () => focus);
        try
        {
            placements.PrepareSources(sources, layout.Characters, slots);
            stacking.Apply(layout, seats, 0);
            check(games.All(g => GameViewStacking.IsTopmost(g.Handle)) && Above(left.Handle, right.Handle) &&
                Above(overlay.Handle, left.Handle), "Applying a pinned custom layout puts the active game above its peer and below Team Bar.");
            using var unrelated = Open(slots[0], true);
            foreach (var game in games) game.Reset();
            focus = right.Handle;
            stacking.Apply(layout, seats, 0);
            check(Above(right.Handle, left.Handle) && Above(overlay.Handle, right.Handle) &&
                Above(unrelated.Handle, right.Handle) && Above(separate.Handle, right.Handle) &&
                games.Select(g => g.Bounds).SequenceEqual(slots) && games.All(g => g.Sizes.Count == 0) &&
                separate.Changed.Count == 0 && Native.GetForegroundWindow() == realForeground,
                "Changing the active game only reorders intersecting seats, preserving unrelated windows, geometry and keyboard focus.");
            foreach (var game in games) game.Reset();
            stacking.Apply(layout, seats, 0);
            focus = unrelated.Handle;
            stacking.Apply(layout, seats, 0);
            check(games.All(g => g.Changed.Count == 0), "Stable and external foreground checks leave the stack untouched.");

            var taskbarLayout = layout with { AlwaysOnTop = false, AvoidTaskbar = false };
            focus = left.Handle;
            stacking.Apply(taskbarLayout, seats, 0);
            check(Above(left.Handle, right.Handle) && Above(right.Handle, taskbar.Handle) &&
                GameViewStacking.IsTopmost(left.Handle) && !GameViewStacking.IsTopmost(separate.Handle),
                "A foreground game can overlap a peer covering the taskbar without pinning a separate seat.");
            focus = unrelated.Handle;
            stacking.Apply(taskbarLayout, seats, 0);
            check(games.All(g => !GameViewStacking.IsTopmost(g.Handle)), "External focus releases both temporary taskbar pins.");

            placements.PrepareSources(sources, layout.Characters, [slots[0], slots[0], slots[2]]);
            using var tile = Open(slots[1]);
            var matching = layout with { MatchMasterResolution = true };
            seats[1] = seats[1] with { Surface = tile.Handle };
            focus = right.Handle;
            stacking.Apply(matching, seats, left.Handle);
            check(Above(tile.Handle, left.Handle) && Above(left.Handle, right.Handle) &&
                !GameViewStacking.IsTopmost(right.Handle), "A focused scaled source promotes its preview while staying behind the reference.");
            focus = left.Handle;
            stacking.Apply(matching, seats, left.Handle);
            check(Above(left.Handle, tile.Handle) && Above(left.Handle, right.Handle),
                "The reference returns above its overlapping preview on focus.");

            seats[1] = seats[1] with { Surface = right.Handle, Slot = slots[0] };
            focus = right.Handle;
            stacking.Apply(layout with { AlwaysOnTop = false }, seats, 0);
            check(Above(right.Handle, left.Handle) && !GameViewStacking.IsTopmost(right.Handle) &&
                right.Bounds == left.Bounds, "Identical custom rectangles can be focused independently in the ordinary band.");
        }
        finally { placements.Restore(); }
        check(games.Select(g => g.Bounds).SequenceEqual(slots) && games.All(g => !GameViewStacking.IsTopmost(g.Handle)) &&
            Native.GetForegroundWindow() == realForeground, "Ending the overlap fixture restores placement without activation.");
        GameViewSession.TestOverlapPlan(layout, slots, games.Select(g => g.Handle).ToArray(), check);
    }
}

internal sealed partial class GameViewSession
{
    internal static void TestOverlapPlan(GameViewLayout layout, Rectangle[] slots, nint[] handles, Action<bool, string> check)
    {
        var matching = layout with { MatchMasterResolution = true, AlwaysOnTop = false };
        using var session = new GameViewSession(false, null, _ => false, () => []);
        session.ApplyForTest(matching, slots, handles, background: true);
        session.CheckWindowsForTest();
        check(session.IsActive && session.SurfaceHandles.SequenceEqual(handles) &&
            handles.Select(h => Control.FromHandle(h)!.Bounds).SequenceEqual(slots),
            "An overlapping reference keeps all fixed windows interactive at their own sizes with matching checked.");
        var separateMaster = matching with { MasterSlot = 2 };
        session.ApplyForTest(separateMaster, slots, [handles[0], handles[1], 0], background: true);
        check(session.IsActive && session.SurfaceHandles.SequenceEqual(new nint[] { handles[0], handles[1], 0 }),
            "Overlapping fixed slots stay usable when an isolated master is offline.");
        var ready = session.plan! with { Homes = handles.Select(h => new Client(h, Environment.ProcessId, 1, "Test")).ToArray() };
        check(ready.FixedMatching && ready.Cover == 2 && !ready.HasPreview(0) && !ready.HasPreview(1),
            "A separate reference can still supply matching for unobstructed slots.");
        var swapping = ready with { Layout = separateMaster with { SwapOnClick = true } };
        check(swapping.HasPreview(0) && swapping.HasPreview(1) && swapping.Target(1) == slots[2],
            "Quick Swap continues to use master-resolution previews for custom slots.");
    }
}
