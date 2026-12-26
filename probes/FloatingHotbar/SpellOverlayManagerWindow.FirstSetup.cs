using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // An unfinished dock shares the editor's normal autosave, but never creates an in-game overlay.
    private readonly Dictionary<string, DockSetupColumn[]> setupDrafts = [];
    private readonly Dictionary<string, SpellOverlayDefinition> setupBars = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, C.CheckBox> setupChoices = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> setupSelection = [];
    private readonly List<string> setupNames = [];
    private string? setupId;

    private void RestoreDockSetups()
    {
        setupId = null;
        setupDrafts.Clear();
        if (savedLibrary.DockSetups is { } saved)
            foreach (var (id, columns) in saved) setupDrafts[id] = columns;
    }

    private Dictionary<string, DockSetupColumn[]>? UnfinishedDocks()
    {
        if (setupDrafts.Count == 0) return null;
        var drafts = setupDrafts.Where(p => p.Key.Length == 0 || containers.Any(d => d.Id == p.Key && d.BarIds.Length == 0))
            .ToDictionary(p => p.Key, p => p.Value);
        return drafts.Count == 0 ? null : drafts;
    }

    private void SetupChanged()
    {
        if (setupId is null) return;
        if (setupSelection.Count == 0) setupDrafts.Remove(setupId);
        else setupDrafts[setupId] = setupSelection.Select(n =>
        {
            var bar = setupBars[n];
            return new DockSetupColumn(bar.Character, bar.Name, bar.VisibleClasses ?? [bar.PersonaClass!]);
        }).ToArray();
        RefreshSetupPreview();
        Dirty(setupOnly: true);
    }

    private void ShowDockStart(SpellBarContainer? dock, bool hasColumns)
    {
        if (pendingDock is not null && pendingDock.Id != selectedContainerId) pendingDock = null;
        FirstDockInspector.Visibility = DockStarter.Visibility = hasColumns ? W.Visibility.Collapsed : W.Visibility.Visible;
        PreviewHeader.Visibility = PreviewFooter.Visibility = PreviewCanvas.Visibility = hasColumns ? W.Visibility.Visible : W.Visibility.Collapsed;
        AddPreviewColumn.Visibility = hasColumns && dock != null ? W.Visibility.Visible : W.Visibility.Collapsed;
        bool newDock = dock is null || dock == pendingDock;
        NewDockMarker.Visibility = !hasColumns && newDock ? W.Visibility.Visible : W.Visibility.Collapsed;
        NewDockButton.Visibility = NewDockMarker.Visibility == W.Visibility.Visible ? W.Visibility.Collapsed : W.Visibility.Visible;
        NewDockButton.Content = setupDrafts.ContainsKey("") ? "Resume new dock" : "+ New dock";
        string? next = hasColumns ? null : newDock ? "" : dock!.Id;
        bool changed = setupId != next;
        if (changed)
        {
            setupId = next;
            setupSelection.Clear();
            setupNames.Clear();
            setupChoices.Clear();
            setupBars.Clear();
            SetupName.Clear();
            SetupCharacters.Children.Clear();
            SetupNameplates.Children.Clear();
            if (next is not null && setupDrafts.TryGetValue(next, out var draft))
                foreach (var column in draft)
                {
                    setupSelection.Add(column.Character);
                    var bar = NewCharacterColumn(column.Character) with { Name = column.Name };
                    setupBars.Add(column.Character, WithPersonas(bar, column.Personas));
                }
        }
        if (hasColumns) return;
        Editor.Visibility = DockInspector.Visibility = W.Visibility.Collapsed;
        CancelDockButton.Visibility = pendingDock is not null ? W.Visibility.Visible : W.Visibility.Collapsed;
        RemoveEmptyDock.Visibility = newDock ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (changed) RefreshSetupRoster();
        else RefreshSetupPreview();
    }

    private IEnumerable<string> SetupTeamNames()
    {
        if (settingsOwner is { } owner) return owner.DockCharacterNames;
        if (review || !FirstDockInspector.IsLoaded) return [];
        try
        {
            string profile = ButtonProfile();
            if (File.Exists(profile))
                return (TeamEditing.Load(profile).Characters ?? []).OfType<CharacterProfile>().Select(c => c.Name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            // Detected characters and manual entry are still usable without a readable team profile.
        }
        return [];
    }

    private void RefreshSetupRoster()
    {
        if (setupId is null) return;
        var names = ColumnCharacterNames().Concat(SetupTeamNames()).Concat(setupNames).Concat(setupSelection)
            .Where(n => !string.IsNullOrWhiteSpace(n) && n.Length <= 30 && !n.Any(char.IsControl))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        // Keep expanded panels, keyboard focus and partially typed names intact across roster changes.
        for (int i = SetupCharacters.Children.Count - 1; i >= 0; i--)
        {
            var existing = (PersonaKeyAccordion)SetupCharacters.Children[i];
            if (names.Contains(existing.Character, StringComparer.OrdinalIgnoreCase)) continue;
            setupChoices.Remove(existing.Character);
            SetupCharacters.Children.RemoveAt(i);
        }
        int index = 0;
        foreach (string name in names)
        {
            if (setupChoices.ContainsKey(name)) { index++; continue; }
            if (!setupBars.TryGetValue(name, out var bar))
                setupBars[name] = bar = NewCharacterColumn(name) with { VisibleClasses = [] };
            var row = SetupCharacterRow(bar, setupSelection.Contains(name, StringComparer.OrdinalIgnoreCase), add =>
            {
                if (add) setupSelection.Add(name);
                else setupSelection.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
                SetupChanged();
                if (add) SetupScroll.ScrollToRightEnd();
            }, updated =>
            {
                setupBars[name] = updated;
                SetupChanged();
            }, out var choice);
            setupChoices[name] = choice;
            SetupCharacters.Children.Insert(index++, row);
        }
        SetupHint.Text = SetupCharacters.Children.Count == 0
            ? "Enter a character name on the right or log in to EverQuest to see your characters."
            : "Check a character to preview their nameplate.";
        RefreshSetupPreview();
    }

    private void RefreshSetupPreview()
    {
        SetupNameplates.Children.Clear();
        foreach (string name in setupSelection)
        {
            var bar = setupBars[name];
            var plate = SampleNameplate(bar, target: false, sample: true);
            plate.Focusable = false;
            plate.Margin = new(0);
            plate.ToolTip = null;
            W.Automation.AutomationProperties.SetName(plate, name + " nameplate");
            var preview = new C.StackPanel();
            if (!string.IsNullOrWhiteSpace(bar.Name))
                preview.Children.Add(new C.TextBlock
                {
                    Text = bar.Name, Foreground = PreviewBrush(previewTheme.Accent), FontSize = 12,
                    TextTrimming = W.TextTrimming.CharacterEllipsis, Margin = new(4,1,4,5)
                });
            preview.Children.Add(plate);
            SetupNameplates.Children.Add(new C.Border
            {
                Child = preview, Width = 210, Margin = new(3), Padding = new(5), CornerRadius = new(7),
                VerticalAlignment = W.VerticalAlignment.Bottom,
                Background = PreviewBrush(previewTheme.Bar), BorderBrush = PreviewBrush(previewTheme.ButtonBorder), BorderThickness = new(1)
            });
        }
        int count = setupSelection.Count;
        // Preserve the dock's single row. Beyond this point, scroll instead of shrinking the type further.
        SetupFit.MinWidth = count * 156;
        SetupCount.Text = count == 1 ? "1 column" : $"{count} columns";
        SetupEmpty.Visibility = count == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        UseSavedColumn.Visibility = definitions.Count > 0 && count == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        int room = SpellOverlayStore.MaxOverlays - definitions.Count;
        NextDockButton.IsEnabled = count > 0 && count <= room;
        foreach (var choice in setupChoices.Values) choice.IsEnabled = choice.IsChecked == true || count < room;
        AddSetupName.IsEnabled = count < room;
        SetupMessage.Text = count >= room ? $"Your library can hold {SpellOverlayStore.MaxOverlays} columns. Space remaining: {room}." : "";
        SetupMessage.Visibility = SetupMessage.Text.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
    }

    private void SetupName_KeyDown(object sender, W.Input.KeyEventArgs e)
    {
        if (e.Key != W.Input.Key.Enter) return;
        e.Handled = true;
        AddSetupName_Click(sender, e);
    }

    private void AddSetupName_Click(object sender, W.RoutedEventArgs e)
    {
        string name = SetupName.Text.Trim();
        if (name.Length is 0 or > 30 || name.Any(char.IsControl))
        {
            SetupName.Focus();
            return;
        }
        if (!setupChoices.TryGetValue(name, out var choice))
        {
            setupNames.Add(name);
            RefreshSetupRoster();
            choice = setupChoices[name];
        }
        if (!choice.IsEnabled) return;
        choice.IsChecked = true;
        SetupName.Clear();
        SetupName.Focus();
    }

    private void UseSavedColumn_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (SelectedContainer is null) CreateContainer();
        OpenColumnTools(manage: false, preferExisting: true);
    });

    private void RemoveEmptyDock_Click(object sender, W.RoutedEventArgs e) => Act(RemoveSelectedDock);

    private void CancelDock_Click(object sender, W.RoutedEventArgs e)
    {
        if (pendingDock is null) return;
        if (setupDrafts.Remove("")) Dirty(setupOnly: true);
        pendingDock = null;
        ReturnToDock(previousDockId);
    }

    private void NextDock_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (setupId is null || setupSelection.Count == 0 || !NextDockButton.IsEnabled ||
            SelectedContainer is { BarIds.Length: > 0 }) return;
        var destination = SelectedContainer ?? NewEmptyDock();
        var columns = setupSelection.Select(n => setupBars[n]).ToArray();
        var updated = destination with { BarIds = columns.Select(c => c.Id).ToArray() };
        var before = DraftLibrary();
        SpellOverlayStore.Validate(before with
        {
            Overlays = [.. before.Overlays, .. columns],
            Containers = [.. containers.Where(d => d.Id != destination.Id), updated]
        });

        if (SelectedContainer is null)
        {
            pendingDock = destination;
            selectedContainerId = destination.Id;
        }
        setupDrafts.Remove(setupId);
        ForgetActionUndo();
        foreach (var column in columns) definitions.Add(column);
        dockSettingsExpanded = true;
        ChangeContainer(updated, redraw: true);
        FlushAutoSave();
        DockCrumb.Focus();
    });
}
