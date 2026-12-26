using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    private enum InventoryStage { Manual, ManualFailed, Ready, Sending, Confirm, Passed, NoChange, Failed }

    private sealed class DiagnosticRow(DetectedClient client, ConnectionState sender) : Observable
    {
        internal DetectedClient Client { get; } = client;
        public PerformanceReading Performance { get; } = new();
        internal InventoryKey? Binding { get; private set; }
        internal InventoryStage Stage { get; private set; }
        internal string Message { get; private set; } = "";
        internal DateTime? Attempted { get; private set; }
        internal string Outcome => Stage switch
        {
            InventoryStage.ManualFailed => "Physical key failed · no send",
            InventoryStage.Ready => "Physical key passed · no send",
            InventoryStage.Confirm => "Physical key passed · sender acknowledged · waiting for visual check",
            InventoryStage.Passed => "Passed · physical key and background send both toggled Inventory",
            InventoryStage.NoChange => "No change in EQ · physical key passed · sender acknowledged",
            InventoryStage.Failed => "Physical key passed · delivery unconfirmed",
            _ => Result
        };
        public string Name => Client.Character.Name + " · " + SpellColumnLayout.ClassBadge(Client.Character.Class);
        public string Shortcut => Binding == null ? "Reading…" : Binding.Key == null ? "Unavailable" :
            Binding.IsDefault ? Binding.Key + " · default" : Binding.Key;
        public string BindingDetail => Binding?.Detail ?? "";
        public ConnectionState Sender { get; private set; } = sender;
        public bool Passed => Stage == InventoryStage.Passed;
        public bool Problem => Stage is InventoryStage.Failed or InventoryStage.ManualFailed or InventoryStage.NoChange;
        public string Result => Stage switch
        {
            InventoryStage.ManualFailed => "Check EQ key",
            InventoryStage.Ready => "Key verified",
            InventoryStage.Sending => "Sending…",
            InventoryStage.Confirm => "Check EQ",
            InventoryStage.Passed => "Passed",
            InventoryStage.NoChange => "No change",
            InventoryStage.Failed => "Send failed",
            _ => "Not tested"
        };
        public string AccessibleLabel => $"{Name}, Inventory {Shortcut}, sender {Sender.Label}, {Result}";
        internal void UpdateSender(ConnectionState state)
        {
            if (state == Sender) return;
            Sender = state;
            Notify(nameof(Sender)); Notify(nameof(AccessibleLabel));
        }
        internal void Read(InventoryKey binding)
        {
            if (Binding == binding) return;
            Binding = binding;
            Notify(nameof(Shortcut)); Notify(nameof(BindingDetail));
            Set(InventoryStage.Manual);
        }
        internal void Set(InventoryStage stage, string message = "")
        {
            if (stage == InventoryStage.Manual) Attempted = null;
            if (stage == InventoryStage.Sending) Attempted = DateTime.Now;
            Stage = stage; Message = message;
            Notify(nameof(Result)); Notify(nameof(Passed)); Notify(nameof(Problem)); Notify(nameof(AccessibleLabel));
        }
    }

    private DiagnosticRow[] diagnosticRows = [];
    private DiagnosticRow? SelectedTrial => DiagnosticClients.SelectedItem as DiagnosticRow;
    private int diagnosticRevision;
    private bool diagnosticReading, diagnosticSending;
    private bool DiagnosticUsesDockLogs => string.Equals(AppInputSession.ActiveProfile,
        SpellOverlayInputHost.ProfilePath, StringComparison.OrdinalIgnoreCase);

    private void DiagnosticPreferences_Click(object sender, W.RoutedEventArgs e) => ShowPreferencePage(PreferencePage.Diagnostics);

    private void DiagnosticVisibility_Changed(object sender, W.DependencyPropertyChangedEventArgs e)
    {
        if (!initialized) return;
        diagnosticRevision++;
        diagnosticReading = false;
        diagnosticRows = [];
        DiagnosticClients.ItemsSource = null;
        PerformanceClients.ItemsSource = null;
        MemoryFeedback.Text = "";
        DiagnosticFeedback.Text = "";
        if (!DiagnosticPreferencePanel.IsVisible) { DisplayIgnoredShortcuts([]); return; }
        RefreshIgnoredShortcuts();
        DiagnosticLogs.IsEnabled = !review && actionReferencePath != null;
        if (review) { ShowDiagnosticGuide(); return; }
        RefreshConnectionStatus();
    }

    internal void RefreshIgnoredShortcuts()
    {
        if (closed || review || !DiagnosticPreferencePanel.IsVisible) return;
        DisplayIgnoredShortcuts(TeamBarApplication.Current?.IgnoredShortcuts ?? []);
    }

    private void DisplayIgnoredShortcuts(IReadOnlyList<string> recent)
    {
        // Snapshot the safe labels so a copy always reflects the list on screen.
        IgnoredShortcutList.ItemsSource = recent.ToArray();
        IgnoredShortcutActions.Visibility = recent.Count == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        IgnoredShortcutEmpty.Visibility = recent.Count == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        IgnoredShortcutFeedback.Text = "";
        UpdateDiagnosticCopy();
    }

    private void IgnoredShortcutClear_Click(object sender, W.RoutedEventArgs e)
    {
        if (review || !IgnoredShortcutClear.IsVisible) return;
        TeamBarApplication.Current?.ClearIgnoredShortcuts();
    }

    private void UpdateDiagnosticCopy() => DiagnosticCopy.IsEnabled = !diagnosticSending && !diagnosticReading &&
        (diagnosticRows.Length > 0 || DiagnosticGroupCheck.Text.Length > 0 || IgnoredShortcutList.HasItems);

    private void UpdateDiagnosticRoster(ConnectionSnapshot snapshot)
    {
        if (diagnosticSending) return;
        // Include the dock-only host. Resolve focus and identity again at send time.
        var roster = (AppInputSession.Current?.ShortcutClients ?? []).Concat(clients.Select(c => c.Client))
            .DistinctBy(c => c.ProcessId).OrderBy(c => c.Character.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        var rows = new List<DiagnosticRow>();
        foreach (var client in roster)
        {
            var match = snapshot.Rows.FirstOrDefault(r => r.Name.Equals(client.Character.Name, StringComparison.OrdinalIgnoreCase));
            var state = match is { ActionReading: not ActionReading.Offline } ? match.Sending :
                AppInputSession.SendingStatus(client) ?? match?.Sending ?? ConnectionState.Send(ActionSender.Waiting, "Waiting", "Refresh characters after EQ finishes loading.");
            if (roster.Count(c => c.Character.Name.Equals(client.Character.Name, StringComparison.OrdinalIgnoreCase)) > 1)
                state = ConnectionState.Send(ActionSender.Disconnected, "Multiple matches", "Keep only one matching character logged in, then refresh.");
            var row = diagnosticRows.FirstOrDefault(t => t.Client.UserAssigned == client.UserAssigned &&
                Identity.Same(t.Client, client) && t.Client.ExecutablePath == client.ExecutablePath) ?? new DiagnosticRow(client, state);
            row.UpdateSender(state);
            rows.Add(row);
        }
        if (!diagnosticRows.SequenceEqual(rows))
        {
            var selectedTrial = SelectedTrial;
            diagnosticRevision++;
            diagnosticRows = rows.ToArray();
            DiagnosticClients.ItemsSource = diagnosticRows;
            PerformanceClients.ItemsSource = diagnosticRows;
            MemoryFeedback.Text = "";
            UpdatePerformanceMonitor();
            DiagnosticClients.SelectedItem = selectedTrial != null && rows.Contains(selectedTrial)
                ? selectedTrial : rows.FirstOrDefault(t => t.Sender.Ready) ?? rows.FirstOrDefault();
            ReadInventoryKeys();
        }
        ShowDiagnosticGuide();
    }

    private async void ReadInventoryKeys()
    {
        var rows = diagnosticRows;
        int revision = ++diagnosticRevision;
        diagnosticReading = true;
        DiagnosticFeedback.Text = "";
        ShowDiagnosticGuide();
        try
        {
            var bindings = await Task.Run(() => rows.Select(t => InventoryKey.Read(t.Client)).ToArray());
            if (revision != diagnosticRevision) return;
            for (int i = 0; i < rows.Length; i++) rows[i].Read(bindings[i]);
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
        {
            if (revision == diagnosticRevision)
                foreach (var row in rows) row.Read(new(null, "Couldn’t read the saved keys. Refresh after EQ finishes saving."));
        }
        finally
        {
            if (revision == diagnosticRevision) { diagnosticReading = false; ShowDiagnosticGuide(); }
        }
    }

    private async void DiagnosticRefresh_Click(object sender, W.RoutedEventArgs e)
    {
        if (review || diagnosticSending || diagnosticReading || refreshing || applying) return;
        TeamBarApplication.Current?.RefreshKeyboardListener();
        DiagnosticRefresh.IsEnabled = false;
        var before = diagnosticRevision;
        if (CanRetrySender) { ClearFloatingStartup(); floatingConnectionPending = HasButtonDrafts || NeedsKeyboardSession; }
        await RefreshClients();
        if (before == diagnosticRevision && DiagnosticPreferencePanel.IsVisible) ReadInventoryKeys();
    }

    private void DiagnosticSelection_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        DiagnosticFeedback.Text = "";
        ShowDiagnosticGuide();
    }

    private void ShowDiagnosticGuide()
    {
        if (!DiagnosticPreferencePanel.IsVisible) return;
        var row = SelectedTrial;
        DiagnosticRefresh.IsEnabled = !review && !diagnosticReading && !diagnosticSending && !refreshing && !applying;
        DiagnosticRefresh.Content = CanRetrySender ? "Retry sender" : "Refresh";
        DiagnosticClients.IsEnabled = !diagnosticSending;
        IgnoredShortcutsTab.IsEnabled = PerformanceTab.IsEnabled = !diagnosticSending;
        string? groupCheck = TeamBarApplication.Current?.LastGroupButtonCheck;
        DiagnosticGroupCheck.Text = groupCheck ?? "";
        DiagnosticGroupCheck.Visibility = groupCheck == null ? W.Visibility.Collapsed : W.Visibility.Visible;
        UpdateDiagnosticCopy();
        DiagnosticTable.Visibility = diagnosticRows.Length > 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        DiagnosticNotice.Text = review ? "Inventory tests are unavailable in a design review." :
            diagnosticRows.Length == 0 ? (FeatureEnabled(MemoryFeature.ScreenDetection) ?
                "No characters detected. Enter the world in EQ Live, then refresh." :
                "Enable Screen Detection in Settings → Memory Reading to test a character.") : "";
        DiagnosticNotice.Visibility = DiagnosticNotice.Text.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        DiagnosticGuide.Visibility = row == null ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (row == null) return;

        string name = row.Client.Character.Name;
        string? key = row.Binding?.Key;
        var stage = row.Stage;
        bool checking = diagnosticReading || row.Binding == null;
        string? block = !FeatureEnabled(MemoryFeature.ScreenDetection) || row.Client.UserAssigned
            ? "Enable Screen Detection in Settings → Memory Reading and refresh to verify this character."
            : key == null ? row.BindingDetail : !row.Sender.Ready ? row.Sender.Detail : null;
        if (checking) Set("Preparing", "Reading saved EQ keys…", "No input will be sent.", "");
        else if ((stage is InventoryStage.Manual or InventoryStage.Ready) && block != null)
            Set("Check setup", $"{name} isn’t ready", block, key == null ? "" : $"{key} · {row.BindingDetail}");
        else switch (stage)
        {
            case InventoryStage.Manual:
                Set("Step 1 of 3   ·   Manual check", $"Press {key} in {name}’s EQ window",
                    "Close chat and any text fields first. Did Inventory open or close?", row.BindingDetail);
                break;
            case InventoryStage.ManualFailed:
                Set("Check EQ settings", "The physical key didn’t toggle Inventory",
                    "Check Options → Keys in EQ. Assign Inventory a unique key, save it and refresh here.", "Team Bar hasn’t sent any input.");
                break;
            case InventoryStage.Ready:
                Set("Step 2 of 3   ·   Background test", $"Send {key} to {name} once",
                    "Keep Team Bar active and the EQ window restored with chat closed. Watch that character’s Inventory window.",
                    "Only the selected character will receive the key.");
                break;
            case InventoryStage.Sending:
                Set("Step 2 of 3   ·   Background test", $"Testing {name}…", "Waiting for the sender to confirm the key release.", "");
                break;
            case InventoryStage.Confirm:
                Set("Step 3 of 3   ·   Verify in EQ", $"Did Inventory open or close for {name}?",
                    row.Message, "Compare with the manual test before sending another key.");
                break;
            case InventoryStage.Passed:
                Set("Test passed", $"{name} responded to both tests",
                    "If an Action Dock button still fails, check its shortcut and whether clicking the dock changes focus.",
                    $"Tested {key} at {row.Attempted:T}.");
                break;
            case InventoryStage.NoChange:
                Set("Check delivery", $"{name}’s Inventory didn’t change",
                    "The sender acknowledged the key. Check for an open text field or hidden Inventory window. Try again with EQ visible and other input tools closed.",
                    $"Copy the results and keep the session log from {row.Attempted:T}.");
                break;
            default:
                Set("Send failed", $"Couldn’t verify input for {name}", row.Message,
                    "Refresh after correcting the problem. Team Bar won’t retry the key automatically.");
                break;
        }
        bool ready = !checking && block == null;
        bool answer = !checking && (stage == InventoryStage.Confirm || ready && stage == InventoryStage.Manual);
        bool finished = !checking && (row.Passed || row.Problem);
        DiagnosticYes.Visibility = DiagnosticNo.Visibility = answer ? W.Visibility.Visible : W.Visibility.Collapsed;
        DiagnosticSend.Visibility = ready && stage == InventoryStage.Ready ? W.Visibility.Visible : W.Visibility.Collapsed;
        DiagnosticSend.Content = $"Send {key} to {name}";
        DiagnosticAgain.Visibility = finished ? W.Visibility.Visible : W.Visibility.Collapsed;
        DiagnosticNext.Visibility = finished && diagnosticRows.Length > 1 ? W.Visibility.Visible : W.Visibility.Collapsed;
        DiagnosticActions.Visibility = answer || finished || DiagnosticSend.Visibility == W.Visibility.Visible
            ? W.Visibility.Visible : W.Visibility.Collapsed;
        DiagnosticActions.IsEnabled = !diagnosticSending && !diagnosticReading;
        void Set(string step, string title, string instruction, string detail)
        {
            DiagnosticStep.Text = step;
            DiagnosticTitle.Text = title;
            DiagnosticInstruction.Text = instruction;
            DiagnosticDetail.Text = detail;
            DiagnosticDetail.Visibility = detail.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        }
    }

    private void DiagnosticAnswer_Click(object sender, W.RoutedEventArgs e)
    {
        if (SelectedTrial is not { } row || diagnosticSending || diagnosticReading || !DiagnosticYes.IsVisible) return;
        bool yes = sender == DiagnosticYes;
        if (row.Stage == InventoryStage.Manual) row.Set(yes ? InventoryStage.Ready : InventoryStage.ManualFailed);
        else if (row.Stage == InventoryStage.Confirm) row.Set(yes ? InventoryStage.Passed : InventoryStage.NoChange);
        ShowDiagnosticGuide();
    }

    private Func<DetectedClient, InventoryKey, Func<bool>, Task<(bool Ok, string Message)>> sendInventory =
        (client, binding, valid) => AppInputSession.Current is { } session
            ? session.TestInventoryAsync(client, binding, valid)
            : Task.FromResult((false, "Sender disconnected. Refresh after reconnecting the character."));

    private async void DiagnosticSend_Click(object sender, W.RoutedEventArgs e)
    {
        if (review || diagnosticReading || diagnosticSending || !DiagnosticSend.IsVisible ||
            SelectedTrial is not { Stage: InventoryStage.Ready, Sender.Ready: true, Binding.Key: not null } row) return;
        int revision = diagnosticRevision;
        bool Valid() => !closed && !closingApplication && InventoryView.IsVisible &&
            SelectedTrial == row && revision == diagnosticRevision && !diagnosticReading && IsActive;
        diagnosticSending = true;
        row.Set(InventoryStage.Sending);
        ShowDiagnosticGuide();
        try
        {
            var result = await sendInventory(row.Client, row.Binding, Valid);
            row.Set(result.Ok ? InventoryStage.Confirm : InventoryStage.Failed, result.Message);
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error) || error is OperationCanceledException)
        { row.Set(InventoryStage.Failed, InputConnectionProblems.Describe(error).Message); }
        finally
        {
            diagnosticSending = false;
            if (!closed) ShowDiagnosticGuide();
        }
    }

    private void DiagnosticAgain_Click(object sender, W.RoutedEventArgs e)
    {
        if (diagnosticSending || diagnosticReading) return;
        SelectedTrial?.Set(InventoryStage.Manual);
        ReadInventoryKeys();
    }

    private void DiagnosticNext_Click(object sender, W.RoutedEventArgs e)
    {
        if (diagnosticRows.Length < 2 || diagnosticSending || diagnosticReading) return;
        int index = DiagnosticClients.SelectedIndex;
        var others = diagnosticRows.Skip(index + 1).Concat(diagnosticRows.Take(index)).ToArray();
        DiagnosticClients.SelectedItem = others.FirstOrDefault(r => !r.Passed && !r.Problem) ?? others[0];
        DiagnosticClients.ScrollIntoView(DiagnosticClients.SelectedItem);
    }

    private string DiagnosticSummary(bool shortcutsOnly = false)
    {
        // Never include file paths, names, chat, raw errors, or unrelated bindings.
        var lines = new List<string> { $"Team Bar {ReleaseUpdateConfiguration.InstalledVersion} · Diagnostics" };
        if (!shortcutsOnly)
        {
            if (diagnosticRows.Length > 0) lines.Add("Inventory key test");
            lines.AddRange(diagnosticRows.Select((r, i) =>
                $"Character {i + 1} · {r.Client.Character.Class} · Inventory {r.Shortcut} · Sender {r.Sender.Label} · {r.Outcome}" +
                (r.Attempted == null ? "" : $" · {r.Attempted:HH:mm:ss}")));
            if (TeamBarApplication.Current?.LastGroupButtonCheck is { } groupCheck) lines.Add(groupCheck);
        }
        if (IgnoredShortcutList.HasItems)
        {
            lines.Add("Ignored shortcuts · Local time");
            lines.AddRange(IgnoredShortcutList.Items.Cast<string>());
        }
        return string.Join(Environment.NewLine, lines);
    }

    private void DiagnosticCopy_Click(object sender, W.RoutedEventArgs e)
    {
        bool shortcutsOnly = sender == IgnoredShortcutCopy;
        if (shortcutsOnly ? !IgnoredShortcutList.HasItems : !DiagnosticCopy.IsEnabled) return;
        var feedback = shortcutsOnly ? IgnoredShortcutFeedback : DiagnosticFeedback;
        try
        {
            W.Clipboard.SetText(DiagnosticSummary(shortcutsOnly));
            feedback.Text = "Results copied without character names or file paths.";
        }
        catch (System.Runtime.InteropServices.ExternalException) { feedback.Text = "Clipboard is busy. Try again."; }
    }
}
