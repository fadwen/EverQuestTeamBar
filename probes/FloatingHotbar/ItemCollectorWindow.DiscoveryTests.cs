using W = System.Windows;

namespace TeamBar;

public partial class ItemCollectorWindow
{
    private static void TestCollectorDiscoveryWarnings(ItemCollectorWindow window, Action<bool, string> check)
    {
        window.preferredClient = null;
        var live = new DetectedClient(1, 100, 11, 0, new("Fellwort", 16, 130));
        var other = live with { ProcessId = 80420, Window = 22, Character = new("Rowan", 4, 120) };
        var beta = live with { ProcessId = 80421, Window = 23, ClientChannel = "Beta", BuildSha256 = CollectorBuild.BetaBuildHash };
        Discovery Scan(params DetectedClient[] running) => CollectorIdentity.Discover(running.Select(c => c.ProcessId),
            pid => running.Single(c => c.ProcessId == pid));
        const string unavailable = "Client PID 80420 unavailable: This EQ build needs a detector update.";

        window.ApplyDiscovery(new([live], [unavailable]), null);
        check(window.ClientChoice.Items.Count == 1 && Equals(window.ClientChoice.SelectedItem, live)
            && window.DiscoveryWarning.Visibility == W.Visibility.Visible
            && window.DiscoveryWarningText.Text == unavailable,
            "one Live character can be selected while another requires a detector update");
        window.UpdateSummary();
        window.DataTabs.SelectedItem = window.RecipesTab;
        window.UpdateSummary();
        check(window.DiscoveryWarning.Visibility == W.Visibility.Visible && window.DiscoveryWarningText.Text == unavailable,
            "discovery warning survives successful-client summary updates and tab changes");

        int activeGeneration = window.generation;
        window.ApplyDiscovery(Scan(live, other, beta), live);
        check(window.DiscoveryWarning.Visibility == W.Visibility.Collapsed && window.DiscoveryWarningText.Text.Length == 0
            && window.ClientChoice.Items.Count == 2 && Equals(window.ClientChoice.SelectedItem, live) && window.generation == activeGeneration,
            "a newly connected character clears obsolete failures while preserving the selected client's collection history");
        window.ClientChoice.SelectedItem = other;
        window.ApplyDiscovery(Scan(live, other), other);
        check(Equals(window.ClientChoice.SelectedItem, other),
            "a Beta game closing preserves the selected Live character");
        activeGeneration = window.generation;
        window.ApplyDiscovery(Scan(other), other);
        check(window.ClientChoice.Items.Count == 1 && Equals(window.ClientChoice.SelectedItem, other) && window.generation == activeGeneration,
            "a different game closing preserves the selected character and the pending collection generation");

        window.ApplyDiscovery(new([], [unavailable]), other);
        check(window.ClientChoice.Items.Count == 0 && window.ClientChoice.SelectedItem is null
            && window.DiscoveryWarning.Visibility == W.Visibility.Visible
            && window.DiscoveryWarningText.Text.Contains("detector update"),
            "an unsupported-only scan shows its failure without manufacturing a selectable character");
        window.ApplyDiscovery(Scan(beta), null);
        check(window.ClientChoice.Items.Count == 0 && window.DiscoveryWarning.Visibility == W.Visibility.Collapsed
            && window.StatusText.Text.Contains("Waiting for Rowan"),
            "an open Beta client produces an empty roster while preserving the missing Live character choice");
        window.DataTabs.SelectedItem = window.InventoryTab;
    }

