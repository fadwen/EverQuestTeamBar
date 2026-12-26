using System.Text.Json;
using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestAlternativesEditor(Action<bool, string> check)
    {
        var originalDefinitions = definitions.ToArray();
        var originalSelected = selected;
        var originalLibrary = savedLibrary;
        var originalSource = spellSource;
        var originalNames = spellNames;
        var originalCatalog = spellCatalog;
        var originalResults = SearchResults.ItemsSource;
        int originalResultIndex = SearchResults.SelectedIndex;
        bool originalDirty = dirty;
        LocalSpellRecord[] records = [
            new(930001, "Fixture slow", 100, 5, 56, 9300, 1, true, []),
            new(930002, "Fixture slow Rk. II", 100, 5, 56, 9300, 5, true, []),
            new(930003, "Fixture bite", 100, 5, 104, 9400, 1, true, []),
            new(930004, "Fixture bite Rk. II", 100, 5, 104, 9400, 5, true, []),
            new(930005, "Fixture cripple", 100, 5, 56, 9500, 1, true, [])];
        var names = new SpellNames(records.ToDictionary(r => r.Id, r => r.Name), "alternatives-editor-fixture", null,
            records.ToDictionary(r => r.Id));
        var primary = new SpellWatch(930001, "My slow", SpellTargetKind.Either, SpellCasterKind.Anyone,
            false, 56, true, ["Shaman"], "Alt+6");
        var other = new SpellWatch(930003, "Independent bite", ClickKey: "Ctrl+F1");
        var fixture = new SpellOverlayDefinition("alternatives-editor-fixture", "Alternatives fixture", "Fixture", [primary, other],
            X: .17, Y: .63, Width: 517, Opacity: .71, Locked: false, Scale: 1.37);
        void Pick(int id)
        {
            var choice = SearchChoice(id, names.Names.GetValueOrDefault(id) ?? "Additional spell " + id, 56);
            SearchResults.ItemsSource = new[] { choice }; SearchResults.SelectedIndex = 0;
        }
        void Add(int id) { AbilityPanel.ChooseAlternative!(); Pick(id); AddAlternative_Click(this, new()); }
        void Remove(int id) => AbilityPanel.RemoveAlternative_Click(new C.Button { Tag = id }, new());
        try
        {
            definitions.Add(fixture); OverlayList.SelectedItem = fixture; SetCatalog(names); dirty = false;
            Pick(930003); SelectRule(-1);
            check(!AddAlternativeButton.IsEnabled && !AbilityPanel.AlternativeEditor.IsEnabled,
                "alternatives require a selected watched rule");
            AddAlternative_Click(this, new());
            check(ReferenceEquals(selected, fixture) && !dirty, "adding without a watched rule cannot alter the draft");
            SelectRule(0);
            AbilityPanel.ChooseAlternative!();
            SpellSearch.Text = "930003";
            check(SpellSourceChoice.Visibility == W.Visibility.Collapsed && NewActionOptions.Visibility == W.Visibility.Collapsed
                && AddAlternativeButton.IsEnabled && SearchResults.SelectedItem is SpellSearchChoice { Id: 930003 },
                "The separate alternative lookup finds unmemorized effects without offering to create an action.");
            AddAlternative_Click(this, new());
            check(selected!.Spells[0].Alternatives is [{ SpellId: 930003, Name: "Fixture bite", IconId: 104 }],
                "adding an alternative retains the explicitly selected spell name, ID and icon");
            check((selected.Spells[0] with { Alternatives = null }) == primary,
                "adding an alternative preserves primary rule settings");
            check(selected.Spells[1] == other, "adding an alternative preserves other watched rows");
            check(dirty && CurrentRuleIndex == 0, "adding an alternative marks its selected watched rule dirty");
            check(ConfigureTab.IsSelected && !choosingAlternative, "Adding an alternative returns to the original action settings.");
            check(AlternativeTarget.Text.Contains(primary.Name), "adding an alternative retains the explicit watched-rule destination");
            check(AbilityPanel.AlternativeList.Items.OfType<SpellSearchChoice>().Single() is { Image: not null }
                && AbilityPanel.AlternativeEditor.IsExpanded && AbilityPanel.AlternativeTitle.Text.EndsWith("(1)"),
                "alternative names retain their installed icons and replace the empty hint");
            var withOneAlternative = selected;
            foreach (int duplicate in new[] { 930001, 930002, 930003, 930004 })
            {
                dirty = false; Add(duplicate);
                check(ReferenceEquals(selected, withOneAlternative) && !dirty && StatusLabel.Text.Contains("already counts"),
                    "alternatives reject exact or verified-rank duplicates of the primary and alternatives: " + duplicate);
            }
            Add(930005); var approved = selected!;
            Pick(930005);
            AddSpell_Click(this, new());
            check(selected!.Spells.Length == 3 && selected.Spells[2].SpellId == 930005
                && selected.Spells[0].Alternatives!.Length == 2,
                "a configured alternative may also be added as an independent watched row");
            SelectRule(0);
            Remove(930003);
            check(selected!.Spells[0].Alternatives is [{ SpellId: 930005 }] && selected.Spells[0].ClickKey == primary.ClickKey
                && selected.Spells[1] == other && dirty,
                "removing one alternative preserves the remaining choice, primary click key and independent row");
            Remove(930005);
            check(selected!.Spells[0].Alternatives is null && AbilityPanel.AlternativeList.Items.Count == 0
                && AbilityPanel.AlternativeTitle.Text == "Alternative spells",
                "removing the final alternative restores the ordinary watched rule");

            Replace(approved); LoadEditor();
            SetCatalog(names with { Sha256 = "refreshed-alternatives-fixture" });
            OverlayName.Text = "Renamed alternatives";
            AbilityPanel.CasterChoice.SelectedIndex = 0; TestRecordSpellKey("PageDown", System.Windows.Input.ModifierKeys.Alt);
            var firstKey = ActionDocks.Items(selected!).First().Key;
            MovePreviewAction(firstKey, 1);
            MovePreviewAction(firstKey, 0);
            check(selected!.Spells[0].Alternatives!.SequenceEqual(approved.Spells[0].Alternatives!)
                && selected.Spells[0].Caster == SpellCasterKind.Mine && selected.Spells[0].ClickKey == "Alt+PageDown"
                && selected.X == fixture.X && selected.Y == fixture.Y && selected.Width == fixture.Width
                && selected.Opacity == fixture.Opacity && selected.Scale == fixture.Scale && selected.Locked == fixture.Locked,
                "catalog refresh, renaming, caster/key edits and reordering preserve alternatives and saved layout");

            string fixturePath = Path.Combine(Path.GetTempPath(), "team-bar-alternatives-editor-" + Guid.NewGuid().ToString("N"), "spell-overlays.json");
            byte[] bytes = SpellOverlayStore.Save(fixturePath, new(1, [selected!]), null);
            var loaded = SpellOverlayStore.Load(fixturePath).Library;
            check(JsonSerializer.Serialize(loaded.Overlays[0], SpellOverlayStore.Json) == JsonSerializer.Serialize(selected, SpellOverlayStore.Json),
                "the editor's alternatives persist with primary settings and layout in an isolated profile");
            savedLibrary = loaded; Remove(930003);
            check(dirty, "removing a saved alternative marks only the editor draft dirty");
            RestoreSavedDraft();
            check(!dirty && selected!.Spells[0].Alternatives!.Length == 2
                && File.ReadAllBytes(fixturePath).SequenceEqual(bytes),
                "discard restores saved alternatives without writing the profile");

            Replace(fixture); LoadEditor();
            for (int i = 0; i < 12; i++) Add(930100 + i);
            var full = selected; dirty = false; Add(930112);
            check(ReferenceEquals(selected, full) && selected!.Spells[0].Alternatives!.Length == 12 && !dirty
                && StatusLabel.Text.Contains("12 alternatives"), "the editor bounds alternative lists without losing the current draft");
            SelectRule(1);
            check(AbilityPanel.AlternativeList.Items.Count == 0 && AlternativeTarget.Text.Contains(other.Name),
                "switching watched rows updates the alternative list and explicit destination");
            RemoveSpell_Click(this, new()); RemoveSpell_Click(this, new());
            check(!AddAlternativeButton.IsEnabled && AbilityPanel.AlternativeList.Items.Count == 0,
                "deleting all watched rows clears and disables alternative controls");
        }
        finally
        {
            spellSource = originalSource; spellNames = originalNames; spellCatalog = originalCatalog; savedLibrary = originalLibrary;
            loading = true; definitions.Clear();
            foreach (var definition in originalDefinitions) definitions.Add(definition);
            selected = originalSelected; OverlayList.SelectedItem = originalSelected;
            loading = false; LoadEditor();
            SearchResults.ItemsSource = originalResults; SearchResults.SelectedIndex = originalResultIndex;
            dirty = originalDirty;
        }
    }
}
