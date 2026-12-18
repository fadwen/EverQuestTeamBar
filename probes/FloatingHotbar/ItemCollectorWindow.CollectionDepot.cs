using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class ItemCollectorWindow
{
    private CollectionDepotCapture? depotCapture;
    private string? depotError, depotFingerprint;
    internal Func<DateTimeOffset> DepotClock = () => DateTimeOffset.UtcNow;
    private static readonly TimeSpan DepotFreshness = TimeSpan.FromSeconds(15);

    private void CollectorRoot_SizeChanged(object sender, W.SizeChangedEventArgs e) => UpdateDepotLayout();
    private void UpdateDepotLayout()
    {
        if (!initialized) return;
        bool compact = (DataTabs.SelectedItem == CollectionDepotTab || DataTabs.SelectedItem == BazaarTab)
            && CollectorRoot.ActualHeight is > 0 and < 650;
        ComparisonHint.Visibility = compact ? W.Visibility.Collapsed : W.Visibility.Visible;
        CharacterPanel.Padding = new W.Thickness(compact ? 8 : 14);
        CharacterPanel.Margin = new W.Thickness(0, 0, 0, compact ? 8 : 12);
    }

    private void AcceptDepot(CollectionDepotCapture capture)
    {
        depotCapture = capture;
        string fingerprint = CollectorFormat.Hash(new { capture.IsOpen, capture.Complete, capture.ReportedItemCount, capture.Items });
        if (fingerprint != depotFingerprint)
        {
            depotFingerprint = fingerprint;
            FilterDepot();
        }
    }
    private void ResetDepot()
    {
        depotCapture = null; depotError = depotFingerprint = null;
        DepotSearch.Text = "";
        FilterDepot();
    }
    private void FilterDepot()
    {
        if (!initialized) return;
        int? selected = (DepotList.SelectedItem as CollectionDepotEntry)?.ItemId;
        string query = DepotSearch.Text.Trim();
        var items = depotCapture is { IsOpen: true, Complete: true } ? depotCapture.Items : [];
        var shown = items.Where(item => query.Length == 0 || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || item.ItemId.ToString().Contains(query, StringComparison.Ordinal)).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        DepotList.ItemsSource = shown;
        DepotList.SelectedItem = shown.FirstOrDefault(item => item.ItemId == selected) ?? shown.FirstOrDefault();
        DepotEmpty.Text = depotCapture is not { IsOpen: true } ? "Open Collection Depot in EverQuest to read its contents."
            : !depotCapture.Complete ? "Waiting for the complete depot to load…"
            : items.Length == 0 ? "The complete depot is empty."
            : "No items match this search. Export still includes the complete depot.";
        DepotEmpty.Visibility = shown.Length == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
    }
    private void DepotFilter_Changed(object sender, W.RoutedEventArgs e) => FilterDepot();
    private void UpdateDepotExportAvailability()
    {
        if (!initialized || DataTabs.SelectedItem != CollectionDepotTab) return;
        ExportControl.IsEnabled = TryDepotExport(out _, out string reason);
        DepotExportState.Text = reason;
        DepotExportState.SetResourceReference(C.TextBlock.ForegroundProperty, ExportControl.IsEnabled ? "Success" : "Muted");
    }

    private bool TryDepotExport(out CollectionDepotExportDocument? snapshot, out string reason)
    {
        snapshot = null;
        reason = "Open Collection Depot in EverQuest and wait for all items to load.";
        if (review) { reason = "Saved previews cannot verify current depot stock."; return false; }
        if (closed || !DataCollectionAccess.CanCollect) { reason = "Enable Data Collection to export the depot."; return false; }
        if (paused) { reason = "Resume reading to verify current depot quantities before exporting."; return false; }
        if (depotError is not null) { reason = "Export is unavailable until the depot can be read successfully again."; return false; }
        if (depotCapture is not { IsOpen: true, Complete: true } capture) return false;
        if (ClientChoice.SelectedItem is not DetectedClient client
            || client.Character.Name != capture.CharacterName || client.Character.Class != capture.CharacterClass
            || client.ClientChannel != capture.ClientChannel || client.BuildSha256 != capture.BuildSha256)
        { reason = "Refresh the selected character before exporting this depot."; return false; }
        var age = DepotClock() - capture.ObservedAtUtc;
        if (age < TimeSpan.FromSeconds(-2) || age > DepotFreshness)
        { reason = "Waiting for a fresh complete depot reading before export."; return false; }
        try { snapshot = CollectionDepotExport.Create(capture, DepotClock()); }
        catch (InvalidDataException error) { reason = error.Message; return false; }
        reason = $"Ready to export all {snapshot.DistinctItemCount:N0} items and their quantities."
            + (snapshot.Items.Length == 0 ? " Importing this empty depot requires confirmation on the website." : "");
        return true;
    }
    private void ExportDepot()
    {
        if (!TryDepotExport(out var preview, out string reason)) { Status(reason, true); return; }
        int version = generation;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Collection Depot snapshot (*.json)|*.json", FileName = CollectionDepotExport.FileName(preview!),
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(DialogOwner) != true) return;
        try
        {
            // Reading continues while the dialog is open. Use the latest full
            // capture, but never cross a pause, character or permission change.
            if (version != generation || DataTabs.SelectedItem != CollectionDepotTab)
                throw new InvalidDataException("The selected reading changed while choosing a file. Start the export again.");
            if (!TryDepotExport(out var snapshot, out reason)) throw new InvalidDataException(reason);
            CollectionDepotExport.WriteNew(dialog.FileName, snapshot!);
            ShowSavedFile($"Saved {snapshot!.DistinctItemCount:N0} depot items locally: " + dialog.FileName);
        }
        catch (Exception error) { Status("Depot was not exported: " + error.Message, true); }
    }
}
