using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static void TestActionPicker(Action<bool,string> check, string output)
    {
        string path = output + ".reuse.json";
        var venom = new SpellWatch(140, "Venom", IconId:56, ClickKey:"Alt+2")
            { ActionId="venom", View=OverlayButtonView.Compact, ShowCompactName=false };
        var slow = new SpellWatch(141, "Slow", IconId:104, ClickKey:"Alt+1") { ActionId="slow" };
        var shield = new SpellWatch(142, "Harmshield", SpellTargetKind.Cooldown, IconId:46, ClickKey:"Alt+3") { ActionId="shield" };
        var first = new SpellOverlayDefinition("first", "Shaman", "Runa", [venom], PersonaClass:"Shaman");
        var second = new SpellOverlayDefinition("second", "Enchanter", "Alder", [slow], PersonaClass:"Enchanter") { ActionOrder=["a:slow"] };
        var third = new SpellOverlayDefinition("third", "Shadowknight", "Fellwort", [shield], PersonaClass:"Shadowknight");
        var lib = new SpellOverlayLibrary(3, [first,second,third]) { ActionButtons=[venom,slow,shield],
            Containers=[new("party","Party",["first","second","third"])] };
        var bytes = SpellOverlayStore.Save(path, lib, null);
        var m = ColumnTestManager(path);
        try
        {
            void Add() { m.AddAction_Click(m, new()); m.UpdateLayout(); }
            C.Button Find(string name, W.DependencyObject? host = null)
            {
                m.UpdateLayout();
                return OverlayTestControls(host ?? m.AddContent).OfType<C.Button>().Single(b => W.Automation.AutomationProperties.GetName(b) == name);
            }
            void Click(string name, W.DependencyObject? host = null)
            {
                var button = Find(name, host);
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));
                m.UpdateLayout();
            }
            void Capture(string name) => GroupEditorTests.Screenshot((W.FrameworkElement)m.Content, output + "." + name + ".png");
            m.savedDockButtons = SpellDockTests.Buttons();
            m.Width=1260; m.Height=810;
            m.Show();
            m.SelectPreviewColumn(second.Id, settings:false);
            m.SetCatalog(new(new Dictionary<int,string> { [147]="Venom cloud" }, "test", null));
            Add();
            check(Find("Key sequence").IsVisible && Find("Display-only tracking").IsVisible &&
                OverlayTestControls(m.AddContent).OfType<C.TextBlock>().Any(t => t.Text.Contains("manually")),
                "The offline picker keeps manual creation and explains unavailable live sources.");
            Capture("add-action");
            Click("Cancel");
            check(m.addPicker == null && m.Editor.IsEnabled && File.ReadAllBytes(path).SequenceEqual(bytes),
                "Canceling the picker leaves the library and its placement unchanged.");
            m.editorAbilities = new([new(486,"Venom strike",0,"Ctrl+A","Hotbar 2",60)]);
            Add();
            m.addPicker!.Search.Text="Venom";
            check(Find("Venom strike").IsVisible && Find("Venom cloud").IsVisible && Find("Venom").IsVisible,
                "One search finds a live AA, a catalog spell and a saved action.");
            Click("Use existing"); Click("Venom");
            Capture("reuse");
            check(Find("Add linked action").IsEnabled && Find("Make independent copy").IsEnabled,
                "A compatible saved action offers both link and copy.");
            Click("Add linked action");
            var linked = m.selected!.Spells.Last();
            check(m.addPicker == null && linked.ActionId == "venom" && m.CurrentRuleIndex == 1 && Find("Make independent here",m.SpellUsage).IsVisible,
                "Linking selects the shared action and offers local separation.");
            Capture("linked");
            Click("Make independent here",m.SpellUsage);
            var local = m.selected.Spells.Last();
            check(local.ActionId != null && local with {ActionId="venom"} == linked && local.ActionId != "venom" &&
                m.selected.ActionOrder!.SequenceEqual(new[]{"a:slow","a:"+local.ActionId}) &&
                m.definitions.Single(b=>b.Id=="first").Spells.Single().ActionId=="venom",
                "Making a spell independent keeps its order and presentation, leaving its source intact.");
            m.SelectPreviewColumn(third.Id,settings:false);
            Add(); Click("Use existing"); Click("Venom"); Click("Make independent copy");
            var copy = m.selected!.Spells.Last();
            check(copy.ActionId != null && copy.ActionId != "venom" && copy.ActionId != local.ActionId &&
                copy.ClickKey == venom.ClickKey && copy.SpellId == venom.SpellId,
                "An independent copy starts with the saved shortcut and a new identity.");
            Add(); Click("Use existing"); Click("Venom");
            check(!Find("Add linked action").IsEnabled && !Find("Make independent copy").IsEnabled,
                "A second placement of the same spell in the same section explains the conflict before saving.");
            Click("Create new");
            check(Find("Key sequence").IsVisible, "Create new returns to action types after searching.");
            Click("Use existing"); Click("Quick heal"); Click("Add linked action");
            check(m.AddFailure.IsVisible && m.AddFailure.Text.Length > 0 && m.addPicker != null &&
                m.selected.DockGroups is not { Length: > 0 } && File.ReadAllBytes(path).SequenceEqual(bytes),
                "A denied save keeps the error and picker visible without adding a phantom placement.");
            Click("Cancel");
            m.editorAbilities = new([new(486,"Venom strike",0,"Ctrl+A","Hotbar 2",60)]);
            Add(); Click("Display-only tracking");
            m.SpellSourceChoice.SelectedIndex = 3;
            m.AddSpell_Click(m, new());
            check(m.selected.Spells.Last() is {SpellId:486, Target:SpellTargetKind.AlternateAbility, HasAction:false},
                "Display-only tracking stays keyless even after choosing a live AA with a binding.");
        }
        finally { m.Close(); }

        // Exercise the normal file-backed path without loading the game-facing runtime.
        var disk = new SpellOverlayManagerWindow(path, userSettings:new MemoryUserSettingsStore())
            { overlaysHidden=true, ReadDockButtons=() => [] };
        try
        {
            disk.SelectPreviewColumn(second.Id, settings:false);
            disk.LinkAbility(second.Id,venom);
            SpellOverlayLibrary Load() => SpellOverlayStore.Load(path).Library;
            var shared = Load();
            check(ActionReferences.Spell(shared,venom).Length == 2 && disk.CurrentRuleIndex == 1,
                "Linking persists both locations and selects the new placement after reconciliation.");
            disk.DetachAbility(second.Id,venom.ActionId!);
            var own = Load().Overlays.Single(b => b.Id == second.Id).Spells.Last();
            check(own.ActionId != venom.ActionId && own.ActionId != null &&
                ActionReferences.Spell(Load(),venom).Length == 1 && disk.selected!.Spells.Last().ActionId == own.ActionId,
                "The independent identity survives a library reload and stays selected.");
            disk.SelectPreviewColumn(third.Id,settings:false);
            var external = SpellOverlayStore.Save(path, Load() with { Overlays=Load().Overlays.Select(b =>
                b.Id == first.Id ? b with { Name="Updated elsewhere" } : b).ToArray() }, File.ReadAllBytes(path));
            bool rejected = false;
            try { disk.LinkAbility(third.Id, venom, copy:true); }
            catch (IOException) { rejected = true; }
            check(rejected && disk.selected!.Spells.Length == 1 && disk.savedLibrary.ActionButtons!.Length == 4 &&
                File.ReadAllBytes(path).SequenceEqual(external),
                "A conflicting disk edit blocks a copy before it changes the registry or the selected column.");
        }
        finally { disk.exiting=true; disk.Close(); }
    }
}
