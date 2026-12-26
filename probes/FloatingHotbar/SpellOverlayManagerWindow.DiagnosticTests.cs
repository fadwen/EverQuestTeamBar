using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestDisplayStates(Action<bool,string> check)
    {
        var before = DraftLibrary();
        var bytes = File.ReadAllBytes(path);
        var current = StatusLabel.Text;
        var previousSelection = SelectedContainer?.Id;
        var oldTarget = PreviewTarget;
        var client = new CharacterConnection("Fellwort", "Shaman", new(true,"Live",""), new(true,"Connected",""),
            ConnectionTarget.Npc, new([new(111,"Malo",2,"Alt+2","Gem 2",134)]));
        var column = definitions.Single(b => b.Character == client.Name);
        var spell = column.Spells.Single(s => s.SpellId == 111);
        ActionDisplayState Inspect(CharacterConnection c, SpellWatch? rule = null) =>
            InspectSpell(column, SelectedContainer, rule ?? spell, c, null);
        var cooldown = Inspect(client);
        check(cooldown is { Blocked:true, CooldownReady:false } && cooldown.Message.Contains("2:14") &&
            Inspect(client,spell with { ShowCooldown=false }).Blocked, "A current timer explains the wait even if the timer is visually hidden.");
        var fresh = client with { Abilities = new([new(111,"Malo",2,"Alt+2","Gem 2",0)]) };
        check(Inspect(fresh) is { Blocked:false, CooldownReady:true } &&
            Inspect(fresh with { Abilities=null }) is { Blocked:false, CooldownReady:false } &&
            Inspect(fresh with { Reading=ConnectionState.Read(ActionReading.Stale,"Stale","") }) is { Blocked:true, CooldownReady:false },
            "Unknown, stale and confirmed zero-second cooldowns have distinct states.");
        var failed = fresh with { Sending=ConnectionState.Failure(InputConnectionProblems.Describe(new UnauthorizedAccessException()),true,"test") };
        var rejected = Inspect(failed);
        check(rejected is { Blocked:true, CooldownReady:true } && rejected.Message.Contains("Windows") && !rejected.Message.Contains("Retrying") &&
            Inspect(fresh with { Persona="Bard" }).Eligibility == ActionEligibility.WrongPersona &&
            Inspect(fresh with { Target=ConnectionTarget.Player }).Eligibility == ActionEligibility.NpcRequired,
            "A ready cooldown does not imply a usable sender, matching persona or correct target.");
        check(Inspect(fresh with { Abilities = null }, spell with { AutoKey=true, ClickKey=null }).Eligibility == ActionEligibility.BindingUnavailable &&
            Inspect(fresh, spell with { AutoKey=false,ClickKey=null }).Eligibility == ActionEligibility.DisplayOnly,
            "Missing automatic bindings and intentional display-only watches have different fixes.");
        var aa = new AbilityAction(486, "Sample AA", 0, null, "Unbound AA", 0) { CanUseCommand = true };
        var aaRule = new SpellWatch(aa.Id, aa.Name, SpellTargetKind.AlternateAbility) { AutoKey = true };
        var unbound = fresh with { Abilities = new([aa]), Target = ConnectionTarget.None };
        var commandState = Inspect(unbound, aaRule);
        check(!commandState.Blocked && commandState.Message.Contains("command") && commandState.Message.Contains("Enter") &&
            Inspect(unbound with { Abilities = new([aa with { CanUseCommand = false }]) }, aaRule).Eligibility == ActionEligibility.BindingUnavailable &&
            Inspect(unbound with { Abilities = new([aa with { Seconds = 10 }]) }, aaRule).Blocked &&
            !Inspect(unbound, aaRule with { AutoKey = false, ClickKey = "Alt+5" }).Message.Contains("command") &&
            Inspect(unbound, aaRule with { AutoKey = false }).Eligibility == ActionEligibility.DisplayOnly,
            "A verified unbound AA uses a command without a target. Cooldowns, ambiguous bindings and manual modes keep their existing behavior.");
        foreach (var eligibility in Enum.GetValues<ActionEligibility>().Where(x=>x!=ActionEligibility.Eligible))
        {
            var state = new ActionDisplayState(Eligibility:eligibility);
            check(state.Blocked && state.Reason.Length > 0 && state.NextStep.Length > 0,
                $"The {eligibility} state gives an explanation and next step.");
        }
        var saved = SpellDockTests.Buttons()[0];
        var filtered = saved with { Value = saved.Value with { TargetRequirement=TargetRequirement.Detrimental } };
        var recipients = InspectButton(filtered, SpellDockTests.Clients(), name => fresh with
            { Name=name, Target=name=="Runa" ? ConnectionTarget.Player : ConnectionTarget.Npc, IsPlayerPet=false });
        check(recipients.Warning && recipients.Message.StartsWith("Runa") &&
            SequenceTarget(filtered.Value, ConnectionTarget.Npc,true) == ActionEligibility.EnemyRequired &&
            SequenceTarget(filtered.Value, ConnectionTarget.Npc,null) == ActionEligibility.TargetUnknown,
            "Sequence explanations identify the affected recipient without assuming a pet is an NPC.");
        var disconnected = Inspect(fresh with { Sending = new(false,"Disconnected","") });
        check(disconnected is { Blocked:true, CooldownReady:true } &&
            Inspect(fresh with { Reading=ConnectionState.Read(ActionReading.Offline,"Offline","") })
                is { Blocked:true, CooldownReady:false },
            "A disconnected sender preserves a verified ready timer while an offline reader cannot claim readiness.");
        var header = OverlayTestControls(PreviewHeader).ToArray();
        check(!header.OfType<C.ComboBox>().Any() && !header.OfType<C.TextBlock>().Any(t=>t.Text=="Sample") &&
            header.OfType<C.RadioButton>().Select(b=>b.Content as string).SequenceEqual(new[] { "NPC", "Player", "Always visible" }),
            "The dock preview keeps all three target filters without a sample state selector.");
        try
        {
            PreviewAlways.IsChecked = true;
            UpdateLayout();
            check(PreviewTarget == SpellTargetKind.Cooldown && columnTiles.Values.SelectMany(t=>t)
                .All(t=>t.Tag is DockAction { Ability:null or { TimerOnly:true } }),
                "Always visible leaves only persistent actions in the preview.");
            PreviewPlayer.IsChecked = true;
            UpdateLayout();
            check(columnTiles.Count == 3 && OverlayTestControls(ActionRows).OfType<C.Button>()
                .Any(b=>b.IsEnabled && W.Automation.AutomationProperties.GetName(b)=="Edit column Fellwort"),
                "Changing the preview target keeps character nameplates selectable.");
        }
        finally
        {
            (oldTarget == SpellTargetKind.Player ? PreviewPlayer : oldTarget == SpellTargetKind.Cooldown ? PreviewAlways : PreviewNpc).IsChecked = true;
            UpdateLayout();
        }
        check(!dirty && previousSelection == SelectedContainer?.Id && PreviewTarget == oldTarget && StatusLabel.Text == current &&
            File.ReadAllBytes(path).SequenceEqual(bytes) && before.Overlays.SequenceEqual(DraftLibrary().Overlays) &&
            !floating.Any() && !AbilityPanel.SpellDiagnosis.IsVisible && !ButtonDiagnosis.IsVisible,
            "Changing preview targets leaves the draft, saved settings, real status, selection and input runtime alone.");
    }
}
