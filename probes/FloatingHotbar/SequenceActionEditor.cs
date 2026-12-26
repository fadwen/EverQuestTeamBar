using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

// The dock inspector and the live pencil use the same draft. Neither owns
// standalone placement settings or the shared keyboard binding store.
internal sealed class SequenceActionEditor : ButtonSettingsEditor
{
    internal static readonly string[] Views = ["Compact", "List", "Icon"];
    private StandaloneButton original;
    private string? icon;
    private readonly ButtonSequenceEditor? sequences;
    private readonly ActionRepeatFields? repeat;
    private readonly ActionGuardFields? guard;
    private readonly ButtonCooldownFields? reuse;
    private readonly TrackedEffectFields? tracking;
    internal C.TextBox LabelField { get; }
    internal C.ComboBox? SizeChoice { get; }
    internal event Action? Changed;
    internal bool DefinitionChanged { get; private set; }

    internal void AcceptSaved(StandaloneButton saved)
    {
        original = saved;
        DefinitionChanged = false;
    }

    // A size change belongs only to this placement. Keep a link to an untouched
    // definition unchanged even when the editor has discovered new characters.
    private void MarkDefinitionChanged()
    {
        DefinitionChanged = true;
        Changed?.Invoke();
    }

    internal SequenceActionEditor(StandaloneButton draft, int placements,
        Action<C.Button, Action<string>> record, Action cancel, Action<string> error,
        Action<C.Button,string?,Action<string?>> chooseIcon, Func<EqIconArtwork?> artwork,
        Func<IReadOnlyDictionary<int,string>>? effects, OverlayButtonView? view, SetupWindow? setup = null,
        string[]? places = null, Action? detach = null, bool review = false)
    {
        original = draft;
        icon = draft.Icon;
        var top = new C.StackPanel();
        Identity = top;
        var header = new C.DockPanel();
        var kind = new C.TextBlock { Text = draft.Preset?.Title ?? "Key sequence", FontSize = 12, Margin = new(8,1,0,0) };
        kind.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        C.DockPanel.SetDock(kind, C.Dock.Right);
        header.Children.Add(kind);
        header.Children.Add(CardHeading("Appearance"));
        top.Children.Add(header);
        var label = new C.TextBlock { Text = "Button name (optional)", FontSize = 12, Margin = new(0,0,0,5) };
        label.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        top.Children.Add(label);
        var info = new C.DockPanel();
        LabelField = new C.TextBox { Text = draft.Label, MaxLength = 24, VerticalContentAlignment = W.VerticalAlignment.Center };
        W.Automation.AutomationProperties.SetName(LabelField, "Button name");
        LabelField.TextChanged += (_, _) => MarkDefinitionChanged();
        var iconButton = new C.Button { Padding = new(2), Width = 38, Height = 36, Margin = new(0,0,6,0), ToolTip = "Choose button icon" };
        W.Automation.AutomationProperties.SetName(iconButton, "Choose button icon");
        void UpdateIcon() => iconButton.Content = OverlayButtonEditor.IconPreview(icon, 28, "◇", artwork());
        iconButton.Click += (_, _) => chooseIcon(iconButton, icon, selected =>
        {
            icon = selected;
            UpdateIcon();
            MarkDefinitionChanged();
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
            var display = new C.DockPanel { Margin = new(0,10,0,0) };
            display.Children.Add(new C.TextBlock { Text = "Size in this column", Margin = new(0,0,10,0), VerticalAlignment = W.VerticalAlignment.Center });
            SizeChoice = new C.ComboBox { ItemsSource = Views, SelectedIndex = (int)current, MinHeight = 32 };
            W.Automation.AutomationProperties.SetName(SizeChoice, "Button size in this column");
            SizeChoice.SelectionChanged += (_, _) => Changed?.Invoke();
            display.Children.Add(SizeChoice);
            Display = display;
        }
        if (draft.CanRepeat)
        {
            repeat = new ActionRepeatFields();
            repeat.AllowRepeat.IsChecked = draft.AllowRepeat;
            repeat.Load(draft.RepeatInterval);
            repeat.AllowRepeatChanged += enabled =>
            {
                if (!enabled)
                {
                    try { repeat.Read(); }
                    catch (InvalidDataException) { repeat.Load(original.RepeatInterval); }
                }
                MarkDefinitionChanged();
            };
            repeat.SetAssistSettings(draft, draft.Characters);
            repeat.AssistSettingsChanged += MarkDefinitionChanged;
            repeat.Minimum.TextChanged += (_, _) => MarkDefinitionChanged();
            repeat.Maximum.TextChanged += (_, _) => MarkDefinitionChanged();
            Repeat = repeat;
        }
        if (draft.Preset is { } preset)
        {
            var details = new GroupActionDetails();
            details.Load(preset, setup);
            Behavior = details;
            return;
        }

        sequences = new ButtonSequenceEditor();
        Behavior = sequences;
        sequences.RecordKey += record;
        sequences.CancelRecording += cancel;
        sequences.ReportError += error;
        sequences.LoadButton(draft.AsTeam(), draft.Id, draft.Rules, draft.RestoreHotbarPages);
        void RefreshConflicts()
        {
            var conflicts = Routing.Conflicts((draft with { Rules = sequences.Capture() }).AsTeam());
            sequences.SetConflicts(conflicts);
            error(string.Join("\n", conflicts.Select(c => c.Message)));
        }
        sequences.Changed += () => { RefreshConflicts(); MarkDefinitionChanged(); };
        RefreshConflicts();
        guard = new ActionGuardFields();
        guard.Requirement.SelectedIndex = (int)draft.TargetRequirement;
        guard.Stop.IsChecked = draft.StopOnTargetChange;
        guard.Requirement.SelectionChanged += (_, _) => MarkDefinitionChanged();
        guard.Stop.Click += (_, _) => MarkDefinitionChanged();
        Guard = guard;
        reuse = new ButtonCooldownFields();
        reuse.Load(draft.Cooldown, _ => MarkDefinitionChanged(), review);
        Cooldown = reuse;
        if (effects != null)
        {
            tracking = new TrackedEffectFields();
            tracking.Load(draft.TrackedEffect, effects, _ => MarkDefinitionChanged());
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
            if (rules.Length == 0) throw new InvalidDataException("Click + to add a key, text, group target or hotbar action.");
            if (rules.Any(r => r.PauseAfterMilliseconds < 0))
                throw new InvalidDataException("Enter a pause between 0 and 600 seconds for each step.");
            edited = edited with
            {
                Cooldown = reuse!.Selection,
                TrackedEffect = tracking == null ? original.TrackedEffect : tracking.Selection,
                Rules = rules, TargetRequirement = (TargetRequirement)guard!.Requirement.SelectedIndex,
                StopOnTargetChange = guard.Stop.IsChecked == true,
                RestoreHotbarPages = sequences.RestoreHotbarPages
            };
        }
        if (repeat != null)
        {
            var interval = repeat.Read();
            edited = edited with
            {
                AllowRepeat = repeat.AllowRepeat.IsChecked == true,
                RepeatAssistCharacters = repeat.AssistCharacters,
                RepeatAssistLeader = repeat.AssistLeader,
                RepeatInterval = original.RepeatInterval is null && interval == ActionSequenceSettings.DefaultRepeatInterval ? null : interval
            };
        }
        StandaloneButtons.Validate(edited);
        return edited;
    }
}
