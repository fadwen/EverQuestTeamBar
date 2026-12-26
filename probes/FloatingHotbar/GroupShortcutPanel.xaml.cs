using System.Windows.Automation;
using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class GroupShortcutPanel : C.UserControl
{
    public GroupShortcutPanel() => InitializeComponent();

    internal C.Button? RecordTrigger { get; set; }

    // Invite has nothing to refresh, so its first useful control is the trigger.
    internal C.Button? FirstControl => RefreshBindings.Visibility == W.Visibility.Visible ? RefreshBindings : RecordTrigger;

    internal void Configure(GroupCommand command, W.RoutedEventHandler refresh)
    {
        AutomationProperties.SetName(this, command.Title);
        AutomationProperties.SetName(Detections, command.Name + " hotbuttons by character");
        AutomationProperties.SetName(RefreshBindings, "Refresh " + command.Name + " bindings");
        RefreshBindings.Click += refresh;
        Instructions.Header = "How to set up " + command.Name;
        Example.Text = command.SocialExample;
        if (command == GroupCommand.Invite)
        {
            // Invites are typed and accepted with a standard EQ key. There are no hotbuttons to detect or override.
            RefreshBindings.Visibility = DetectionGrid.Visibility = Overrides.Visibility = W.Visibility.Collapsed;
            Description.Text = "The character you’re playing invites your other connected characters. " + command.DeliveryHint;
            InstructionsText.Text = "Enable Spell Bar Data and Screen Detection. Close EQ chat on every character, then use the shortcut from the character who should invite. For example, Team Bar types:";
            InstructionsNote.Text = "Characters with a target press Escape once or twice to clear it, which can also close an open EQ window. " +
                "They accept about a second after their invite with their saved Invite/Follow key, which is Ctrl+I unless you changed it in EQ, and press it again if they haven’t joined. " +
                "If that key is cleared or shared with another action, Team Bar types /invite instead. Only a group’s leader can invite.";
            return;
        }
        Description.Text = $"Connected group members in your zone {command.Name.ToLowerInvariant()} the character you’re playing. " + command.DeliveryHint;
        InstructionsText.Text = "Enable Spell Bar Data and keep F2–F6 assigned to group members in EQ. " +
            $"For a hotbutton, put {command.Slash} on its own line in an EQ social, place it on a hotbar and assign a unique key. " +
            (command == GroupCommand.Assist ? "This example also starts an attack and a discipline." : "A single line is enough.");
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
