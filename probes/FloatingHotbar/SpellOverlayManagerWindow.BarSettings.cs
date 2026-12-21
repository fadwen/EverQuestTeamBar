using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly HashSet<string> expandedBarSettings = [];
    private void ApplyBarSettingsExpansion()
    {
        bool expanded = selected is not null && expandedBarSettings.Contains(selected.Id);
        SpellWorkspace.Visibility = expanded ? W.Visibility.Collapsed : W.Visibility.Visible;
        BarSettingsPanel.Visibility = expanded ? W.Visibility.Visible : W.Visibility.Collapsed;
        BarSettingsToggle.Content = expanded ? "⌄  Column settings" : "›  Column settings";
        BarSettingsToggle.IsEnabled = selected is not null;
        W.Automation.AutomationProperties.SetName(BarSettingsToggle, expanded ? "Collapse column settings" : "Expand column settings");
    }
    private void ToggleBarSettings_Click(object sender, W.RoutedEventArgs e)
    {
        e.Handled = true;
        CloseAddPicker();
        if (selected is not { } definition) return;
        if (!expandedBarSettings.Add(definition.Id))
        {
            expandedBarSettings.Remove(definition.Id);
            if (CurrentRuleIndex < 0 && previewInlineKey is null) SelectRule(FirstVisibleRule());
        }
        else
        {
            previewInlineKey = null;
            SelectRule(-1);
            ColumnScroll.ScrollToTop();
        }
        RefreshActionRows();
        ApplyBarSettingsExpansion();
    }
}
