using C = System.Windows.Controls;
using System.Collections.ObjectModel;

namespace TeamBar;

public partial class ButtonSequenceEditor : C.UserControl
{
    internal event Action? Changed;
    internal event Action<C.Button, Action<string>>? RecordKey;
    internal event Action? CancelRecording;
    internal event Action<string>? ReportError;
    private TeamDefinition team = null!;
    private string buttonId = "";
    internal readonly ObservableCollection<RuleRow> rows = [];
    internal readonly List<RecipientChoice> choices = [];

    private static readonly TargetSelector AllTarget = new() { Audience = TeamAudience.AllCharacters };
    private static readonly RecipientChoice AllChoice = new(TeamEditing.SelectorKey(AllTarget), "All characters",
        "Default for every connected character", AllTarget);

    public ButtonSequenceEditor()
    {
        InitializeComponent();
        SkipActive.Click += (_, _) => Changed?.Invoke();
        RestorePages.Click += (_, _) => Changed?.Invoke();
        rows.CollectionChanged += (_, _) => UpdateRestoreOption();
    }

    internal bool RestoreHotbarPages => RestorePages.IsChecked == true;

    private void UpdateRestoreOption()
    {
        bool hasSwitch = rows.Any(r => HotbarPageStep.Parse(r.Chord) != null);
        RestorePages.Visibility = hasSwitch ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (!hasSwitch) RestorePages.IsChecked = false;
    }

    internal void ClearButton()
    {
        CancelRecording?.Invoke();
        sequenceButtonId = null;
        AllEditor.Content = null;
        SkipActive.Visibility = System.Windows.Visibility.Collapsed;
        SkipActive.IsChecked = false;
        pendingRecipients.Clear();
        rows.Clear();
        choices.Clear();
        CharacterKeyRows.Children.Clear();
        openSequence = null;
    }

    internal void LoadButton(TeamDefinition roster, string id, ButtonRule[] rules, bool restoreHotbarPages = false)
    {
        team = roster;
        buttonId = id;
        if (sequenceButtonId != id) pendingRecipients.Clear();
        var selectors = team.Characters.Select(c => new TargetSelector(CharacterId: c.Id))
            .Concat(team.Personas.Where(p => p.Class is not null).Select(p => new TargetSelector(PersonaId: p.Id))).ToList();
        selectors.AddRange(rules.Select(r => r.Target).Where(t => t.Audience is null));
        SkipActive.IsChecked = rules.Any(r => r.Target.Audience == TeamAudience.AllOtherCharacters);
        rows.Clear(); choices.Clear();
        // Keep older class-wide steps in their original sequence, but never offer
        // their selectors when recording or moving a key.
        var savedRecipients = new Dictionary<string, RecipientChoice>();
        foreach (var target in selectors.DistinctBy(TeamEditing.SelectorKey))
        {
            string label = TeamEditing.SelectorLabel(team, target);
            string detail = target.PersonaId is not null ? "Only while this persona is active" : target.CharacterId is not null ? target.Class is null ? "Any active persona" : "Only while this class is active" : "Class default · all matching characters";
            var choice = new RecipientChoice(TeamEditing.SelectorKey(target), label, detail, target);
            savedRecipients.Add(choice.Id, choice);
            if (target.CharacterId is not null || target.PersonaId is not null) choices.Add(choice);
        }
        foreach (var rule in rules)
        {
            var choice = rule.Target.Audience is not null ? AllChoice : savedRecipients[TeamEditing.SelectorKey(rule.Target)];
            // A new overlay button starts with the bar's character checked, awaiting +.
            if (rule.Key.Length == 0) pendingRecipients.Add(choice.Id);
            else AddRow(choice, rule.Key, rule.PauseAfterMilliseconds);
        }
        RestorePages.IsChecked = restoreHotbarPages && RestorePages.Visibility == System.Windows.Visibility.Visible;
        ShowButtonKeys();
    }

    internal ButtonRule[] Capture()
    {
        var shared = SkipActive.IsChecked == true ? AllTarget with { Audience = TeamAudience.AllOtherCharacters } : AllTarget;
        return rows.Select(r => new ButtonRule(r.Target == AllChoice ? shared : r.Target.Target, r.Chord)
            { PauseAfterMilliseconds = r.PauseAfterMilliseconds }).ToArray();
    }

