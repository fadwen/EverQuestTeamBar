using System.Reflection;
using System.Runtime.InteropServices;

namespace TeamBar;

internal static partial class GameViewConditionalPlacementTests
{
    private const int WindowPositionChanging = 0x0046, WindowPositionChanged = 0x0047, WindowSize = 0x0005,
        SystemCommand = 0x0112;
    private const uint NoSize = 0x0001, NoMove = 0x0002, NoActivate = 0x0010, NoZOrder = 0x0004,
        NoOwnerZOrder = 0x0200, NoChanging = 0x0400;

    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        internal nint Window, After;
        internal int X, Y, Width, Height;
        internal uint Flags;
    }

    private sealed class PlacementFixture : Form
    {
        internal List<uint> Changing { get; } = [];
        internal List<uint> Changed { get; } = [];
        internal List<nint> Sizes { get; } = [];
        internal List<nint> Commands { get; } = [];
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams
        {
            get { var parameters = base.CreateParams; parameters.ExStyle |= 0x08000000; return parameters; }
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WindowPositionChanging)
                Changing.Add(Marshal.PtrToStructure<Position>(message.LParam).Flags);
            else if (message.Msg == WindowPositionChanged)
                Changed.Add(Marshal.PtrToStructure<Position>(message.LParam).Flags);
            else if (message.Msg == WindowSize) Sizes.Add(message.WParam);
            else if (message.Msg == SystemCommand) Commands.Add(message.WParam);
            base.WndProc(ref message);
        }
        internal void Reset() { Changing.Clear(); Changed.Clear(); Sizes.Clear(); Commands.Clear(); }
    }

    internal static void Run(string output)
    {
        var checks = new List<string>();
        var observations = new List<object>();
        void Check(bool passed, string message)
        { if (!passed) throw new InvalidOperationException(message); checks.Add(message); }
        var position = typeof(GameViewPlacements).GetMethod("PositionOuter", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The production outer-frame helper is missing.");
        void Place(nint window, Rectangle bounds, bool exactSize) =>
            position.Invoke(null, [window, "Conditional placement fixture", bounds, exactSize]);
        var primary = Screen.PrimaryScreen ?? throw new InvalidOperationException("A display is required.");
        var screens = new[] { primary }.Concat(Screen.AllScreens.Where(s => !s.Primary &&
            (s.Bounds.X < 0 || s.Bounds.Y < 0)));
        foreach (var screen in screens)
        {
            var area = screen.WorkingArea;
            using var fixture = new PlacementFixture
            {
                Text = "Conditional placement fixture", StartPosition = FormStartPosition.Manual,
                FormBorderStyle = FormBorderStyle.Sizable, ShowInTaskbar = false,
                Location = new(area.Left + 30, area.Top + 30), ClientSize = new(300, 180)
            };
            fixture.Show();
            Application.DoEvents();
            nint foreground = Native.GetForegroundWindow();
            foreach (bool exact in new[] { false, true })
            {
                var original = GameViewPlacements.Bounds(fixture.Handle);
                fixture.Reset();
                Place(fixture.Handle, original, exact);
                Check(fixture.Changing.Count == 0 && fixture.Changed.Count == 0 && fixture.Sizes.Count == 0 &&
                    fixture.Commands.Count == 0 && GameViewPlacements.Bounds(fixture.Handle) == original,
                    $"{screen.DeviceName}, exact {exact}: identical placement sends no position, size or mode messages.");

                void Verify(Rectangle target, uint required, uint prohibited, int sizeMessages, string operation)
                {
                    fixture.Reset();
                    Place(fixture.Handle, target, exact);
                    uint stable = NoActivate | NoZOrder | NoOwnerZOrder | required | (exact ? NoChanging : 0u);
                    Check(GameViewPlacements.Bounds(fixture.Handle) == target,
                        $"{screen.DeviceName}, exact {exact}: {operation} reaches the exact requested outer bounds.");
                    Check(fixture.Changed.Count == 1 && (fixture.Changed[0] & stable) == stable &&
                        (fixture.Changed[0] & prohibited) == 0,
                        $"{screen.DeviceName}, exact {exact}: {operation} preserves native placement flags and changes only required dimensions.");
                    Check(fixture.Changing.Count == (exact ? 0 : 1) &&
                        fixture.Changing.All(flags => (flags & stable) == stable && (flags & prohibited) == 0) &&
                        fixture.Sizes.Count == sizeMessages && fixture.Sizes.All(state => state == 0),
                        $"{screen.DeviceName}, exact {exact}: {operation} sends only the required sizing and negotiation messages.");
                    Check(fixture.Commands.Count == 0 && fixture.WindowState == FormWindowState.Normal &&
                        Native.GetForegroundWindow() == foreground,
                        $"{screen.DeviceName}, exact {exact}: {operation} leaves window mode and foreground unchanged.");
                    observations.Add(new { screen = screen.DeviceName, exact, operation, target,
                        changing = fixture.Changing.ToArray(), changed = fixture.Changed.ToArray(), sizes = fixture.Sizes.Count });
                }

                var moved = original with { X = original.X + 17, Y = original.Y + 13 };
                Verify(moved, NoSize, NoMove, 0, "move only");
                var resized = moved with { Width = moved.Width + 40, Height = moved.Height + 26 };
                Verify(resized, NoMove, NoSize, 1, "size only");
                Verify(original, 0, NoMove | NoSize, 1, "move and size");
            }
            fixture.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            var maximized = GameViewPlacements.Bounds(fixture.Handle);
            fixture.Reset();
            Place(fixture.Handle, maximized, false);
            Place(fixture.Handle, maximized, true);
            Check(fixture.Changing.Count == 0 && fixture.Changed.Count == 0 && fixture.Sizes.Count == 0 &&
                fixture.Commands.Count == 0 && fixture.WindowState == FormWindowState.Maximized &&
                GameViewPlacements.Bounds(fixture.Handle) == maximized,
                $"{screen.DeviceName}: identical maximized placements keep the existing mode without native messages.");
        }
        TestCustomOverlap(primary.WorkingArea.Location, Check);
        bool keptFailure = false;
        try { Place(0, new Rectangle(10, 20, 300, 200), true); }
        catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException failure &&
            failure.Message == "Windows could not position Conditional placement fixture's native frame.") { keptFailure = true; }
        Check(keptFailure, "An unavailable native window retains the existing placement error.");
        CollectorFormat.WriteNew(output, new { passed = true, checks, observations, gameInputSent = false,
            scope = "Owned Windows Forms only on the fixture desktop; no game windows are discovered or controlled." });
    }
}
