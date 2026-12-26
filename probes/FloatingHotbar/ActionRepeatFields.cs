using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public sealed class ActionRepeatFields : C.StackPanel
{
    internal C.TextBox Minimum { get; } = new() { Width = 62, MaxLength = 12, ToolTip = "Shortest wait in seconds, at least 1." };
    internal C.TextBox Maximum { get; } = new() { Width = 62, MaxLength = 12, ToolTip = "Longest wait in seconds, up to 600." };

    private C.StackPanel? assistOptions;
    internal string? AssistLeader { get; private set; }
    internal string[]? AssistCharacters { get; private set; }
    internal event Action? AssistSettingsChanged;

    internal C.CheckBox AllowRepeat { get; } = new() { Content = "Allow repeat on long press" };
    internal C.StackPanel Timing { get; } = new() { Margin = new(8,10,0,0), Visibility = W.Visibility.Collapsed };
    internal event Action<bool>? AllowRepeatChanged;

    public ActionRepeatFields()
    {
        var divider = new C.Border { BorderThickness = new(0,1,0,0), Padding = new(0,11,0,0),
            Margin = new(0,12,0,0), Child = AllowRepeat };
        divider.SetResourceReference(C.Border.BorderBrushProperty, "Line");
        AllowRepeat.SetResourceReference(StyleProperty, "FloatingToggle");
        W.Automation.AutomationProperties.SetName(AllowRepeat, (string)AllowRepeat.Content);
        AllowRepeat.Checked += (_, _) => Toggle(true);
        AllowRepeat.Unchecked += (_, _) => Toggle(false);
        Children.Add(divider);
        Children.Add(Timing);
        SetAutomationNames("Minimum repeat seconds", "Maximum repeat seconds");
        var range = new C.WrapPanel();
        Minimum.Width = Maximum.Width = 49;
        range.Children.Add(new C.TextBlock { Text = "Repeat every", Margin = new(0,0,6,0), VerticalAlignment = W.VerticalAlignment.Center });
        range.Children.Add(Minimum);
        range.Children.Add(new C.TextBlock { Text = "to", Margin = new(6,0,6,0), VerticalAlignment = W.VerticalAlignment.Center });
        range.Children.Add(Maximum);
        range.Children.Add(new C.TextBlock { Text = "seconds", Margin = new(6,0,0,0), VerticalAlignment = W.VerticalAlignment.Center });
        Timing.Children.Add(range);
        var hint = new C.TextBlock
        {
            Text = "Each repeat waits a random time in this range. Click again to stop.",
            FontSize = 12, Margin = new(0,5,0,0), TextWrapping = W.TextWrapping.Wrap
        };
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        Timing.Children.Add(hint);
        Load(null);
    }

    private void Toggle(bool enabled)
    {
        Timing.Visibility = enabled ? W.Visibility.Visible : W.Visibility.Collapsed;
        AllowRepeatChanged?.Invoke(enabled);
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
    internal void SetAssistSettings(StandaloneButton? button, CharacterProfile[] characters)
    {
        if (assistOptions != null) Children.Remove(assistOptions);
        assistOptions = null;
        AssistLeader = button?.RepeatAssistLeader;
        AssistCharacters = button?.RepeatAssistCharacters;
        if (button is null || button.Preset != GroupCommand.Assist) return;

        var panel = new C.StackPanel { Margin = new(0,12,0,0) };
        assistOptions = panel;
        Children.Add(panel);
        var names = characters.Concat(button.Characters).Select(c => c.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
        const string leaderLabel = "Repeat Assist leader";
        panel.Children.Add(ActionEditor.Heading(leaderLabel));
        var leader = new C.ComboBox
        {
            ItemsSource = names.Prepend("Character you’re playing").ToArray(),
            SelectedIndex = Array.FindIndex(names, name => name.Equals(AssistLeader, StringComparison.OrdinalIgnoreCase)) + 1,
            MinHeight = 32, Margin = new(0,0,0,12)
        };
        W.Automation.AutomationProperties.SetName(leader, leaderLabel);
        panel.Children.Add(leader);
        panel.Children.Add(ActionEditor.Heading("Repeat Assist for"));
        var all = new C.CheckBox { Content = "All current and future members", IsChecked = AssistCharacters is null };
        W.Automation.AutomationProperties.SetName(all, "Repeat Assist for all current and future members");
        panel.Children.Add(all);
        var choices = new C.WrapPanel { Margin = new(0,3,0,0) };
        panel.Children.Add(choices);
        var hint = new C.TextBlock { FontSize = 12, Margin = new(0,5,0,0), TextWrapping = W.TextWrapping.Wrap };
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        panel.Children.Add(hint);
        var members = new List<(string Name, C.CheckBox Box)>();
        void RefreshRecipients()
        {
            // Keep a leader's saved recipient choice for when a different character leads.
            foreach (var (name, member) in members)
                member.Visibility = name.Equals(AssistLeader, StringComparison.OrdinalIgnoreCase) ? W.Visibility.Collapsed : W.Visibility.Visible;
            hint.Text = AssistCharacters != null && !members.Any(m => m.Box.Visibility == W.Visibility.Visible && m.Box.IsChecked == true)
                ? "Manual Assist only. Select another character to allow repeats."
                : "A repeat keeps its starting leader. A single click assists the character you’re playing. Background repeat keys don’t switch your selection.";
        }
        foreach (var name in names)
        {
            var member = new C.CheckBox { Content = name, IsChecked = button.ReceivesRepeatedAssist(name), Margin = new(0,5,16,0) };
            W.Automation.AutomationProperties.SetName(member, "Repeat Assist for " + name);
            members.Add((name, member));
            choices.Children.Add(member);
            member.Click += (_, _) =>
            {
                all.IsChecked = false;
                AssistCharacters = members.Where(m => m.Box.IsChecked == true).Select(m => m.Name).ToArray();
                RefreshRecipients();
                AssistSettingsChanged?.Invoke();
            };
        }
        all.Click += (_, _) =>
        {
            foreach (var member in members) member.Box.IsChecked = all.IsChecked;
            AssistCharacters = all.IsChecked == true ? null : [];
            RefreshRecipients();
            AssistSettingsChanged?.Invoke();
        };
        leader.SelectionChanged += (_, _) =>
        {
            if (leader.SelectedIndex < 0) return;
            AssistLeader = leader.SelectedIndex == 0 ? null : names[leader.SelectedIndex - 1];
            RefreshRecipients();
            AssistSettingsChanged?.Invoke();
        };
        RefreshRecipients();
    }

    internal RepeatInterval Read() => ActionSequenceSettings.ParseRepeatInterval(Minimum.Text, Maximum.Text);
}
