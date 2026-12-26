#if !TEAMBAR_PUBLIC_RELEASE
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SetupWindow
{
    private void ReferenceDeletionSelfTest(Action<bool, string> check)
    {
        var button = selected!;
        var action = new SpellWatch(101, "Ward") { ActionId = "ward" };
        var column = new SpellOverlayDefinition("one", "Heals", "Runa", [action], PersonaClass: "Cleric",
            DockGroups: [new("inline", "Quick", SpellDockSide.Inline, [button.Id])]);
        var dock = new SpellBarContainer("party", "Party", ["one", "two"])
            { DockGroups = [new("edge", "Emergency", SpellDockSide.Top, [button.Id])] };
        var library = new SpellOverlayLibrary(3,
            [column, column with { Id = "two", Enabled = false }, column with { Id = "unplaced" }])
            { Containers = [dock], ActionButtons = [action] };
        var spells = ActionReferences.Spell(library, action);
        check(spells.Length == 3 && spells.Distinct().Count() == 3 && spells.Any(s => s.Contains("Saved columns"))
            && ActionReferences.Spell(library, action with { ActionId = "independent" }).Length == 0,
            "Usage follows shared IDs across disabled, same-name and unplaced columns, excluding independent copies.");
        var group = new ButtonGroup("reference-test", "Utilities", [new(button.Id, 0)]);
        groupDrafts.Add(group);
        Save(includeClients: false);
        var locations = ActionReferences.Button(library, CurrentTeam(), button.Document! with { Floating = true });
        check(locations.Length == 6 && locations.Distinct().Count() == 6 && locations.Contains("Party › Top Dock › Emergency"),
            "Count the shared edge once, plus inline placements, groups and floating controls.");

        string path = profilePath + ".reference-fixture.json";
        var originalPath = actionReferencePath;
        var originalConfirm = ConfirmDeletion;
        try
        {
            actionReferencePath = path;
            var revision = SpellOverlayStore.Save(path, library, null);
            int prompts = 0;
            ConfirmDeletion = (_, _) => { prompts++; return true; };
            void Delete() => DeleteLibraryItem_Click(new C.Button { DataContext = button }, new(C.Button.ClickEvent));
            Delete();
            check(prompts == 0 && standaloneDrafts.Contains(button) && ButtonUsage.Content is C.Expander { IsExpanded: true, ToolTip: string names }
                && names.Contains("Emergency") && names.Contains("Utilities"), "List live placements before allowing a shared button to be deleted.");

            var empty = new SpellOverlayLibrary(3, []) { Containers = [] };
            revision = SpellOverlayStore.Save(path, empty, revision);
            ConfirmDeletion = (_, _) => { revision = SpellOverlayStore.Save(path, library, revision); return true; };
            Delete();
            check(standaloneDrafts.Contains(button) && TeamEditing.Load(profilePath).Groups!.Single(g => g.Id == group.Id).Buttons.Length == 1,
                "A newly added placement during confirmation must block deletion and preserve groups.");
            SpellOverlayStore.Save(path, empty, revision);
            DeleteRequest? asked = null;
            ConfirmDeletion = (_, request) => { asked = request; return true; };
            string buttonPath = StandaloneButtons.PathFor(profilePath, button.Id);
            using (var busy = new FileStream(buttonPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                Delete();
            check(standaloneDrafts.Contains(button) && File.Exists(buttonPath)
                && TeamEditing.Load(profilePath).Groups!.Single(g => g.Id == group.Id).Buttons.Length == 1,
                "An archive failure restores saved group members and leaves the button available.");
            Delete();
            check(asked?.Explanation.Contains("Utilities") == true && !standaloneDrafts.Contains(button)
                && TeamEditing.Load(profilePath).Groups!.Single(g => g.Id == group.Id).Buttons.Length == 0,
                "Confirmation names affected groups and removes their references on disk.");
        }
        finally
        {
            ConfirmDeletion = originalConfirm;
            actionReferencePath = originalPath;
            referenceCache = null;
        }
        groupDrafts.Remove(groupDrafts.Single(g => g.Id == group.Id));
        Save(includeClients: false);
    }
}
#endif
