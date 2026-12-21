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
            setup.CloseForExit();
            TeamEditing.Save(profile, team, []);
            store.UpdateKeyboardBindings(_ => [new(KeyboardShortcuts.SwitchTo("Rowan"), "Shift+Alt+1")]);
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => connections == 7 && !setup.restoreFloatingPending,
                "A character shortcut reconnects without visible controls.");
            setup.CloseForExit();
            store.UpdateKeyboardBindings(_ => []);
            StandaloneButtons.Remove(saved.Path, File.ReadAllBytes(saved.Path));
            store.SaveSharing(new() { Enabled = true, ShowIndicator = false });
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => connections == 8 && !setup.HasButtonDrafts && !setup.restoreFloatingPending,
                "Pass-through connects a team with an empty button library.");
            setup.CloseForExit();
            store.SaveSharing(new() { Enabled = false, ShowCharacterIcons = true });
            setup = host.DiscoverySetup(profile);
            setup.Show();
            Await(() => connections == 9 && !setup.restoreFloatingPending, "Icons can edit membership while pass-through is paused.");
            var retryNow=DateTime.UtcNow;
            setup.FloatingConnectClock=()=>retryNow;
            setup.connectHotkeys=()=>{ connections++; throw new IOException("Expected one restored EQ window"); };
            setup.floatingConnectionPending=true; setup.TryConnectFloating();
            Await(()=>!setup.applying && connections==10 && setup.floatingConnectionPending && setup.floatingRetryTimer.IsEnabled,
                "A temporary sender startup failure keeps the automatic connection request pending.");
            setup.ConnectionSummary_Click(setup, new());
            setup.Settle();
            Await(() => setup.ConnectionRows.Items.OfType<ConnectionRow>().Any(row => row.Sending.Retrying && row.Sending.Label == "Retrying")
                && !setup.ConnectionTechnical.IsExpanded && !setup.ConnectionRaw.IsVisible,
                "Only a scheduled retry is shown as retrying. Raw details start collapsed.");
            setup.TryConnectFloating();
            Await(()=>connections==10,"Discovery cannot busy-loop sender startup while retry backoff is active.");
            retryNow=retryNow.AddSeconds(5); setup.connectHotkeys=()=>{connections++;return Task.CompletedTask;};
            setup.RetryFloatingConnection();
            Await(()=>!setup.applying && connections==11 && !setup.floatingConnectionPending && !setup.floatingRetryTimer.IsEnabled
                && !setup.ConnectionRows.Items.OfType<ConnectionRow>().Any(row => row.Sending.Retrying),
                "The unchanged selected clients reconnect automatically after a temporary failure clears.");
            setup.connectHotkeys=()=>{connections++;throw new IOException("Input API already redirected by another component");};
            setup.floatingConnectionPending=true;setup.TryConnectFloating();
            Await(()=>!setup.applying && connections==12,"An input component conflict is reported.");
            retryNow=retryNow.AddMinutes(1);setup.TryConnectFloating();
            setup.ConnectionTechnical.IsExpanded = true;
            setup.Settle();
            Await(()=>connections==12 && !setup.floatingConnectionPending && !setup.floatingRetryTimer.IsEnabled
                && setup.ConnectionRows.Items.OfType<ConnectionRow>().Any(row => row.Sending.Label == "Failed" && !row.Sending.Retrying)
                && setup.ConnectionRaw.Text.Contains("Input API already redirected by another component"),
                "An input conflict has no scheduled retry. The original failure remains available in technical details.");
            setup.TestConnectionPanel(root, checks);
            Await(() => connections == 12, "Inspecting the connection panel does not start a sender.");
        }
        finally { setup.CloseForExit(); }
        CollectorFormat.WriteNew(output, new { passed = true, checks, gameInputSent = false, processMemoryRead = false });
    }

    private void TestConnectionPanel(string directory, List<string> checks)
    {
        void Check(bool ok, string explanation) { if (!ok) throw new InvalidOperationException(explanation); checks.Add(explanation); }
        var live = new ConnectionState(true, "Live", "Character and target data are current.");
        var online = new ConnectionState(true, "Connected", "");
        var retry = ConnectionState.Failure(InputConnectionProblems.Describe(new IOException("Expected one restored EQ window")),
            true, "Simulated temporary startup failure");
        var blocked = ConnectionState.Failure(InputConnectionProblems.Describe(new UnauthorizedAccessException()),
            false, "Simulated Windows access failure");
        var offline = ConnectionState.Read(ActionReading.Offline, "Offline", "Log in and finish loading this character.");
        var sample = new ConnectionSnapshot([new("Rowan", "Ranger", live, online), new("Ivy", "Cleric", live, retry),
            new("Thorn", "Bard", new(false, "Waiting", "Finish loading or refresh characters."), blocked),
            new("Larch", "", offline, offline)]);
        Width = 960; Height = 680;
        ConnectionTechnical.IsExpanded = false;
        ConnectionScroll.ScrollToTop();
        ClearFloatingStartup();
        Status("");
        Settle();
        EditionTitle.Text = "Team Bar · Sample";
        DisplayConnections(sample);
        UpdateLayout();
        Check(ReadingTotal.Text == "Reading 2/3" && SendingTotal.Text == "Sending 1/3" && ConnectionRows.Items.Count == 4,
            "Header counts separate reading from sending and exclude offline names without losing their rows.");
        Check(ConnectionSummary.ActualWidth > 0 && ConnectionSummary.ActualWidth + SettingsButton.ActualWidth +
            EditionTitle.ActualWidth + 60 < AppChrome.ActualWidth && ConnectionScroll.ActualHeight <= 205
            && LibraryPanel.ActualHeight > 175 && !TeamSelectionPanel.IsVisible, "At minimum size the header and expanded panel leave the editor usable.");
        GroupEditorTests.Screenshot(AppChrome, Path.Combine(directory, "connections-compact.png"));
        ConnectionTechnical.IsExpanded = true;
        Settle();
        DisplayConnections(sample);
        UpdateLayout();
        Check(ConnectionRaw.Text.Contains("Simulated Windows access failure") && ConnectionRaw.IsVisible
            && ConnectionRaw.TranslatePoint(new(0,0), ConnectionScroll).Y < ConnectionScroll.ActualHeight,
            "Technical details expose the original errors separately from the plain-language rows.");
        GroupEditorTests.Screenshot(AppChrome, Path.Combine(directory, "connections-technical.png"));
        CloseConnectionPanel();
        Check(!ConnectionPanel.IsVisible && !ConnectionTechnical.IsExpanded && TeamSelectionPanel.IsVisible,
            "Closing the connection panel hides technical data and restores the team selection panel.");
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
