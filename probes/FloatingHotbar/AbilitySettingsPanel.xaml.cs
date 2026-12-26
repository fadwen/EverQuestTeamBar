using W = System.Windows;
using C = System.Windows.Controls;
using static TeamBar.SpellOverlayManagerWindow;

namespace TeamBar;

// Both hosts supply the ability's real saved rule, catalog and persistence
// callback. Never use an inferred click key from a live tile as the draft.
internal partial class AbilitySettingsPanel : C.UserControl
{
    internal Action<SpellWatch, bool>? Changed;
    internal Action? Remove, Detach, ChooseAlternative, RepeatEdited;
    internal Action<string>? ReportProblem;
    internal Func<ShortcutRecorder>? Recorder;
    private ShortcutRecorder? recording;
    private SpellOverlayCatalog? spellCatalog;
    private SpellWatch? current;
    private bool loading;
    private (string?, int, SpellTargetKind)? keyChoiceRule;
    public C.Grid Tools => PreviewTools;
    internal bool InvalidRepeat => SpellRepeatError.Visibility == W.Visibility.Visible;

    public AbilitySettingsPanel()
    {
        InitializeComponent();
        PreviewView.ItemsSource = SequenceActionEditor.Views;
        AllowSpellRepeat.Click += AllowSpellRepeat_Click;
        SpellRepeatMinimum.TextChanged += SpellRepeat_Changed;
        SpellRepeatMaximum.TextChanged += SpellRepeat_Changed;
        ChooseSpellKey.Chosen += chord => { CancelRecording(); SetSpellKey(chord); };
        ChooseSpellKey.Current = () => current?.ClickKey;
        TargetChoice.ItemsSource = new[] { "NPC target", "Player target", "NPC or player", AlwaysVisibleSection };
        CasterChoice.ItemsSource = new[] { "My casts", "Anyone’s casts" };
    }

    internal void Load(SpellOverlayDefinition? column, SpellWatch? rule, System.Windows.Media.ImageSource? image, string[] places,
        SpellOverlayCatalog? catalog, AbilitySnapshot abilities, Func<SpellAlternative, SpellSearchChoice> alternative,
        bool preserveRepeatInput = false)
    {
        loading = true;
        try
        {
            spellCatalog = catalog;
            current = rule;
            // Never carry an unused choice to another spell, even when the editor moves itself.
            (string?, int, SpellTargetKind)? keyRule = rule is null ? null : (column?.Id, rule.SpellId, rule.Target);
            if (keyRule != keyChoiceRule)
            {
                ChooseSpellKey.IsOpen = false;
                AlternativeEditor.IsExpanded = false;
                keyChoiceRule = keyRule;
            }
            SelectedSpellName.Text = rule?.Name ?? "Select an action";
            SelectedSpellIcon.Source = image;
            SelectedSpellIcon.Visibility = SelectedSpellIcon.Source == null ? W.Visibility.Collapsed : W.Visibility.Visible;
            SelectedSpellHint.Text = rule is null ? "Select an action in the preview."
                : $"{ActionKind(rule.Target)} · {column?.CharacterPersona}";
            SelectedSpellSettings.Visibility = rule is null ? W.Visibility.Collapsed : W.Visibility.Visible;
            RuleEditor.IsEnabled = rule is not null;
            TargetChoice.SelectedIndex = rule?.TimerOnly == true ? 3 : (int)(rule?.Target ?? SpellTargetKind.Npc);
            TargetChoice.IsEnabled = rule is null || IsSpell(rule.Target);
            bool targetEffect = rule is { TimerOnly: false };
            CasterSettings.Visibility = targetEffect || rule?.TrackSlow != null ? W.Visibility.Visible : W.Visibility.Collapsed;
            AlternativeEditor.Visibility = targetEffect && rule!.TrackSlow == null ? W.Visibility.Visible : W.Visibility.Collapsed;
            CasterChoice.SelectedIndex = (int)(rule?.Caster ?? SpellCasterKind.Mine);
            ActiveOnly.Visibility = rule is { TimerOnly: false, HasAction: false, ManualKeyPending: false }
                ? W.Visibility.Visible : W.Visibility.Collapsed;
            ActiveOnly.IsChecked = rule?.ShowMissing == false;
            SpellUsage.Content = places.Length < 2 ? null : new ActionUsage(places, () => Detach?.Invoke());
            if (places.Length >= 2) SelectedSpellHint.Text += " · Shared behavior, local size and label visibility";
            SpellAlias.Text = rule?.Alias ?? "";
            LoadActionTracking(rule);
            LoadClickBehavior(rule, preserveRepeatInput);
            AlternativeEditor.IsEnabled = rule is not null;
            AlternativeList.ItemsSource = (rule?.Alternatives ?? []).Select(alternative).ToArray();
            int count = rule?.Alternatives?.Length ?? 0;
            AlternativeTitle.Text = count == 0 ? "Alternative spells" : $"Alternative spells ({count})";
            ShowAbilityHint(abilities);
        }
        finally { loading = false; }
    }

