using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private readonly C.Border targetNameplate = new() { CornerRadius = new(6), BorderThickness = new(1), Margin = new(0, 0, 0, 10) };
    private readonly CharacterNameplateResources targetHealthFill = new(healthOnly: true);
    private readonly C.TextBlock targetHealthText = new() { FontSize = 13, FontWeight = W.FontWeights.SemiBold,
        Margin = new(8, 0, 0, 0), VerticalAlignment = W.VerticalAlignment.Center };
    internal Action<string, int, SpellTargetKind>? OpenSpellSettings;

    private void UpdateTargetNameplate(SpellOverlayDefinition definition, SpellOverlayState state)
    {
        var visibility = definition.ShowTargetNameplate || state.TargetDisplay == SpellTargetDisplay.Status
            ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (targetNameplate.Visibility != visibility) { targetNameplate.Visibility = visibility; measureNeeded = true; }
        bool named = state.TargetDisplay == SpellTargetDisplay.Name;
        double? hp = named && state.TargetHealthPercent is >= 0 and <= 100 ? state.TargetHealthPercent : null;
        targetHealthFill.SetValues(hp, null, null, null);
        if (target.Text != state.Target) { target.Text = state.Target; measureNeeded = true; }
        string detail = !named ? "" : hp is { } value ? $"{value:0}% HP" : "HP —";
        if (targetHealthText.Text != detail) targetHealthText.Text = detail;
        targetHealthText.Visibility = named ? W.Visibility.Visible : W.Visibility.Collapsed;

        // Preserve the full name on narrow columns and the reason for any read failure.
        string tip = named ? $"{state.Target} · {targetHealthFill.Description}\n{state.Message}".TrimEnd() : state.Message;
        if (!Equals(target.ToolTip, tip)) target.ToolTip = targetNameplate.ToolTip = tip;
    }
}
