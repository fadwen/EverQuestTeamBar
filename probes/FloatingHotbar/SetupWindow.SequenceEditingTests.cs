#if !TEAMBAR_PUBLIC_RELEASE
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace TeamBar;

public partial class SetupWindow
{
    private void SequenceEditorSelfTest(Action<bool, string> check)
    {
        static IEnumerable<W.DependencyObject> Children(W.DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < M.VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Children(M.VisualTreeHelper.GetChild(root, i))) yield return child;
        }
        var original = selected!;
        var originalRules = original.Rules;
        var originalRequirement = original.TargetRequirement;
        bool originalStop = original.StopOnTargetChange;
        bool originalRestore = original.RestoreHotbarPages;
        var originalRepeat = original.RepeatInterval;
        bool originalAllowRepeat = original.AllowRepeat;
        var originalCooldown = original.Document?.Cooldown;
        try
        {
            Sequences.ShowButtonKeys(); Settle();
            check(ButtonActionEditor.Repeat == SequenceControls && ButtonActionEditor.Guard == ButtonGuard
                && ButtonActionEditor.Cooldown == ButtonReuse && ButtonActionEditor.Tracking == ButtonEffect && ButtonActionEditor.Display == RecipientPanel
                && ButtonActionEditor.Advanced == ButtonAdvanced && ButtonHeading.Text == "Key sequence",
                "The action library puts sequence settings in the shared editor with local display and shortcut options.");
            check(SequenceControls.AllowRepeat.IsChecked == originalAllowRepeat &&
                (SequenceControls.Timing.Visibility == W.Visibility.Visible) == originalAllowRepeat &&
                ButtonActionEditor.Children.OfType<C.Border>().Count(card => card.Visibility == W.Visibility.Visible) == 4 &&
                ReferenceEquals(SequenceControls.Parent, ((W.FrameworkElement)ButtonActionEditor.Behavior!).Parent),
                "The library groups click behavior with the long-press switch and reveals only the enabled timing.");
            SequenceControls.AllowRepeat.IsChecked = true;
            Settle();
            Children(Sequences.RuleList).OfType<InlineSequenceRow>().Single(v => v.Actions.Contains(Sequences.rows[0])).Edit(Sequences.rows[0]);
            Settle();
            var pause = Children(Sequences.RuleList).OfType<C.TextBox>().First(c => c.IsVisible &&
                W.Automation.AutomationProperties.GetName(c) == "Pause after in seconds");
            pause.Text = "5"; Settle();
            SequenceTargetRequirement.SelectedIndex = (int)TargetRequirement.Detrimental;
            StopSequenceOnTargetChange.IsChecked = true;
            SequenceTargetRequirement.SelectedIndex = (int)TargetRequirement.Any; Settle();
            check(TargetStopOptions.Visibility == W.Visibility.Collapsed && StopSequenceOnTargetChange.IsChecked == true,
                "Any target hides the stop options in Settings while retaining the checkbox preference.");
            SequenceTargetRequirement.SelectedIndex = (int)TargetRequirement.Detrimental; Settle();
            check(TargetStopOptions.Visibility == W.Visibility.Visible && ReferenceEquals(TargetStopOptions.Parent, SequenceTargetRequirement.Parent),
                "Settings groups the target dropdown and visible stop options for filtered targets.");
            check(RepeatMinimumSeconds.IsEnabled && RepeatMaximumSeconds.IsEnabled
                && RepeatMinimumSeconds.Text == "1" && RepeatMaximumSeconds.Text == "2" && original.RepeatInterval is null,
                "Allowing long press exposes the one-to-two-second range without changing the saved interval.");
            Sequences.AddRow(Sequences.rows[0].Target, "Alt+2", 4000); CaptureRules(); MarkChanged();
            check(original.Rules[0].PauseAfterMilliseconds == 5000 && original.Rules[^1].PauseAfterMilliseconds == 4000
                && original.TargetRequirement == TargetRequirement.Detrimental && original.StopOnTargetChange
                && original.RepeatInterval is null && RepeatMinimumSeconds.IsEnabled && SaveControl.IsEnabled,
                "The compiled editor captures per-action pauses and target guards without changing key order.");
            SaveStandalone();
            var saved = StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == original.Id);
            check(saved.Value.Rules[0].PauseAfterMilliseconds == 5000 && saved.Value.Rules[^1].Key == "Alt+2"
                && saved.Value.TargetRequirement == TargetRequirement.Detrimental && saved.Value.StopOnTargetChange
                && saved.Value.RepeatInterval is null,
                "Sequence pauses and target guards survive the normal save path.");
            Settle();
            GroupEditorTests.Screenshot(ButtonEditor, profilePath + ".sequence-editor.png");
            GroupEditorTests.Screenshot(ButtonActionEditor, profilePath + ".sequence-actions.png");

