using TeamBar;

// A background test cannot see the foreground move, but activation still
// changes this thread's active window. Hold our own window active instead.
internal sealed class ActiveWindowWatch : IDisposable
{
    private readonly Form holder = new() { Text = "Team Bar · Activation test", FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false,
        StartPosition = FormStartPosition.Manual, Bounds = new(-32000, -32000, 1, 1) };
    internal ActiveWindowWatch()
    {
        holder.Show(); Native.SetActiveWindow(holder.Handle); Application.DoEvents();
        if (Native.GetActiveWindow() != holder.Handle) throw new InvalidOperationException("The activation test could not hold its own window active.");
    }
    internal bool Kept { get { Application.DoEvents(); return Native.GetActiveWindow() == holder.Handle; } }
    public void Dispose() => holder.Dispose();
}

internal sealed partial class FloatingWorkspace
{
    internal static void TestOverlayBandKeepsFocus(string profile)
    {
        static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
        var team = new TeamDefinition(1, [new("runa", "Runa")], [new("runa-sk", "runa", "Shadowknight")], [new("sit", "Sit", [])]);
        DetectedClient[] clients = [new(11, 1, 111, 0, new("Runa", 5, 130))];
        using var journal = new StreamWriter(Stream.Null); using var watch = new ActiveWindowWatch();
        using var workspace = new FloatingWorkspace(new("unused-controller", team, TeamEditing.Bind(team, clients), clients), [], profile, journal);
        workspace.Show();
        Check(watch.Kept && GameViewStacking.IsTopmost(workspace.Handle), "Floating buttons must open in the topmost band without taking focus.");
        workspace.SetOverlayTopmost(false);
        Check(watch.Kept && !GameViewStacking.IsTopmost(workspace.Handle), "Unpinning floating buttons must not activate them.");
        workspace.SetOverlayTopmost(true);
        Check(watch.Kept && GameViewStacking.IsTopmost(workspace.Handle), "Repinning floating buttons must not activate them or close the tray menu.");
        workspace.SetOverlayTopmost(false); workspace.Hide(); workspace.SetOverlayTopmost(true);
        workspace.connected = workspace.surfacesReady = true; workspace.UpdateSurfaceVisibility();
        Check(watch.Kept && workspace.Visible && GameViewStacking.IsTopmost(workspace.Handle), "Floating buttons shown again must take the current band without taking focus.");
        workspace.Close();
    }
}
