using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static void TestActionUndo(Action<bool, string> check, string output)
    {
        string path = output + ".action-undo.json";
        var first = new SpellWatch(111, "First", ClickKey: "Alt+1")
            { ActionId = "first", View = OverlayButtonView.Compact, ShowCompactName = false };
        var player = new SpellWatch(112, "Player", SpellTargetKind.Player) { ActionId = "player" };
        var last = new SpellWatch(113, "Last") { ActionId = "last" };
        var quick = new SpellDockGroup("quick", "Quick", SpellDockSide.Inline, ["heal"])
            { Placements = [new("heal", 0, 2) { View = OverlayButtonView.SpellList }] };
        string[] order = ["a:first", "b:quick:heal", "a:player", "a:last"];
        var main = new SpellOverlayDefinition("main", "Main", "Runa", [first, player, last],
            PersonaClass: "Shadowknight", DockGroups: [quick]) { ActionOrder = order };
        var linked = new SpellOverlayDefinition("linked", "Linked", "Fellwort",
            [first with { View = OverlayButtonView.SpellList, ShowCompactName = true }], PersonaClass: "Shaman");
        var dock = new SpellBarContainer("team", "Team", [main.Id, linked.Id]) { DockGroups = SpellDockTests.Groups() };
        var library = new SpellOverlayLibrary(3, [main, linked]) { ActionButtons = [first, player, last], Containers = [dock] };
        var bytes = SpellOverlayStore.Save(path, library, null);
        var manager = ColumnTestManager(path);
        try
        {
            void Undo() => manager.UndoColumn_Click(manager.UndoColumn, new());
            SpellOverlayDefinition Main() => manager.definitions.Single(b => b.Id == main.Id);
            string[] Keys() => ActionDocks.Items(Main()).Select(a => a.Key).ToArray();
            manager.savedDockButtons = SpellDockTests.Buttons();
            manager.SelectPreviewColumn(main.Id, ColumnView.Actions);
            manager.MovePreviewAction("a:last", 0);
            check(manager.UndoPanel.Visibility == W.Visibility.Visible && Keys().First() == "a:last" && Keys()[2] == "a:player",
                "A filtered move offers Undo without moving a hidden player-only spell.");
            manager.CommitColumnWidth(main.Id, 420);
            Undo();
            check(Keys().SequenceEqual(order) && Main().Width == 420 && manager.UndoPanel.Visibility == W.Visibility.Collapsed,
                "Undo restores the full mixed order and keeps unrelated column edits.");

            manager.SelectRule(0);
            manager.RemoveSpell_Click(manager, new());
            check(!Keys().Contains("a:first") && manager.DraftLibrary().ActionButtons!.Any(a => a.ActionId == "first"),
                "Removing a linked spell leaves its action definition available.");
            manager.SelectPreviewColumn(linked.Id, ColumnView.Actions);
            manager.SelectRule(0);
            manager.AbilityPanel.SpellAlias.Text = "Updated in another column";
            Undo();
            check(Keys().SequenceEqual(order) && Main().Spells[0] is
                { Alias: "Updated in another column", View: OverlayButtonView.Compact, ShowCompactName: false } &&
                manager.selected is { } current && current.Id == linked.Id && current.Spells[0].ShowCompactName,
                "A restored spell uses the latest shared behavior and its previous local size and label.");

            manager.SelectPreviewColumn(main.Id, ColumnView.Actions);
            manager.ReplaceUndoable(Main() with { DockGroups = [quick.WithLayout([])] });
            manager.savedDockButtons = [];
            Undo();
            check(!Keys().Contains("b:quick:heal") && manager.lastActionUndo != null && manager.StatusLabel.Text.Contains("saved button"),
                "An unavailable button blocks Undo without creating a broken placement.");
            manager.savedDockButtons = SpellDockTests.Buttons();
            Undo();
            check(Keys().SequenceEqual(order) && Main().DockGroups!.Single().Layout.Single() == quick.Layout.Single(),
                "Retry restores the original button ID, explicit row, local view and order.");

            manager.OpenSharedGroups(dock.Id, SpellDockSide.Bottom);
            var group = manager.SelectedDock!;
            manager.MoveDockGroup(group with { Side = SpellDockSide.Top });
            Undo();
            check(manager.SelectedDock?.Side == group.Side && manager.sharedGroupsSelected,
                "Undo returns a shared group to its original dock edge.");
            manager.MoveDockGroup(group.WithLayout([]));
            manager.UpdateDock(manager.SelectedDock! with { Name = "Later edit" });
            Undo();
            check(manager.SelectedDock is { Name: "Later edit", ButtonIds.Length: 0 } && manager.StatusLabel.Text.Contains("newer placements"),
                "Undo refuses to replace a group modified after removal.");
            manager.DismissUndo_Click(manager, new());
            check(manager.lastActionUndo == null && manager.UndoPanel.Visibility == W.Visibility.Collapsed &&
                File.ReadAllBytes(path).SequenceEqual(bytes), "Dismissing Undo clears the action and leaves preview-only data on disk alone.");
        }
        finally { manager.Close(); }
    }
}
