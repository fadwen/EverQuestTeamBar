using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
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
            check(DiagnosticPreferencePanel.IsVisible && !DiagnosticTable.IsVisible && !DiagnosticSend.IsVisible && !DiagnosticCopy.IsEnabled,
                "Diagnostics opens without any characters and cannot send from an empty roster.");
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
            check(sent.SequenceEqual([(2, "I")]) && !DiagnosticClients.IsEnabled && !DiagnosticRefresh.IsEnabled && !DiagnosticYes.IsVisible,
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
            string summary = DiagnosticSummary();
            check(summary.Contains("Passed") && summary.Contains("No change") && !summary.Contains("Alder") &&
                !summary.Contains("Fellwort") && !summary.Contains(directory), "Copied results omit names and file paths.");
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
            Click(GeneralPreferencesNav);
            check(!DiagnosticPreferencePanel.IsVisible && diagnosticRows.Length == 0 && sent.Count == 2,
                "Leaving Diagnostics clears test selections and never resends a key.");
        }
        finally
        {
            sendInventory = previous;
            Width = width; Height = height;
            clients.Clear();
            foreach (var option in original) clients.Add(option);
            RefreshConnectionStatus();
        }
    }
}
