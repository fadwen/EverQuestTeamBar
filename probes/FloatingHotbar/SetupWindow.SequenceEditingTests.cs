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
        var originalRepeat = original.RepeatInterval;
        try
        {
            Sequences.ShowButtonKeys(); Settle();
            check(ButtonActionEditor.Repeat == SequenceControls && ButtonActionEditor.Guard == ButtonGuard
                && ButtonActionEditor.Tracking == ButtonEffect && ButtonActionEditor.Display == RecipientPanel
                && ButtonActionEditor.Advanced == ButtonAdvanced && ButtonHeading.Text == "Key sequence",
                "The action library puts sequence settings in the shared editor with local display and shortcut options.");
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
                "Existing buttons expose the editable one-to-two-second hold-to-repeat default without changing saved defaults.");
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
                && StopSequenceOnTargetChange.IsChecked == true
                && selected!.RepeatInterval == new RepeatInterval(1250, 2250),
                "Reloading keeps fractional pauses, repeat bounds and both target controls without starting input.");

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
                "The default hold interval round-trips without a repeat-enabled flag.");
        }
        finally
        {
            ButtonList.SelectedItem = original;
            original.Rules = originalRules;
            original.TargetRequirement = originalRequirement;
            original.StopOnTargetChange = originalStop;
            original.RepeatInterval = originalRepeat;
            LoadButton(); MarkChanged(); SaveStandalone();
        }
    }
}
#endif
