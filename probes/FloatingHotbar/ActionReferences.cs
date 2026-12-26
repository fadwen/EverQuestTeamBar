namespace TeamBar;

// Count saved placements, including hidden or unplaced columns. Projecting a
// dock onto its active characters would multiply its shared controls and omit
// offline characters. The reusable definition itself is never a placement.
internal static class ActionReferences
{
    internal static string Summary(string[] locations) =>
        locations.Length == 1 ? "Used in 1 place" : $"Used in {locations.Length} places";

    internal static string[] Spell(SpellOverlayLibrary library, SpellWatch action)
    {
        var docks = SpellContainers.From(library);
        return NumberDuplicates(library.Overlays
            .Where(bar => bar.Spells.Any(rule => action.ActionId != null
                ? rule.ActionId == action.ActionId : ReferenceEquals(rule, action)))
            .Select(bar => ColumnLabel(docks, bar)));
    }

    internal static string[] Button(SpellOverlayLibrary library, TeamDefinition team, StandaloneButton button)
    {
        string[] placements = [.. DockButton(library, button.Id), .. GroupButton(team, button.Id)];
        return button.Floating ? [.. placements, "Floating button"] : placements;
    }

    internal static string[] GroupButton(TeamDefinition team, string id) =>
        NumberDuplicates((team.Groups ?? []).Where(g => g.Buttons.Any(p => p.ButtonId == id))
            .Select(g => "Button group · " + g.ManagementName));

    internal static string[] DockButton(SpellOverlayLibrary library, string id)
    {
        var docks = SpellContainers.From(library);
        var names = new List<string>();
        foreach (var bar in library.Overlays)
            foreach (var group in bar.DockGroups ?? [])
                if (group.ButtonIds.Contains(id))
                    names.Add(ColumnLabel(docks, bar) + " › " + group.EditorName);
        foreach (var dock in docks)
            foreach (var group in dock.DockGroups ?? [])
                if (group.ButtonIds.Contains(id))
                    names.Add($"{dock.Name} › {SpellDockGroup.EdgeLabel(group.Side, group.Name)}");
        return NumberDuplicates(names);
    }

    private static string ColumnLabel(SpellBarContainer[] docks, SpellOverlayDefinition bar)
    {
        var dock = docks.FirstOrDefault(d => d.BarIds.Contains(bar.Id));
        return $"{dock?.Name ?? "Saved columns"} › {bar.EditorName} ({bar.CharacterPersona})";
    }

    private static string[] NumberDuplicates(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return names.Select(name =>
        {
            var label = name;
            int suffix = 2;
            while (!seen.Add(label)) label = $"{name} ({suffix++})";
            return label;
        }).ToArray();
    }
}
