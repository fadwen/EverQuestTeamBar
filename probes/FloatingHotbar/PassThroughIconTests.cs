using System.Drawing.Imaging;

namespace TeamBar;

internal static class PassThroughIconTests
{
    private sealed class TestWindow : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    internal static void Run(string directory, Action<bool, string> check)
    {
        var client = new DetectedClient(101, 23, 17, 0, new("Elm", 10, 130));
        string entity = Path.Combine(directory, "test-icons");
        var frame = new GameFrame("first", "First monitor", new(50, 100, 800, 500));
        int toggles = 0;
        Action? beforeInput = null;
        using var icon = new PassThroughIcon(client, entity, _ => toggles++, message => throw new InvalidOperationException(message),
            () => beforeInput?.Invoke());
        var foreground = Native.GetForegroundWindow();
        icon.Place(frame);
        icon.Present(true, false);
        check(icon.Visible && Native.GetForegroundWindow() == foreground && frame.Area.Contains(icon.Bounds),
            "The keyboard icon appears in the client area without activating its window.");
        check(TeamBarApplication.AboveIcon([23, 17], 23, 17) && !TeamBarApplication.AboveIcon([17, 23], 23, 17),
            "Stacked EQ windows give the visible character priority.");
        void Capture(string name)
        {
            using var image = new Bitmap(icon.Width, icon.Height);
            icon.DrawToBitmap(image, icon.ClientRectangle);
            image.Save(Path.Combine(directory, "key-icon-" + name + ".png"), ImageFormat.Png);
        }
        icon.UpdateState(true, true, 200);
        Capture("ready");
        icon.Flash(true, 201);
        icon.UpdateState(true, true, 202);
        check(icon.Display == PassThroughIcon.State.Sending, "An acknowledged sender flashes up.");
        Capture("sending");
        icon.Flash(false, 210);
        icon.UpdateState(true, true, 220);
        check(icon.Display == PassThroughIcon.State.Receiving, "A receiving character flashes down.");
        Capture("receiving");
        icon.UpdateState(true, true, 210 + PassThroughIcon.FlashMs);
        check(icon.Display == PassThroughIcon.State.Ready, "Activity returns to the included appearance.");
        icon.UpdateState(true, false, 900);
        check(icon.Display == PassThroughIcon.State.Paused, "Global pause is distinct from individual exclusion.");
        Capture("paused");
        icon.Flash(true, 940);
        icon.UpdateState(false, true, 955);
        check(icon.Display == PassThroughIcon.State.Excluded, "Opting out overrides an activity flash immediately.");
        Capture("excluded");
        var point = new Point(icon.Left + 10, icon.Top + 10);
        var origin = icon.Location;
        icon.BeginPress(point, 1000);
        icon.EndPress(point, 1100);
        check(toggles == 1 && !icon.Movable && icon.Location == origin, "A click on a gray icon re-enables it.");
        icon.BeginPress(point, 1300);
        icon.MovePress(point, 1899);
        check(!icon.Movable, "A short press cannot unlock positioning.");
        icon.MovePress(point, 1900);
        check(icon.Movable && toggles == 1, "Holding for 600 ms unlocks movement without changing participation.");
        Capture("unlocked");
        var delta = new Size(-93, 65);
        icon.EndPress(point + delta, 2000);
        check(icon.Location == origin + delta && toggles == 1 && icon.Movable, "Long-press drag saves the new location without toggling.");
        icon.BeginPress(point + delta, 2100);
        icon.EndPress(point + delta, 2200);
        check(toggles == 2, "A stationary click still toggles while unlocked.");
        icon.BeginPress(point + delta, 2300);
        icon.EndPress(new(-500, -500), 2400);
        check(icon.Location == frame.Area.Location && toggles == 2, "An unlocked drag stays inside the game frame.");
        icon.UpdateState(true, true, 5399);
        check(icon.Movable, "Moving restarts the relock timer.");
        icon.UpdateState(true, true, 5400);
        check(!icon.Movable && icon.Location == frame.Area.Location, "Three idle seconds lock the new position.");
        icon.BeginPress(new(60,110), 6000);
        icon.EndPress(new(180,210), 6800);
        var saved = icon.Location;
        icon.Place(frame with { Area = new(-1300, 150, 625, 360) });
        check(icon.Left < 0 && icon.Top > 150 && !icon.Movable, "Resizing follows the character into a smaller frame.");
        var neighbor = new Rectangle(450, 100, 800, 500);
        icon.Place(frame, 17, [neighbor]);
        icon.BeginPress(icon.Location, 7100);
        icon.EndPress(new(1200, 870), 7800);
        check(icon.Right == neighbor.Left && icon.Bottom == frame.Area.Bottom && toggles == 2,
            "Dragging across an overlapping character stops the entire keyboard at the last exposed pixel.");
        saved = icon.Location;
        var behind = new Rectangle(300, 100, 800, 500);
        check(icon.Place(frame, 17, [behind]) && icon.Right == behind.Left,
            "An overlapping foreground character temporarily displaces the icon.");
        check(!icon.Place(frame, 17, [frame.Area]), "A fully covered character has no clickable icon.");
        icon.Present(false, false);
        check(icon.Place(frame, 17) && icon.Location == saved, "Uncovering the client restores its preferred anchor.");
        icon.Present(true, false);
        icon.Location = new(900, 0);
        check(icon.Place(frame, 17) && icon.Location == saved, "An external move is corrected even when EQ has not moved.");

