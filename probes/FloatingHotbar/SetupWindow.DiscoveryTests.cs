using W = System.Windows;

namespace TeamBar;

public partial class SetupWindow
{
    internal static void RunDiscoveryTest(string output)
    {
        string root = Path.GetFullPath(output) + ".fixtures";
        if (File.Exists(output) || Directory.Exists(root)) throw new IOException("Use a fresh roster test output.");
        Directory.CreateDirectory(root);
        using var access = GameDataAccess.FixtureScope(true);
        var app = new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new W.Threading.DispatcherSynchronizationContext(app.Dispatcher));
        string profile = Path.Combine(root, "team.json");
        var team = new TeamDefinition(1, [new("ranger", "Rowan")], [new("ranger-persona", "ranger", "Ranger")], []);
        TeamEditing.Save(profile, team, []);
        StandaloneButtons.Save(StandaloneButtons.PathFor(profile, "assist"), new(1, "assist", "Assist", team.Characters, team.Personas,
            [new(new(CharacterId: "ranger"), "H")], []), null);

        GameSession Window(string folder, string channel, int pid)
        {
            string directory = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
            string executable = Path.Combine(directory, "eqgame.exe");
            File.WriteAllBytes(executable, []);
            File.WriteAllText(Path.Combine(directory, "LaunchPad.ini"), $"[Settings]\nid=eq\nappName=EverQuest\nenvironment={channel}\n");
            return new(pid, pid * 3, pid * 9, 0, "Fixture window") { Installation = EqInstallationDiscovery.FromExecutable(executable) };
        }
        var live = Window("Portable A", "live", 311);
        var beta = Window("Portable B", "beta", 312);
        var store = new LocalUserSettingsStore(Path.Combine(root, "settings.json"));
        store.SaveScreenDirectory(live.Installation!.Directory);
        GameSession[] running = [];
        int scans = 0;
        Discovery Discover()
        {
            Interlocked.Increment(ref scans);
            return new(ClientSessions.LiveWindows(Volatile.Read(ref running)).Select(w => new DetectedClient(w.ProcessId,
                w.StartedUtcTicks, w.Window, w.Left, new("Rowan", 4, 120)) { ExecutablePath = w.Installation!.Executable }).ToArray(), []);
        }
        int connections = 0;
        using var host = TeamBarApplication.DiscoveryFixture(app, store, (file, controller) => new SetupWindow(file, controller, Discover, userSettings: store,
            windowProvider: () => Volatile.Read(ref running), requiresWindowedMode: _ => false)
        {
            ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
            connectHotkeys = () => { connections++; return Task.CompletedTask; }
        });
        var setup = host.DiscoverySetup(profile);
        var checks = new List<string>();
        void Await(Func<bool> condition, string message)
        {
            long deadline = Environment.TickCount64 + 10000;
            while (!condition() && Environment.TickCount64 < deadline) { setup.Settle(); Thread.Sleep(15); }
            if (!condition()) throw new InvalidOperationException($"{message} Status: {setup.StatusText.Text}. Roster: {setup.TeamCount.Text}. Files: {setup.ScreenFolderPath.Text}.");
            checks.Add(message);
        }
        try
        {
            setup.Show();
            setup.ScreensTab.IsChecked = true;
            Await(() => Volatile.Read(ref scans) > 0 && !setup.refreshing && setup.clients.Count == 0 &&
                setup.ChooseEqShortcut.IsVisible && setup.ScreenFolderPath.Text == "Waiting for EverQuest Live",
                "Opening Settings before the game shows an empty roster and the optional shortcut fallback.");
            Await(() => connections == 0 && setup.restoreFloatingPending && setup.FloatButton.IsChecked == true,
                "A saved floating button waits for the first eligible character without a checkbox change.");
            Volatile.Write(ref running, [live, beta]);
            Await(() => !setup.refreshing && setup.clients.Count == 1 && !setup.TeamCount.Text.Contains("Beta") &&
                setup.ScreenFolderPath.Text == $"Live · {live.Installation!.Directory}" && !setup.ChooseEqShortcut.IsVisible,
                "The Settings timer picks up a new Live character and installation while ignoring the open Beta client.");
            var observed = setup.clients.Single();
            observed.Included = true;
            Await(() => observed.CanConnect && setup.SelectedClients().SingleOrDefault() == observed.Client && setup.CanConnectHotkeys,
                "A detected custom-folder Live character can be selected and connected as a native hotkey recipient.");
            Await(() => connections == 1 && setup.pendingFloatingButtons.Count == 0,
                "Discovery connects the saved floating button once without a separate command.");
            setup.Hide();
            host.DiscoverySetup(profile).Show();
            setup.LoadButton();
            setup.Settle();
            Await(() => connections == 1 && !setup.restoreFloatingPending,
                "Reopening the same setup from the tray does not request another connection.");
            setup.FloatButton.IsChecked = false;
            setup.FlushAutoSave();
            Await(() => connections == 1 && !StandaloneButtons.Load(profile).Single().Value.Floating,
                "Loading and hiding a button never start a new sender.");
            setup.FloatButton.IsChecked = true;
            setup.FlushAutoSave();
            Await(() => connections == 2 && StandaloneButtons.Load(profile).Single().Value.Floating,
                "Checking a standalone button with a selected character connects after saving.");
            setup.FloatButton.IsChecked = false;
            setup.FloatButton.IsChecked = true;
            setup.FlushAutoSave();
            Await(() => connections == 3, "A quick off/on before autosave still requests a single connection.");
            setup.FloatButton.IsChecked = false;
            setup.FlushAutoSave();
            setup.FloatButton.IsChecked = true;
            setup.FloatButton.IsChecked = false;
            setup.FlushAutoSave();
            Await(() => connections == 3, "Turning floating off cancels a queued start.");
            Volatile.Write(ref running, [beta]);
            Await(() => !setup.refreshing && setup.clients.Count == 0 && !setup.TeamCount.Text.Contains("Beta") &&
                setup.ScreenFolderPath.Text == "Waiting for EverQuest Live" && setup.ChooseEqShortcut.IsVisible &&
                setup.ScreenFolderNotice.Text == $"Offline files · Live · {live.Installation!.Directory}",
                "Closing Live restores its offline file settings even while Beta is running.");
            setup.FloatButton.IsChecked = true;
            setup.FlushAutoSave();
            setup.Hide();
            Volatile.Write(ref running, [live, beta]);
            Await(() => connections == 4, "An offline floating button can connect after minimizing to the tray.");

            setup.CloseForExit();
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => !setup.refreshing && connections == 5 && !setup.restoreFloatingPending,
                "Starting with EQ already running restores a previously checked button exactly once.");
            setup.CloseForExit();

