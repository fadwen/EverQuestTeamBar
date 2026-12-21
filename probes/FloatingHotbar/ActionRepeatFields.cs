using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public sealed class ActionRepeatFields : C.StackPanel
{
    internal C.TextBox Minimum { get; } = new() { Width = 62, MaxLength = 12, ToolTip = "Shortest wait in seconds, at least 1." };
    internal C.TextBox Maximum { get; } = new() { Width = 62, MaxLength = 12, ToolTip = "Longest wait in seconds, up to 600." };

    private C.StackPanel? assistRecipients;
    internal string[]? AssistCharacters { get; private set; }
    internal event Action? RecipientsChanged;

    public ActionRepeatFields()
    {
        Margin = new(0,12,0,0);
        Children.Add(ActionEditor.Heading("Repeat on long press"));
        SetAutomationNames("Minimum repeat seconds", "Maximum repeat seconds");
        var range = new C.StackPanel { Orientation = C.Orientation.Horizontal };
        range.Children.Add(Minimum);
        range.Children.Add(new C.TextBlock { Text = "to", Margin = new(6,0,6,0), VerticalAlignment = W.VerticalAlignment.Center });
        range.Children.Add(Maximum);
        range.Children.Add(new C.TextBlock { Text = "seconds", Margin = new(6,0,0,0), VerticalAlignment = W.VerticalAlignment.Center });
        Children.Add(range);
        var hint = new C.TextBlock
        {
            Text = "Hold to repeat with a random wait in this range. Click again to stop.",
            FontSize = 12, Margin = new(0,5,0,0), TextWrapping = W.TextWrapping.Wrap
        };
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        Children.Add(hint);
        Load(null);
    }

    internal void SetAutomationNames(string minimum, string maximum)
    {
        W.Automation.AutomationProperties.SetName(Minimum, minimum);
        W.Automation.AutomationProperties.SetName(Maximum, maximum);
    }

    internal void Load(RepeatInterval? interval)
    {
        var value = interval ?? ActionSequenceSettings.DefaultRepeatInterval;
        Minimum.Text = ActionSequenceSettings.FormatPauseSeconds(value.MinimumMilliseconds);
        Maximum.Text = ActionSequenceSettings.FormatPauseSeconds(value.MaximumMilliseconds);
    }

    // The same editor is used from Action Buttons, the dock inspector and the pencil.
    // Use the saved roster too, so editing while someone is offline retains their choice.
    internal void SetAssistRecipients(StandaloneButton? button, CharacterProfile[] characters)
    {
        if (assistRecipients != null) Children.Remove(assistRecipients);
        assistRecipients = null;
        AssistCharacters = button?.RepeatAssistCharacters;
        if (button is null || button.Preset != GroupCommand.Assist) return;

        var panel = new C.StackPanel { Margin = new(0,12,0,0) };
        assistRecipients = panel;
        Children.Add(panel);
        panel.Children.Add(ActionEditor.Heading("Repeat Assist for"));
        var all = new C.CheckBox { Content = "All current and future members", IsChecked = AssistCharacters is null };
        W.Automation.AutomationProperties.SetName(all, "Repeat Assist for all current and future members");
        panel.Children.Add(all);
        var choices = new C.WrapPanel { Margin = new(0,3,0,0) };
        panel.Children.Add(choices);
        var hint = new C.TextBlock { FontSize = 12, Margin = new(0,5,0,0), TextWrapping = W.TextWrapping.Wrap };
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        panel.Children.Add(hint);
        void Explain() => hint.Text = AssistCharacters is { Length: 0 }
            ? "Manual Assist only. Select a character to allow repeats."
            : "Repeats keep the starting leader and skip anyone already on that target. Manual Assist includes the whole group.";
        Explain();

        var members = new List<(string Name, C.CheckBox Box)>();
        foreach (var name in characters.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            var member = new C.CheckBox { Content = name, IsChecked = button.ReceivesRepeatedAssist(name), Margin = new(0,5,16,0) };
            W.Automation.AutomationProperties.SetName(member, "Repeat Assist for " + name);
            members.Add((name, member));
            choices.Children.Add(member);
            member.Click += (_, _) =>
            {
                all.IsChecked = false;
                AssistCharacters = members.Where(m => m.Box.IsChecked == true).Select(m => m.Name).ToArray();
                Explain();
                RecipientsChanged?.Invoke();
            };
        }
        all.Click += (_, _) =>
        {
            foreach (var member in members) member.Box.IsChecked = all.IsChecked;
            AssistCharacters = all.IsChecked == true ? null : [];
            Explain();
            RecipientsChanged?.Invoke();
        };
    }

    internal RepeatInterval Read() => ActionSequenceSettings.ParseRepeatInterval(Minimum.Text, Maximum.Text);
}