    internal void ShowAbilityHint(AbilitySnapshot editorAbilities)
    {
        var rule = current;
        DetectedKey.Text = "";
        AbilityHint.Text = rule?.AutoKey == true ? editorAbilities.EditorHint(rule, spellCatalog, key => DetectedKey.Text = key) : "";
        DetectedKeyBadge.Visibility = DetectedKey.Text.Length == 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        LoadSlowTimer(rule, editorAbilities);
        RuleEditor.Visibility = rule is { TimerOnly: false } || SlowTimerPanel.Visibility == System.Windows.Visibility.Visible
            ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    private void ChangeTracking(Func<SpellWatch, SpellWatch> change)
    {
        if (!loading && current is { } rule) Changed?.Invoke(change(rule), false);
    }

    private void Rule_Changed(object sender, W.RoutedEventArgs e)
    {
        if (loading || current is not { } rule || TargetChoice.SelectedIndex < 0 || CasterChoice.SelectedIndex < 0) return;
        var target = IsSpell(rule.Target) ? (SpellTargetKind)TargetChoice.SelectedIndex : rule.Target;
        if (target == SpellTargetKind.Cooldown && rule.Alternatives is { Length: > 0 })
        {
            loading = true;
            try { TargetChoice.SelectedIndex = (int)rule.Target; }
            finally { loading = false; }
            ReportProblem?.Invoke($"Remove alternative spells before switching to {AlwaysVisibleSection}.");
            return;
        }
        ChangeTracking(w => w with { Target = target, Caster = (SpellCasterKind)CasterChoice.SelectedIndex,
            ShowMissing = ActiveOnly.IsChecked != true, TrackSlow = target == SpellTargetKind.Player ? null : w.TrackSlow });
    }

    internal C.CheckBox AllowSpellRepeat => SpellRepeatFields.AllowRepeat;
    internal C.StackPanel SpellRepeatPanel => SpellRepeatFields.Timing;
    internal C.TextBox SpellRepeatMinimum => SpellRepeatFields.Minimum;
    internal C.TextBox SpellRepeatMaximum => SpellRepeatFields.Maximum;
    private void SpellRepeat_Changed(object sender, C.TextChangedEventArgs e)
    {
        if (loading || current is not { } rule) return;
        if (!rule.AllowRepeat || !(rule.HasAction || rule.ManualKeyPending)) return;
        RepeatEdited?.Invoke();
        RepeatInterval interval;
        try { interval = SpellRepeatFields.Read(); }
        catch (InvalidDataException error)
        {
            SpellRepeatError.Text = "Range not saved. " + error.Message;
            SpellRepeatError.Visibility = W.Visibility.Visible;
            return;
        }
        SpellRepeatError.Visibility = W.Visibility.Collapsed;
        if (interval == (rule.RepeatInterval ?? ActionSequenceSettings.DefaultRepeatInterval)) return;
        // Don't reformat a decimal while the user is typing.
        Changed?.Invoke(rule with { RepeatInterval = interval == ActionSequenceSettings.DefaultRepeatInterval ? null : interval }, true);
    }

    internal void CancelRecording()
    {
        if (recording?.Current?.Button == RecordSpellKey) recording.Stop();
    }
    private void RecordSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        if (loading || current is not { } rule || Recorder == null) return;
        recording = Recorder();
        recording.Start(RecordSpellKey, chord => { if (ReferenceEquals(rule, current)) SetSpellKey(chord); });
    }

