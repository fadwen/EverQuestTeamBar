using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private AddActionPicker? addPicker;
    private string? addColumnId;

    private void ClosePicker_Click(object sender, W.RoutedEventArgs e) => CancelAddPicker();
    private void CancelAddPicker()
    {
        CloseAddPicker();
        if (selectedEdge is { } side && SelectedContainer is { } dock && !HasButtonsOn(dock, side))
            OpenContainerSettings(dock, expand: false);
    }
    private void CloseAddPicker()
    {
        if (addPicker == null) return;
        addPicker = null;
        addColumnId = null;
        AddContent.Content = null;
        AddInspector.Visibility = W.Visibility.Collapsed;
        Editor.IsEnabled = selected != null;
        DockInspector.IsEnabled = true;
    }

    private string SourceHint(string? columnId)
    {
        if (columnId == null) return "Use a saved button here. Add spells, AAs and items inside a character column.";
        if (selected?.Id != columnId) return "Open “Spell, AA or item” to check this character’s live abilities. Manual key sequences are available here.";
        if (editorAbilities.Sources.Length == 0)
            return (editorAbilities.Problem ?? "Live gems, AAs and items are unavailable.") + " You can still record keys manually.";
        return editorAbilities.Problem ?? "";
    }

    private void RefreshAddSources() => addPicker?.RefreshSources(SourceHint(addColumnId));

    private IEnumerable<PickerSpell> FindAbilities(SpellOverlayDefinition bar, string query)
    {
        bool Match(string name, int id) => name.Contains(query, StringComparison.OrdinalIgnoreCase) || query == id.ToString();
        // A spell, AA and item can share an ID.
        var seen = new HashSet<(SpellTargetKind Kind, int Id)>();
        if (selected?.Id == bar.Id)
            foreach (var source in editorAbilities.Sources.OrderByDescending(s => s.Name.Equals(query, StringComparison.OrdinalIgnoreCase)))
                if (Match(source.Name, source.Id) && seen.Add((source.Kind, source.Id)))
                    yield return new(source.Id, source.Name, SourceFor(source.Kind), source.IsSpell
                        ? $"Spell · Gem {source.Gem} · {source.Key ?? "No shortcut"}"
                        : $"{ActionKind(source.Kind)} · {PickerBinding(source)}");
    }

    private void StartAbility(string column, bool displayOnly, PickerSpell? match, bool pencil)
    {
        if (pencil) ReopenSettings();
        if (!LeaveAttached()) throw new InvalidOperationException("Resolve the unsaved button changes first.");
        SelectPreviewColumn(column, ColumnView.Actions);
        if (selected?.Id != column) throw new InvalidOperationException("Select the character column again.");
        newTimerOwner = null;
        ShowAbilityPicker();
        NewDisplayOnly.IsChecked = displayOnly;
        SpellSourceChoice.SelectedIndex = match?.Source ?? GemSource;
        AddTargetChoice.SelectedIndex = FixedPickerTarget is null ? PreviewSection : 2;
        SpellSearch.Text = match?.Name ?? "";
        RefreshSearchResults();
        if (match != null)
        {
            var result = SearchResults.Items.OfType<SpellSearchChoice>().FirstOrDefault(s => s.Id == match.Id);
            if (result != null)
            {
                SearchResults.SelectedItem = result;
                SearchResults.ScrollIntoView(result);
            }
        }
    }

    private void ShowAddPicker(Action<W.Window>? pencil, string title, SpellOverlayDefinition? bar, TeamDefinition team,
        SavedButton[] buttons, string[] included, Action<SavedButton,bool> configureButton, Action<GroupCommand?> createButton)
    {
        var window = pencil == null ? null : OverlayButtonEditor.AddActions(previewTheme);
        AddActionPicker? picker = null;
        var returnFocus = System.Windows.Input.Keyboard.FocusedElement as W.UIElement;
        void Cancel()
        {
            if (window != null) window.Close();
            else if (addPicker == picker)
            {
                CancelAddPicker();
                if (returnFocus is { IsEnabled: true, IsVisible: true }) returnFocus.Focus();
            }
        }
        void Submit(Action operation, bool keepOnCancel = false)
        {
            if (window != null) { window.SubmitPicker(operation); return; }
            if (picker != addPicker) return;
            try
            {
                operation();
                // A saved button dialog closes the picker itself after a successful placement.
                // Cancel returns to the filtered list with its search intact.
                if (addPicker == picker && !keepOnCancel) CloseAddPicker();
            }
            catch (Exception error)
            {
                AddFailure.Text = error.Message;
                AddFailure.Visibility = W.Visibility.Visible;
                Status(error.Message, true);
            }
        }
        var choices = SavedChoices(team, buttons, included, bar,
            (saved, alreadyHere) => Submit(() => configureButton(saved, alreadyHere), keepOnCancel: true),
            bar == null ? null : (spell, copy) => Submit(() => LinkAbility(bar.Id, spell, copy)));
        picker = new AddActionPicker(title, choices, command => Submit(() => createButton(command)),
            bar == null ? null : (displayOnly, match) => Submit(() => StartAbility(bar.Id, displayOnly, match, window != null)),
            query => bar == null ? [] : FindAbilities(bar, query), Cancel);
        picker.RefreshSources(SourceHint(bar?.Id));
        if (window != null)
        {
            window.HostPicker(picker);
            pencil!(window);
            return;
        }

        CloseColumnTools();
        CloseAddPicker();
        CancelSpellRecording();
        AbilityPanel.ChooseSpellKey.IsOpen = false;
        addPicker = picker;
        addColumnId = bar?.Id;
        AddFailure.Visibility = W.Visibility.Collapsed;
        AddContent.Content = picker;
        AddContent.ScrollToTop();
        Editor.IsEnabled = DockInspector.IsEnabled = false;
        AddInspector.Visibility = W.Visibility.Visible;
        picker.FocusInitial();
    }

    // The inspector, the pencil and the library use the same searchable
    // definitions. Only a placement has a destination and duplicate checks.
    private ReusableAction[] SavedChoices(TeamDefinition team, SavedButton[] buttons, string[] included,
        SpellOverlayDefinition? destination, Action<SavedButton, bool> configureButton, Action<SpellWatch, bool>? chooseAbility)
    {
        var choices = new List<ReusableAction>();
        foreach (var saved in buttons)
        {
            var button = saved.Value;
            bool alreadyHere = included.Contains(button.Id);
            choices.Add(ReusableAction.ForButton(button, ActionReferences.Button(savedLibrary, team, button),
                () => configureButton(saved, alreadyHere)));
        }
        if (chooseAbility != null)
        {
            foreach (var spell in savedLibrary.ActionButtons ?? [])
            {
                var problem = destination == null ? null : PlacementProblem(destination, spell);
                string kind = ActionKind(spell.Target);
                var target = spell.TimerOnly ? AlwaysVisibleSection : spell.Target == SpellTargetKind.Either ? "NPC or player" :
                    spell.Target == SpellTargetKind.Player ? "Player" : "NPC";
                var summary = $"{spell.Name} · {target} · {spell.KeyLabel}";
                choices.Add(new(spell.DisplayName, kind, summary, ActionReferences.Spell(savedLibrary, spell),
                    $"{spell.DisplayName} {summary} {spell.SpellId}", () => new C.Image { Width = 24, Height = 24, Source = spellIcons.Get(spell.IconId, spell.Target) },
                    problem, problem, copy => chooseAbility(spell, copy)));
            }
        }
        return choices.ToArray();
    }

    private void SelectPlacedButton(string ownerId, bool shared, string? groupId, string buttonId, SpellDockSide side)
    {
        CloseAddPicker();
        SpellDockGroup? group;
        if (shared)
        {
            // The same linked button can already be present on a different edge.
            groupId ??= containers.First(c => c.Id == ownerId).DockGroups?
                .FirstOrDefault(g => g.Side == side && g.ButtonIds.Contains(buttonId))?.Id;
            OpenSharedGroups(ownerId, side, groupId);
            group = SelectedDock;
        }
        else
        {
            SelectPreviewColumn(ownerId, ColumnView.Actions);
            group = selected?.DockGroups?.FirstOrDefault(g => (groupId == null || g.Id == groupId) && g.ButtonIds.Contains(buttonId));
            if (group?.Side == SpellDockSide.Inline)
            {
                previewInlineKey = ActionDocks.ButtonKey(group.Id, buttonId);
                SelectRule(-1);
                RefreshActionRows();
            }
            else dockSelection = groupId;
        }
        if (group != null) OpenAttached(group, buttonId);
    }
}
