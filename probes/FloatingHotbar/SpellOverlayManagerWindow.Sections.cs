using W = System.Windows;
using M = System.Windows.Media;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private bool refreshingRules;
    private int CurrentRuleIndex => selectedRule?.Index ?? -1;
    private static bool InSection(SpellWatch rule, SpellTargetKind section) => section == SpellTargetKind.Cooldown
        ? rule.TimerOnly : rule.Target == section || section != SpellTargetKind.AlternateAbility && rule.Target == SpellTargetKind.Either;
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
        if (selected is not null && expandedBarSettings.Remove(selected.Id)) ApplyBarSettingsExpansion();
    }
    private void ShowConfigure()
    {
        if (CurrentRuleIndex >= 0) ShowActionInspector();
        SpellTabs.SelectedItem = ConfigureTab;
        ConfigureScroll.ScrollToTop();
    }
    private void ShowAdd_Click(object sender, W.RoutedEventArgs e) { ShowActionInspector(); SpellTabs.SelectedItem = AddTab; SpellSearch.Focus(); }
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