        icon.BeginPress(saved, 8000);
        icon.MovePress(new(1200, 850), 8700);
        check(icon.Right == frame.Area.Right && icon.Bottom == frame.Area.Bottom, "An adjacent window cannot receive a dragged icon.");
        var preview = frame with { Area = new(-650, 80, 300, 200) };
        beforeInput = () => icon.Place(preview, 29);
        icon.EndPress(new(1200, 850), 8800);
        check(!icon.Movable && preview.Area.Contains(icon.Bounds) && toggles == 2,
            "A swap between ticks cancels the drag and follows the character to its preview without toggling.");
        beforeInput = null;
        icon.Place(frame, 17);
        check(icon.Location == saved, "A swap during a drag leaves the saved anchor untouched.");
        icon.BeginPress(saved, 9000);
        beforeInput = () => icon.Place(frame, 30);
        icon.EndPress(saved, 9100);
        check(toggles == 2, "Replacing the surface in the same slot cancels an in-flight click.");
        beforeInput = null;
        icon.BeginPress(saved, 9200);
        icon.MovePress(new(700, 350), 9900);
        icon.Present(false, false);
        icon.EndPress(new(700, 350), 10000);
        check(!icon.Movable && icon.Location == saved && toggles == 2, "Losing the preview cancels the pending position change.");

        var area = new Rectangle(0, 0, 200, 100);
        check(PassThroughIcon.Fit(area, new(42, 28), new(150, 65), [new(100, 0, 100, 100), new(0, 50, 100, 50)]) ==
            new Rectangle(58, 22, 42, 28), "Overlapping neighbors can constrain both axes at once.");
        check(PassThroughIcon.Fit(area, new(42, 28), new(10, 10), [new(0, 0, 90, 100), new(110, 0, 90, 100)]) == null &&
            PassThroughIcon.Fit(new(0, 0, 41, 28), new(42, 28), Point.Empty, []) == null,
            "The icon stays hidden when only a thin strip is exposed.");
        using var restored = new PassThroughIcon(client with { Character = new("Elm", 3, 130) }, entity, _ => { }, _ => { });
        restored.Place(frame);
        check(restored.Location == saved && !icon.Visible, "The saved position survives relaunch and persona changes.");

        using var window = new TestWindow { StartPosition = FormStartPosition.Manual, ShowInTaskbar = false,
            Text = "Team Bar · Test client", Bounds = new(40, 50, 360, 230) };
        window.Show();
        var fixture = client with { ProcessId = Environment.ProcessId, Window = window.Handle.ToInt64() };
        GameFrame? Read() => AnchorPositions.ReadFrame(fixture, null, out _, requireVisibleSlot: true);
        var initial = Read();
        check(initial != null && restored.Place(initial) && window.RectangleToScreen(window.ClientRectangle).Contains(restored.Bounds),
            "A real window's borders and title bar are outside the icon's allowed area.");
        window.Bounds = new(430, 90, 270, 170);
        var resized = Read();
        check(resized != null && resized != initial && restored.Place(resized) &&
            window.RectangleToScreen(window.ClientRectangle).Contains(restored.Bounds),
            "Moving and resizing a Windows client keeps the keyboard within its current client area.");
        window.Hide();
        check(Read() == null, "Hiding the Windows client invalidates the icon frame.");
    }
}
