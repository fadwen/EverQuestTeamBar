using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private readonly C.Border nameplate = new() { CornerRadius = new(6), BorderThickness = new(1) };
    private readonly CharacterNameplateResources nameplateResources = new();
    private readonly C.Border classBadge = new() { CornerRadius = new(10), BorderThickness = new(1), Padding = new(8, 2, 8, 2),
        Margin = new(8, 0, 0, 0), VerticalAlignment = W.VerticalAlignment.Center };
    private readonly C.TextBlock classBadgeText = new() { FontSize = 11, FontWeight = W.FontWeights.Bold,
        VerticalAlignment = W.VerticalAlignment.Center, TextAlignment = W.TextAlignment.Center };
    private void InitializeNameplate()
    {
        classBadge.Child = classBadgeText;
        nameplate.Child = NameplateContent(nameplateResources, heading, classBadge);
        targetNameplate.Child = NameplateContent(targetHealthFill, target, targetHealthText);
        InitializeCharacterFocus();
        UpdateNameplateTheme();
    }
    internal static C.Grid NameplateContent(CharacterNameplateResources fill, C.TextBlock name, W.FrameworkElement detail)
    {
        var row = new C.Grid { Margin = new(10, 7, 10, 7) };
        row.ColumnDefinitions.Add(new() { Width = new(1, W.GridUnitType.Star) });
        row.ColumnDefinitions.Add(new() { Width = W.GridLength.Auto });
        name.FontSize = 16; name.FontWeight = W.FontWeights.SemiBold;
        name.VerticalAlignment = W.VerticalAlignment.Center; name.TextTrimming = W.TextTrimming.CharacterEllipsis;
        row.Children.Add(name); C.Grid.SetColumn(detail, 1); row.Children.Add(detail);
        var plate = new C.Grid();
        plate.Children.Add(fill); plate.Children.Add(row);
        return plate;
    }
    private void UpdateNameplateTheme()
    {
        nameplate.Background = Brush(theme.Button); nameplate.BorderBrush = Brush(theme.ButtonBorder);
        targetNameplate.Background = nameplate.Background; targetNameplate.BorderBrush = nameplate.BorderBrush;
        nameplateResources.SetTheme(theme); targetHealthFill.SetTheme(theme);
        target.Foreground = targetHealthText.Foreground = Brush(theme.Text);
        heading.Foreground = Brush(theme.Text); classBadgeText.Foreground = Brush(theme.Accent);
        UpdateCharacterFocusAppearance();
    }
    private void UpdateNameplate(SpellOverlayDefinition definition, SpellOverlayState state)
    {
        string? characterClass = state.CharacterClass ?? definition.PersonaClass;
        string badge = SpellColumnLayout.ClassBadge(characterClass);
        if (heading.Text != definition.Character || classBadgeText.Text != badge) measureNeeded = true;
        heading.Text = definition.Character;
        // Only the live class decides whether to draw mana. A saved persona is
        // useful for the badge while disconnected, but is not a resource reading.
        nameplateResources.Visibility = definition.ShowNameplateResources ? W.Visibility.Visible : W.Visibility.Collapsed;
        nameplateResources.SetValues(state.CharacterHealthPercent, state.CharacterManaPercent,
            state.CharacterEndurancePercent, state.CharacterClass);
        string resourceHint = definition.ShowNameplateResources ? nameplateResources.Description : "";
        heading.ToolTip = definition.ShowNameplateResources ? definition.Character + "\n" + resourceHint : definition.Character;
        nameplate.ToolTip = heading.ToolTip;
        if (classBadgeText.Text != badge)
        {
            classBadgeText.Text = badge;
            classBadgeText.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            classBadge.Width = 2 * (classBadgeText.DesiredSize.Width + classBadge.Padding.Left + classBadge.Padding.Right
                + classBadge.BorderThickness.Left + classBadge.BorderThickness.Right);
        }
        characterBadgeClassName = characterClass ?? "Class unavailable";
        UpdateCharacterFocusAppearance();
        W.Automation.AutomationProperties.SetName(nameplate, definition.Character + " · " + (characterClass ?? "Class unavailable"));
        W.Automation.AutomationProperties.SetHelpText(nameplate, resourceHint);
        W.Automation.AutomationProperties.SetName(classBadge, characterClass ?? "Class unavailable");
    }
}
