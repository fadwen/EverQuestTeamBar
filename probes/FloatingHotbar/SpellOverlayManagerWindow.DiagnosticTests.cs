using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestDisplayStates(Action<bool,string> check, string output)
    {
        var before = DraftLibrary();
        var bytes = File.ReadAllBytes(path);
        var current = StatusLabel.Text;
        var previousSelection = SelectedContainer?.Id;
        var old = SampleCondition.SelectedIndex;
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
        void Sample(DockSample mode)
        {
            SampleCondition.SelectedIndex = (int)mode;
            UpdateLayout();
        }
        bool ReadyMarker() => OverlayTestControls(ActionRows).OfType<C.Border>().Any(b => b.IsVisible &&
            W.Automation.AutomationProperties.GetName(b) == "Ready");
        try
        {
            Sample(DockSample.NoTarget);
            check(!SampleTargetControls.IsEnabled && columnTiles.Values.SelectMany(t=>t).All(t=>t.Tag is DockAction { Ability:null or { TimerOnly:true } }) &&
                OverlayTestControls(ActionRows).OfType<C.TextBlock>().Any(t=>t.Text=="No target"),
                "No target leaves only persistent actions and clears sample target HP.");
            Sample(DockSample.PersonaHidden);
            check(columnTiles.Count == 3 && OverlayTestControls(ActionRows).OfType<C.Button>()
                .Any(b=>b.IsEnabled && W.Automation.AutomationProperties.GetName(b)=="Edit column Fellwort"),
                "Persona-hidden sample columns keep selectable nameplates.");
            Sample(DockSample.Offline);
            check(!ReadyMarker() && SampleExplanation.Text.Contains("offline") &&
                columnTiles.Values.SelectMany(t=>t).All(t=>t.ToolTip.ToString()!.Contains("Sample")),
                "The offline sample cannot show a ready check or claim to be live.");
            Sample(DockSample.InputUnavailable);
            check(ReadyMarker() && columnTiles.Values.SelectMany(t=>t).Any(t=>t.ToolTip.ToString()!.Contains("not connected")),
                "A sample disconnected sender is independent of the cooldown check.");
            Sample(DockSample.Cooldown);
            check(!ReadyMarker() && OverlayTestControls(ActionRows).OfType<C.TextBlock>().Any(t=>t.IsVisible && t.Text=="2:14"),
                "The cooldown sample shows remaining time on the actual tile and suppresses the green check.");
            GroupEditorTests.Screenshot((W.FrameworkElement)Content, output + ".sample-cooldown.png");
        }
        finally { SampleCondition.SelectedIndex = old; UpdateLayout(); }
        check(!dirty && previousSelection == SelectedContainer?.Id && PreviewTarget == oldTarget && StatusLabel.Text == current &&
            File.ReadAllBytes(path).SequenceEqual(bytes) && before.Overlays.SequenceEqual(DraftLibrary().Overlays) &&
            !floating.Any() && !SpellDiagnosis.IsVisible && !ButtonDiagnosis.IsVisible,
            "Cycling all sample conditions leaves the draft, saved settings, real status, selection and input runtime alone.");
    }
}