    private void SendSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        if (current is { HasAction: false, ManualKeyPending: false } rule)
            SetSpellKey(rule.PausedManualKey, automatic: rule.PausedManualKey is null);
    }
    internal void NoSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        CancelRecording();
        SetSpellKey(null);
    }
    private void AutoSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        CancelRecording();
        SetSpellKey(null, automatic: true);
    }
    private void ManualSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        if (current is { ClickKey: null }) SetSpellKey(null, pending: true);
    }
    internal void SetSpellKey(string? chord, bool automatic = false, bool pending = false)
    {
        if (loading || current is not { } rule) return;
        var updated = rule with
        {
            ClickKey = chord, AutoKey = automatic, ManualKeyPending = pending,
            PausedManualKey = chord == null && !automatic && !pending
                ? rule.ClickKey ?? rule.PausedManualKey : null
        };
        if (rule == updated) return;
        ChooseSpellKey.IsOpen = false;
        Changed?.Invoke(updated, false);
    }

    private void AllowSpellRepeat_Click(object sender, W.RoutedEventArgs e) =>
        ChangeTracking(rule => rule with { AllowRepeat = AllowSpellRepeat.IsChecked == true });

    private void LoadClickBehavior(SpellWatch? rule, bool preserveRepeatInput)
    {
        CancelRecording();
        bool sends = rule is { HasAction: true } or { ManualKeyPending: true };
        bool automatic = rule?.AutoKey == true;
        SendSpellKey.IsChecked = sends;
        NoSpellKey.IsChecked = !sends;
        ShortcutSettings.Visibility = sends ? W.Visibility.Visible : W.Visibility.Collapsed;
        AutoSpellKey.IsChecked = automatic;
        ManualSpellKey.IsChecked = sends && !automatic;
        AutoSpellKey.ToolTip = rule != null && !IsSpell(rule.Target)
            ? "Use the detected shortcut. If unbound, type its EQ command and press Enter."
            : "Find the memorized spell and use its EQ shortcut.";
        AutomaticDetails.Visibility = automatic ? W.Visibility.Visible : W.Visibility.Collapsed;
        ManualDetails.Visibility = sends && !automatic ? W.Visibility.Visible : W.Visibility.Collapsed;
        RecordSpellKey.Content = rule?.ClickKey ?? "Record shortcut";
        AllowSpellRepeat.IsChecked = rule?.AllowRepeat == true;
        SpellRepeatPanel.Visibility = sends && rule!.AllowRepeat ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (!preserveRepeatInput)
        {
            SpellRepeatFields.Load(rule?.RepeatInterval);
            SpellRepeatError.Visibility = W.Visibility.Collapsed;
        }
    }


    private void Alias_Changed(object sender, C.TextChangedEventArgs e) =>
        ChangeTracking(w => w with { Alias = string.IsNullOrWhiteSpace(SpellAlias.Text) ? null : SpellAlias.Text });

    internal void ShowCompactName_Click(object sender, W.RoutedEventArgs e) =>
        ChangeTracking(w => w with { ShowCompactName = ShowCompactName.IsChecked == true });
    internal void ShowActionCooldown_Click(object sender,W.RoutedEventArgs e) =>
        ChangeTracking(w=>w with { ShowCooldown=ShowActionCooldown.IsChecked==true });
    private void LoadActionTracking(SpellWatch? rule)
    {
        bool compact = rule?.View == OverlayButtonView.Compact;
        bool showName = rule?.View == OverlayButtonView.SpellList || compact && rule!.ShowCompactName;
        ShowCompactName.Visibility = compact ? W.Visibility.Visible : W.Visibility.Collapsed;
        ShowCompactName.IsChecked = rule?.ShowCompactName ?? true;
        ShowCompactName.Content = rule is null || IsSpell(rule.Target) ? "Show spell name or alias" : "Show name or alias";
        SpellAliasPanel.Visibility = showName ? W.Visibility.Visible : W.Visibility.Collapsed;
        SharedAliasNote.Visibility = SpellUsage.Content == null ? W.Visibility.Collapsed : W.Visibility.Visible;
        LabelPreviewIcon.Visibility = SelectedSpellIcon.Visibility;
        LabelPreview.Visibility = showName || SelectedSpellIcon.Source == null ? W.Visibility.Visible : W.Visibility.Collapsed;
        LabelPreview.Text = rule?.DisplayName ?? "";
        ShowActionCooldown.IsChecked = rule?.ShowCooldown != false;
        TrackedParts.Children.Clear();
        TriggeredHint.Visibility = W.Visibility.Collapsed;
        if (rule is null || rule.TimerOnly || rule.TrackSlow != null) return;

        var plan = spellCatalog?.Resolve(rule.SpellId);
        bool alternatives = rule.Alternatives is { Length: > 0 };
        if (plan?.Error is { } error)
        {
            TriggeredHint.Text = error + ". Missing alerts are paused for this spell.";
            TriggeredHint.Visibility = W.Visibility.Visible;
            return;
        }
        if (alternatives)
        {
            TriggeredHint.Text = "All required effects of one option must be present.";
            TriggeredHint.Visibility = W.Visibility.Visible;
            return;
        }
        if (plan?.Children is not { Length: > 1 } parts) return;
        TriggeredHint.Text = "Tracked effects · Select at least one";
        TriggeredHint.Visibility = W.Visibility.Visible;
        var active = plan.SelectedEffects(rule);
        foreach (var part in parts)
        {
            bool required = active.Length == 1 && active.Contains(part);
            var check = new C.CheckBox { Content = part.Name, IsChecked = active.Contains(part),
                IsEnabled = !required, Margin = new(0,7,0,0) };
            check.Click += (_, _) =>
            {
                if (current != rule || !TrackedParts.Children.Contains(check)) return;
                var hidden = parts.Where(p => p == part ? check.IsChecked != true : !active.Contains(p))
                    .Select(p => p.SpellIds[0]).ToArray();
                ChangeTracking(w => w with { HiddenEffects = hidden.Length == 0 ? null : hidden });
            };
            TrackedParts.Children.Add(check);
        }
    }

    private bool loadingSlowTimer;
    private void LoadSlowTimer(SpellWatch? rule, AbilitySnapshot editorAbilities)
    {
        loadingSlowTimer = true;
        try
        {
            var options = SlowTimerOptions(rule, spellCatalog, editorAbilities);
            SlowTimerPanel.Visibility = options.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
            if (SlowTimerChoice.ItemsSource is not TimerOption[] previous || !previous.SequenceEqual(options))
                SlowTimerChoice.ItemsSource = options;
            SlowTimerChoice.SelectedItem = options.FirstOrDefault(o => o.Value == rule?.TrackSlow);
            SlowTimerHint.Text = rule?.TrackSlow == SlowTracking.LanguidBite
                ? "The timer starts when the bleed lands. Clicking still uses the slow."
                : "Changing the timer keeps the same shortcut.";
        }
        finally { loadingSlowTimer = false; }
    }
    private void SlowTimer_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (loadingSlowTimer || SlowTimerChoice.SelectedItem is not TimerOption option) return;
        ChangeTracking(rule => rule with { TrackSlow = option.Value });
    }

    internal Func<string, SpellSearchChoice[]>? FindAlternatives;
    private void ShowAdd_Click(object sender, W.RoutedEventArgs e)
    {
        if (ChooseAlternative != null) { ChooseAlternative(); return; }
        InlineSearch.Visibility = W.Visibility.Visible;
        AlternativeQuery.Clear();
        AlternativeQuery.Focus();
        InlineSearch.BringIntoView();
    }

    private void SearchAlternative(object sender, C.TextChangedEventArgs e)
    {
        Matches.ItemsSource = FindAlternatives?.Invoke(AlternativeQuery.Text.Trim());
        Matches.SelectedIndex = Matches.Items.Count > 0 ? 0 : -1;
    }

    private void AcceptAlternative(object sender, W.RoutedEventArgs e)
    {
        if (Matches.SelectedItem is SpellSearchChoice choice && AddAlternative(choice)) CancelAlternative(sender, e);
    }

    private void CancelAlternative(object sender, W.RoutedEventArgs e) => InlineSearch.Visibility = W.Visibility.Collapsed;
    private void RemovePreviewAction_Click(object sender, W.RoutedEventArgs e) => Remove?.Invoke();

    internal bool AddAlternative(SpellSearchChoice choice)
    {
        if (current is not { TimerOnly: false } rule) return false;
        bool Matches(int id) => id == choice.Id || spellCatalog?.SameRankFamily(id, choice.Id) == true;
        var alternatives = rule.Alternatives ?? [];
        int existing = Array.FindIndex(alternatives, a => Matches(a.SpellId));
        if (Matches(rule.SpellId) || existing >= 0)
        {
            AlternativeList.SelectedIndex = existing;
            ReportProblem?.Invoke("That spell or another rank already counts as present for " + rule.Name + ".");
            return false;
        }
        if (alternatives.Length >= SpellOverlayStore.MaxAlternatives)
        {
            ReportProblem?.Invoke($"Use up to {SpellOverlayStore.MaxAlternatives} alternatives per watched spell.");
            return false;
        }
        ChangeTracking(w => w with { Alternatives = [.. alternatives, new(choice.Id, choice.Name, choice.Icon)] });
        AlternativeEditor.IsExpanded = true;
        AlternativeList.SelectedIndex = alternatives.Length;
        return true;
    }

    internal void RemoveAlternative_Click(object sender, W.RoutedEventArgs e)
    {
        if (sender is not W.FrameworkElement { Tag: int id } || current?.Alternatives is not { } alternatives) return;
        var remaining = alternatives.Where(a => a.SpellId != id).ToArray();
        if (remaining.Length != alternatives.Length)
            ChangeTracking(w => w with { Alternatives = remaining.Length == 0 ? null : remaining });
    }
}
