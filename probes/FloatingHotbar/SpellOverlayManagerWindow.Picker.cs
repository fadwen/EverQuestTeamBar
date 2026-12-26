using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private (string Id, string Character, string? Class)? pickerOwner;
    private const int GemSource = 0, AaSource = 1, ItemSource = 2;
    private int PreviewSection => PreviewAlways.IsChecked == true ? 2 : PreviewPlayer.IsChecked == true ? 1 : 0;
    private bool choosingAlternative;
    private static int SourceFor(SpellTargetKind target) => target switch
    {
        SpellTargetKind.AlternateAbility => AaSource,
        SpellTargetKind.Item => ItemSource,
        _ => GemSource
    };
    private SpellTargetKind? FixedPickerTarget => SpellSourceChoice.SelectedIndex switch
    {
        AaSource => SpellTargetKind.AlternateAbility,
        ItemSource => SpellTargetKind.Item,
        _ => null
    };
    internal static bool IsSpell(SpellTargetKind target) => SourceFor(target) == GemSource;
    internal static string ActionKind(SpellTargetKind target) => target switch
    {
        SpellTargetKind.AlternateAbility => "AA",
        SpellTargetKind.Item => "Item",
        _ => "Spell"
    };
    private void DisplayOnly_Click(object sender, W.RoutedEventArgs e)
    {
        if (FixedPickerTarget is not null) RefreshSearchResults();
    }
    private static string PickerBinding(AbilityAction source, bool displayOnly = false)
    {
        if (ActionDisplayState.CommandLabel(source) is { } command)
            return displayOnly ? "Display only · No key is sent" : "Type " + command;
        return source.Binding + (source.Key is null ? "" : $" · {source.Key}");
    }
    private void ResetTrackingChoice()
    {
        if (NewDisplayOnly.IsChecked != true) return;
        NewDisplayOnly.IsChecked = false;
        if (FixedPickerTarget is not null) RefreshSearchResults();
    }
    private void ResetPickerForBar()
    {
        var owner = selected is null ? ((string, string, string?)?)null : (selected.Id, selected.Character, selected.PersonaLabel);
        if (owner == pickerOwner) return;
        pickerOwner = owner;
        catalogRequest++;
        editorAbilities = new([]);
        NewDisplayOnly.IsChecked = false;
        if (AddTab.IsSelected) CloseAbilityPicker();
        if (initialized) RefreshSearchResults();
    }
    private void Search_Changed(object sender, C.TextChangedEventArgs e) { if (initialized) RefreshSearchResults(); }
    private void Source_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (!initialized) return;
        // IDs can overlap across gems, AAs and items.
        SearchResults.SelectedItem = null;
        AddTargetChoice.SelectedIndex = FixedPickerTarget is null ? PreviewSection : 2;
        RefreshSearchResults();
    }
    private void RefreshSearchResults()
    {
        string query = SpellSearch.Text.Trim();
        bool Match(int id, string name) => query.Length == 0 || id.ToString() == query || name.Contains(query, StringComparison.OrdinalIgnoreCase);
        int? selectedId = (SearchResults.SelectedItem as SpellSearchChoice)?.Id;
        var chosenSource = SpellSourceChoice.SelectedIndex;
        AddTargetChoice.IsEnabled = FixedPickerTarget is null;
        if (!choosingAlternative)
        {
            SpellSearchChoice AbilityChoice(AbilityAction source)
            {
                if (source.IsSpell) return SearchChoice(source.Id, source.Name, null);
                if (source.IsItem)
                {
                    int? itemIcon = source.Icon > 0 ? source.Icon : null;
                    return new(source.Id, source.Name, itemIcon, spellIcons.Get(itemIcon, SpellTargetKind.Item));
                }
                int? icon = spellCatalog?.AbilityIcon(source.Name);
                return new(source.Id, source.Name, icon, spellIcons.Get(icon));
            }
            SearchResults.ItemsSource = editorAbilities.Sources.Where(s => SourceFor(s.Kind) == chosenSource && Match(s.Id, s.Name))
                .OrderBy(s => s.Gem).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .Select(s => AbilityChoice(s) with { SourceInfo = PickerBinding(s, NewDisplayOnly.IsChecked == true) }).ToArray();
            SearchHint.Text = SearchResults.Items.Count > 0
                ? "Search by name or ID."
                : editorAbilities.Sources.Any(s => SourceFor(s.Kind) == chosenSource) ? "No matches. Try another name or ID."
                : editorAbilities.Problem ?? (chosenSource == ItemSource ? "No items found. Check the active character and refresh."
                    : "No matching abilities. Check the active persona and refresh.");
        }
        else
        {
            // Effects such as procs can count as present even when they cannot be memorized.
            SearchResults.ItemsSource = FindAlternativeSpells(spellNames, query, SearchChoice);
            SearchHint.Text = spellSource?.Error is { } problem ? problem
                : query.Length == 0 ? "Search for an alternative spell by name or ID. All ranks count." : "Choose an alternative spell. All ranks count.";
        }
        SearchResults.SelectedItem = SearchResults.Items.OfType<SpellSearchChoice>().FirstOrDefault(c => c.Id == selectedId)
            ?? SearchResults.Items.OfType<SpellSearchChoice>().FirstOrDefault();
        UpdateAlternativeAction();
        UpdateNewSlowTimer();
    }
}
