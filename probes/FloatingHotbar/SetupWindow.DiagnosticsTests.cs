using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    private bool fixtureControlsConnections;

    private void TestInventoryGuide(string directory, Action<bool, string> check, Action<Func<bool>> wait)
    {
        void Click(C.Button b) { b.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, b)); Settle(); }
        var original = clients.ToArray();
        var previous = sendInventory;
        double width = Width, height = Height;
        var folder = Directory.CreateDirectory(Path.Combine(directory, "Inventory Test")).FullName;
        File.WriteAllText(Path.Combine(folder, "eqclient.ini"), "[KeyMaps]\n");
        var example = new DetectedClient(2, 100, 300, 0, new("Alder", 2, 130))
            { ExecutablePath = Path.Combine(folder, "eqgame.exe") };
        var other = example with { ProcessId = 3, Window = 301, Character = new("Fellwort", 10, 130) };
        var third = example with { ProcessId = 4, Window = 302, Character = new("Runa", 5, 130) };
        File.WriteAllText(Path.Combine(folder, "Alder_test_CLR.ini"), "[KeyMaps]\n");
        File.WriteAllText(Path.Combine(folder, "Fellwort_test_SHM.ini"), "[KeyMaps]\nKEYMAPPING_INVENTORY_1=268435479\n");
        File.WriteAllText(Path.Combine(folder, "Runa_test_SHD.ini"), "[KeyMaps]\n");
        var connected = ConnectionState.Send(ActionSender.Connected, "Connected", "Ready");
        var disconnected = ConnectionState.Send(ActionSender.Disconnected, "Disconnected", "Show a dock with a shortcut or enable a floating button.");
        void Display() => DisplayConnections(new(clients.Select(c => new CharacterConnection(c.Name, c.Client.Character.Class,
            connected, c.Client.ProcessId == 4 ? disconnected : connected)).ToArray()));
        try
        {
            var sent = new List<(int Id, string? Key)>();
            var response = new TaskCompletionSource<(bool, string)>(TaskCreationOptions.RunContinuationsAsynchronously);
            sendInventory = (client, key, _) =>
            {
                sent.Add((client.ProcessId, key.Key));
                return response.Task;
            };
            clients.Clear();
            Click(DiagnosticPreferencesNav);
            // The timer would otherwise replace the simulated sender statuses
            // with a snapshot of the (deliberately absent) live sender.
            fixtureControlsConnections = true;
            check(DiagnosticPreferencePanel.IsVisible && !DiagnosticTable.IsVisible && !DiagnosticSend.IsVisible && !DiagnosticCopy.IsEnabled,
                "Diagnostics opens without any characters and cannot send from an empty roster.");
            IgnoredShortcutsTab.IsChecked = true; Settle();
            check(IgnoredShortcutEmpty.IsVisible && !IgnoredShortcutActions.IsVisible && !performanceTimer.IsEnabled &&
                !InventoryView.IsVisible, "Ignored shortcuts starts with an empty state and no test or sampling activity.");
            const string latest = "17:33:21 · Follow · The sender is reconnecting. Try again once connected.";
            const string older = "17:31:05 · Switch character · EQ chat is open. Close chat and try again.";
            DisplayIgnoredShortcuts([latest, older]); Settle();
            check(!IgnoredShortcutEmpty.IsVisible && IgnoredShortcutClear.IsVisible && IgnoredShortcutCopy.IsVisible &&
                IgnoredShortcutList.Items.Cast<string>().SequenceEqual([latest, older]) && DiagnosticCopy.IsEnabled &&
                DiagnosticSummary().Contains(latest) && !DiagnosticSummary().Contains("Inventory key test"),
                "Recent skipped shortcuts remain readable and copyable while every sender is offline.");
            RefreshIgnoredShortcuts(); Settle();
            check(!IgnoredShortcutList.HasItems && IgnoredShortcutEmpty.IsVisible && !DiagnosticCopy.IsEnabled,
                "An empty history clears the displayed entries and the copied summary.");
            PerformanceTab.IsChecked = true; Settle();
            check(!RefreshAllMemory.IsEnabled && !performanceTimer.IsEnabled && !PerformanceTable.IsVisible &&
                PerformanceStatus.Text.Contains("No EQ clients"), "An empty performance view neither samples nor refreshes.");
            InventoryTab.IsChecked = true; Settle();
            foreach (var client in new[] { example, other, third }) clients.Add(new(client, true));
            Display();
            wait(() => !diagnosticReading);
            Settle();
            check(diagnosticRows.Length == 3 && diagnosticRows[0].Shortcut == "I · default" && diagnosticRows[1].Shortcut == "Alt+I"
                && DiagnosticYes.IsVisible && !DiagnosticSend.IsVisible && sent.Count == 0, "Opening diagnostics reads each character’s keys without sending.");
            var name = SettingsDescendants(DiagnosticClients).OfType<C.TextBlock>().First(t => t.Text.Contains("Alder"));
            check(name.Foreground == FindResource("Text") && DiagnosticTable.IsVisible,
                "Diagnostic names use the current theme’s text color.");
            RenderSettings(Path.Combine(directory, "diagnostics.png"));
            Click(DiagnosticNo);
            check(SelectedTrial?.Stage == InventoryStage.ManualFailed && sent.Count == 0 && !DiagnosticSend.IsVisible,
                "A failed physical test offers key setup help and no background send.");
            Click(DiagnosticAgain); wait(() => !diagnosticReading);
            Click(DiagnosticYes);
            check(SelectedTrial?.Stage == InventoryStage.Ready && sent.Count == 0 && DiagnosticSend.IsVisible,
                "Confirming the physical test only reveals the explicit single-character send.");
            Click(DiagnosticSend); Click(DiagnosticSend);
            check(sent.SequenceEqual([(2, "I")]) && !DiagnosticClients.IsEnabled && !DiagnosticRefresh.IsEnabled && !DiagnosticYes.IsVisible &&
                !IgnoredShortcutsTab.IsEnabled,
                "A pending send locks the recipient and rejects a duplicate click.");
            response.SetResult((true, "The sender confirmed I for Alder. Check whether Inventory opened or closed."));
            wait(() => !diagnosticSending);
            check(SelectedTrial?.Stage == InventoryStage.Confirm && DiagnosticYes.IsVisible && SelectedTrial.Passed == false,
                "Sender acknowledgment still requires an observed change in EQ.");
            Click(DiagnosticYes);
            check(SelectedTrial?.Passed == true && sent.Count == 1, "A confirmed Inventory toggle passes without a second key.");
            Click(DiagnosticNext);
            check(SelectedTrial?.Client == other && !DiagnosticSend.IsVisible, "Changing characters requires a separate manual test.");
            Click(DiagnosticYes);
            Width = MinWidth; Height = MinHeight; Settle();
            RenderSettings(Path.Combine(directory, "diagnostics-narrow.png"));
            check(DiagnosticSend.IsVisible && DiagnosticSend.Content.ToString()!.Contains("Alt+I") && DiagnosticSend.ActualWidth < DiagnosticGuide.ActualWidth,
                "A remapped key and its exact recipient fit in the compact settings view.");
            Click(DiagnosticSend); wait(() => !diagnosticSending);
            Click(DiagnosticNo);
            check(SelectedTrial?.Stage == InventoryStage.NoChange && sent.Count == 2 && sent.Last() == (3, "Alt+I") &&
                diagnosticRows[0].Passed, "An acknowledged but invisible result stays separate from successful delivery to another character.");
            DisplayIgnoredShortcuts([latest, older]);
            string summary = DiagnosticSummary();
            check(summary.Contains("Passed") && summary.Contains("No change") && summary.Contains(latest) && !summary.Contains("Alder") &&
                !summary.Contains("Fellwort") && !summary.Contains(directory), "Copied results include ignored shortcuts and omit names and file paths.");
            IgnoredShortcutsTab.IsChecked = true; Settle();
            string shortcutSummary = DiagnosticSummary(shortcutsOnly: true);
            check(shortcutSummary.Contains(latest) && shortcutSummary.Contains(older) && !shortcutSummary.Contains("Inventory") &&
                !shortcutSummary.Contains("Alt+I") && !performanceTimer.IsEnabled && sent.Count == 2,
                "The shortcut tab copies only shortcut diagnostics and leaves Inventory results intact.");
            RenderSettings(Path.Combine(directory, "diagnostics-ignored-shortcuts.png"));
            InventoryTab.IsChecked = true; Settle();
            Click(DiagnosticNext);
            check(SelectedTrial?.Client == third && !DiagnosticSend.IsVisible && !DiagnosticYes.IsVisible &&
                DiagnosticInstruction.Text.Contains("dock"), "A disconnected sender offers connection help and cannot send.");
            DiagnosticClients.SelectedIndex = 0; Settle();
            Click(DiagnosticAgain); wait(() => !diagnosticReading);
            Click(DiagnosticYes);
            sendInventory = (_, _, _) => Task.FromResult((false, "Close chat first."));
            Click(DiagnosticSend);
            check(SelectedTrial?.Stage == InventoryStage.Failed && DiagnosticInstruction.Text.Contains("Close chat") && !DiagnosticSend.IsVisible,
                "A sender rejection gives a reason and cannot automatically retry.");
            LightThemeChoice.IsChecked = true; Height = height; Width = width; Settle();
            RenderSettings(Path.Combine(directory, "diagnostics-light.png"));
            DarkThemeChoice.IsChecked = true;
            TestPerformancePanel(directory, check, wait, Display);
            Click(GeneralPreferencesNav);
            check(!DiagnosticPreferencePanel.IsVisible && diagnosticRows.Length == 0 && !IgnoredShortcutList.HasItems && sent.Count == 2,
                "Leaving Diagnostics clears test selections and never resends a key.");
        }
        finally
        {
            sendInventory = previous;
            Width = width; Height = height;
            clients.Clear();
            foreach (var option in original) clients.Add(option);
            fixtureControlsConnections = false;
            RefreshConnectionStatus();
        }
    }

    private void TestPerformancePanel(string directory, Action<bool, string> check, Action<Func<bool>> wait, Action display)
    {
        var previousRead = readPerformance;
        var previousRefresh = refreshMemory;
        var calls = new System.Collections.Concurrent.ConcurrentQueue<int>();
        using var gate = new ManualResetEventSlim(false);
        var first = diagnosticRows[0];
        var original = clients.ToArray();
        double width = Width, height = Height;
        int tick = -1;
        void Click(C.Button button) => button.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, button));
        const long mib = 1L << 20;
        try
        {
            readPerformance = c =>
            {
                int n = c.ProcessId == 2 ? Interlocked.Increment(ref tick) : Volatile.Read(ref tick);
                long resident = calls.Contains(c.ProcessId) && c.ProcessId != 3 ? 405 + c.ProcessId * 11 : 1340 + c.ProcessId * 7 - n * 2;
                return new(resident * mib, (3620 + c.ProcessId * 5 + n) * mib,
                    TimeSpan.FromMinutes(1600 + 102 * c.ProcessId + n), TimeSpan.FromSeconds(20 + n * 0.01 * c.ProcessId * Environment.ProcessorCount),
                    1 + n * System.Diagnostics.Stopwatch.Frequency);
            };
            refreshMemory = c =>
            {
                calls.Enqueue(c.ProcessId);
                if (!gate.Wait(3000)) return new(0, null, "Timed out");
                return c.ProcessId == 3 ? new(0, null, "Access denied.") : new(1350 * mib, 225 * mib);
            };
            PerformanceTab.IsChecked = true;
            wait(() => RefreshAllMemory.IsEnabled && !samplingPerformance);
            Settle();
            check(PerformanceTable.IsVisible && performanceTimer.IsEnabled && !InventoryView.IsVisible &&
                first.Performance.Cpu == "—" && calls.IsEmpty, "Opening Performance only reads counters. CPU needs two samples.");
            wait(() => first.Performance.Cpu.Contains('%'));
            check(first.Performance.ResidentChange.StartsWith('-') && first.Performance.PrivateChange.StartsWith('+'),
                "Resident and private changes are measured independently against the opening sample.");
            var buttons = SettingsDescendants(PerformanceClients).OfType<C.Button>().Where(b => b.Content as string == "Refresh memory").ToArray();
            check(buttons.Length == 3 && buttons.All(b => b.IsEnabled) && calls.IsEmpty, "Polling includes a character with no sender and never trims automatically.");
            RenderSettings(Path.Combine(directory, "performance.png"));
            Click(buttons[2]); Click(buttons[2]); Click(RefreshAllMemory);
            wait(() => !calls.IsEmpty);
            check(refreshingMemory && !RefreshAllMemory.IsEnabled && !buttons[0].IsEnabled && calls.SequenceEqual([4]),
                "An individual refresh targets only that row and blocks concurrent refreshes.");
            gate.Set();
            wait(() => !refreshingMemory && !samplingPerformance);
            check(diagnosticRows[2].Performance.Result.Contains("225 MiB") && first.Performance.Result == "",
                "Only the refreshed row retains an immediate before and after reading.");
            Click(RefreshAllMemory);
            wait(() => !refreshingMemory && !samplingPerformance);
            check(calls.SequenceEqual([4, 2, 3, 4]) && MemoryFeedback.Text.Contains("2 of 3") &&
                diagnosticRows[1].Performance.Problem && !diagnosticRows[2].Performance.Problem,
                "Refresh all tries each client once and isolates a permission failure.");
            Width = MinWidth; Height = MinHeight; Settle();
            RenderSettings(Path.Combine(directory, "performance-narrow.png"));
            check(buttons.All(b => b.ActualWidth > 0 && b.TranslatePoint(new(b.ActualWidth, 0), PerformanceTable).X <= PerformanceTable.ActualWidth),
                "Refresh actions fit the narrow settings panel.");
            LightThemeChoice.IsChecked = true; Width = width; Height = height; Settle();
            RenderSettings(Path.Combine(directory, "performance-light.png"));
            DarkThemeChoice.IsChecked = true;
            gate.Reset();
            Click(RefreshAllMemory);
            wait(() => calls.Count == 5);
            clients.Clear();
            foreach (var entry in original) clients.Add(new(entry.Client with { StartedUtcTicks = 500 }, true));
            display();
            gate.Set();
            wait(() => !refreshingMemory && !samplingPerformance && !diagnosticReading);
            check(calls.Count == 5 && diagnosticRows.All(r => r.Performance.Result == "") && MemoryFeedback.Text == "",
                "An in-flight batch never trims replacements or attaches old results to a reused PID.");
            InventoryTab.IsChecked = true; Settle();
            check(!performanceTimer.IsEnabled && InventoryView.IsVisible && diagnosticRows.All(r => r.Performance.ResidentChange == ""),
                "Switching back to the Inventory test stops sampling and clears the performance baseline.");
        }
        finally
        {
            gate.Set();
            InventoryTab.IsChecked = true;
            readPerformance = previousRead;
            refreshMemory = previousRefresh;
            Width = width; Height = height;
        }
    }
}
