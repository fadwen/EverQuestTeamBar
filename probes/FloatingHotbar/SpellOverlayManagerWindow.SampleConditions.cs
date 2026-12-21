using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // Conditions belong only to this editor. Never project them onto the saved
    // library, the sender roster, or the live character's status.
    private enum DockSample { Normal, NoTarget, Offline, PersonaHidden, Cooldown, InputUnavailable }
    private DockSample SampleMode => SampleCondition.SelectedIndex < 0 ? DockSample.Normal : (DockSample)SampleCondition.SelectedIndex;
    private static string SampleLabel(DockSample mode) => mode switch
    {
        DockSample.Normal => "Connected",
        DockSample.NoTarget => "No target",
        DockSample.Offline => "Offline",
        DockSample.PersonaHidden => "Persona hidden",
        DockSample.Cooldown => "On cooldown",
        _ => "Input unavailable"
    };

    private void SampleCondition_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (!initialized) return;
        SampleTargetControls.IsEnabled = SampleMode != DockSample.NoTarget;
        SampleExplanation.Text = SampleMode switch
        {
            DockSample.NoTarget => "Sample · Only always-visible actions remain. Targeted sequences still check each recipient.",
            DockSample.Offline => "Sample · The character is offline. Readings stop and the column stays here for editing.",
            DockSample.PersonaHidden => "Sample · A different persona is active. The column stays editable here but would be hidden in game.",
            DockSample.Cooldown => "Sample · Spells and AAs have 2:14 left. A hidden timer still prevents a cast.",
            DockSample.InputUnavailable => "Sample · Reading works, but the sender is disconnected. A checkmark only means the cooldown is over.",
            _ => ""
        };
        SampleExplanation.Visibility = SampleExplanation.Text.Length > 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        RefreshActionRows();
    }

    private ActionDisplayState SampleState(SpellWatch? spell, StandaloneButton? saved)
    {
        var state = new ActionDisplayState(Sample:true);
        state = SampleMode switch
        {
            DockSample.Offline => state with { Reading = ActionReading.Offline, Sender = ActionSender.Disconnected },
            DockSample.PersonaHidden => state with { Eligibility = ActionEligibility.WrongPersona },
            DockSample.InputUnavailable => state with { Sender = ActionSender.Disconnected },
            _ => state
        };
        if (spell != null)
        {
            var timer = SampleMode is DockSample.Offline or DockSample.PersonaHidden ? (int?)null :
                SampleMode == DockSample.Cooldown ? 134 : 0;
            return state with { CooldownSeconds = timer, Eligibility = !spell.HasAction &&
                state.Eligibility == ActionEligibility.Eligible ? ActionEligibility.DisplayOnly : state.Eligibility };
        }
        if (saved == null) return state with { Eligibility = ActionEligibility.MissingAction };
        if (state.Eligibility != ActionEligibility.Eligible || state.Reading != ActionReading.Live) return state;
        // Always visible is a layout filter. In isolation it says nothing about
        // the target of any sequence recipient.
        ConnectionTarget sample = SampleMode == DockSample.NoTarget ? ConnectionTarget.None :
            PreviewTarget == SpellTargetKind.Npc ? ConnectionTarget.Npc :
            PreviewTarget == SpellTargetKind.Player ? ConnectionTarget.Player : ConnectionTarget.Unknown;
        if (sample == ConnectionTarget.Unknown) return state;
        return state with { Eligibility = SequenceTarget(saved, sample, false) };
    }

    private void DescribeSample(C.Border tile, SpellWatch? spell, StandaloneButton? saved, string name)
    {
        var state = SampleState(spell, saved);
        string info = name + (spell == null ? "" : "  ·  " + spell.KeyLabel);
        if (state.Blocked || spell?.ShowCooldown == true) info += "\n" + state.Message;
        else info += "\nSample · Select to edit.";
        tile.ToolTip = info;
        W.Automation.AutomationProperties.SetHelpText(tile, info);
        if (state.Blocked && state.Eligibility != ActionEligibility.DisplayOnly) tile.Opacity = .68;
    }

    private void RenderSampleTimer(SpellOverlayWindow.SpellTile face, SpellWatch spell)
    {
        var state = SampleState(spell, null);
        face.SetReady(spell.ShowCooldown && state.CooldownReady);
        if (spell.ShowCooldown && state.CooldownSeconds is > 0)
        {
            face.Time.Text = AbilityAction.FormatCountdown(state.CooldownSeconds);
            face.Time.Foreground = PreviewBrush("#FFE0A5");
            face.Time.Visibility = W.Visibility.Visible;
            face.Border.Background = PreviewBrush("#303942");
            if (spell.View == OverlayButtonView.IconOnly)
            {
                face.Time.FontSize = 10;
                face.Time.Background = PreviewBrush("#303942");
                face.Time.TextAlignment = W.TextAlignment.Center;
                face.Time.VerticalAlignment = W.VerticalAlignment.Bottom;
                C.Panel.SetZIndex(face.Time, 2);
            }
        }
        else if (spell.TimerOnly) face.Time.Visibility = W.Visibility.Collapsed;
        else face.Time.Text = "—";
    }
}
