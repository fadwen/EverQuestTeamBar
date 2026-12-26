using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public sealed class ActionGuardFields : C.StackPanel
{
    internal C.ComboBox Requirement { get; } = new()
    {
        ItemsSource = new[] { "Any target", "Players and player pets", "NPCs (excluding player pets)" },
        SelectedIndex = 0,
        ToolTip = "Target filters require Enable Spell Bar Data. NPCs can be friendly."
    };
    internal C.StackPanel StopOptions { get; } = new() { Visibility = W.Visibility.Collapsed };
    internal C.CheckBox Stop { get; } = new()
    {
        Content = "Stop when target changes or dies", Margin = new(0,8,0,0),
        ToolTip = "Cancel remaining keypresses for this recipient when their target changes, disappears or dies. A spell already casting continues."
    };

    public ActionGuardFields()
    {
        Children.Add(ActionEditor.CardHeading("Target & timers"));
        Children.Add(ActionEditor.Heading("Send only when"));
        W.Automation.AutomationProperties.SetName(Requirement, "Target requirement");
        W.Automation.AutomationProperties.SetName(StopOptions, "Target stop options");
        W.Automation.AutomationProperties.SetName(Stop, (string)Stop.Content);
        Stop.SetResourceReference(W.FrameworkElement.StyleProperty, "FloatingToggle");
        Children.Add(Requirement);
        Children.Add(StopOptions);
        StopOptions.Children.Add(Stop);
        var hint = new C.TextBlock
        {
            Text = "Each recipient uses their own target. With stop off, repeat waits for the next matching target.",
            FontSize = 12, Margin = new(0,5,0,0), TextWrapping = W.TextWrapping.Wrap
        };
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        StopOptions.Children.Add(hint);
        Requirement.SelectionChanged += (_, _) =>
            StopOptions.Visibility = Requirement.SelectedIndex > 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
    }
}
