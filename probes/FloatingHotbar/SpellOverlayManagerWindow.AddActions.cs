using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private AddActionPicker? addPicker;
    private string? addColumnId;

    private void ClosePicker_Click(object sender, W.RoutedEventArgs e) => CloseAddPicker();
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
        if (columnId == null) return "Shared controls use saved buttons. Add spells and AAs inside a character column.";
        if (selected?.Id != columnId) return "Open Spell or AA to check this character’s live abilities. Manual key sequences are available here.";
        if (editorAbilities.Sources.Length == 0)
            return (editorAbilities.Problem ?? "Live gems and AAs are unavailable.") + " You can still search the catalog or record keys manually.";
        return editorAbilities.Problem ?? "";
    }

    private void RefreshAddSources() => addPicker?.RefreshSources(SourceHint(addColumnId));

    private IEnumerable<PickerSpell> FindAbilities(SpellOverlayDefinition bar, string query)
    {
        bool Match(string name, int id) => name.Contains(query, StringComparison.OrdinalIgnoreCase) || query == id.ToString();
        var seen = new HashSet<(bool, int)>();
        if (selected?.Id == bar.Id)
            foreach (var source in editorAbilities.Sources.OrderByDescending(s => s.Name.Equals(query, StringComparison.OrdinalIgnoreCase)))
                if (Match(source.Name, source.Id) && seen.Add((source.IsAA, source.Id)))
                    yield return new(source.Id, source.Name, source.IsAA ? 3 : 2,
                        (source.IsAA ? "AA · " + source.Binding : "Spell · Gem " + source.Gem) + " · " + (source.Key ?? "No shortcut"));
        var catalog = selected?.Id == bar.Id ? spellNames : ActionEffectNames(bar);
        foreach (var (id, name) in catalog.Where(x => Match(x.Value, x.Key))
            .OrderByDescending(p => p.Value.Equals(query, StringComparison.OrdinalIgnoreCase)).ThenBy(p => p.Value.Length))
            if (seen.Add((false, id))) yield return new(id, name, 0, "Spell catalog · " + id);
    }

    private void StartAbility(string column, bool displayOnly, PickerSpell? match, bool pencil)
    {
        if (pencil) ReopenSettings();
        if (!LeaveAttached()) throw new InvalidOperationException("Save or cancel the current button edit first.");
        SelectPreviewColumn(column, settings: false);
        if (selected?.Id != column) throw new InvalidOperationException("Select the character column again.");
        ShowAdd_Click(this, new());
        displayOnlyChoice = displayOnly;
        NewDisplayOnly.IsChecked = displayOnly;
        SpellSourceChoice.SelectedIndex = match?.Source ?? 0;
        if (SpellSourceChoice.SelectedIndex == 0)
            AddTargetChoice.SelectedIndex = PreviewAlways.IsChecked == true ? 2 : PreviewPlayer.IsChecked == true ? 1 : 0;
        SpellSearch.Text = match?.Name ?? "";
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
        SavedButton[] buttons, string[] included, Action<SavedButton,bool> addButton, Action<GroupCommand?> createButton)
    {
        var window = pencil == null ? null : OverlayButtonEditor.AddActions(previewTheme);
        AddActionPicker? picker = null;
        var returnFocus = System.Windows.Input.Keyboard.FocusedElement as W.UIElement;
        void Cancel()
        {
            if (window != null) window.Close();
            else if (addPicker == picker)
            {
                CloseAddPicker();
                if (returnFocus is { IsEnabled: true, IsVisible: true }) returnFocus.Focus();
            }
        }
        void Submit(Action operation)
        {
            if (window != null) { window.SubmitPicker(operation); return; }
            if (picker != addPicker) return;
            try
            {
                operation();
                if (addPicker == picker) CloseAddPicker();
            }
            catch (Exception error)
            {
                AddFailure.Text = error.Message;
                AddFailure.Visibility = W.Visibility.Visible;
                Status(error.Message, true);
            }
        }
        var choices = SavedChoices(team, buttons, included, bar,
            (saved, copy) => Submit(() => addButton(saved, copy)),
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
        ChooseSpellKey.IsOpen = false;
        addPicker = picker;
        addColumnId = bar?.Id;
        AddFailure.Visibility = W.Visibility.Collapsed;
        AddContent.Content = picker;
        AddContent.ScrollToTop();
        Editor.IsEnabled = DockInspector.IsEnabled = false;
        AddInspector.Visibility = W.Visibility.Visible;
        picker.Search.Focus();
    }

    // The inspector, the pencil and the library use the same searchable
    // definitions. Only a placement has a destination and duplicate checks.
    private ReusableAction[] SavedChoices(TeamDefinition team, SavedButton[] buttons, string[] included,
        SpellOverlayDefinition? destination, Action<SavedButton, bool> chooseButton, Action<SpellWatch, bool>? chooseAbility)
    {
        var choices = new List<ReusableAction>();
        foreach (var saved in buttons)
        {
            var button = saved.Value;
            choices.Add(ReusableAction.ForButton(button, ActionReferences.Button(savedLibrary, team, button),
                included.Contains(button.Id), copy => chooseButton(saved, copy)));
        }
        if (chooseAbility != null)
        {
            foreach (var spell in savedLibrary.ActionButtons ?? [])
            {
                var problem = destination == null ? null : PlacementProblem(destination, spell);
                string kind = spell.Target == SpellTargetKind.AlternateAbility ? "AA" : "Spell";
                var target = spell.TimerOnly ? AlwaysVisibleSection : spell.Target == SpellTargetKind.Either ? "NPC or player" :
                    spell.Target == SpellTargetKind.Player ? "Player" : "NPC";
                var summary = $"{spell.Name} · {target} · {spell.KeyLabel}";
                choices.Add(new(spell.DisplayName, kind, summary, ActionReferences.Spell(savedLibrary, spell),
                    $"{spell.DisplayName} {summary} {spell.SpellId}", () => new C.Image { Width = 24, Height = 24, Source = spellIcons.Get(spell.IconId) },
                    problem, problem, copy => chooseAbility(spell, copy)));
            }
        }
        return choices.ToArray();
    }

    private void SelectPlacedButton(string ownerId, bool shared, string? groupId, string buttonId)
    {
        CloseAddPicker();
        SpellDockGroup? group;
        if (shared)
        {
            dockSelection = groupId;
            OpenSharedGroups(ownerId);
            group = SelectedDock;
        }
        else
        {
            SelectPreviewColumn(ownerId, settings: false);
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
