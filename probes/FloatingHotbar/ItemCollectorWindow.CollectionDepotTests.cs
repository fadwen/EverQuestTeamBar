using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class ItemCollectorWindow
{
    private static async Task TestCollectionDepot(ItemCollectorWindow window, Action<bool, string> check, string theme, string output)
    {
        async Task Layout()
        { await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); window.UpdateLayout(); }
        var at = new DateTimeOffset(2026, 12, 3, 7, 15, 0, TimeSpan.Zero);
        var client = new DetectedClient(900001, 100, 11, 0, new("Fixture", 2, 130));
        var capture = new CollectionDepotCapture(at, "Live", Identity.BuildHash, "Fixture", "Cleric", true, true, 851,
            Enumerable.Range(1, 851).Select(i => new CollectionDepotEntry(100000 + i, $"Fixture collectible {i:0000}", i == 1 ? 44 : i % 7 + 1)).ToArray());
        var previousSource = window.ClientChoice.ItemsSource;
        object? previousSelection = window.ClientChoice.SelectedItem, previousTab = window.DataTabs.SelectedItem;
        var previousClock = window.DepotClock;
        bool previousReview = window.review, previousPaused = window.paused, previousEnabled = window.CollectionDepotTab.IsEnabled;
        double width = window.Width, height = window.Height;
        using var permissions = GameDataAccess.FixtureScope(true);
        try
        {
            check(!window.timer.IsEnabled && !window.targetTimer.IsEnabled,
                $"{theme}: depot UI fixture has no runtime discovery or memory-reading timers.");
            window.preservingClient = true;
            try { window.ClientChoice.ItemsSource = new[] { client }; window.ClientChoice.SelectedItem = client; }
            finally { window.preservingClient = false; }
            window.CollectionDepotTab.IsEnabled = true;
            window.review = false; window.paused = false; window.DepotClock = () => at;
            window.ResetDepot(); window.DataTabs.SelectedItem = window.CollectionDepotTab;
            window.UpdateSummary(); await Layout();
            check(window.DepotEmpty.IsVisible && !window.ExportControl.IsEnabled && Equals(window.ExportControl.Content, "Export depot"),
                $"{theme}: the depot tab has a loading/open hint and cannot export a fabricated empty stock list.");
            window.AcceptDepot(capture); window.UpdateSummary(); await Layout();
            check(window.DepotList.Items.Count == 851 && !window.DepotEmpty.IsVisible && window.ExportControl.IsEnabled
                && window.Counts.Text.Contains("851 distinct")
                && window.SelectedSnapshot() is CollectionDepotExportDocument { Items.Length: 851 },
                $"{theme}: all 851 distinct stock rows render and verified full stock enables export without server setup.");
            window.ShowContributionStatus();
            check(!window.StatusText.IsVisible && !window.SaveHint.IsVisible && !window.ContributionFooter.IsVisible
                && window.CollectorBrand.IsVisible && window.ContributionsControl.IsVisible,
                $"{theme}: healthy local readings have no duplicate status or inactive upload footer.");
            window.contributionIssue = "Test upload error"; window.ShowContributionStatus();
            check(window.ContributionFooter.IsVisible && window.ContributionState.Text.Contains("Test upload error"),
                $"{theme}: an upload problem remains visible even when no uploads are queued.");
            window.contributionIssue = null; window.ShowContributionStatus();
            window.ShowSavedFile("Saved test snapshot");
            check(window.SaveHint.IsVisible, $"{theme}: successful exports show the saved path.");
            window.SaveHint.Visibility = W.Visibility.Collapsed;
            window.DepotSearch.Text = "Fixture collectible 0001"; await Layout();
            check(window.DepotList.Items.Count == 1 && window.SelectedSnapshot() is CollectionDepotExportDocument full
                && full.Items.Length == 851 && full.Items.Single(item => item.ItemId == 100001).Quantity == 44,
                $"{theme}: local search never narrows the complete export or changes stack quantities.");
            window.DepotSearch.Text = "no matching item"; await Layout();
            check(window.DepotEmpty.IsVisible && window.ExportControl.IsEnabled
                && window.SelectedSnapshot() is CollectionDepotExportDocument { Items.Length: 851 },
                $"{theme}: an empty search result cannot be mistaken for an empty depot.");
            window.DepotSearch.Text = "";
            var rows = window.DepotList.ItemsSource;
            window.AcceptDepot(capture with { ObservedAtUtc = at.AddSeconds(2) });
            window.DepotClock = () => at.AddSeconds(2); window.UpdateSummary();
            check(ReferenceEquals(rows, window.DepotList.ItemsSource), $"{theme}: unchanged polling preserves depot rows and selection.");
            window.depotError = "Synthetic incomplete read"; window.UpdateSummary();
            check(!window.ExportControl.IsEnabled && window.SelectedSnapshot() is null && window.StatusText.Text.Contains("stale"),
                $"{theme}: a failed refresh marks retained stock stale and blocks replacement exports.");
            window.depotError = null;
            window.paused = true; window.UpdateSummary();
            check(!window.ExportControl.IsEnabled && window.DepotExportState.Text.Contains("Resume"),
                $"{theme}: paused readings cannot export old quantities as current stock.");
            window.paused = false; window.DepotClock = () => at.AddSeconds(18); window.UpdateDepotExportAvailability();
            check(!window.ExportControl.IsEnabled && window.DepotExportState.Text.Contains("fresh"),
                $"{theme}: export expires when no fresh full read arrives even if an earlier poll is still busy.");
            window.DepotClock = () => at;
            using (GameDataAccess.FixtureScope(false))
            {
                window.UpdateSummary();
                check(!window.ExportControl.IsEnabled && window.SelectedSnapshot() is null,
                    $"{theme}: losing Data Collection permission blocks export even while complete stock is retained.");
            }
            window.AcceptDepot(capture with { CharacterClass = "Warrior" }); window.UpdateSummary();
            check(!window.ExportControl.IsEnabled && window.DepotExportState.Text.Contains("selected character"),
                $"{theme}: a changed persona cannot export stock under a mismatched selected reading.");
            window.AcceptDepot(capture with { Complete = false, Items = [], ReportedItemCount = 851 }); window.UpdateSummary(); await Layout();
            check(window.DepotList.Items.Count == 0 && !window.ExportControl.IsEnabled && window.DepotEmpty.Text.Contains("load"),
                $"{theme}: loading clears the displayed stock and cannot export a partial replacement.");
            window.AcceptDepot(capture with { IsOpen = false, Complete = false, Items = [] }); window.UpdateSummary();
            check(!window.ExportControl.IsEnabled && window.DepotEmpty.Text.Contains("Open Collection Depot"),
                $"{theme}: a closed depot cannot export cached contents.");
            window.AcceptDepot(capture with { Items = [], ReportedItemCount = 0 }); window.UpdateSummary(); await Layout();
            check(window.ExportControl.IsEnabled && window.DepotEmpty.Text.Contains("complete depot is empty")
                && window.DepotExportState.Text.Contains("confirmation"),
                $"{theme}: a verified empty depot is explicit and describes the website clear confirmation.");
            window.AcceptDepot(capture); window.UpdateSummary(); await Layout();
            window.DepotList.ScrollIntoView(window.DepotList.Items[^1]); await Layout();
            check(window.DepotList.ItemContainerGenerator.ContainerFromIndex(850) is C.DataGridRow,
                $"{theme}: the complete 851-item list can scroll to its final quantity row.");
            string directory = Path.GetDirectoryName(Path.GetFullPath(output))!;
            GroupEditorTests.Screenshot(window.CollectorRoot, Path.Combine(directory, "depot-" + theme.ToLowerInvariant() + ".png"));
            window.Width = window.MinWidth; window.Height = window.MinHeight; await Layout();
            GroupEditorTests.Screenshot(window.CollectorRoot, Path.Combine(directory, "depot-minimum-" + theme.ToLowerInvariant() + ".png"));
            check(window.DepotList.ActualHeight > 80
                && window.ExportControl.TranslatePoint(new W.Point(window.ExportControl.ActualWidth, window.ExportControl.ActualHeight), window.CollectorRoot).X <= window.CollectorRoot.ActualWidth
                && window.DepotList.TranslatePoint(new W.Point(0, window.DepotList.ActualHeight), window.CollectorRoot).Y <= window.CollectorRoot.ActualHeight,
                $"{theme}: the depot grid and export control stay reachable at minimum viewer size (root {window.CollectorRoot.ActualHeight:N0}, grid {window.DepotList.ActualHeight:N0}).");
            window.review = true; window.ShowContributionStatus(); window.UpdateSummary();
            check(!window.ExportControl.IsEnabled, $"{theme}: saved-snapshot preview cannot certify current depot stock.");
            window.ResetDepot(); window.UpdateSummary();
            check(window.depotCapture is null && window.DepotList.Items.Count == 0 && window.DepotSearch.Text.Length == 0,
                $"{theme}: changing the selected reading clears stock and search.");
            await TestCollectionDepotEmbedded(capture, client, check, theme, output);
        }
        finally
        {
            window.review = previousReview; window.paused = previousPaused; window.DepotClock = previousClock;
            window.ShowContributionStatus();
            window.Width = width; window.Height = height; window.ResetDepot();
            window.preservingClient = true;
            try { window.ClientChoice.ItemsSource = previousSource; window.ClientChoice.SelectedItem = previousSelection; }
            finally { window.preservingClient = false; }
            window.CollectionDepotTab.IsEnabled = previousEnabled; window.DataTabs.SelectedItem = previousTab;
            window.UpdateSummary();
        }
    }

    private static async Task TestCollectionDepotEmbedded(CollectionDepotCapture capture, DetectedClient client,
        Action<bool, string> check, string theme, string output)
    {
        string directory = Path.Combine(Path.GetFullPath(output) + ".fixtures", "depot-settings-" + theme.ToLowerInvariant());
        Directory.CreateDirectory(directory);
        string profile = Path.Combine(directory, "team.json");
        TeamEditing.Save(profile, new TeamDefinition(1, [new("fixture", "Fixture")], [new("cleric", "fixture", "Cleric")], []), []);
        var settings = new MemoryUserSettingsStore(new() { Theme = Enum.Parse<AppearanceTheme>(theme), EnableDataCollection = true });
        var host = new SetupWindow(profile, "input-free-depot-review", () => new([], []), reviewOnly: true,
            userSettings: settings, windowProvider: () => []);
        var depot = new ItemCollectorWindow(reviewOnly: true);
        async Task Layout()
        { await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); host.UpdateLayout(); }
        try
        {
            host.ApplicationLifetimeFooter.Visibility = W.Visibility.Visible;
            host.Show(); host.ShowDataSettings(depot);
            depot.preservingClient = true;
            try { depot.ClientChoice.ItemsSource = new[] { client }; depot.ClientChoice.SelectedItem = client; }
            finally { depot.preservingClient = false; }
            depot.CollectionDepotTab.IsEnabled = true;
            depot.AcceptDepot(capture);
            depot.DataTabs.SelectedItem = depot.CollectionDepotTab; depot.UpdateSummary();
            await Layout();
            check(W.Window.GetWindow(depot.CollectorRoot) == host && !depot.timer.IsEnabled && !depot.targetTimer.IsEnabled,
                $"{theme}: the real Settings host embeds the depot without starting discovery, uploads or game-memory timers.");
            GroupEditorTests.Screenshot((W.FrameworkElement)host.Content, Path.Combine(directory, "normal.png"));
            host.Width = host.MinWidth; host.Height = host.MinHeight; await Layout();
            GroupEditorTests.Screenshot((W.FrameworkElement)host.Content, Path.Combine(directory, "minimum.png"));
            check(depot.ContributionsControl.IsVisible && depot.ContributionsControl.TranslatePoint(
                new W.Point(depot.ContributionsControl.ActualWidth, 0), depot.CollectorRoot).X <= depot.CollectorRoot.ActualWidth
                && depot.CharacterPanel.TranslatePoint(new(), depot.CollectorRoot).Y == depot.CollectorRoot.Padding.Top,
                $"{theme}: character and contribution controls share the top row at minimum settings size.");
            check(depot.DepotList.ActualHeight > 80
                && depot.ExportControl.TranslatePoint(new W.Point(depot.ExportControl.ActualWidth, depot.ExportControl.ActualHeight), depot.CollectorRoot).X <= depot.CollectorRoot.ActualWidth
                && depot.DepotList.TranslatePoint(new W.Point(0, depot.DepotList.ActualHeight), depot.CollectorRoot).Y <= depot.CollectorRoot.ActualHeight,
                $"{theme}: embedded Collection Depot retains a scrollable quantity list and reachable export control at minimum Settings size (root {depot.CollectorRoot.ActualHeight:N0}, grid {depot.DepotList.ActualHeight:N0}).");
        }
        finally { depot.Close(); host.CloseForExit(); }
    }
}