    private static async Task TestCollectorReconnects(ItemCollectorWindow window, Action<bool, string> check)
    {
        window.ClientChoice.ItemsSource = null; window.preferredClient = null; window.waitingForClient = null;
        var first = new DetectedClient(80430, 100, 31, 0, new("Fellwort", 16, 130));
        var other = new DetectedClient(80431, 101, 32, 100, new("Rowan", 4, 120));
        window.ApplyDiscovery(new([first, other], []), null);
        var initialHistory = window.history;
        int activeGeneration = window.generation;
        var chosenExport = @"C:\Collector fixture\Fellwort_server-Achievements.txt";
        window.selectedCollectionExport = chosenExport; window.nextCollectionSearch = DateTimeOffset.MaxValue;
        var leveled = first with { Left = 50, Character = first.Character with { Level = 131 } };
        window.ApplyDiscovery(new([other, leveled], []), first);
        check(Equals(window.ClientChoice.SelectedItem, leveled) && window.generation == activeGeneration
            && ReferenceEquals(initialHistory, window.history) && window.selectedCollectionExport == chosenExport,
            "periodic discovery preserves observations and the chosen achievements export when only level, position or roster order changes");

        var at = DateTimeOffset.UtcNow;
        var poll = new TargetCapture(1, Guid.NewGuid(), at, "Live", Identity.BuildHash, "live-selected-target-1",
            "selected-target", 1, 1, "Fellwort", "Berserker", new(151, "bazaar", "The Bazaar"),
            new(1, "Polling fixture", 10, 1, "NPC"), "Synthetic reconnect fixture");
        var oldRead = new TaskCompletionSource<TargetCapture>(TaskCreationOptions.RunContinuationsAsynchronously);
        var inFlight = window.ReadTarget(leveled, () => oldRead.Task);
        window.ApplyDiscovery(new([other], []), leveled);
        oldRead.SetResult(poll); await inFlight;
        check(window.ClientChoice.SelectedItem is null && window.preferredClient?.Character.Name == "Fellwort"
            && window.generation == activeGeneration + 1 && !ReferenceEquals(initialHistory, window.history)
            && window.targetCapture is null && window.StatusText.Text.Contains("Waiting for Fellwort"),
            "a selected client disappearing waits for that character and rejects its in-flight observation instead of collecting another client");
        check(window.selectedCollectionExport is null && window.nextCollectionSearch == default,
            "changing client forgets the chosen achievements export and looks for the next character's export at once");
        window.review = false;
        try
        {
            window.DataTabs.SelectedItem = window.TargetTab;
            window.UpdateSummary();
            check(window.StatusText.Text.Contains("Waiting for Fellwort") && !window.ExportControl.IsEnabled,
                "the reconnect waiting message and cleared export survive a tab change");
        }
        finally { window.review = true; }

        var returned = first with { ProcessId = 80432, StartedUtcTicks = 200, Window = 33, Character = new("Fellwort", 10, 130) };
        window.ApplyDiscovery(new([other, returned], []), null);
        check(Equals(window.ClientChoice.SelectedItem, returned) && window.waitingForClient is null,
            "a unique returning character reconnects across process, window and persona changes");
        initialHistory = window.history; activeGeneration = window.generation;
        var persona = returned with { Character = first.Character };
        window.ApplyDiscovery(new([other, persona], []), returned);
        check(Equals(window.ClientChoice.SelectedItem, persona) && window.generation == activeGeneration + 1
            && !ReferenceEquals(initialHistory, window.history),
            "a persona changing inside the same process and window replaces stale identity and collection history");

        window.ApplyDiscovery(new([other], []), persona);
        var duplicate = persona with { ProcessId = 80433, Window = 34 };
        window.ApplyDiscovery(new([other, persona, duplicate], []), null);
        check(window.ClientChoice.SelectedItem is null && window.StatusText.Text.Contains("more than one matching client"),
            "ambiguous returning identities wait for an explicit selection");
        window.ClientChoice.SelectedItem = duplicate;
        window.ApplyDiscovery(new([persona, duplicate, other], []), duplicate);
        check(Equals(window.ClientChoice.SelectedItem, duplicate),
            "an explicit choice between matching clients remains attached to its exact session");
        window.ApplyDiscovery(new([other], []), duplicate);
        window.ClientChoice.SelectedItem = other;
        window.ApplyDiscovery(new([first, other], []), other);
        check(Equals(window.ClientChoice.SelectedItem, other) && window.preferredClient?.Character.Name == "Rowan",
            "manually choosing another character while waiting replaces the reconnect preference");

        var installed = first with { ExecutablePath = @"C:\Collector fixture\Live One\eqgame.exe" };
        check(SameCollectorAffinity(installed, returned with { ExecutablePath = installed.ExecutablePath!.ToUpperInvariant(), BuildSha256 = new string('a', 64) })
            && !SameCollectorAffinity(installed, returned with { ExecutablePath = @"C:\Collector fixture\Live Two\eqgame.exe" })
            && !SameCollectorAffinity(installed, returned with { ExecutablePath = installed.ExecutablePath, ClientChannel = "Beta" })
            && !SameCollectorAffinity(installed, returned with { ExecutablePath = installed.ExecutablePath, UserAssigned = true }),
            "reconnect affinity allows a newly validated build but requires the same Live installation and a verified identity");
        window.ClientChoice.SelectedItem = first;
        window.ApplyDiscovery(new([other, installed], []), first);
        check(window.ClientChoice.SelectedItem is null,
            "the same character name from another installation cannot silently replace the remembered client");

        window.lastWindows = [new(first.ProcessId, first.StartedUtcTicks, first.Window)];
        window.nextRosterRetry = 6000;
        check(!window.RosterRefreshDue(window.lastWindows, 5999) && window.RosterRefreshDue(window.lastWindows, 6000)
            && window.RosterRefreshDue([], 1000),
            "unchanged game windows receive bounded periodic identity refreshes and changed windows refresh promptly");

        using var permission = GameDataAccess.FixtureScope(true);
        window.ApplyDiscovery(new([first, other], []), null);
        window.ClientChoice.SelectedItem = first;
        var scan = new TaskCompletionSource<Discovery>(TaskCreationOptions.RunContinuationsAsynchronously);
        var discover = window.Discover(() => scan.Task, background: true);
        window.ClientChoice.SelectedItem = other;
        scan.SetResult(new([first], []));
        check(!await discover && Equals(window.ClientChoice.SelectedItem, other),
            "a scan completing after a manual character change cannot overwrite the new selection");

        scan = new(TaskCreationOptions.RunContinuationsAsynchronously);
        discover = window.Discover(() => scan.Task, background: true);
        window.Pause_Click(window.PauseControl, new W.RoutedEventArgs());
        scan.SetResult(new([first], []));
        check(!await discover && Equals(window.ClientChoice.SelectedItem, other),
            "pausing collection discards an in-flight roster scan");
        window.Pause_Click(window.PauseControl, new W.RoutedEventArgs());

        scan = new(TaskCreationOptions.RunContinuationsAsynchronously);
        discover = window.Discover(() => scan.Task, background: true);
        GameDataAccess.SetEnabled(MemoryFeature.DataCollection, false);
        scan.SetResult(new([first], []));
        check(!await discover && Equals(window.ClientChoice.SelectedItem, other),
            "disabling collection discards an in-flight roster scan");
        GameDataAccess.SetEnabled(MemoryFeature.DataCollection, true);

        scan = new(TaskCreationOptions.RunContinuationsAsynchronously);
        discover = window.Discover(() => scan.Task, background: true);
        window.ClientChoice.IsDropDownOpen = true;
        scan.SetResult(new([first], []));
        check(!await discover && Equals(window.ClientChoice.SelectedItem, other),
            "background discovery does not replace choices while the character dropdown is open");
        window.ClientChoice.IsDropDownOpen = false;
        window.ClientChoice.ItemsSource = null; window.preferredClient = null; window.waitingForClient = null;
        window.DataTabs.SelectedItem = window.InventoryTab;
    }
}
