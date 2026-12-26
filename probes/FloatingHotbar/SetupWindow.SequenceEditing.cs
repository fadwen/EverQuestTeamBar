using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    private C.TextBox RepeatMinimumSeconds => SequenceControls.Minimum;
    private C.TextBox RepeatMaximumSeconds => SequenceControls.Maximum;
    private C.ComboBox SequenceTargetRequirement => ButtonGuard.Requirement;
    private C.CheckBox StopSequenceOnTargetChange => ButtonGuard.Stop;
    private C.StackPanel TargetStopOptions => ButtonGuard.StopOptions;

    private void InitializeActionFields()
    {
        SequenceControls.AllowRepeatChanged += enabled =>
        {
            if (!initialized || loading || selected is null) return;
            selected.AllowRepeat = enabled;
            // Turning off an unfinished interval restores the saved values in the draft.
            loading = true;
            try
            {
                RepeatMinimumSeconds.Text = selected.RepeatMinimumSeconds;
                RepeatMaximumSeconds.Text = selected.RepeatMaximumSeconds;
            }
            finally { loading = false; }
            MarkChanged();
        };
        SequenceControls.AssistSettingsChanged += () =>
        {
            if (!initialized || loading || selected?.Document is not { } doc || doc.Preset != GroupCommand.Assist) return;
            selected.Document = doc with
            {
                RepeatAssistLeader = SequenceControls.AssistLeader,
                RepeatAssistCharacters = SequenceControls.AssistCharacters
            };
            MarkChanged();
        };
        RepeatMinimumSeconds.TextChanged += (_, _) => CaptureRepeatOptions();
        RepeatMaximumSeconds.TextChanged += (_, _) => CaptureRepeatOptions();
        SequenceTargetRequirement.SelectionChanged += (_, _) => CaptureSequenceOptions();
        StopSequenceOnTargetChange.Checked += (_, _) => CaptureSequenceOptions();
        StopSequenceOnTargetChange.Unchecked += (_, _) => CaptureSequenceOptions();
    }

    private void CaptureRepeatOptions()
    {
        if (!initialized || loading || selected is null) return;
        selected.RepeatMinimumSeconds = RepeatMinimumSeconds.Text;
        selected.RepeatMaximumSeconds = RepeatMaximumSeconds.Text;
        MarkChanged();
    }

    private void CaptureSequenceOptions()
    {
        if (!initialized || loading || selected is null || SequenceTargetRequirement.SelectedIndex < 0) return;
        selected.TargetRequirement = (TargetRequirement)SequenceTargetRequirement.SelectedIndex;
        selected.StopOnTargetChange = StopSequenceOnTargetChange.IsChecked == true;
        MarkChanged();
    }
}