            var saved = StandaloneButtons.Load(profile).Single();
            StandaloneButtons.Save(saved.Path, saved.Value with { Floating = false }, saved.Bytes);
            var group = new ButtonGroup("combat", "Combat", []);
            TeamEditing.Save(profile, team with { Groups = [group] }, []);
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => !setup.refreshing && setup.clients.Count == 1 && connections == 5 && !setup.restoreFloatingPending,
                "An empty group and a library-only button do not start a sender.");
            setup.CloseForExit();

            TeamEditing.Save(profile, team with { Groups = [group with { Buttons = [new("assist", 0)] }] }, []);
            Volatile.Write(ref running, []);
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => !setup.refreshing && setup.restoreFloatingPending && connections == 5,
                "A nonempty group queues restoration with no individually floating buttons.");
            setup.Hide();
            Volatile.Write(ref running, [live]);
            Await(() => connections == 6 && !setup.restoreFloatingPending,
                "A saved group restores from the tray when EQ starts later.");
            setup.CloseForExit();

            Volatile.Write(ref running, []);
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => !setup.refreshing && setup.restoreFloatingPending, "Group startup waits for EQ.");
            host.CloseFloatingForDiscoveryTest();
            setup.Hide();
            Volatile.Write(ref running, [live]);
            host.DiscoverySetup(profile).Show();
            Await(() => !setup.refreshing && setup.clients.Count == 1 && connections == 6 && !setup.restoreFloatingPending,
                "Close floating buttons cancels startup even when EQ launches later and the tray is reopened.");
        }
        finally { setup.CloseForExit(); }
        CollectorFormat.WriteNew(output, new { passed = true, checks, gameInputSent = false, processMemoryRead = false });
    }
}

internal sealed partial class TeamBarApplication
{
    internal static TeamBarApplication DiscoveryFixture(W.Application app, IUserSettingsStore settings,
        Func<string, string, SetupWindow> factory) => new(app, factory, settings) { idleShutdownPending = true };
    internal SetupWindow DiscoverySetup(string path) => EnsureSetup(path, "absent-controller.exe");
    internal void CloseFloatingForDiscoveryTest() =>
        menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Single(i => i.Text == "Close floating buttons").PerformClick();
}
