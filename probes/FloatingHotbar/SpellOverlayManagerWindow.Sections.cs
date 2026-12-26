using W = System.Windows;
using M = System.Windows.Media;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private bool refreshingRules;
    private int CurrentRuleIndex => selectedRule?.Index ?? -1;
    private static bool InSection(SpellWatch rule, SpellTargetKind section) => section == SpellTargetKind.Cooldown
        ? rule.TimerOnly : rule.Target == section || IsSpell(section) && rule.Target == SpellTargetKind.Either;
    private void SelectRule(int index, string? section = null)
    {
        var choices = watchChoices.Where(c => c.Index == index).ToArray();
        SelectChoice(choices.FirstOrDefault(c => c.Section == section) ?? choices.FirstOrDefault());
    }
    private bool CurrentChoice(SpellWatchChoice? choice) => selected is not null && choice is not null
        && choice.Index >= 0 && choice.Index < selected.Spells.Length && ReferenceEquals(selected.Spells[choice.Index], choice.Rule);
    private void ShowActionInspector()
    {
        CloseColumnTools();
        if (selected is null || columnView == ColumnView.Actions) return;
        columnView = ColumnView.Actions;
        ApplyBarSettingsExpansion();
    }
    private void ShowConfigure()
    {
        if (CurrentRuleIndex >= 0) ShowActionInspector();
        CloseAbilityPicker();
        AbilityPanel.ConfigureScroll.ScrollToTop();
        if (CurrentRuleIndex >= 0) RevealSelectedAction();
    }
    private void RevealSelectedAction()
    {
        // Fit to width can still scroll vertically. Wait for the inspector
        // to take its space before revealing the selected action.
        Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (!closed && ActionInspector != null) DockLink.ActionTarget?.BringIntoView();
        }));
    }
    private void ShowAbilityPicker(bool alternative = false)
    {
        ShowActionInspector();
        SetAlternativeMode(alternative);
        AddTab.Visibility = W.Visibility.Visible;
        SpellTabs.SelectedItem = AddTab;
        AddScroll.ScrollToTop();
        SpellSearch.Focus();
    }
    private void SpellTabs_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!initialized || !ReferenceEquals(e.OriginalSource, SpellTabs) || !AddTab.IsSelected) return;
        ConfigureTab.Visibility = DockTab.Visibility = W.Visibility.Collapsed;
        if (!choosingAlternative) _ = RefreshEditorCatalog();
    }
    private void SetAlternativeMode(bool alternative)
    {
        if (choosingAlternative == alternative) return;
        choosingAlternative = alternative;
        AddTab.Header = alternative ? "Alternative spell" : "Spells, AAs & items";
        SpellSourceChoice.Visibility = NewActionOptions.Visibility = AddTargetChoice.Visibility = AddAbilityButton.Visibility =
            alternative ? W.Visibility.Collapsed : W.Visibility.Visible;
        AddAlternativeButton.Visibility = AlternativeTarget.Visibility = alternative ? W.Visibility.Visible : W.Visibility.Collapsed;
        SpellSearch.Clear();
        RefreshSearchResults();
    }
    private void CloseAbilityPicker()
    {
        ConfigureTab.Visibility = W.Visibility.Visible;
        SpellTabs.SelectedItem = ConfigureTab;
        // A hidden header strip alone still lets Ctrl+Tab leave the selected action.
        AddTab.Visibility = DockTab.Visibility = W.Visibility.Collapsed;
        SetAlternativeMode(false);
    }
    private void CancelAbility_Click(object sender, W.RoutedEventArgs e)
    {
        ResetTrackingChoice();
        if (CurrentRuleIndex < 0 && selected is not null) SelectPreviewColumn(selected.Id);
        else ShowConfigure();
    }
    private DropLine? dropLine;
    private long lastDragScroll;
    private void ClearDropLine()
    {
        if (dropLine is null) return;
        System.Windows.Documents.AdornerLayer.GetAdornerLayer(dropLine.AdornedElement)?.Remove(dropLine); dropLine = null;
    }
    private sealed class DropLine(W.UIElement element, bool after, M.Brush brush, bool vertical = false) : System.Windows.Documents.Adorner(element)
    {
        protected override void OnRender(M.DrawingContext context)
        {
            IsHitTestVisible = false;
            if (vertical)
            {
                double x = after ? AdornedElement.RenderSize.Width - 1 : 1;
                context.DrawLine(new(brush, 3), new(x, 0), new(x, AdornedElement.RenderSize.Height));
                return;
            }
            double y = after ? AdornedElement.RenderSize.Height - 1 : 1;
            context.DrawLine(new(brush, 2), new(0, y), new(AdornedElement.RenderSize.Width, y));
        }
    }
}
