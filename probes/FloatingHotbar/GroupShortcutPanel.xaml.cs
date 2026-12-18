using System.Windows.Automation;
using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class GroupShortcutPanel : C.UserControl
{
    public GroupShortcutPanel() => InitializeComponent();

    internal void Configure(GroupCommand command, W.RoutedEventHandler refresh)
    {
        AutomationProperties.SetName(this, command.Title);
        AutomationProperties.SetName(Detections, command.Name + " hotbuttons by character");
        AutomationProperties.SetName(RefreshBindings, "Refresh " + command.Name + " bindings");
        RefreshBindings.Click += refresh;
        Description.Text = $"Connected group members in the same zone {command.Name.ToLowerInvariant()} the active character.";
        Instructions.Header = "How to set up " + command.Name;
        InstructionsText.Text = $"Put {command.Slash} on its own line in an EQ social and bind a unique key to its hotbutton. " +
            $"Keep that hotbar page active. Team Bar prefers a plain {command.Slash} button. EQ runs every line of a multi-line social. " +
            "Enable spell bar data and use F2–F6 for party targeting.";
    }

    internal void ShowStatus(string message)
    {
        CommandStatus.Text = message;
        CommandStatus.Visibility = message.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
    }
}
