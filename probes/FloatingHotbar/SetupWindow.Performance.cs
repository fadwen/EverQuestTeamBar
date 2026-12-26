using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    private sealed class PerformanceReading : Observable
    {
        private ClientPerformanceSample? sample, baseline;
        private string lastRefresh = "";
        private bool refreshFailed;
        public bool Available => sample is { Error: null };
        public string Cpu { get; private set; } = "—";
        public string Resident => Available ? Size(sample!.ResidentBytes) : "—";
        public string Private => Available ? Size(sample!.PrivateBytes) : "—";
        public string ResidentChange => Available ? Change(sample!.ResidentBytes - baseline!.ResidentBytes) : "";
        public string PrivateChange => Available ? Change(sample!.PrivateBytes - baseline!.PrivateBytes) : "";
        public string Uptime => Available ? $"Up {(int)sample!.Uptime.TotalHours}h {sample.Uptime.Minutes:00}m" : "—";
        public string Result => sample?.Error ?? lastRefresh;
        public bool Problem => sample?.Error != null || refreshFailed;

        private static string Size(long bytes) => $"{bytes / 1048576d:N0} MiB";
        private static string Change(long bytes) => $"{bytes / 1048576d:+#,0;-#,0;0} MiB";

        internal void Update(ClientPerformanceSample? next)
        {
            Cpu = next?.CpuPercentSince(sample) is double percent ? $"{percent:F1}%" : "—";
            if (next == null) baseline = null;
            else if (next.Error == null) baseline ??= next;
            sample = next;
            Notify(nameof(Cpu)); Notify(nameof(Resident)); Notify(nameof(Private)); Notify(nameof(Uptime));
            Notify(nameof(ResidentChange)); Notify(nameof(PrivateChange));
            Notify(nameof(Available)); Notify(nameof(Problem)); Notify(nameof(Result));
        }

        internal void Record(MemoryRefreshResult result)
        {
            refreshFailed = result.Error != null;
            lastRefresh = result.Error ?? (result.AfterBytes is long after
                ? $"Refreshed at {DateTime.Now:T}  ·  {Size(result.BeforeBytes)} → {Size(after)}"
                : $"Refreshed at {DateTime.Now:T}  ·  Immediate reading unavailable");
            Notify(nameof(Problem)); Notify(nameof(Result));
        }
    }

    private readonly W.Threading.DispatcherTimer performanceTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private Func<DetectedClient, ClientPerformanceSample> readPerformance = ClientPerformance.Read;
    private Func<DetectedClient, MemoryRefreshResult> refreshMemory = ClientPerformance.Refresh;
    private int performanceVersion;
    private bool samplingPerformance, refreshingMemory;
    private bool Monitoring => !review && !closed && !closingApplication && PerformanceView.IsVisible &&
        WindowState != W.WindowState.Minimized;

    private void InitializePerformanceMonitor()
    {
        PerformanceView.IsVisibleChanged += (_, _) => { performanceVersion++; UpdatePerformanceMonitor(); };
        StateChanged += (_, _) => { performanceVersion++; UpdatePerformanceMonitor(); };
        Closed += (_, _) => performanceTimer.Stop();
        performanceTimer.Tick += (_, _) => SamplePerformance();
    }

    private void UpdatePerformanceMonitor()
    {
        performanceTimer.Stop();
        RefreshAllMemory.IsEnabled = false;
        PerformanceTable.Visibility = diagnosticRows.Length > 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (!Monitoring)
        {
            foreach (var row in diagnosticRows) row.Performance.Update(null);
            if (review) PerformanceStatus.Text = "Client performance is unavailable in a design review.";
            return;
        }
        if (diagnosticRows.Length == 0)
        {
            PerformanceStatus.Text = "No EQ clients detected. Enter the world or assign a character to an EQ window.";
            return;
        }
        PerformanceStatus.Text = "Reading client performance…";
        performanceTimer.Start();
        SamplePerformance();
    }

    private async void SamplePerformance()
    {
        if (!Monitoring || diagnosticRows.Length == 0 || samplingPerformance || refreshingMemory) return;
        var rows = diagnosticRows;
        int version = performanceVersion;
        samplingPerformance = true;
        try
        {
            var samples = await Task.Run(() => rows.Select(row => readPerformance(row.Client)).ToArray());
            // An older poll must never overwrite a newer roster or the result of a manual refresh.
            if (!Monitoring || version != performanceVersion || rows != diagnosticRows) return;
            for (int i = 0; i < rows.Length; i++) rows[i].Performance.Update(samples[i]);
            PerformanceStatus.Text = $"Updated {DateTime.Now:T}  ·  Every 2 seconds  ·  Memory changes since monitoring started";
            RefreshAllMemory.IsEnabled = rows.Any(row => row.Performance.Available);
        }
        finally { samplingPerformance = false; }
    }

    private async void RefreshMemory_Click(object sender, W.RoutedEventArgs e)
    {
        if (!Monitoring || refreshingMemory || diagnosticSending) return;
        bool all = sender == RefreshAllMemory;
        var selected = (sender as C.Button)?.DataContext as DiagnosticRow;
        int count = diagnosticRows.Length;
        var targets = diagnosticRows.Where(row => row.Performance.Available && (all || row == selected)).ToArray();
        if (targets.Length == 0) return;

        refreshingMemory = true;
        RefreshAllMemory.IsEnabled = PerformanceClients.IsEnabled = false;
        int version = ++performanceVersion;
        int successes = 0;
        try
        {
            // Use only the rows present at the click. Never substitute a reconnected EQ process.
            foreach (var row in targets)
            {
                if (!Monitoring || version != performanceVersion) return;
                if (!diagnosticRows.Contains(row)) continue;
                MemoryFeedback.Text = $"Refreshing {row.Client.Character.Name}…";
                var result = await Task.Run(() => refreshMemory(row.Client));
                if (!Monitoring || version != performanceVersion) return;
                if (!diagnosticRows.Contains(row)) continue;
                row.Performance.Record(result);
                if (result.Error == null) successes++;
            }
            MemoryFeedback.Text = all && targets.Any(diagnosticRows.Contains) ? $"Memory refreshed for {successes} of {count} clients." : "";
        }
        finally
        {
            refreshingMemory = false;
            PerformanceClients.IsEnabled = true;
            if (version != performanceVersion) MemoryFeedback.Text = "";
            if (Monitoring) SamplePerformance();
        }
    }
}
