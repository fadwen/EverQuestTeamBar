using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

// The dock inspector and the live pencil use the same draft. Neither owns
// standalone placement settings or the shared keyboard binding store.
internal sealed class SequenceActionEditor : ActionEditor
{
    internal static readonly string[] Views = ["Compact", "List", "Icon"];
    private readonly StandaloneButton original;
    private string? icon;
    private readonly ButtonSequenceEditor? sequences;
    private readonly ActionRepeatFields? repeat;
    private readonly ActionGuardFields? guard;
    private readonly TrackedEffectFields? tracking;
    internal C.TextBox LabelField { get; }
    internal C.ComboBox? SizeChoice { get; }
    internal event Action? Changed;

    internal SequenceActionEditor(StandaloneButton draft, int placements,
        Action<C.Button, Action<string>> record, Action cancel, Action<string> error,
        Action<C.Button,string?,Action<string?>> chooseIcon, Func<EqIconArtwork?> artwork,
        Func<IReadOnlyDictionary<int,string>>? effects, OverlayButtonView? view, SetupWindow? setup = null,
        string[]? places = null, Action? detach = null)
    {
        original = draft;
        icon = draft.Icon;
        var top = new C.StackPanel();
        Identity = top;
        top.Children.Add(Heading(draft.Preset?.Title ?? "Key sequence"));
        var label = new C.TextBlock { Text = "Button name (optional)", FontSize = 12, Margin = new(0,0,0,5) };
        label.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        top.Children.Add(label);
        var info = new C.DockPanel();
        LabelField = new C.TextBox { Text = draft.Label, MaxLength = 24, VerticalContentAlignment = W.VerticalAlignment.Center };
        W.Automation.AutomationProperties.SetName(LabelField, "Button name");
        LabelField.TextChanged += (_, _) => Changed?.Invoke();
        var iconButton = new C.Button { Padding = new(2), Width = 38, Height = 36, Margin = new(0,0,6,0), ToolTip = "Choose button icon" };
        W.Automation.AutomationProperties.SetName(iconButton, "Choose button icon");
        void UpdateIcon() => iconButton.Content = OverlayButtonEditor.IconPreview(icon, 28, "◇", artwork());
        iconButton.Click += (_, _) => chooseIcon(iconButton, icon, selected =>
        {
            icon = selected;
            UpdateIcon();
            Changed?.Invoke();
        });
        UpdateIcon();
        info.Children.Add(iconButton);
        info.Children.Add(LabelField);
        top.Children.Add(info);
        if (places is { Length: > 1 } && detach != null)
            top.Children.Add(new ActionUsage(places, detach));
        else if (placements > 1)
        {
            var hint = new C.TextBlock { Text = $"Shared across {placements} placements", Margin = new(0,7,0,0), FontSize = 12 };
            hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
            top.Children.Add(hint);
        }
        if (view is { } current)
        {
            var display = new C.StackPanel { Margin = new(0,14,0,0) };
            display.Children.Add(Heading("Display in this location"));
            SizeChoice = new C.ComboBox { ItemsSource = Views, SelectedIndex = (int)current, MinHeight = 32 };
            W.Automation.AutomationProperties.SetName(SizeChoice, "Button size in this column");
            SizeChoice.SelectionChanged += (_, _) => Changed?.Invoke();
            display.Children.Add(SizeChoice);
            Display = display;
        }
        if (draft.CanRepeat)
        {
            repeat = new ActionRepeatFields();
            repeat.Load(draft.RepeatInterval);
            repeat.SetAssistRecipients(draft, draft.Characters);
            repeat.RecipientsChanged += () => Changed?.Invoke();
            repeat.Minimum.TextChanged += (_, _) => Changed?.Invoke();
            repeat.Maximum.TextChanged += (_, _) => Changed?.Invoke();
            Repeat = repeat;
        }
        if (draft.Preset is { } preset)
        {
            var details = new GroupActionDetails();
            details.Load(preset, setup);
            Behavior = details;
            return;
        }

        sequences = new ButtonSequenceEditor { Margin = new(0,12,0,0) };
        Behavior = sequences;
        sequences.RecordKey += record;
        sequences.CancelRecording += cancel;
        sequences.ReportError += error;
        sequences.LoadButton(draft.AsTeam(), draft.Id, draft.Rules);
        void RefreshConflicts()
        {
            var conflicts = Routing.Conflicts((draft with { Rules = sequences.Capture() }).AsTeam());
            sequences.SetConflicts(conflicts);
            error(string.Join("\n", conflicts.Select(c => c.Message)));
        }
        sequences.Changed += () => { RefreshConflicts(); Changed?.Invoke(); };
        RefreshConflicts();
        guard = new ActionGuardFields();
        guard.Requirement.SelectedIndex = (int)draft.TargetRequirement;
        guard.Stop.IsChecked = draft.StopOnTargetChange;
        guard.Requirement.SelectionChanged += (_, _) => Changed?.Invoke();
        guard.Stop.Click += (_, _) => Changed?.Invoke();
        Guard = guard;
        if (effects != null)
        {
            tracking = new TrackedEffectFields();
            tracking.Load(draft.TrackedEffect, effects, _ => Changed?.Invoke());
            Tracking = tracking;
        }
    }

    internal OverlayButtonView? ViewChange(OverlayButtonView? previous) =>
        SizeChoice is { SelectedIndex: >= 0 } size && (OverlayButtonView)size.SelectedIndex != previous
            ? (OverlayButtonView)size.SelectedIndex : null;

    internal StandaloneButton Capture()
    {
        var edited = original with { Label = LabelField.Text.Trim(), Icon = icon };
        if (sequences != null)
        {
            var rules = sequences.Capture();
            if (rules.Length == 0) throw new InvalidDataException("Click + to record a key or target a group member.");
            if (rules.Any(r => r.PauseAfterMilliseconds < 0))
                throw new InvalidDataException("Enter a pause between 0 and 600 seconds for each key.");
            edited = edited with
            {
                TrackedEffect = tracking == null ? original.TrackedEffect : tracking.Selection,
                Rules = rules, TargetRequirement = (TargetRequirement)guard!.Requirement.SelectedIndex,
                StopOnTargetChange = guard.Stop.IsChecked == true
            };
        }
        if (repeat != null)
        {
            var interval = repeat.Read();
            edited = edited with
            {
                RepeatAssistCharacters = repeat.AssistCharacters,
                RepeatInterval = original.RepeatInterval is null && interval == ActionSequenceSettings.DefaultRepeatInterval ? null : interval
            };
        }
        StandaloneButtons.Validate(edited);
        return edited;
    }
}