    internal void SetConflicts(RoutingConflict[] selectedConflicts)
    {
        for (int index = 0; index < rows.Count; index++)
            rows[index].SetConflicts(string.Join("\n", selectedConflicts
                .Where(conflict => conflict.RuleIndices.Contains(index)).Select(conflict => conflict.Message)));
    }

    internal void AddRow(RecipientChoice target, string key, int pauseAfterMilliseconds = 0)
    {
        var row = new RuleRow(target, key, pauseAfterMilliseconds);
        row.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName is not (nameof(RuleRow.Target) or nameof(RuleRow.Chord) or nameof(RuleRow.PauseSeconds))) return;
            if (change.PropertyName == nameof(RuleRow.Chord)) UpdateRestoreOption();
            Changed?.Invoke();
            if (change.PropertyName == nameof(RuleRow.Target)) ShowButtonKeys();
        };
        rows.Add(row);
    }

    private string? sequenceButtonId;
    // Empty checked rows only expose + while editing this button. They never become routing rules.
    private readonly HashSet<string> pendingRecipients = [];
    private InlineSequenceRow? openSequence;
    private const int MaxButtonSteps = 24;

    // Group for display only. Keep the ordered rule list and its exact selectors
    // intact, including saved profiles and legacy character + class selectors.
    internal void ShowButtonKeys()
    {
        CancelRecording?.Invoke();
        pendingRuleDrag = null;
        var button = new TeamButton(buttonId, "", Capture());
        bool same = buttonId == sequenceButtonId;
        sequenceButtonId = buttonId;
        var expanded = CharacterKeyRows.Children.OfType<PersonaKeyAccordion>().Where(a => a.IsExpanded)
            .Select(a => a.Character).ToHashSet(StringComparer.OrdinalIgnoreCase);
        openSequence = null;
        CharacterKeyRows.Children.Clear();
        var assigned = rows.ToLookup(row => row.Target);
        foreach (var group in assigned) pendingRecipients.Remove(group.Key.Id);
        var shared = assigned[AllChoice].ToArray();
        bool hasAll = shared.Length != 0;
        AllEditor.Content = Editor(AllChoice, AllChoice.Label, "");
        SkipActive.Visibility = hasAll ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (!hasAll) SkipActive.IsChecked = false;
        var legacy = assigned.Where(group => group.Key.Target is { CharacterId: null, PersonaId: null, Class: not null }).ToArray();
        EmptyRoster.Visibility = team.Characters.Length == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        var profiles = team.Personas.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var byCharacter = choices.ToLookup(c => c.Target.PersonaId is { } id ? profiles[id].CharacterId : c.Target.CharacterId,
            StringComparer.OrdinalIgnoreCase);

        foreach (var character in team.Characters.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            var recipients = byCharacter[character.Id].ToArray();
            var any = recipients.First(c => c.Target is { PersonaId: null, Class: null });
            var personas = recipients.Where(c => c != any).OrderBy(c => c.Label).ToArray();
            int count = personas.Count(c => assigned.Contains(c));
            bool hasDefault = assigned.Contains(any);
            var group = new PersonaKeyAccordion(character.Name, personas.Length, count, hasDefault || hasAll)
                { IsExpanded = same ? expanded.Contains(character.Name) : count > 0 };
            var defaultRow = Editor(any, "Any class", hasAll && hasDefault ? "Override" : "", hasDefault ? [] : shared);
            group.DefaultEditor.Content = defaultRow;
            // In the pencil editor a character's name can use half the row.
            // Let a text step span the full width underneath that header.
            void SpanHeader(bool full)
            {
                if (full && group.Heading.RowDefinitions.Count == 0)
                {
                    group.Heading.RowDefinitions.Add(new() { Height = System.Windows.GridLength.Auto });
                    group.Heading.RowDefinitions.Add(new() { Height = System.Windows.GridLength.Auto });
                }
                C.Grid.SetRow(group.DefaultEditor, full ? 1 : 0);
                C.Grid.SetColumn(group.DefaultEditor, full ? 0 : 1);
                C.Grid.SetColumnSpan(group.DefaultEditor, full ? 2 : 1);
                group.DefaultEditor.HorizontalAlignment = full ? System.Windows.HorizontalAlignment.Stretch : System.Windows.HorizontalAlignment.Right;
            }
            if (defaultRow.HasTextStep) SpanHeader(true);
            else defaultRow.TextPicker.IsVisibleChanged += (_, e) => SpanHeader(e.NewValue is true);
            foreach (var persona in personas)
            {
                var profile = persona.Target.PersonaId is { } id ? profiles[id]
                    : new PersonaProfile("", character.Id, persona.Target.Class);
                string label = persona.Target.PersonaId != null ? profile.Class ?? "Saved profile"
                    : (profile.Class ?? "Any class") + " (legacy)";
                string status;
                RuleRow[] inherited = [];
                if (assigned.Contains(persona))
                {
                    bool classDefault = legacy.Any(g => Routing.ClassKey(g.Key.Target.Class) == Routing.ClassKey(profile.Class));
                    status = hasAll || hasDefault || classDefault ? "Override" : "";
                }
                else
                {
                    // Use the sender's winning selectors. Bind to the original steps so
                    // recording a new chord or typing a pause updates the preview in place.
                    inherited = Routing.WinningRules(button, profile).Select(match => rows[match.Index]).ToArray();
                    status = inherited.FirstOrDefault()?.Target.Target switch
                    {
                        null => "Off",
                        { Audience: not null } => "Uses all characters",
                        { CharacterId: null } => "Uses legacy keys",
                        { Class: null } => "Uses default",
                        _ => "Uses legacy keys"
                    };
                }
                group.PersonaRows.Children.Add(Wrap(Editor(persona, label, status, inherited), 34));
            }
            CharacterKeyRows.Children.Add(group);
        }

        foreach (var group in legacy)
        {
            var view = Editor(group.Key, group.Key.Label, "Legacy · " + group.Key.Label);
            view.EnabledKey.Visibility = view.Add.Visibility = System.Windows.Visibility.Collapsed;
            CharacterKeyRows.Children.Add(Wrap(view, 12));
        }

        InlineSequenceRow Editor(RecipientChoice choice, string label, string status, RuleRow[]? inherited = null)
        {
            var view = new InlineSequenceRow(choice, label, assigned[choice].ToArray(), status, inherited ?? []);
            view.ShowAddKey(assigned.Contains(choice) || pendingRecipients.Contains(choice.Id));
            BindSequence(view);
            return view;
        }
        static C.Border Wrap(InlineSequenceRow editor, int indent)
        {
            var border = new C.Border { BorderThickness = new(0, 1, 0, 0), Padding = new(indent, 5, 12, 5), Child = editor };
            border.SetResourceReference(C.Border.BorderBrushProperty, "PanelLine");
            return border;
        }
    }

    private void BindSequence(InlineSequenceRow view)
    {
        view.OpeningDetails += current =>
        {
            if (openSequence != current) openSequence?.CloseDetails();
            openSequence = current;
        };
        var target = view.Recipient;
        var steps = view.Actions;
        if (steps.Length > 0)
        {
            view.Steps.PreviewMouseLeftButtonDown += RuleGrip_MouseDown;
            view.Steps.AllowDrop = true;
            view.Steps.DragOver += Rule_DragOver;
            view.Steps.Drop += Rule_Drop;
        }
        view.EnabledKey.Click += (_, _) =>
        {
            bool enabled = view.EnabledKey.IsChecked == true;
            if (steps.Length == 0)
            {
                if (enabled) pendingRecipients.Add(target.Id);
                else pendingRecipients.Remove(target.Id);
                if (!enabled) view.CloseDetails();
                view.ShowAddKey(enabled);
            }
            else if (!enabled)
            {
                foreach (var step in steps) rows.Remove(step);
                FinishSequenceChange();
            }
        };
        view.Add.Click += (_, _) =>
        {
            if (rows.Count >= MaxButtonSteps)
            {
                ReportError?.Invoke($"A button can have up to {MaxButtonSteps} actions.");
                return;
            }
            view.ChooseAction();
        };
        void CommitStep(string label)
        {
            CancelRecording?.Invoke();
            if (view.Editing is { } existing) existing.Chord = label;
            else AddRow(target, label);
            FinishSequenceChange();
        }
        view.UseHotbar.Click += (_, _) =>
        {
            if (view.HotbarNumber.SelectedItem is int bar && view.HotbarStepNumber.SelectedItem is int number)
                CommitStep(view.ChoosingPage ? new HotbarPageStep(bar, number).Key : new HotbarButtonStep(bar, number).Key);
        };
        void ChooseText(object sender, System.Windows.RoutedEventArgs _)
        {
            CancelRecording?.Invoke();
            view.ChooseText();
        }
        view.NewText.Click += ChooseText;
        view.ChangeText.Click += ChooseText;
        view.UseText.Click += (_, _) =>
        {
            if (view.TextKey is { } key) CommitStep(key);
        };
        void ChooseMember(RuleRow? edit)
        {
            view.NewStep.Visibility = view.Details.Visibility = System.Windows.Visibility.Collapsed;
            string? own = target.Target.CharacterId ?? team.Personas.FirstOrDefault(p => p.Id == target.Target.PersonaId)?.CharacterId;
            var names = team.Characters.Where(c => c.Id != own).Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
            view.Member.ItemsSource = names;
            view.Member.Text = edit is null ? names.FirstOrDefault() ?? "" : MemberTarget.Name(edit.Chord) ?? "";
            view.MemberPicker.Visibility = System.Windows.Visibility.Visible;
            view.MemberPicker.BringIntoView();
        }
        view.NewTarget.Click += (_, _) => ChooseMember(null);
        view.Retarget.Click += (_, _) => ChooseMember(view.Editing);
        view.UseMember.Click += (_, _) =>
        {
            string label = MemberTarget.Prefix + view.Member.Text.Trim();
            try { MemberTarget.Name(label); }
            catch (InvalidDataException error) { ReportError?.Invoke(error.Message); return; }
            CommitStep(label);
        };
        view.NewKey.Click += (_, _) =>
        {
            RecordKey?.Invoke(view.NewKey, chord =>
            {
                AddRow(target, chord);
                FinishSequenceChange();
            });
        };
        view.NewKeyChoice.Chosen += chord =>
        {
            CancelRecording?.Invoke();
            AddRow(target, chord);
            FinishSequenceChange();
        };
        view.Record.Click += (_, _) =>
        {
            if (view.Editing is { } row) RecordKey?.Invoke(view.Record, chord => row.Chord = chord);
        };
        view.ChooseKey.Chosen += chord =>
        {
            CancelRecording?.Invoke();
            if (view.Editing is { } row) row.Chord = chord;
        };
        view.Remove.Click += (_, _) =>
        {
            if (view.Editing is { } row && rows.Remove(row)) FinishSequenceChange();
        };
        view.Earlier.Click += (_, _) => Shift(-1);
        view.Later.Click += (_, _) => Shift(1);
        void Shift(int direction)
        {
            if (view.Editing is not { } step) return;
            int next = Array.IndexOf(steps, step) + direction;
            if (next >= 0 && next < steps.Length) MoveRule(step, rows.IndexOf(steps[next]) + (direction > 0 ? 1 : 0));
        }
        view.MoveTo.IsEnabled = target != AllChoice || choices.Count > 0;
        view.MoveTo.Click += (_, _) => view.ChooseDestination(choices.Append(AllChoice).Where(c => c != target).ToArray());
        view.Options.SelectionChanged += (_, _) => view.Confirm.IsEnabled = view.Options.SelectedItem is RecipientChoice;
        view.Confirm.Click += (_, _) =>
        {
            if (view.Options.SelectedItem is RecipientChoice choice && view.Editing is { } row) row.Target = choice;
        };
    }

    internal void FinishSequenceChange()
    {
        Changed?.Invoke();
        ShowButtonKeys();
    }
}
