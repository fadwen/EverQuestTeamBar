namespace TeamBar;

internal static class DockColumnCopyTests
{
    internal static void Run(Action<bool, string> check, string output)
    {
        var spell = new SpellWatch(101, "Slow", ClickKey: "Alt+1", Alternatives: [new(102, "Other slow")])
            { ActionId = "slow", HiddenEffects = [103], View = OverlayButtonView.Compact };
        var original = new SpellOverlayDefinition("source", "Support", "Alder", [spell], Width: 318,
            PersonaClass: "Shaman", DockGroups:
            [
                new("team:one", "Team", SpellDockSide.Inline, ["assist", "heal"], Columns: 2,
                    Placements: [new("assist", 0, 1) { View = OverlayButtonView.IconOnly }, new("heal", 1, 0)])
                    { ColumnNames = ["Attacks", "Heals"] },
                new("two", "Second", SpellDockSide.Inline, ["assist"])
            ])
        {
            ColumnGroup = "Legacy", ColumnOrder = 3, ShowNameplateResources = false,
            ActionOrder = ["b:two:assist", "a:slow", "b:team:one:assist", "b:team:one:heal"]
        };
        var copy = DockColumnCopies.Duplicate(original, "Support copy");
        check(copy.Id != original.Id && copy.Name == "Support copy" && copy.ColumnGroup is null && copy.ColumnOrder == 0
            && copy.Width == 318 && !copy.ShowNameplateResources && copy.CharacterPersona == original.CharacterPersona,
            "Duplicate retains character and appearance while starting with its own column identity.");
        var groups = copy.DockGroups!;
        check(groups.Select(g => g.Id).Concat(original.DockGroups!.Select(g => g.Id)).Distinct().Count() == 4
            && !ReferenceEquals(copy.Spells[0].Alternatives, spell.Alternatives)
            && !ReferenceEquals(copy.Spells[0].HiddenEffects, spell.HiddenEffects)
            && !ReferenceEquals(groups[0].Placements, original.DockGroups![0].Placements)
            && !ReferenceEquals(groups[0].ColumnNames, original.DockGroups![0].ColumnNames),
            "The copied groups have fresh IDs and their mutable arrays are independent.");
        var firstDock = new SpellBarContainer("first", "First", [original.Id])
            { DockGroups = [new("shared", "Support", SpellDockSide.Bottom, ["heal"])] };
        var saved = new SpellOverlayLibrary(3, [original]) { ActionButtons = [spell], Containers = [firstDock] };
        var draft = saved with
        {
            Overlays = [original, copy],
            Containers = [firstDock, new("second", "Second", [copy.Id])]
        };
        var path = output + ".column-copy.json";
        SpellOverlayStore.Save(path, ActionDocks.Compose(saved, draft), null);
        var loaded = SpellOverlayStore.Load(path).Library;
        check(loaded.ActionButtons is [{ ActionId: "slow" }] && loaded.Containers![0].DockGroups is [{ Id: "shared" }]
            && loaded.Containers![1].DockGroups is [] && SpellContainers.Active(loaded).Select(b => b.Id).SequenceEqual([original.Id, copy.Id]),
            "Duplicating into a new dock leaves shared controls in the original dock and preserves linked actions after reload.");
        var restored = loaded.Overlays[1];
        var items = ActionDocks.Items(restored);
        check(items.Select(a => a.Key).SequenceEqual([ActionDocks.ButtonKey(groups[1].Id, "assist"), "a:slow",
                ActionDocks.ButtonKey(groups[0].Id, "assist"), ActionDocks.ButtonKey(groups[0].Id, "heal")])
            && items[2].Placement is { Column: 0, Row: 1, View: OverlayButtonView.IconOnly }
            && items[2].Group!.ColumnNames!.SequenceEqual(["Attacks", "Heals"]),
            "Mixed order, placement style and row gaps survive reload even with the same button in two copied groups.");
        var updated = ActionDocks.SetView(restored, items[1], OverlayButtonView.SpellList);
        var synced = ActionDocks.Sync(updated, original with { Spells = [spell with { ClickKey = "Alt+2" }] });
        check(synced.Spells[0] is { ClickKey: "Alt+2", View: OverlayButtonView.SpellList }
            && original.Spells[0].View == OverlayButtonView.Compact,
            "Linked shortcut changes propagate but each copy keeps its own placement style.");
    }
}