            foreach (string invalid in new[] { "", "-1", "NaN", "Infinity", "601", ActionSequenceSettings.FormatPauseSeconds(600001) })
            {
                pause.Text = invalid; Settle();
                check(!SaveControl.IsEnabled && ButtonValidationMessage.Visibility == W.Visibility.Visible
                    && File.ReadAllBytes(saved.Path).SequenceEqual(saved.Bytes),
                    "An invalid pause remains an unfinished edit and cannot replace the saved button: " + invalid);
            }
            pause.Text = ActionSequenceSettings.FormatPauseSeconds(5250); Settle();
            SaveStandalone();
            saved = StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == original.Id);
            foreach (var invalid in new[] { ("", "2"), ("0", "2"), ("-1", "2"), ("NaN", "2"), ("3", "2"), ("1", "601") })
            {
                RepeatMinimumSeconds.Text = invalid.Item1; RepeatMaximumSeconds.Text = invalid.Item2; Settle();
                check(!SaveControl.IsEnabled && ButtonValidationMessage.Visibility == W.Visibility.Visible
                    && File.ReadAllBytes(saved.Path).SequenceEqual(saved.Bytes),
                    "An invalid repeat range cannot replace the saved button: " + invalid);
            }
            RepeatMinimumSeconds.Text = ActionSequenceSettings.FormatPauseSeconds(1250);
            RepeatMaximumSeconds.Text = ActionSequenceSettings.FormatPauseSeconds(2250); Settle();
            SaveStandalone(); LoadButton(); Settle();
            check(Sequences.rows[0].PauseAfterMilliseconds == 5250 && Sequences.rows[^1].PauseAfterMilliseconds == 4000
                && SequenceTargetRequirement.SelectedIndex == (int)TargetRequirement.Detrimental
                && StopSequenceOnTargetChange.IsChecked == true && SequenceControls.AllowRepeat.IsChecked == true
                && selected!.RepeatInterval == new RepeatInterval(1250, 2250),
                "Reloading keeps fractional pauses, repeat bounds and both target controls without starting input.");
            RepeatMinimumSeconds.Text = "";
            SequenceControls.AllowRepeat.IsChecked = false;
            Settle();
            check(SaveControl.IsEnabled && SequenceControls.Timing.Visibility == W.Visibility.Collapsed,
                "A hidden, unfinished interval cannot block saving a single-click button.");
            SaveStandalone(); LoadButton(); Settle();
            var once = StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == original.Id).Value;
            check(!once.AllowRepeat && !once.CanRepeatOnHold && once.RepeatInterval == new RepeatInterval(1250, 2250)
                && SequenceControls.AllowRepeat.IsChecked == false, "The saved button keeps its range while long press is off.");
            SequenceControls.AllowRepeat.IsChecked = true;
            Settle();
            check(SequenceControls.Timing.Visibility == W.Visibility.Visible && SequenceControls.Read() == once.RepeatInterval,
                "Re-enabling long press restores the last saved range.");

            var last = Sequences.rows[^1]; Sequences.MoveRule(last, 0);
            check(original.Rules[0].Key == "Alt+2" && original.Rules[0].PauseAfterMilliseconds == 4000,
                "Reordering a keypress carries its pause with it.");
            SaveStandalone();
            DuplicateButton_Click(this, new());
            var duplicate = selected!;
            check(duplicate.Id != original.Id && duplicate.TargetRequirement == TargetRequirement.Detrimental
                && duplicate.StopOnTargetChange && duplicate.Rules[0].PauseAfterMilliseconds == 4000
                && duplicate.RepeatInterval == new RepeatInterval(1250, 2250),
                "Duplicating a saved button keeps its pauses, repeat range and target guards.");
            RemoveSelectedLibraryItem();
            ButtonList.SelectedItem = original;
            RepeatMinimumSeconds.Text = "1"; RepeatMaximumSeconds.Text = "2"; Settle();
            check(SaveControl.IsEnabled && RepeatMinimumSeconds.IsEnabled && selected!.RepeatInterval is null,
                "Restoring the default range keeps a legacy button's optional saved interval absent.");
            SaveStandalone();
            check(StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == original.Id).Value.RepeatInterval is null,
                "The default hold interval need not be written explicitly.");

            void Press(C.Button control)
            {
                control.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, control));
                Settle();
            }
            InlineSequenceRow FirstSequence() => Children(Sequences.RuleList).OfType<InlineSequenceRow>()
                .Single(v => v.Actions.Contains(Sequences.rows[0]));
            const string command = "/useitem Really Long Item Name";
            var textView = FirstSequence();
            int beforeText = Sequences.rows.Count;
            Press(textView.Add); Press(textView.NewText);
            check(textView.TextPicker.IsVisible && textView.PressEnter.IsChecked == false && !textView.UseText.IsEnabled &&
                KeyRecorder.Current == null, "Type text starts empty without recording or adding Enter.");
            textView.TextEntry.Text = new string('a', TypeTextStep.MaxLength + 1);
            check(!textView.UseText.IsEnabled && textView.TextProblem.IsVisible && Sequences.rows.Count == beforeText,
                "An oversized text step stays in the picker and cannot commit a truncated command.");
            textView.TextEntry.Text = command;
            Press(textView.UseText);
            var typedRow = Sequences.rows[^1];
            check(Sequences.rows.Count == beforeText + 1 && TypeTextStep.Parse(typedRow.Chord) == new TypeTextStep(command, false) &&
                SaveControl.IsEnabled, "The whole command is stored as one literal step with no automatic Enter.");
            textView = FirstSequence();
            var chip = Children(textView.Steps).OfType<C.Button>().Single(b => b.DataContext == typedRow);
            check(chip.ToolTip is C.TextBlock tip && tip.Text.Contains(command) &&
                Children(chip).OfType<C.TextBlock>().Any(t => t.Text == new TypeTextStep(command, false).Summary),
                "The text step shows its summary and offers the complete command on hover.");
            Press(chip);
            check(textView.ChangeText.IsVisible && !textView.Record.IsVisible && !textView.ChooseKey.IsVisible,
                "Editing text offers text controls instead of the single-key recorder.");
            textView.Pause.Text = "1";
            Press(textView.ChangeText);
            textView.TextEntry.Text = "Discard this edit";
            textView.PressEnter.IsChecked = true;
            Press(textView.CancelText);
            textView.Edit(typedRow);
            Press(textView.ChangeText);
            check(textView.TextEntry.Text == command && textView.PressEnter.IsChecked == false,
                "Cancel restores the original text and Enter preference.");
            const string revised = "/say A + B  + C";
            textView.TextEntry.Text = revised;
            textView.PressEnter.IsChecked = true;
            Press(textView.UseText);
            int oldIndex = Sequences.rows.IndexOf(typedRow);
            textView = FirstSequence();
            textView.Edit(typedRow);
            Press(textView.Earlier);
            int newIndex = Sequences.rows.IndexOf(typedRow);
            check(newIndex >= 0 && newIndex < oldIndex && typedRow.PauseAfterMilliseconds == 1000,
                "Moving a text step keeps the pause after the whole step.");
            SaveStandalone(); LoadButton(); Settle();
            typedRow = Sequences.rows[newIndex];
            check(TypeTextStep.Parse(typedRow.Chord) == new TypeTextStep(revised, true) && typedRow.PauseAfterMilliseconds == 1000,
                "Reloading preserves spaces, capitalization, punctuation, Enter and the final pause.");
            textView = FirstSequence();
            textView.Edit(typedRow);
            Press(textView.Remove);
            check(Sequences.rows.Count == beforeText && Sequences.rows.All(r => TypeTextStep.Parse(r.Chord) == null),
                "Removing a text step leaves the original sequence intact.");
            void AddHotbarStep(bool page, int number)
            {
                var view = FirstSequence();
                Press(view.Add); Press(page ? view.NewPage : view.NewHotbarButton);
                check(view.HotbarPicker.Visibility == W.Visibility.Visible && view.HotbarNumber.Items.Count == 11 &&
                    view.HotbarStepNumber.Items.Count == (page ? 10 : 12) && KeyRecorder.Current == null,
                    "The hotbar picker offers valid bars and " + (page ? "pages" : "buttons") + " without recording a key.");
                view.HotbarNumber.SelectedItem = 1;
                view.HotbarStepNumber.SelectedItem = number;
                Press(view.UseHotbar);
            }
            check(Sequences.RestorePages.Visibility == W.Visibility.Collapsed,
                "Plain keys keep the hotbar restore option hidden.");
            AddHotbarStep(true, 3);
            check(Sequences.RestorePages.Visibility == W.Visibility.Visible && !Sequences.RestoreHotbarPages,
                "Adding a page switch offers automatic return without enabling it.");
            Sequences.RestorePages.IsChecked = true;
            Sequences.RestorePages.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, Sequences.RestorePages));
            AddHotbarStep(false, 12);
            AddHotbarStep(true, 1);
            check(SaveControl.IsEnabled && original.Rules.TakeLast(3).Select(r => r.Key).SequenceEqual(
                [new HotbarPageStep(1, 3).Key, new HotbarButtonStep(1, 12).Key, new HotbarPageStep(1, 1).Key]),
                "The main editor keeps a page switch, EQ button lookup and return switch in order.");
            var timer = new ButtonCooldown(team.Characters[0].Name, SpellTargetKind.Item, 123, "Lucky charm");
            ButtonReuse.Choose(timer);
            SaveStandalone();
            var stored = StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == original.Id).Value;
            LoadButton(); Settle();
            check(stored.Rules.SequenceEqual(original.Rules) && stored.RestoreHotbarPages && Sequences.RestoreHotbarPages,
                "Hotbar steps and automatic return reload without saving character-specific page shortcuts.");
            check(stored.Cooldown == timer && ButtonReuse.Selection == timer,
                "The main editor restores an item timer even without a live item catalog.");
            DuplicateButton_Click(this, new());
            check(selected!.Id != original.Id && selected.RestoreHotbarPages && Sequences.RestoreHotbarPages,
                "Duplicating a saved button preserves automatic hotbar return.");
            check(ButtonReuse.Selection == timer, "A copy keeps its independent reuse timer.");
            ButtonReuse.Choose(null);
            check(DocumentFor(selected!).Cooldown is null && original.Document?.Cooldown == timer,
                "Clearing the copy’s timer leaves the original unchanged.");
            RemoveSelectedLibraryItem();
        }
        finally
        {
            ButtonList.SelectedItem = original;
            original.Rules = originalRules;
            original.TargetRequirement = originalRequirement;
            original.StopOnTargetChange = originalStop;
            original.RestoreHotbarPages = originalRestore;
            original.RepeatInterval = originalRepeat;
            original.AllowRepeat = originalAllowRepeat;
            if (original.Document is { } doc) original.Document = doc with { Cooldown = originalCooldown };
            LoadButton(); MarkChanged(); SaveStandalone();
        }
    }
}
#endif
