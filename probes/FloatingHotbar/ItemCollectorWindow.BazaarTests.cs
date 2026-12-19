using System.ComponentModel;
using System.Windows.Data;
using W = System.Windows;

namespace TeamBar;

public partial class ItemCollectorWindow
{
    internal static void RunBazaarUiTests(string output)
    {
        var app = new W.Application();
        var window = new ItemCollectorWindow(reviewOnly: true);
        window.CollectionExports = _ => [];
        var checks = new List<string>(); Exception? failure = null;
        void Check(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); checks.Add(message); }
        async Task RefreshExport()
        {
            await window.collectionRefresh;
            window.nextCollectionSearch = default;
            window.UpdateBazaar();
            await window.collectionRefresh;
        }
        async Task Layout()
        { await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); window.UpdateLayout(); }
        window.ContentRendered += async (_, _) =>
        {
            using var permissions = GameDataAccess.FixtureScope(true);
            try
            {
                var at = new DateTimeOffset(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);
                var client = new DetectedClient(900001, 100, 11, 0, new("Fixture", 2, 130));
                var depot = new CollectionDepotCapture(at, "Live", Identity.BuildHash, "Fixture", "Cleric", true, true, 1,
                    [new(100001, "Fixture collectible", 5)]);
                var bazaar = new BazaarCapture(at, "Live", Identity.BuildHash, "Fixture", "Cleric", true, true, 3,
                    [new(0, 100001, "Fixture collectible", 9, 1_900_000, "First trader"),
                     new(1, 100002, "Needed collectible", 2, 2_000, "Second trader"),
                     new(2, 100001, "Fixture collectible", 4, 30_000, "Another trader")]);
                string exportPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, "Fixture_server-Achievements.txt");
                File.WriteAllLines(exportPath, ["Favors of Fortune: Collections", "I\tTainted Love", "I\t\tNeeded collectible\t0/1", "C\t\tFixture collectible", "Favors of Fortune: Special"]);
                string olderExport = Path.Combine(Path.GetDirectoryName(exportPath)!, "Fixture_older-Achievements.txt"), swappedExport = Path.Combine(Path.GetDirectoryName(exportPath)!, "Fixture_other-Achievements.txt");
                File.WriteAllLines(olderExport, ["Shattering of Ro: Collections", "I\tOld Trinkets", "I\t\tCracked Idol\t0/1", "Shattering of Ro: Special"]);
                File.WriteAllLines(swappedExport, ["Favors of Fortune: Collections", "I\tTainted Love", "C\t\tNeeded collectible", "I\t\tFixture collectible\t0/1", "Favors of Fortune: Special"]);
                foreach (AppearanceTheme theme in new[] { AppearanceTheme.Light, AppearanceTheme.Dark })
                {
                    ThemePalette.Apply(window.Resources, theme);
                    window.Width = 1180; window.Height = 850;
                    window.preservingClient = true;
                    try { window.ClientChoice.ItemsSource = new[] { client }; window.ClientChoice.SelectedItem = client; }
                    finally { window.preservingClient = false; }
                    window.BazaarTab.IsEnabled = true;
                    window.DataTabs.SelectedItem = window.BazaarTab;
                    window.review = false; window.paused = false; window.BazaarClock = () => at;
                    window.ResetDepot(); window.ResetBazaar(); window.UpdateSummary(); await Layout();
                    Check(!window.timer.IsEnabled && !window.targetTimer.IsEnabled && window.BazaarEmpty.IsVisible
                        && !window.ExportControl.IsEnabled && window.SelectedSnapshot() is null,
                        $"{theme}: an empty Bazaar preview has no runtime readers, input controls or fabricated export.");

                    window.AcceptDepot(depot); window.AcceptBazaar(bazaar); window.UpdateSummary(); await Layout();
                    Check(window.BazaarList.Items.Count == 3 && !window.BazaarEmpty.IsVisible
                        && window.bazaarRows[0].Quantity == 9 && window.bazaarRows[0].DepotQuantity == 5
                        && window.bazaarRows[0].PriceDisplay == BazaarDepotComparison.FormatPrice(1_900_000)
                        && window.bazaarRows[1].DepotQuantity == 0 && window.bazaarRows[2].DepotQuantity == 5,
                        $"{theme}: separate trader listings show price each, for-sale quantity and verified depot stock, including real zero.");
                    Check(window.BazaarList.Items.Cast<BazaarDepotRow>().Select(row => row.ListingIndex).SequenceEqual([0, 1, 2])
                        && window.BazaarList.Columns.Single(column => Equals(column.Header, "Price each")).SortMemberPath == "PriceCopper"
                        && window.BazaarList.Columns.Single(column => Equals(column.Header, "In depot")).SortMemberPath == "DepotQuantity",
                        $"{theme}: initial ordering follows the game and price/stock columns use numeric sort values.");
                    var view = CollectionViewSource.GetDefaultView(window.BazaarList.ItemsSource);
                    view.SortDescriptions.Add(new(nameof(BazaarDepotRow.PriceCopper), ListSortDirection.Ascending));
                    string selectedKey = window.bazaarRows[0].Key;
                    window.BazaarList.SelectedItem = window.bazaarRows[0];
                    window.AcceptDepot(depot with { ObservedAtUtc = at.AddSeconds(2), Items = [depot.Items[0] with { Quantity = 6 }] });
                    window.AcceptBazaar(bazaar with { ObservedAtUtc = at.AddSeconds(2) });
                    window.BazaarClock = () => at.AddSeconds(2); window.UpdateSummary(); await Layout();
                    Check(window.BazaarList.Items.Cast<BazaarDepotRow>().Select(row => row.PriceCopper).SequenceEqual([2_000L, 30_000L, 1_900_000L])
                        && (window.BazaarList.SelectedItem as BazaarDepotRow)?.Key == selectedKey
                        && window.bazaarRows[0].DepotQuantity == 6,
                        $"{theme}: a stock refresh preserves numeric price sorting and selected listing.");
                    var source = window.BazaarList.ItemsSource;
                    window.AcceptBazaar(bazaar with { ObservedAtUtc = at.AddSeconds(3) });
                    Check(ReferenceEquals(source, window.BazaarList.ItemsSource), $"{theme}: unchanged polling does not replace grid rows.");

                    window.AcceptDepot(depot with { Items = [depot.Items[0] with { Quantity = 30 }] }); window.UpdateSummary();
                    window.BazaarList.SelectedItem = window.bazaarRows.Single(row => row.ListingIndex == 1);
                    window.BazaarStockThreshold.Text = "30"; await Layout();
                    Check(window.bazaarRows.Length == 1 && window.bazaarRows[0].ListingIndex == 1
                        && (window.BazaarList.SelectedItem as BazaarDepotRow)?.ListingIndex == 1
                        && window.Counts.Text.Contains("1 of 3") && window.Counts.Text.Contains("2 hidden"),
                        $"{theme}: entering thirty immediately hides both sellers at exactly thirty owned, retaining a visible selection and honest counts.");
                    source = window.BazaarList.ItemsSource;
                    window.AcceptBazaar(bazaar);
                    Check(ReferenceEquals(source, window.BazaarList.ItemsSource), $"{theme}: unchanged polling with an active filter does not replace grid rows.");
                    window.AcceptDepot(depot with { Items = [depot.Items[0] with { Quantity = 29 }] }); window.UpdateSummary();
                    Check(window.bazaarRows.Length == 3
                        && window.BazaarList.Items.Cast<BazaarDepotRow>().Select(row => row.PriceCopper).SequenceEqual([2_000L, 30_000L, 1_900_000L]),
                        $"{theme}: refreshed stock below the threshold returns listings with the chosen price sort intact.");
                    window.BazaarList.SelectedItem = window.bazaarRows[0];
                    window.AcceptDepot(depot with { Items = [depot.Items[0] with { Quantity = 31 }] }); window.UpdateSummary();
                    Check(window.bazaarRows.Length == 1 && window.BazaarList.SelectedItem is null,
                        $"{theme}: stock rising above the threshold hides listings and clears a now-hidden selection.");
                    foreach (string invalid in new[] { "0", "-1", "30.5", "not a number", "2147483648" })
                    {
                        window.BazaarStockThreshold.Text = invalid;
                        Check(window.bazaarRows.Length == 3 && window.BazaarStockFilterHint.Text.Contains("Enter a whole number")
                            && !window.Counts.Text.Contains("hidden"),
                            $"{theme}: invalid filter '{invalid}' visibly explains the error and shows all listings instead of retaining the previous filter.");
                    }
                    window.BazaarStockThreshold.Text = "30";
                    window.AcceptBazaar(bazaar with { ReportedResultCount = 2, Items = [bazaar.Items[0], bazaar.Items[2]] });
                    Check(window.bazaarRows.Length == 0 && window.BazaarEmpty.Visibility == W.Visibility.Visible
                        && window.BazaarEmpty.Text.Contains("All 2 listings have at least 30") && window.BazaarEmpty.Text.Contains("clear"),
                        $"{theme}: an entirely filtered search explains why it is empty and how to reveal its results.");
                    window.ClearBazaarStockFilter_Click(window, new());
                    Check(window.BazaarStockThreshold.Text.Length == 0 && window.bazaarRows.Length == 2
                        && !window.Counts.Text.Contains("hidden") && !window.BazaarStockFilterHint.Text.Contains("Enter a whole number"),
                        $"{theme}: Clear restores all current listings and removes the filter warning without a new game search.");
                    window.AcceptBazaar(bazaar); window.CollectionExports = _ => [exportPath]; await RefreshExport();
                    object Choice(string label) => window.BazaarCollectionFilter.Items.Cast<object>().Single(item => item.ToString() == label);
                    Check(window.bazaarRows.Length == 3 && window.bazaarRows[1].CollectionDisplay == "Missing · Tainted Love"
                        && window.bazaarRows[0].CollectionDisplay == "Collected" && (window.BazaarCollectionFilter.ToolTip as string)?.Contains("Fixture_server-Achievements.txt") == true && window.BazaarCollectionHint.Visibility != W.Visibility.Visible
                        && window.BazaarCollectionFilter.SelectedItem?.ToString() == "All listings",
                        $"{theme}: the achievements export labels each listing without hiding any until a filter is chosen.");
                    window.BazaarCollectionFilter.SelectedItem = Choice("Items missing from Favors of Fortune");
                    Check(window.bazaarRows.Length == 1 && window.bazaarRows[0].Name == "Needed collectible"
                        && window.Counts.Text.Contains("1 of 3") && window.Counts.Text.Contains("2 hidden by collections"),
                        $"{theme}: choosing an expansion shows only listings that character still needs for it.");
                    var partialPath = Path.Combine(Path.GetDirectoryName(exportPath)!, "Fixture_partial-Achievements.txt");
                    File.WriteAllLines(partialPath, ["Favors of Fortune: Collections", "I\tTainted Love"]);
                    window.CollectionExports = _ => [partialPath]; await RefreshExport();
                    Check(window.collectionFailed && window.bazaarRows.Length == 3 && window.BazaarCollectionHint.Text.Contains("incomplete"),
                        $"{theme}: incomplete progress reveals every listing and leaves the filter ready to retry.");
                    File.WriteAllLines(partialPath, File.ReadAllLines(exportPath));
                    await RefreshExport();
                    Check(!window.collectionFailed && window.bazaarRows.Length == 1,
                        $"{theme}: a complete replacement export restores the selected filter.");
                    window.CollectionExports = _ => []; await RefreshExport();
                    Check(window.bazaarRows.Length == 3 && window.BazaarState.Text.Contains("Collection filter will apply") && window.BazaarChooseExport.Visibility != W.Visibility.Visible
                        && window.BazaarCollectionHint.Visibility == W.Visibility.Visible && window.BazaarCollectionHint.Text.Contains("/outputfile achievements")
                        && window.BazaarCollectionFilter.SelectedItem?.ToString() == "Items missing from Favors of Fortune",
                        $"{theme}: a missing export shows every listing and keeps the chosen expansion for when it returns.");
                    window.CollectionExports = _ => [exportPath, olderExport]; await RefreshExport();
                    Check(window.bazaarRows.Length == 3 && window.BazaarCollectionHint.Text.Contains("More than one server")
                        && window.BazaarCollectionHint.Visibility == W.Visibility.Visible && !window.Counts.Text.Contains("hidden by collections")
                        && window.BazaarState.Text.Contains("will apply when this character's achievements export is read")
                        && window.BazaarChooseExport.Visibility == W.Visibility.Visible,
                        $"{theme}: exports from several servers are never guessed between, so every listing stays visible and Choose export appears.");
                    window.CollectionExports = _ => [exportPath, swappedExport]; window.selectedCollectionExport = swappedExport; await RefreshExport();
                    Check(window.bazaarRows.Length == 2 && window.bazaarRows.All(row => row.Name == "Fixture collectible")
                        && window.BazaarChooseExport.Visibility == W.Visibility.Visible,
                        $"{theme}: after picking one server's export, Choose export stays available to change it.");
                    window.selectedCollectionExport = exportPath; await RefreshExport();
                    Check(window.bazaarRows.Length == 1 && window.bazaarRows[0].Name == "Needed collectible",
                        $"{theme}: picking the other export corrects the listings.");
                    window.CollectionExports = _ => [exportPath, olderExport]; window.selectedCollectionExport = olderExport; await RefreshExport();
                    Check(window.bazaarRows.Length == 3 && window.BazaarCollectionHint.Text.Contains("has no Favors of Fortune collections")
                        && window.BazaarCollectionHint.Visibility == W.Visibility.Visible && window.BazaarState.Text.Contains("lists Favors of Fortune")
                        && !window.Counts.Text.Contains("hidden by collections") && window.BazaarCollectionFilter.SelectedItem?.ToString() == "Items missing from Favors of Fortune",
                        $"{theme}: an export without the chosen expansion is unknown progress, so it hides nothing and says why.");
                    window.CollectionExports = _ => [exportPath]; await RefreshExport();
                    Check(window.bazaarRows.Length == 1 && window.selectedCollectionExport is null && window.BazaarChooseExport.Visibility != W.Visibility.Visible,
                        $"{theme}: a pick that no longer matches is dropped, and the chosen expansion applies again with the one export, without Choose export.");
                    window.AcceptBazaar(bazaar with { ReportedResultCount = 1, Items = [bazaar.Items[0]] });
                    Check(window.bazaarRows.Length == 0 && window.BazaarEmpty.Text == "None of these listings are items missing from Favors of Fortune. Choose All listings to show them.",
                        $"{theme}: an empty collection filter says which choice hid the listings.");
                    window.AcceptBazaar(bazaar); window.CollectionExports = _ => [swappedExport]; window.BazaarStockThreshold.Text = "5"; await RefreshExport();
                    Check(window.bazaarRows.Length == 0 && window.BazaarEmpty.Text == "The depot stock and collection filters hide all 3 listings. Clear the stock filter or choose All listings to show more.",
                        $"{theme}: when both filters hide listings, the empty list names both instead of saying nothing is missing.");
                    window.BazaarStockThreshold.Text = ""; window.CollectionExports = _ => [exportPath]; await RefreshExport();
                    window.BazaarCollectionFilter.SelectedItem = Choice("All listings");
                    Check(window.bazaarRows.Length == 3 && !window.Counts.Text.Contains("hidden"), $"{theme}: All listings removes the collection filter.");
                    window.AcceptBazaar(bazaar); window.BazaarStockThreshold.Text = "30"; await Layout();

                    string directory = Path.GetDirectoryName(Path.GetFullPath(output))!;
                    GroupEditorTests.Screenshot(window.CollectorRoot, Path.Combine(directory, "bazaar-" + theme.ToString().ToLowerInvariant() + ".png"));
                    window.Width = window.MinWidth; window.Height = window.MinHeight; await Layout();
                    GroupEditorTests.Screenshot(window.CollectorRoot, Path.Combine(directory, "bazaar-minimum-" + theme.ToString().ToLowerInvariant() + ".png"));
                    Check(window.BazaarList.ActualHeight > 80
                        && window.BazaarList.TranslatePoint(new W.Point(0, window.BazaarList.ActualHeight), window.CollectorRoot).Y <= window.CollectorRoot.ActualHeight,
                        $"{theme}: Bazaar stock remains scrollable at minimum viewer size.");
                    Check(window.BazaarStockThreshold.IsVisible && window.BazaarStockThreshold.ActualWidth >= 100
                        && window.BazaarStockFilterHint.TranslatePoint(new W.Point(0, window.BazaarStockFilterHint.ActualHeight), window.CollectorRoot).Y
                            < window.BazaarList.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y,
                        $"{theme}: the quantity filter and explanation remain visible above the list at minimum viewer size.");
                    Check(window.BazaarCollectionFilter.IsVisible && Math.Abs(window.BazaarCollectionFilter.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y
                            - window.BazaarStockThreshold.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y) < 12,
                        $"{theme}: Show shares the stock filter row so the collection filter never shrinks the list.");
                    double listTop = window.BazaarList.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y;
                    window.CollectionExports = _ => [exportPath, olderExport]; await RefreshExport(); await Layout();
                    Check(window.BazaarChooseExport.IsVisible && Math.Abs(window.BazaarChooseExport.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y
                            - window.BazaarStockThreshold.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y) < 12,
                        $"{theme}: Choose export fits on the filter row at minimum viewer size.");
                    window.CollectionExports = _ => [exportPath]; await RefreshExport(); await Layout();
                    Check(Math.Abs(window.BazaarList.TranslatePoint(new W.Point(0, 0), window.CollectorRoot).Y - listTop) < 1,
                        $"{theme}: the list returns to its height once one export matches.");

                    window.depotError = "Synthetic failed read"; window.UpdateSummary();
                    Check(window.bazaarRows.Length == 3 && window.bazaarRows.All(row => row.DepotQuantity is null && row.DepotQuantityDisplay == "—")
                        && window.BazaarState.Text.Contains("unknown", StringComparison.OrdinalIgnoreCase)
                        && window.BazaarState.Text.Contains("Stock filter will apply") && window.Counts.Text.Contains("0 hidden"),
                        $"{theme}: depot read failure reveals all current listings as unknown despite the active filter, without fabricating zero.");
                    window.depotError = null; window.AcceptDepot(depot with { IsOpen = false, Complete = false, Items = [] }); window.UpdateSummary();
                    Check(window.bazaarRows.All(row => row.DepotQuantity is null), $"{theme}: a closed depot cannot certify previously displayed quantities.");
                    window.AcceptDepot(depot); window.BazaarClock = () => at.AddSeconds(20);
                    window.AcceptBazaar(bazaar with { ObservedAtUtc = at.AddSeconds(20) }); window.UpdateSummary();
                    Check(window.bazaarRows.Length == 3 && window.bazaarRows.All(row => row.DepotQuantity is null),
                        $"{theme}: fresh bazaar listings never reuse expired depot counts.");
                    window.BazaarClock = () => at.AddSeconds(40); window.UpdateBazaar();
                    Check(window.bazaarRows.Length == 0 && window.Counts.Text.Contains("Waiting"),
                        $"{theme}: listings and their summary expire even while a reader could still be busy.");

                    window.BazaarClock = () => at; window.AcceptBazaar(bazaar);
                    await window.collectionRefresh;
                    using var started = new ManualResetEventSlim();
                    using var finish = new ManualResetEventSlim();
                    int scans = 0;
                    bool onUi = true;
                    window.CollectionExports = _ =>
                    {
                        Interlocked.Increment(ref scans);
                        onUi = window.Dispatcher.CheckAccess();
                        started.Set();
                        if (!finish.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
                        return [swappedExport];
                    };
                    window.nextCollectionSearch = default; window.UpdateBazaar();
                    var pending = window.collectionRefresh;
                    Check(await Task.Run(() => started.Wait(TimeSpan.FromSeconds(5))) && !onUi,
                        $"{theme}: export discovery runs away from the dispatcher.");
                    window.UpdateBazaar();
                    window.paused = true; window.UpdateSummary();
                    finish.Set(); await pending;
                    await RefreshExport();
                    Check(scans == 1 && window.collectionProgress is null, $"{theme}: no overlapping scans, reads while paused or stale results.");
                    window.CollectionExports = _ => [exportPath];
                    Check(window.bazaarRows.Length == 0 && window.BazaarState.Text.Contains("Resume"),
                        $"{theme}: pausing immediately removes actionable comparison rows.");
                    window.paused = false; window.UpdateSummary(); await window.collectionRefresh;
                    using (GameDataAccess.FixtureScope(false))
                    {
                        window.UpdateSummary();
                        Check(window.bazaarRows.Length == 0 && window.BazaarState.Text.Contains("Enable Data Collection"),
                            $"{theme}: permission loss immediately clears the current comparison.");
                    }
                    window.AcceptBazaar(bazaar with { CharacterClass = "Warrior" }); window.UpdateSummary();
                    Check(window.bazaarRows.Length == 0, $"{theme}: selected-character persona mismatches cannot show stock for another reading.");
                    window.AcceptBazaar(bazaar with { Complete = false, Items = [] }); window.UpdateSummary();
                    Check(window.bazaarRows.Length == 0 && window.BazaarState.Text.Contains("loading"),
                        $"{theme}: a changing search clears the previous listing set until a complete reading arrives.");
                    window.AcceptBazaar(bazaar); window.bazaarError = "Synthetic failed read"; window.UpdateSummary();
                    Check(window.bazaarRows.Length == 0, $"{theme}: failed Bazaar refresh does not retain actionable old listings.");
                    for (int retry = 0; retry < 3; retry++)
                    {
                        window.bazaarError = null; window.AcceptBazaar(bazaar); window.UpdateSummary();
                        window.bazaarError = "Synthetic failed read"; window.UpdateSummary();
                    }
                    window.bazaarError = null; window.AcceptBazaar(bazaar); window.UpdateSummary();
                    Check(CollectionViewSource.GetDefaultView(window.BazaarList.ItemsSource).SortDescriptions.Count == 1
                        && window.BazaarList.Items.Cast<BazaarDepotRow>().Select(row => row.PriceCopper).SequenceEqual([2_000L, 30_000L, 1_900_000L]),
                        $"{theme}: repeated failed and successful refreshes preserve one price sort without accumulating hidden sorts.");
                    window.bazaarError = "Synthetic failed read"; window.UpdateSummary();
                    window.ResetBazaar(); window.AcceptBazaar(bazaar); window.UpdateSummary();
                    Check(CollectionViewSource.GetDefaultView(window.BazaarList.ItemsSource).SortDescriptions.Count == 0
                        && window.BazaarList.Columns.All(column => column.SortDirection is null)
                        && window.BazaarList.Items.Cast<BazaarDepotRow>().Select(row => row.ListingIndex).SequenceEqual([0, 1, 2]),
                        $"{theme}: resetting an unavailable sorted comparison restores game order without hidden sorting.");
                    window.bazaarError = null; window.AcceptBazaar(bazaar); window.UpdateSummary();
                    window.DataTabs.SelectedItem = window.CollectionDepotTab;
                    Check(window.bazaarCapture is null && window.BazaarList.Items.Count == 0 && window.BazaarStockThreshold.Text == "30",
                        $"{theme}: leaving the tab clears its listing cache while retaining the stock filter for the next visit.");
                    window.BazaarStockThreshold.Clear();
                    window.review = true;
                }
                CollectorFormat.WriteNew(output, new { passed = true, checks, gameInputSent = false, processMemoryRead = false });
            }
            catch (Exception error) { failure = error; }
            finally { window.Close(); }
        };
        app.Run(window);
        if (failure is not null) throw failure;
    }
}
