namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static ActionEligibility SpellTarget(SpellWatch watch, ConnectionTarget target) =>
        watch.TimerOnly ? ActionEligibility.Eligible : target == ConnectionTarget.Unknown ? ActionEligibility.TargetUnknown :
        watch.Target switch
        {
            SpellTargetKind.Player when target != ConnectionTarget.Player => ActionEligibility.PlayerRequired,
            SpellTargetKind.Npc when target != ConnectionTarget.Npc => ActionEligibility.NpcRequired,
            SpellTargetKind.Either when target == ConnectionTarget.None => ActionEligibility.TargetRequired,
            _ => ActionEligibility.Eligible
        };

    private static ActionEligibility SequenceTarget(StandaloneButton button, ConnectionTarget target, bool? playerPet)
    {
        if (button.TargetRequirement == TargetRequirement.Any && !button.StopOnTargetChange) return ActionEligibility.Eligible;
        if (target == ConnectionTarget.Unknown || target == ConnectionTarget.Npc && playerPet == null &&
            button.TargetRequirement != TargetRequirement.Any) return ActionEligibility.TargetUnknown;
        return button.TargetRequirement switch
        {
            TargetRequirement.Beneficial when target != ConnectionTarget.Player && playerPet != true => ActionEligibility.FriendlyRequired,
            TargetRequirement.Detrimental when target != ConnectionTarget.Npc || playerPet == true => ActionEligibility.EnemyRequired,
            _ when target == ConnectionTarget.None => ActionEligibility.TargetRequired,
            _ => ActionEligibility.Eligible
        };
    }

    private static ActionDisplayState ContextFor(CharacterConnection client)
    {
        string? detail = !client.Reading.Ready ? client.Reading.Detail : !client.Sending.Ready ? client.Sending.Detail : null;
        return new(client.ActionReading, client.ActionSender, Detail:detail);
    }

    private static ActionEligibility ColumnProblem(SpellOverlayDefinition bar, SpellBarContainer? dock, CharacterConnection client)
    {
        if (!bar.Enabled || dock?.Enabled == false) return ActionEligibility.Hidden;
        if (string.IsNullOrWhiteSpace(bar.Character)) return ActionEligibility.CharacterMissing;
        if (!string.IsNullOrEmpty(client.Persona) && !bar.MatchesPersona(client.Persona)) return ActionEligibility.WrongPersona;
        if (!(dock?.Locked ?? bar.Locked)) return ActionEligibility.Editing;
        return ActionEligibility.Eligible;
    }

    private static ActionDisplayState InspectSpell(SpellOverlayDefinition bar, SpellBarContainer? dock, SpellWatch watch,
        CharacterConnection client, SpellOverlayCatalog? catalog)
    {
        var context = ContextFor(client);
        var issue = ColumnProblem(bar, dock, client);
        if (issue == ActionEligibility.Eligible && client.Reading.Ready)
        {
            if (watch.PersonaClasses is { } classes && !classes.Contains(client.Persona, StringComparer.OrdinalIgnoreCase))
                issue = ActionEligibility.WrongPersona;
            else if (watch.HasAction) issue = SpellTarget(watch, client.Target);
        }
        var ability = client.Abilities?.Find(watch, catalog);
        var state = ActionDisplayState.Spell(watch, ability, context with { Eligibility = issue });
        if (state.Eligibility == ActionEligibility.BindingUnavailable && client.Abilities?.Problem is { } problem &&
            !client.Abilities.Sources.Any(a => SourceFor(a.Kind) == SourceFor(watch.Target)))
            return state with { Detail = problem };
        return state;
    }

    private static (string Message, bool Warning) InspectButton(SavedButton saved, DetectedClient[] roster,
        Func<string, CharacterConnection> resolve)
    {
        var button = saved.Value;
        var entry = SpellDockRules.Describe(button.Id, [saved], roster);
        var state = ActionDisplayState.Button(entry, button, roster);
        if (state.Blocked) return (state.Message, true);

        // Recipient targets can differ from the owning column's target. If
        // one fails, identify it instead of saying the entire button failed.
        var recipients = StandaloneButtons.Resolve(button, roster).Select(t => t.ProcessId).ToHashSet();
        var problems = new List<string>();
        foreach (var recipient in roster.Where(r => recipients.Contains(r.ProcessId)))
        {
            var client = resolve(recipient.Character.Name);
            var required = SequenceTarget(button, client.Target, client.IsPlayerPet);
            var status = new ActionDisplayState(Sender:client.ActionSender, Eligibility:required, Detail:client.Sending.Detail);
            if (status.Blocked) problems.Add(client.Name + " · " + status.Message);
        }
        if (problems.Count != 0)
        {
            string others = problems.Count > 1 ? $" (+{problems.Count - 1} more)" : "";
            return (problems[0] + others, true);
        }
        return (button.Preset == GroupCommand.Invite ? "Group command · Use from the character who should invite." :
            button.Preset != null ? "Group command · Use from a grouped character in EQ." :
            "Sender connected · " + (recipients.Count == 1 ? "1 matching character." : $"{recipients.Count} matching characters."), false);
    }

    // Called after selection and after the existing poll. A sample fixture
    // never supplies data to this path. Do not perform discovery or a game read.
    private void RefreshActionDiagnosis()
    {
        if (!initialized || closed || review || !runtimeInitialized || !OverlayReviewRoot.IsVisible) return;
        try { PresentActionDiagnosis(); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or InvalidDataException or IOException)
        {
            // Diagnosis is optional. A roster or saved action can change between
            // observations. Never close an overlay or interrupt a save for this.
            var panel = attached == null ? AbilityPanel.SpellDiagnosis : ButtonDiagnosis;
            panel.Show("Status unavailable. Refresh characters and reselect this action.", true);
            panel.ToolTip = error.Message;
        }
    }

    private void PresentActionDiagnosis()
    {
        AbilityPanel.SpellDiagnosis.ToolTip = ButtonDiagnosis.ToolTip = null;
        if (attached is { } edit)
        {
            var problem = SelectedContainer is { Enabled:false } ? ActionEligibility.Hidden :
                SelectedContainer is { Locked:false } ? ActionEligibility.Editing : ActionEligibility.Eligible;
            if (!edit.SharedDock && selected != null)
            {
                var owner = ConnectionForColumn(selected);
                problem = ColumnProblem(selected, SelectedContainer, owner);
                if (problem == ActionEligibility.Eligible && (!owner.Reading.Ready || !owner.Sending.Ready))
                {
                    ButtonDiagnosis.Show(ContextFor(owner).Message, true);
                    return;
                }
            }
            if (problem != ActionEligibility.Eligible)
            {
                ButtonDiagnosis.Show(new ActionDisplayState(Eligibility:problem).Message, true);
                return;
            }
            var current = savedDockButtons.FirstOrDefault(b => b.Value.Id == edit.Source.Value.Id);
            if (current == null) ButtonDiagnosis.Show(new ActionDisplayState(Eligibility:ActionEligibility.MissingAction).Message, true);
            else
            {
                var (message, warning) = InspectButton(current, detected, ConnectionFor);
                ButtonDiagnosis.Show(message, warning);
            }
            return;
        }
        if (selected == null || selectedRule is not SpellWatchChoice item || !CurrentChoice(item))
        {
            AbilityPanel.SpellDiagnosis.Show(null);
            return;
        }
        var status = InspectSpell(selected, SelectedContainer, item.Rule, ConnectionForColumn(selected), spellCatalog);
        AbilityPanel.SpellDiagnosis.Show(!status.Blocked && !item.Rule.ShowCooldown ? null : status.Message,
            status.Blocked && status.Eligibility != ActionEligibility.DisplayOnly);
    }
}
