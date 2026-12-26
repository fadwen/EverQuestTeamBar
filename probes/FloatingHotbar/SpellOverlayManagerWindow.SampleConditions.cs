using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // The preview shows ready abilities. The target filter only affects the example, never live input.
    private ActionDisplayState SampleState(SpellWatch? spell, StandaloneButton? saved)
    {
        var state = new ActionDisplayState(Sample: true);
        if (spell != null)
            return state with { CooldownSeconds = 0, Eligibility = spell.HasAction ? ActionEligibility.Eligible : ActionEligibility.DisplayOnly };
        if (saved == null) return state with { Eligibility = ActionEligibility.MissingAction };
        var target = PreviewTarget switch
        {
            SpellTargetKind.Npc => ConnectionTarget.Npc,
            SpellTargetKind.Player => ConnectionTarget.Player,
            _ => ConnectionTarget.Unknown
        };
        return target == ConnectionTarget.Unknown ? state : state with { Eligibility = SequenceTarget(saved, target, false) };
    }

    private void DescribeSample(C.Border tile, SpellWatch? spell, StandaloneButton? saved, string name)
    {
        var state = SampleState(spell, saved);
        string info = name + (spell == null ? "" : "  ·  " + spell.KeyLabel);
        if (saved?.Cooldown is { } watch) info += $"\nReuse timer · {watch.Character} · {watch.Name}";
        if (state.Blocked || spell?.ShowCooldown == true) info += "\n" + state.Message;
        else info += "\nSample · Select to edit.";
        tile.ToolTip = info;
        W.Automation.AutomationProperties.SetHelpText(tile, info);
        if (state.Blocked && state.Eligibility != ActionEligibility.DisplayOnly) tile.Opacity = .68;
    }

    private static void PreviewReuse(ButtonCooldown _, SpellOverlayWindow.SpellTile tile) => tile.SetTimer(0);

    private static void RenderSampleTimer(SpellOverlayWindow.SpellTile face, SpellWatch spell) =>
        face.SetTimer(0, spell.ShowCooldown, spell.TimerOnly ? null : "—");
}
