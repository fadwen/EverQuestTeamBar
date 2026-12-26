using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static SpellSearchChoice[] FindAlternativeSpells(IReadOnlyDictionary<int, string>? names, string query,
        Func<int, string, int?, SpellSearchChoice> choice) =>
        names == null || query.Length == 0 ? [] : names
            .Where(p => p.Key.ToString() == query || p.Value.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Value, StringComparer.OrdinalIgnoreCase).Take(80)
            .Select(p => choice(p.Key, p.Value, null)).ToArray();

    private void UpdateAlternativeAction()
    {
        var rule = selectedRule?.Rule;
        AddAbilityButton.IsEnabled = !choosingAlternative && SearchResults.SelectedItem is SpellSearchChoice;
        AddAlternativeButton.IsEnabled = choosingAlternative && rule is { TimerOnly: false } && SearchResults.SelectedItem is SpellSearchChoice;
        AlternativeTarget.Text = rule is null ? "Select a watched spell to add an alternative." : "Alternative for: " + rule.Name;
        AlternativeTarget.ToolTip = AlternativeTarget.Text;
        AddAlternativeButton.ToolTip = rule is null ? AlternativeTarget.Text : "Add the selected result as an alternative for " + rule.Name;
    }

    private void Picker_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (!initialized) return;
        UpdateAlternativeAction();
        UpdateNewSlowTimer();
    }

    private void AddAlternative_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (!initialized || loading || selected is null || CurrentRuleIndex < 0 || !choosingAlternative ||
            SearchResults.SelectedItem is not SpellSearchChoice choice) return;
        if (AbilityPanel.AddAlternative(choice)) ShowConfigure();
    });


}
