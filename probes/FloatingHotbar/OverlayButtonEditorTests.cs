using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;
using Interop = System.Windows.Interop;

namespace TeamBar;

internal static class OverlayButtonEditorTests
{
    internal static void Run(Action<bool, string> check, string output) => OverlayButtonEditor.TestOverlayEditor(check, output);

    internal static bool ShowsFavoriteGold(C.Border? border) =>
        border is { Visibility: W.Visibility.Visible, BorderBrush: M.SolidColorBrush rim,
            Effect: M.Effects.DropShadowEffect { BlurRadius: > 0, Opacity: > 0 } glow }
        && border.BorderThickness.Left > 0 && rim.Color == M.Color.FromRgb(0xFF, 0xE5, 0x8F)
        && glow.Color == M.Color.FromRgb(0xDA, 0xA4, 0x1B);
}

internal partial class OverlayButtonEditor
{
    internal void MoveHeaderFixture(Action moveWindow) => DragShortcutEditor(moveWindow);

    internal static void TestOverlayEditor(Action<bool, string> check, string output)
    {
        var theme = FloatingThemes.Presets.Single(p => p.Id == "dark");
        var catalog = new AbilitySnapshot([
            new(76, "Fixture spell", 1, null, "", 0), new(76, "Fixture AA", 0, null, "", 9),
            new(76, "Fixture item", -1, null, "", 30), new(76, "Fixture item", -1, null, "", 30)]);
        check(ButtonCooldownFields.Matches("Oak", catalog, "fiXT", null).Length == 3 &&
            ButtonCooldownFields.Matches("Oak", catalog, "fixture", SpellTargetKind.Item)
                is [{ Character: "Oak", Target: SpellTargetKind.Item, Name: "Fixture item", Id: 76 }] &&
            ButtonCooldownFields.Matches("Oak", catalog, "AA", SpellTargetKind.Cooldown).Length == 0,
            "Timer search keeps spell, item and AA IDs distinct, filters by source and lists duplicate items once.");
        CharacterProfile[] characters = [new("oak", "Oak"), new("birch", "Birch")];
        PersonaProfile[] personas = [new("oak-shaman", "oak", "Shaman")];
        var value = new StandaloneButton(1, "assist", "Assist & Attack", characters, personas,
            [new(new(CharacterId: "birch"), "Ctrl+Shift+Y") { PauseAfterMilliseconds = 5000 }, new(new(PersonaId: "oak-shaman"), "Alt+3")],
            [new(Class: "Shaman")], FollowCharacterId: "oak", Floating: false)
        { View = OverlayButtonView.SpellList, Icon = "swords", TargetRequirement = TargetRequirement.Beneficial, StopOnTargetChange = true, RepeatInterval = new(1500, 2500) };
        SavedButton[] saved = [new("fixture", value, []), new("fixture2", value with { Id = "follow", Label = "Follow Oak", Icon = "follow" }, [])];
        List<W.DependencyObject> Descendants(W.DependencyObject root)
        {
            var result = new List<W.DependencyObject> { root };
            for (int i = 0; i < M.VisualTreeHelper.GetChildrenCount(root); i++)
                result.AddRange(Descendants(M.VisualTreeHelper.GetChild(root, i)));
            return result;
        }
        void Layout(OverlayButtonEditor panel)
        {
            var root = (W.FrameworkElement)panel.Content;
            root.Measure(new W.Size(panel.Width, double.PositiveInfinity));
            root.Arrange(new W.Rect(0, 0, panel.Width, root.DesiredSize.Height));
            root.UpdateLayout();
        }
        T Find<T>(OverlayButtonEditor panel, string name) where T : W.UIElement
        {
            Layout(panel);
            return Descendants(panel.PanelRoot).OfType<T>().Single(c => W.Automation.AutomationProperties.GetName(c) == name);
        }
        void Click(OverlayButtonEditor panel, string name) =>
            Find<C.Button>(panel, name).RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));

        InlineSequenceRow Persona(OverlayButtonEditor panel)
        {
            Layout(panel);
            return Descendants(panel.PanelRoot).OfType<InlineSequenceRow>().Single(v => v.Recipient.Target.PersonaId == "oak-shaman");
        }
        InlineSequenceRow EditPersona(OverlayButtonEditor panel)
        {
            var view = Persona(panel);
            view.Edit(view.Actions.Single());
            Layout(panel);
            return view;
        }
        void Press(C.Button button) => button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));

        SavedButton? picked = null;
        ReusableAction[] Options() => saved.Select(b => ReusableAction.ForButton(b.Value,
            b.Value.Id == "assist" ? ["Oak · Quick actions"] : [], () => picked = b)).ToArray();
        var picker = AddActions(theme);
        picker.HostPicker(new AddActionPicker("Quick actions", Options(), _ => { }, null, _ => [], picker.Close));
        try
        {
            check(!picker.IsShortcutEditor && picker.HeaderGrip.Visibility == W.Visibility.Collapsed
                && picker.EditorOutline.Visibility == W.Visibility.Collapsed,
                "The saved-button picker keeps its anchored header and ordinary border.");
            Click(picker, "Use existing");
            Click(picker, "Assist & Attack");
            check(picked?.Value.Id == "assist", "A saved button opens its configuration immediately.");
            GroupEditorTests.Screenshot(picker.PanelRoot, output + ".button-picker.png");
            Find<C.TextBox>(picker, "Search saved actions").Text = "follow";
            check(Find<C.Button>(picker, "Follow Oak").IsEnabled
                && !Descendants(picker.PanelRoot).OfType<C.Button>().Any(b => W.Automation.AutomationProperties.GetName(b) == "Assist & Attack"),
                "Typing in the overlay picker filters saved buttons.");
            Click(picker, "Follow Oak");
            check(picked == saved[1], "The filtered result passes its original definition to the editor without placing it.");
        }
        finally { picker.Close(); }

        var library = AddActions(theme, "Action library");
        bool canceled = false;
        GroupCommand? created = null;
        picked = null;
        library.HostPicker(new AddActionPicker("", Options(), command => created = command,
            null, _ => [], () => canceled = true, manageLibrary: true));
        try
        {
            var filter = Find<C.ComboBox>(library, "Action type");
            filter.SelectedIndex = 1;
            Layout(library);
            check(!Descendants(library.PanelRoot).OfType<C.Button>().Any(b => W.Automation.AutomationProperties.GetName(b) == "Follow Oak"),
                "The library starts on saved actions and can filter sequences out of spell results.");
            filter.SelectedIndex = 3;
            var search = Find<C.TextBox>(library, "Search saved actions");
            search.Text = "follow";
            Click(library, "Follow Oak");
            check(picked == saved[1], "Managing a saved action opens its definition directly without placing it.");
            Click(library, "Create new");
            Click(library, GroupCommand.Assist.ButtonLabel);
            check(created == GroupCommand.Assist, "Creation in the library shares the same group command choices.");
            var source = Interop.HwndSource.FromHwnd(new Interop.WindowInteropHelper(library).EnsureHandle());
            var escape = new I.KeyEventArgs(I.Keyboard.PrimaryDevice, source, 0, I.Key.Escape) { RoutedEvent = I.Keyboard.KeyDownEvent };
            search.RaiseEvent(escape);
            check(escape.Handled && canceled, "Escape cancels the shared picker from the search field.");
        }
        finally { library.Close(); }

        bool HasPlacementOptions(OverlayButtonEditor panel) => Descendants(panel.PanelRoot).Any(element =>
        {
            var label = element is C.TextBlock text ? text.Text : W.Automation.AutomationProperties.GetName(element);
            return label is "Overlay display" or "Show as a floating button" or "Floating button placement" or "Follow character"
                || label.StartsWith("Auto-show for ", StringComparison.Ordinal);
        });

        void CheckPresetDetails(OverlayButtonEditor panel, GroupCommand command)
        {
            Layout(panel);
            var details = Descendants(panel.PanelRoot).OfType<GroupActionDetails>().Single();
            var fields = Descendants(details);
            var labels = fields.OfType<C.TextBlock>().Where(t => t.Visibility == W.Visibility.Visible)
                .Select(t => t.Text).ToArray();
            check(details.Visibility == W.Visibility.Visible && labels.Contains("When clicked") &&
                labels.Any(t => t.Contains(command.Slash)) &&
                labels.Any(t => t.Contains("Settings → Keyboard Shortcuts → " + command.Title)) &&
                !fields.OfType<C.Button>().Any(b => b.Visibility == W.Visibility.Visible),
                "The pencil explains the group action and points to its shared settings without navigating away.");
            check(labels.Any(t => t.Contains("Return to previous target")) == (command == GroupCommand.Follow)
                && !HasPlacementOptions(panel), "Only Follow shows target restoration. Attached presets hide standalone placement.");
            var keys = fields.OfType<C.Expander>().Single();
            var rows = (C.StackPanel)keys.Content;
            check(!keys.IsExpanded && rows.Children.Count == 0, "Opening a preset does not look up EQ keys.");
            keys.IsExpanded = true;
            Layout(panel);
            check(rows.Children.OfType<C.TextBlock>().Any(t => t.Text.Contains("Connect a Live character")),
                "The offline pencil explains why it cannot show character bindings.");
        }

        StandaloneButton? groupSaved = null;
        var preset = value with { GroupAction = GroupCommand.Follow.Trigger, Rules = [], Label = "Follow me",
            TargetRequirement = TargetRequirement.Any, StopOnTargetChange = false, RepeatInterval = null };
        StandaloneButtons.Validate(preset);
        var groupEditor = (OverlayButtonEditor)CreateEditor(theme, preset, false, 1, b => groupSaved = b);
        try
        {
            Layout(groupEditor);
            check(!Descendants(groupEditor.PanelRoot).OfType<ButtonSequenceEditor>().Any(),
                "Preset pencil editing keeps the shared command without showing custom sequences.");
            Find<C.TextBox>(groupEditor, "Button name").Text = "Gather up";
            CheckPresetDetails(groupEditor, GroupCommand.Follow);
            check(groupSaved is null, "Inspecting Follow bindings keeps the edited button pending.");
            Click(groupEditor, "Done");
            check(groupSaved is { Label: "Gather up", Rules.Length: 0 } && groupSaved.Preset == GroupCommand.Follow,
                "A renamed pencil preset retains the follow command.");
        }
        finally { groupEditor.Close(); }
        var assistPreset = preset with { GroupAction = GroupCommand.Assist.Trigger, Label = "Assist me" };
        StandaloneButton? assistSaved = null;
        var assistEditor = (OverlayButtonEditor)CreateEditor(theme, assistPreset, false, 1, b => assistSaved = b,
            advanced: _ => new C.TextBlock { Text = "Fixture shortcuts" });
        try
        {
            CheckPresetDetails(assistEditor, GroupCommand.Assist);
            var assist = Descendants(assistEditor.PanelRoot).OfType<SequenceActionEditor>().Single();
            check(assistSaved is null && assist.Advanced is not null && assist.Repeat is ActionRepeatFields &&
                assist.Capture() is { RepeatAssistLeader: null, RepeatAssistCharacters: null, RepeatInterval: null },
                "An unchanged Assist shows repeat and shortcut controls while retaining absent defaults.");
            var skip = Find<C.CheckBox>(assistEditor,"Repeat Assist for Birch");
            skip.IsChecked = false;
            skip.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, skip));
            Find<C.ComboBox>(assistEditor, "Repeat Assist leader").SelectedItem = "Birch";
            Find<C.TextBox>(assistEditor, "Maximum repeat seconds").Text = "5";
            Click(assistEditor, "Done");
            check(assistSaved is { Rules.Length: 0, RepeatAssistLeader: "Birch", RepeatAssistCharacters: ["Oak"], RepeatInterval.MaximumMilliseconds: 5000 }
                && assistSaved.Preset == GroupCommand.Assist,
                "The pencil saves repeat leader, recipients and timing while retaining the group action.");
        }
        finally { assistEditor.Close(); }
        StandaloneButton? targetSaved = null;
        var groupTargetEditor = (OverlayButtonEditor)CreateEditor(theme, value, false, 1, b => targetSaved = b);
        try
        {
            var recipient = Persona(groupTargetEditor);
            Press(recipient.Add); Press(recipient.NewTarget);
            check(recipient.Member.Text == "Birch", "Target list excludes the character running the sequence.");
            Press(recipient.UseMember);
            var timer = new ButtonCooldown("Oak", SpellTargetKind.AlternateAbility, 99, "Fixture AA");
            Descendants(groupTargetEditor.PanelRoot).OfType<ButtonCooldownFields>().Single().Choose(timer);
            Click(groupTargetEditor, "Done");
            check(targetSaved?.Cooldown == timer, "The pencil saves an AA timer without requiring a column or target effect.");
            check(targetSaved?.Rules.Any(r => r.Key == "Target Birch") == true,
                "The overlay pencil saves a named group member instead of a physical slot.");
        }
        finally { groupTargetEditor.Close(); }

        StandaloneButton? pageSaved = null;
        var pageEditor = (OverlayButtonEditor)CreateEditor(theme, value with
        {
            RestoreHotbarPages = true,
            Rules = [new(new(CharacterId: "birch"), new HotbarPageStep(2, 3).Key), .. value.Rules]
        }, false, 1, b => pageSaved = b);
        try
        {
            Layout(pageEditor);
            var sequence = Descendants(pageEditor.PanelRoot).OfType<ButtonSequenceEditor>().Single();
            check(sequence.RestorePages.Visibility == W.Visibility.Visible && sequence.RestoreHotbarPages,
                "The pencil opens with the saved hotbar return option selected.");
            sequence.RestorePages.IsChecked = false;
            sequence.RestorePages.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, sequence.RestorePages));
            Click(pageEditor, "Done");
            check(pageSaved is { RestoreHotbarPages: false } && pageSaved.Rules[0].Key == new HotbarPageStep(2, 3).Key,
                "Turning off automatic return in the pencil keeps the actual page switch.");
        }
        finally { pageEditor.Close(); }

        StandaloneButton? result = null;
        var editor = (OverlayButtonEditor)CreateEditor(theme, value, false, 2, b => result = b);
        editor.currentArtwork = () => new EqIconArtwork(Path.GetFullPath(output) + ".no-eq-install");
        editor.readIconCatalog = _ => EqIconCatalog.FromNames([], []);
        try
        {
            Layout(editor);
            check(!HasPlacementOptions(editor), "The attached-button editor omits display, floating, placement and auto-show sections.");
            check(editor.IsShortcutEditor && editor.HeaderGrip.Visibility == W.Visibility.Visible
                && OverlayButtonEditorTests.ShowsFavoriteGold(editor.EditorOutline),
                "Editing an existing button exposes its movable header and steady DKP favorite gold rim and glow.");
            check(Descendants(editor.PanelRoot).OfType<C.TextBlock>().Any(t => t.Text == "Shared across 2 placements")
                && !Descendants(editor.PanelRoot).OfType<C.Button>().Any(b => W.Automation.AutomationProperties.GetName(b) is "Make independent" or "Keep synced"),
                "The editor shows how many placements share a button without a switch to detach it.");
            var targetChoice = Find<C.ComboBox>(editor, "Target requirement");
            var targetOptions = Find<C.StackPanel>(editor, "Target stop options");
            targetChoice.SelectedIndex = (int)TargetRequirement.Any;
            check(targetOptions.Visibility == W.Visibility.Collapsed && Find<C.CheckBox>(editor, "Stop when target changes or dies").IsChecked == value.StopOnTargetChange,
                "Any target hides the grouped stop options without discarding the saved checkbox preference.");
            targetChoice.SelectedIndex = (int)value.TargetRequirement;
            check(targetOptions.Visibility == W.Visibility.Visible && ReferenceEquals(targetOptions.Parent, targetChoice.Parent),
                "Filtered targets show the stop option grouped with the target dropdown.");
            var stopCheck=Find<C.CheckBox>(editor,"Stop when target changes or dies");
            stopCheck.ApplyTemplate();
            check(stopCheck.Template.FindName("Box",stopCheck) is C.Border && stopCheck.Template.FindName("Tick",stopCheck) is C.TextBlock,
                "Pencil target settings use the same rounded checkbox as the inline editor.");
            Press(EditPersona(editor).Record);
            var modifiers = I.ModifierKeys.Control | I.ModifierKeys.Shift | I.ModifierKeys.Alt;
            long scanY = InputKeys.Scan("Y") << 16;
            check(editor.ConsumeKey(0x104, 0x12, 0x38 << 16, modifiers) && editor.Recording,
                "Holding a modifier leaves the selected recipient listening for its main key.");
            check(editor.ConsumeKey(0x104, 0x59, scanY, modifiers) && !editor.Recording
                && editor.ConsumeKey(0x104, 0x59, scanY | (1L << 30), modifiers)
                && editor.ConsumeKey(0x105, 0x59, scanY, modifiers),
                "Recording a three-modifier shortcut consumes the chord, repeat and release without creating a second action.");
            check(!editor.ConsumeKey(0x100, 0x59, scanY, I.ModifierKeys.None), "Ordinary typing remains available outside shortcut recording.");
            Click(editor, "Choose button icon"); Click(editor, "Symbols"); Click(editor, "Melody");
            Find<C.TextBox>(editor, "Button name").Text = " ";
            Click(editor, "Done");
            check(result?.Rules[1].Key == "Ctrl+Shift+Alt+Y" && result.Id == value.Id && result.Rules[0] == value.Rules[0]
                && result.Rules[1].Target == value.Rules[1].Target && result.Icon == "melody" && result.Label == "" && result.ShowFor == value.ShowFor
                && result.FollowCharacterId == value.FollowCharacterId && !result.Floating && value.Rules[1].Key == "Alt+3"
                && result.TargetRequirement == value.TargetRequirement && result.StopOnTargetChange == value.StopOnTargetChange
                && result.Rules[0].PauseAfterMilliseconds == 5000 && result.RepeatInterval == value.RepeatInterval
                && result.View == OverlayButtonView.SpellList,
                "An icon-only edit keeps the saved button ID, other recipients, visibility, anchor, pauses, repeat range and target guards.");
            foreach (string key in InputKeys.Names)
            {
                string chord = "";
                editor.BeginRecording(new C.Button(), key => chord = key);
                int scan = InputKeys.Scan(key);
                long detail = ((long)(scan & 0x7f) << 16) | ((scan & 0x80) != 0 ? 1L << 24 : 0);
                // All physical inputs are synthetic and addressed only to the recorder.
                editor.ConsumeKey(0x100, 0, detail, I.ModifierKeys.None);
                editor.ConsumeKey(0x101, 0, detail, I.ModifierKeys.None);
                if (chord != key || editor.Recording) throw new InvalidDataException("Recorder lost key " + key);
            }
            check(true, "All supported physical keys round-trip through the overlay recorder, including keypad Enter, Escape, Tab and extended navigation.");
        }
        finally { editor.Close(); }
        int saves = 0;
        var creating = (OverlayButtonEditor)CreateEditor(theme, value with { Label = "", Rules = [new(new(CharacterId: "oak"), "")] },
            true, 0, _ => saves++);
        try
        {
            check(!creating.IsShortcutEditor && creating.HeaderGrip.Visibility == W.Visibility.Collapsed
                && creating.EditorOutline.Visibility == W.Visibility.Collapsed,
                "The new-button editor stays anchored with its ordinary border.");
            Layout(creating);
            var sequences = Descendants(creating.PanelRoot).OfType<ButtonSequenceEditor>().Single();
            check(sequences.FindName("ClassKeyDefaults") == null && sequences.choices.Count == 3 &&
                sequences.choices.All(c => c.Target.PersonaId != null || c.Target.CharacterId != null),
                "The pencil offers individual character and persona overrides without class-wide choices.");
            var shared = (InlineSequenceRow)sequences.AllEditor.Content;
            shared.EnabledKey.IsChecked = true;
            shared.EnabledKey.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, shared.EnabledKey));
            check(!creating.Recording && sequences.Capture().Length == 0 && shared.Add.Visibility == W.Visibility.Visible,
                "Checking All characters exposes + without recording or changing recipients.");
            Press(shared.Add); Press(shared.NewKey);
            long endScan = ((long)(InputKeys.Scan("End") & 0x7f) << 16) | (1L << 24);
            check(creating.Recording && creating.ConsumeKey(0x100, 0x23, endScan, I.ModifierKeys.None)
                && creating.ConsumeKey(0x101, 0x23, endScan, I.ModifierKeys.None)
                && sequences.Capture().Single() is { Target.Audience: TeamAudience.AllCharacters, Key: "End" },
                "Recording End creates exactly one shared step in the pencil.");
            sequences.SkipActive.IsChecked = true;
            sequences.SkipActive.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, sequences.SkipActive));
            var captured = sequences.Capture();
            sequences.LoadButton(value.AsTeam(), value.Id, captured);
            check(sequences.SkipActive.IsChecked == true && captured.Single().Target.Audience == TeamAudience.AllOtherCharacters
                && sequences.Capture().SequenceEqual(captured) && Persona(creating).SequenceStatus.Text == "Uses all characters",
                "All other characters reloads with muted inherited persona steps.");
            shared = (InlineSequenceRow)sequences.AllEditor.Content;
            Press(shared.Add); Press(shared.NewPage);
            shared.HotbarNumber.SelectedItem = 11;
            shared.HotbarStepNumber.SelectedItem = 10;
            Press(shared.CancelHotbar);
            check(sequences.Capture().SequenceEqual(captured) && !creating.Recording,
                "Canceling a page choice leaves the pencil sequence intact.");
            Press(shared.Add); Press(shared.NewPage);
            shared.HotbarNumber.SelectedItem = 11;
            shared.HotbarStepNumber.SelectedItem = 10;
            Press(shared.UseHotbar);
            shared = (InlineSequenceRow)sequences.AllEditor.Content;
            shared.Edit(shared.Actions.Last());
            check(shared.ChangeHotbar.Visibility == W.Visibility.Visible && shared.Record.Visibility == W.Visibility.Collapsed,
                "A page switch opens its own editor without a key recorder.");
            shared.Pause.Text = "2";
            Press(shared.ChangeHotbar);
            check(shared.HotbarNumber.SelectedItem is 11 && shared.HotbarStepNumber.SelectedItem is 10,
                "The pencil reopens on the stored hotbar and page.");
            shared.HotbarNumber.SelectedItem = 2;
            shared.HotbarStepNumber.SelectedItem = 3;
            Press(shared.UseHotbar);
            shared = (InlineSequenceRow)sequences.AllEditor.Content;
            Press(shared.Add); Press(shared.NewHotbarButton);
            shared.HotbarNumber.SelectedItem = 2;
            shared.HotbarStepNumber.SelectedItem = 12;
            Press(shared.UseHotbar);
            var steps = sequences.Capture();
            check(steps.Length == 3 && steps[1].Key == new HotbarPageStep(2, 3).Key && steps[1].PauseAfterMilliseconds == 2000 &&
                steps[2].Key == new HotbarButtonStep(2, 12).Key && steps.All(r => r.Target.Audience == TeamAudience.AllOtherCharacters),
                "The pencil preserves the pause and recipients when editing a page switch and appending a hotbar button.");
            shared = (InlineSequenceRow)sequences.AllEditor.Content;
            Press(shared.Add); Press(shared.NewText);
            shared.TextEntry.Text = TypeTextStepTests.Example;
            Layout(creating);
            check(shared.TextPicker.Visibility == W.Visibility.Visible && !creating.Recording &&
                shared.PressEnter.IsChecked == false && shared.UseText.IsEnabled,
                "The pencil supports typed keys without capturing a shortcut or adding Enter.");
            GroupEditorTests.Screenshot(shared.TextPicker, output + ".type-text.png");
            shared.PressEnter.IsChecked = true;
            Press(shared.UseText);
            check(sequences.Capture().Last() is { Target.Audience: TeamAudience.AllOtherCharacters } typed &&
                TypeTextStep.Parse(typed.Key) == new TypeTextStep(TypeTextStepTests.Example, true),
                "The pencil retains the exact text, explicit Enter and recipient choice.");
            sequences.RestorePages.IsChecked = true;
            shared = (InlineSequenceRow)sequences.AllEditor.Content;
            shared.EnabledKey.IsChecked = false;
            shared.EnabledKey.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, shared.EnabledKey));
            check(sequences.Capture().Length == 0 && sequences.SkipActive.IsChecked == false &&
                !sequences.RestoreHotbarPages && sequences.RestorePages.Visibility == W.Visibility.Collapsed,
                "Removing the last shared page sequence clears both skip and hotbar return options.");
            Click(creating, "Add to bar"); Find<C.TextBox>(creating, "Button name").Text = "Test";
            Click(creating, "Add to bar");
            check(saves == 0 && creating.ErrorMessage.Text.Contains("add a key, text, group target or hotbar action"), "Incomplete in-overlay drafts stay open and never reach persistence.");
        }
        finally { creating.Close(); }

        var defaults = value with
        {
            Personas = [.. personas, new("oak-ranger", "oak", "Ranger")],
            Rules = [new(new(CharacterId: "oak"), "1") { PauseAfterMilliseconds = 5000 },
                new(new(CharacterId: "oak"), "2"), new(new(PersonaId: "oak-ranger"), "Alt+4")]
        };
        StandaloneButton? savedDefaults = null;
        var inline = (OverlayButtonEditor)CreateEditor(theme, defaults, false, 2, b => savedDefaults = b);
        try
        {
            void SelectPersona(bool enabled)
            {
                var box = Persona(inline).EnabledKey;
                box.IsChecked = enabled;
                box.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, box));
            }
            int Inherited() => Persona(inline).Steps.Children.OfType<C.Border>().Count(b => !b.IsHitTestVisible);
            check(Inherited() == 2 && Persona(inline).SequenceStatus.Text == "Uses default",
                "The pencil shows muted, read-only inherited steps beside another persona's override.");
            GroupEditorTests.Screenshot(inline.PanelRoot, output + ".pencil-defaults.png");
            SelectPersona(true);
            check(!inline.Recording && Inherited() == 2 && Persona(inline).Add.Visibility == W.Visibility.Visible,
                "Checking a persona only reveals + and keeps the default active.");
            Press(Persona(inline).Add); Press(Persona(inline).NewKey);
            long scan = InputKeys.Scan("3") << 16;
            check(inline.Recording && inline.ConsumeKey(0x100, '3', scan, I.ModifierKeys.Alt)
                && inline.ConsumeKey(0x101, '3', scan, I.ModifierKeys.None)
                && Persona(inline).Actions.Single().Chord == "Alt+3" && Inherited() == 0
                && Persona(inline).SequenceStatus.Text == "Override" && savedDefaults is null,
                "The first key replaces the whole inherited sequence in the draft only.");
            SelectPersona(false);
            check(Inherited() == 2 && savedDefaults is null, "Clearing the override immediately restores the default.");
            Click(inline, "Done");
            check(savedDefaults?.Rules.SequenceEqual(defaults.Rules) == true,
                "The pencil saves only real steps without duplicating inherited keys or changing other personas.");
        }
        finally { inline.Close(); }

        StandaloneButton? sequenceResult = null;
        var sequenceEditor = (OverlayButtonEditor)CreateEditor(theme, value with { Floating = true }, false, 1, edited => sequenceResult = edited);
        try
        {
            Layout(sequenceEditor);
            var birch = Descendants(sequenceEditor.PanelRoot).OfType<InlineSequenceRow>()
                .Single(v => v.Recipient.Target.CharacterId == "birch");
            birch.Edit(birch.Actions.Single());
            check(birch.Pause.Text == "5", "The first key retains its saved pause.");
            var pause = EditPersona(sequenceEditor).Pause;
            check(pause.Text == "0" && birch.Editing == null, "Opening another step moves the pause editor to that step.");
            foreach (string invalid in new[] { "", "-1", "NaN", "Infinity", "601", ActionSequenceSettings.FormatPauseSeconds(600001) })
            {
                pause.Text = invalid; Click(sequenceEditor, "Done");
                check(sequenceResult is null && sequenceEditor.ErrorMessage.Text.Contains("pause", StringComparison.OrdinalIgnoreCase),
                    "The popup refuses an invalid pause before persistence: " + invalid);
            }
            pause.Text = ActionSequenceSettings.FormatPauseSeconds(4250);
            Find<C.ComboBox>(sequenceEditor, "Target requirement").SelectedIndex = (int)TargetRequirement.Detrimental;
            Find<C.CheckBox>(sequenceEditor, "Stop when target changes or dies").IsChecked = false;
            Click(sequenceEditor, "Done");
            check(sequenceResult?.Rules[0].PauseAfterMilliseconds == 5000 && sequenceResult.Rules[1].PauseAfterMilliseconds == 4250
                && sequenceResult.TargetRequirement == TargetRequirement.Detrimental && !sequenceResult.StopOnTargetChange
                && sequenceResult.Rules.Select(rule => rule.Key).SequenceEqual(value.Rules.Select(rule => rule.Key)),
                "The popup edits fractional pauses and target guards while preserving keypress order.");
            check(sequenceResult is { View: OverlayButtonView.SpellList, Floating: true, FollowCharacterId: "oak" }
                && sequenceResult.ShowFor == value.ShowFor,
                "Editing attached actions preserves the saved display, floating state, placement and visibility without exposing those options.");
            var draft = new ButtonDraft(value.AsTeam().Buttons.Single()) { Document = sequenceResult };
            draft.View = OverlayButtonView.Compact;
            check(draft.Document!.View == OverlayButtonView.Compact, "The main button editor still owns the saved display preference.");
        }
        finally { sequenceEditor.Close(); }

        StandaloneButton? repeatResult = null;
        var repeatEditor = (OverlayButtonEditor)CreateEditor(theme, value with { RepeatInterval = null }, false, 1, b => repeatResult = b);
        try
        {
            var minimum = Find<C.TextBox>(repeatEditor, "Minimum repeat seconds");
            var maximum = Find<C.TextBox>(repeatEditor, "Maximum repeat seconds");
            var allow = Find<C.CheckBox>(repeatEditor, "Allow repeat on long press");
            var fields = Descendants(repeatEditor.PanelRoot).OfType<SequenceActionEditor>().Single();
            var timing = ((ActionRepeatFields)fields.Repeat!).Timing;
            check(minimum.Text == "1" && maximum.Text == "2" && allow.IsChecked == true
                && timing.Visibility == W.Visibility.Visible && fields.Behavior is ButtonSequenceEditor behavior
                && ReferenceEquals(behavior.Parent, ((ActionRepeatFields)fields.Repeat!).Parent),
                "The pencil groups existing sequences with the same enabled long-press option and timing.");
            minimum.Text = "0";
            allow.IsChecked = false;
            check(timing.Visibility == W.Visibility.Collapsed && fields.Capture() is { AllowRepeat: false, RepeatInterval: null },
                "An invalid pencil interval is discarded when long press is switched off.");
            allow.IsChecked = true;
            check(timing.Visibility == W.Visibility.Visible && minimum.Text == "1", "Rechecking shows the saved delay.");
            foreach (var invalid in new[] { ("", "2"), ("0", "2"), ("-1", "2"), ("NaN", "2"), ("3", "2"), ("1", "601") })
            {
                minimum.Text = invalid.Item1; maximum.Text = invalid.Item2; Click(repeatEditor, "Done");
                check(repeatResult is null && repeatEditor.ErrorMessage.Visibility == W.Visibility.Visible,
                    "The popup refuses an invalid repeat range before persistence: " + invalid);
            }
            minimum.Text = ActionSequenceSettings.FormatPauseSeconds(1250);
            maximum.Text = ActionSequenceSettings.FormatPauseSeconds(2250); Click(repeatEditor, "Done");
            check(repeatResult?.RepeatInterval == new RepeatInterval(1250, 2250)
                && repeatResult.Rules.SequenceEqual(value.Rules) && repeatResult.TargetRequirement == value.TargetRequirement
                && repeatResult.StopOnTargetChange == value.StopOnTargetChange,
                "A fractional repeat range saves without changing action order, pauses or target guards.");
        }
        finally { repeatEditor.Close(); }
        var repeatDefault = (OverlayButtonEditor)CreateEditor(theme, value with { RepeatInterval = null }, false, 1, b => repeatResult = b);
        try
        {
            repeatResult = null;
            Click(repeatDefault, "Done");
            check(repeatResult is null, "Closing an untouched button does not rewrite its saved revision.");
            Find<C.TextBox>(repeatDefault, "Button name").Text = "Default repeat";
            Click(repeatDefault, "Done");
            check(repeatResult?.RepeatInterval is null && repeatResult?.Rules.SequenceEqual(value.Rules) == true,
                "Saving a default interval preserves absent legacy configuration and all existing actions.");
        }
        finally { repeatDefault.Close(); }

        var sizes = new List<OverlayButtonView?>();
        int writes = 0;
        var resizing = (OverlayButtonEditor)CreateEditor(theme, value, false, 1, _ => writes++,
            view: OverlayButtonView.Compact, setView: sizes.Add);
        try
        {
            var size = Find<C.ComboBox>(resizing, "Button size in this column");
            size.SelectedIndex = (int)OverlayButtonView.SpellList;
            check(resizing.FlushButtonEdit(), "A pencil size change can be flushed before navigation.");
            size.SelectedIndex = (int)OverlayButtonView.Compact;
            check(resizing.FlushButtonEdit(), "The original size can be restored without reopening the pencil.");
            Click(resizing, "Done");
            check(writes == 2 && sizes is [OverlayButtonView.SpellList, OverlayButtonView.Compact],
                "Each size edit uses the latest placement and Done never duplicates an autosave.");
        }
        finally { resizing.Close(); }

        var single = (OverlayButtonEditor)CreateEditor(theme, value with { AllowRepeat = false }, false, 1, b => repeatResult = b);
        try
        {
            var allow = Find<C.CheckBox>(single, "Allow repeat on long press");
            var repeat = Descendants(single.PanelRoot).OfType<ActionRepeatFields>().Single();
            check(allow.IsChecked == false && repeat.Timing.Visibility == W.Visibility.Collapsed,
                "An opted-out button opens with no timing fields in the pencil.");
            allow.IsChecked = true;
            repeat.Maximum.Text = "4";
            allow.IsChecked = false;
            repeatResult = null;
            Click(single, "Done");
            check(repeatResult is { AllowRepeat: false, RepeatInterval: { MinimumMilliseconds: 1500, MaximumMilliseconds: 4000 } },
                "The pencil saves a new range even when long press is turned off before Done.");
        }
        finally { single.Close(); }

        var sequenceExample = value with
        {
            Label = "DoT sequence", TargetRequirement = TargetRequirement.Detrimental, StopOnTargetChange = true, RepeatInterval = null,
            Rules = [new(new(PersonaId: "oak-shaman"), "Alt+1") { PauseAfterMilliseconds = 5000 },
                new(new(PersonaId: "oak-shaman"), "Alt+2") { PauseAfterMilliseconds = 4000 }]
        };
        var sequencePreview = (OverlayButtonEditor)CreateEditor(theme, sequenceExample, false, 1, _ => { });
        try
        {
            Layout(sequencePreview);
            GroupEditorTests.Screenshot(sequencePreview.PanelRoot, output + ".sequence-editor.png");
        }
        finally { sequencePreview.Close(); }
        var repeatPreview = (OverlayButtonEditor)CreateEditor(theme, sequenceExample with
        {
            Label = "Spam 1 & 2", RepeatInterval = new(1000, 2000),
            Rules = [new(new(PersonaId: "oak-shaman"), "1"), new(new(PersonaId: "oak-shaman"), "2")]
        }, false, 1, _ => { });
        try
        {
            Layout(repeatPreview);
            GroupEditorTests.Screenshot(repeatPreview.PanelRoot, output + ".repeat-editor.png");
        }
        finally { repeatPreview.Close(); }

        // Exercise the real HWND-scoped WPF filter with messages raised only in
        // this fixture dispatcher. These messages never enter the OS input queue.
        StandaloneButton? recorded = null;
        var shown = (OverlayButtonEditor)CreateEditor(theme, value, false, 1, b => recorded = b);
        var other = new W.Window { ShowInTaskbar = false };
        try
        {
            nint otherHandle = new Interop.WindowInteropHelper(other).EnsureHandle();
            shown.Left = -10000; shown.Top = -10000; shown.Show(); shown.Activate();
            shown.Dispatcher.Invoke(() => { }, W.Threading.DispatcherPriority.ApplicationIdle);
            check(shown.IsActive, "Shown fixture editor can activate and take keyboard focus for shortcut recording.");
            var image = new M.Imaging.RenderTargetBitmap((int)Math.Ceiling(shown.ActualWidth), (int)Math.Ceiling(shown.ActualHeight),
                96, 96, M.PixelFormats.Pbgra32);
            image.Render(shown);
            var encoder = new M.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(M.Imaging.BitmapFrame.Create(image));
            using (var file = File.Create(output + ".button-shortcuts.png")) encoder.Save(file);
            var strip = new byte[24 * 4];
            image.CopyPixels(new W.Int32Rect(image.PixelWidth / 2, 0, 1, strip.Length / 4), strip, 4, 0);
            bool halo = false, rimAfterHalo = false;
            for (int i = 0; i < strip.Length; i += 4)
            {
                int b = strip[i], g = strip[i + 1], r = strip[i + 2], a = strip[i + 3];
                if (a is > 8 and < 235 && r > g && g > b) halo = true;
                else if (halo && a >= 245 && r > 230 && g > 195 && b is > 80 and < 180) rimAfterHalo = true;
            }
            check(rimAfterHalo, "The rendered editor has visible amber pixels outside its solid gold rim.");
            var active = EditPersona(shown);
            Press(active.Record);
            bool Raise(nint hwnd, int message, int key, int scan)
            {
                var msg = new Interop.MSG { hwnd = hwnd, message = message, wParam = key, lParam = scan << 16 };
                return Interop.ComponentDispatcher.RaiseThreadMessage(ref msg);
            }
            Raise(otherHandle, 0x0100, 'X', InputKeys.Scan("X"));
            check(shown.Recording && active.Actions.Single().Chord == "Alt+3", "An unrelated window's message cannot update the selected overlay recipient.");
            nint editorHwnd = new Interop.WindowInteropHelper(shown).Handle;
            active.ChooseKey.IsOpen = true; shown.UpdateLayout(); active.ChooseKey.Key.Focus();
            check(!shown.Recording && !Raise(editorHwnd, 0x0100, 'H', InputKeys.Scan("H")) && active.Actions.Single().Chord == "Alt+3",
                "Typing in Choose a key stops recording and leaves the step unchanged.");
            Press(active.Record); active.ChooseKey.Key.Focus();
            check(!shown.Recording && active.Actions.Single().Chord == "Alt+3", "Recording started with the picker open stops when the picker takes focus.");
            active.ChooseKey.IsOpen = false; Press(active.Record);
            bool down = Raise(editorHwnd, 0x0100, 'Y', InputKeys.Scan("Y"));
            bool up = Raise(editorHwnd, 0x0101, 'Y', InputKeys.Scan("Y"));
            Click(shown, "Done");
            check(down && up && recorded?.Rules[1].Key == "Y" && recorded.Rules[1].Target == value.Rules[1].Target
                && recorded.Rules[0] == value.Rules[0] && !shown.IsVisible,
                "A focused editor consumes its own key messages and saves the recorded shortcut only on the selected recipient.");
        }
        finally { if (shown.IsVisible) shown.Close(); other.Close(); }
        TestIconGallery(theme, value, check, output);
    }
}
