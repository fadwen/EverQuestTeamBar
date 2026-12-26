using System.Diagnostics;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;

namespace TeamBar;

public partial class SetupWindow
{
    private InputConnectionProblem? floatingStartupProblem;
    private string? floatingStartupTechnical;
    private DetectedClient[] floatingStartupClients = [];
    private bool CanRetrySender => floatingStartupProblem != null &&
        floatingStartupClients.Any(previous => clients.Any(c => c.Included && ConnectionSnapshot.MatchesSender(previous, c.Client)));
    private readonly W.Threading.DispatcherTimer floatingRetryTimer = new();

    private void InitializeConnections()
    {
        floatingRetryTimer.Tick += (_, _) => RetryFloatingConnection();
        Closed += (_, _) => floatingRetryTimer.Stop();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) RefreshConnectionStatus();
            else CloseConnectionPanel();
        };
        SizeChanged += (_, _) => FitConnectionPanel();
        if (review)
        {
            ConnectionSummary.IsEnabled = false;
            ReadingTotal.Text = "Design review";
            SendingTotal.Text = "No connection";
        }
    }

    private void FitConnectionPanel()
    {
        ConnectionScroll.MaxHeight = Math.Clamp(ActualHeight * .3, 110, 240);
        // A short window cannot fit two rosters and the action editor at once.
        bool compact = ConnectionPanel.Visibility == W.Visibility.Visible && ActualHeight < 820;
        TeamSelectionPanel.Visibility = compact ? W.Visibility.Collapsed : W.Visibility.Visible;
        EditorBody.RowDefinitions[1].Height = new W.GridLength(compact ? 0 : 20);
    }

    // A pending flag alone cannot wake up a client whose roster hasn't changed.
    // Schedule just the existing retryable startup path, never replay user input.
    private void ScheduleFloatingRetry()
    {
        floatingRetryTimer.Stop();
        if (closed || closingApplication || !floatingConnectionPending) return;
        var remaining = nextFloatingRetry - FloatingConnectClock();
        floatingRetryTimer.Interval = remaining > TimeSpan.Zero ? remaining : TimeSpan.FromSeconds(5);
        floatingRetryTimer.Start();
    }

    private void RetryFloatingConnection()
    {
        floatingRetryTimer.Stop();
        if (closed || closingApplication || !floatingConnectionPending) return;
        TryConnectFloating();
        // A scan or save can still be in progress when the delay expires.
        if (floatingConnectionPending && !floatingRetryTimer.IsEnabled) ScheduleFloatingRetry();
    }

    private void ClearFloatingStartup()
    {
        floatingRetryTimer.Stop();
        floatingStartupProblem = null;
        floatingStartupTechnical = null;
        floatingStartupClients = [];
        nextFloatingRetry = DateTime.MinValue;
        floatingRetryFailures = 0;
    }

    private void ConnectionSummary_Click(object sender, W.RoutedEventArgs e)
    {
        if (ConnectionPanel.Visibility == W.Visibility.Visible) { CloseConnectionPanel(); return; }
        ConnectionPanel.Visibility = W.Visibility.Visible;
        FitConnectionPanel();
        ConnectionChevron.Text = "⌃";
        ConnectionSummary.ToolTip = "Hide character connections";
        ConnectionScroll.ScrollToTop();
        RefreshConnectionStatus();
    }

    private void CloseConnectionPanel()
    {
        if (ConnectionPanel.Visibility != W.Visibility.Visible) return;
        ConnectionPanel.Visibility = W.Visibility.Collapsed;
        FitConnectionPanel();
        ConnectionChevron.Text = "⌄";
        ConnectionSummary.ToolTip = "Show reading and sending status for each character";
        ConnectionTechnical.IsExpanded = false;
        LogFolderFeedback.Text = "";
    }

    private void ConnectionPanel_KeyDown(object sender, I.KeyEventArgs e)
    {
        if (e.Key != I.Key.Escape || ConnectionPanel.Visibility != W.Visibility.Visible) return;
        CloseConnectionPanel();
        ConnectionSummary.Focus();
        e.Handled = true;
    }

    private void RefreshConnectionStatus()
    {
#if !TEAMBAR_PUBLIC_RELEASE
        if (fixtureControlsConnections) return;
#endif
        if (closed || !initialized || review || !IsVisible) return;
        var snapshot = ConnectionSnapshot.Capture(clients.Select(c => c.Client), team.Characters.Select(c => c.Name),
            ReferenceEditor, floatingStartupProblem, floatingRetryTimer.IsEnabled, floatingStartupTechnical, floatingStartupClients);
        DisplayConnections(snapshot);
    }

    private sealed record ConnectionRow(string Name, string Persona, ConnectionState Reading, ConnectionState Sending);

    private void DisplayConnections(ConnectionSnapshot snapshot)
    {
        // Count the current roster. Saved characters that are offline still
        // appear below the live ones, without inflating the totals.
        int total = snapshot.Rows.Count(r => r.ActionReading != ActionReading.Offline);
        SetSummary(ReadingTotal, "Reading", snapshot.ReadingCount, FeatureEnabled(MemoryFeature.SpellBarData));
        SetSummary(SendingTotal, "Sending", snapshot.SendingCount, true);
        W.Automation.AutomationProperties.SetName(ConnectionSummary, $"Character connections. {ReadingTotal.Text}. {SendingTotal.Text}.");
        if (DiagnosticPreferencePanel.IsVisible) UpdateDiagnosticRoster(snapshot);
        if (ConnectionPanel.Visibility != W.Visibility.Visible) return;

        RefreshConnections.IsEnabled = !refreshing && !applying && RefreshCharactersButton.IsEnabled;
        RefreshConnections.Content = refreshing ? "Refreshing…" : applying ? "Connecting…" :
            CanRetrySender ? "Retry sender" : "Refresh characters";
        ConnectionNotice.Text = total == 0 ? NoClients.Text : lastScanErrors.Length > 0
            ? "Some windows couldn’t be identified. See technical details and logs." : "";
        ConnectionNotice.Visibility = ConnectionNotice.Text.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        // Preserve scroll and text selection when only a target or cooldown changed.
        var rows = snapshot.Rows.OrderBy(r => r.ActionReading == ActionReading.Offline)
            .Select(r => new ConnectionRow(r.Name, r.Persona, r.Reading, r.Sending)).ToArray();
        if (ConnectionRows.ItemsSource is not ConnectionRow[] shown || !shown.SequenceEqual(rows))
            ConnectionRows.ItemsSource = rows;
        if (ConnectionTechnical.IsExpanded)
        {
            var lines = new List<string>(lastScanErrors);
            foreach (var row in snapshot.Rows)
            {
                if (!string.IsNullOrEmpty(row.Reading.Technical)) lines.Add($"{row.Name} · Reading · {row.Reading.Technical}");
                if (!string.IsNullOrEmpty(row.Sending.Technical)) lines.Add($"{row.Name} · Sending · {row.Sending.Technical}");
            }
            if (floatingStartupTechnical is { } error && !lines.Any(l => l.Contains(error))) lines.Add(error);
            string raw = lines.Count == 0 ? "No connection errors reported." : string.Join("\n", lines.Distinct());
            if (ConnectionRaw.Text != raw) ConnectionRaw.Text = raw;
        }

        void SetSummary(C.TextBlock field, string name, int ready, bool enabled)
        {
            field.Text = !enabled ? name + " off" : total == 0 ? name + " —" : $"{name} {ready}/{total}";
            field.SetResourceReference(C.TextBlock.ForegroundProperty, !enabled || total == 0 ? "Muted" :
                ready == total ? "Success" : "WarningText");
        }
    }

    private async void RefreshConnections_Click(object sender, W.RoutedEventArgs e)
    {
        if (review || applying || refreshing) return;
        if (CanRetrySender) { Refresh_Click(sender, e); return; }
        RefreshConnections.IsEnabled = false;
        await RefreshClients();
    }

    private void ConnectionTechnical_Expanded(object sender, W.RoutedEventArgs e)
    {
        RefreshConnectionStatus();
        ConnectionScroll.ScrollToTop();
    }

    private void OpenConnectionLogs_Click(object sender, W.RoutedEventArgs e)
    {
        if (review || actionReferencePath is null) return;
        bool diagnostic = sender == DiagnosticLogs;
        var feedback = diagnostic ? DiagnosticFeedback : LogFolderFeedback;
        bool dockLogs = diagnostic ? DiagnosticUsesDockLogs : sender == OpenDockLogs;
        string folder = dockLogs ? Path.GetDirectoryName(SpellOverlayInputHost.ProfilePath)!
            : Path.Combine(Path.GetDirectoryName(profilePath)!, "sessions");
        try
        {
            feedback.Text = "";
            if (!Directory.Exists(folder)) { feedback.Text = "No logs have been saved here yet."; return; }
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            feedback.Text = "Couldn’t open the logs. " + error.Message;
        }
    }
}
