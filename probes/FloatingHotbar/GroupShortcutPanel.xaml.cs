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
        Description.Text = $"Connected group members in your zone {command.Name.ToLowerInvariant()} the character you’re playing. " + command.DeliveryHint;
        Instructions.Header = "How to set up " + command.Name;
        InstructionsText.Text = "Enable Spell Bar Data and keep F2–F6 assigned to group members in EQ. " +
            $"For a hotbutton, put {command.Slash} on its own line in an EQ social, place it on a hotbar and assign a unique key. " +
            (command == GroupCommand.Assist ? "This example also starts an attack and a discipline." : "A single line is enough.");
        Example.Text = command.SocialExample;
        InstructionsNote.Text = $"Team Bar prefers a single-line {command.Slash} social. Pressing the hotkey runs every line. " +
            $"Without a hotkey, Team Bar types only {command.Slash} and presses Enter. Typing requires Screen Detection and closed chat with no draft.\n\n" +
            "To switch pages automatically, bind both the destination and return pages in EQ. Bars can share page keys. Resolve conflicting bindings or set a manual override.";
    }

    internal void ShowStatus(string message)
    {
        CommandStatus.Text = message;
        CommandStatus.Visibility = message.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
    }
}
