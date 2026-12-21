namespace TeamBar;

// Containers own placement; saved bars own character/persona, spells and actions.
internal sealed record SpellBarContainer(string Id, string Name, string[] BarIds, bool Enabled = true,
    bool FollowCharacterWindow = false, OverlayDesktopPosition? FreePosition = null,
    double X = .5, double Y = .2, double Scale = 1, bool Locked = true, ScreenPosition[]? Screens = null)
{
    public SpellDockGroup[]? DockGroups { get; init; }
    public bool TightSpacing { get; init; }
    public bool ShowNameplateResources { get; init; } = true;
    public bool ShowTargetNameplate { get; init; } = true;
}

internal static class SpellContainers
{
    internal static SpellBarContainer[] From(SpellOverlayLibrary library) => library.Containers ??
        library.Overlays.GroupBy(SpellColumnLayout.Key).Select(group =>
        {
            var bars = group.OrderBy(b=>b.ColumnOrder).ThenBy(b=>b.Id,StringComparer.Ordinal).ToArray(); var first = bars[0];
            string id = "container-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(first.Id)))[..24].ToLowerInvariant();
            return new SpellBarContainer(id, string.IsNullOrWhiteSpace(first.ColumnGroup) ? first.EditorName : first.ColumnGroup, bars.Select(b=>b.Id).ToArray(),
                true, first.FollowCharacterWindow, first.FreePosition, first.X, first.Y, first.Scale, first.Locked, first.Screens);
        }).ToArray();
    internal static SpellOverlayDefinition[] Active(SpellOverlayLibrary library) => From(library).Where(c=>c.Enabled)
        .SelectMany(c=>c.BarIds.Select((id,index)=>Project(library.Overlays.Single(b=>b.Id==id), c,index))).Where(b=>b.Enabled).ToArray();
    internal static SpellOverlayDefinition Project(SpellOverlayDefinition bar, SpellBarContainer container, int index) => bar with
    { ShowNameplateResources = bar.UseDockNameplates ? container.ShowNameplateResources : bar.ShowNameplateResources,
        ShowTargetNameplate = bar.UseDockNameplates ? container.ShowTargetNameplate : bar.ShowTargetNameplate,
        TightSpacing=container.TightSpacing, ColumnGroup = container.Id, ColumnOrder = index, FollowCharacterWindow = container.FollowCharacterWindow,
        FreePosition = container.FreePosition, X = container.X, Y = container.Y, Scale = container.Scale, Locked = container.Locked, Screens = container.Screens,
        DockGroups = container.DockGroups is null ? bar.DockGroups : [..bar.DockGroups ?? [], ..container.DockGroups] };
    internal static SpellOverlayLibrary Normalize(SpellOverlayLibrary library)
    {
        if(library.Containers is null) return library;
        var bars=library.Overlays.ToArray();bool changed=false;
        var containers=library.Containers.Select(c=>
        {
            var groups=(c.DockGroups ?? []).ToList();
            foreach(var id in c.BarIds)
            {
                int index=Array.FindIndex(bars,b=>b.Id==id);if(index<0) continue;
                var external=(bars[index].DockGroups ?? []).Where(g=>g.Side!=SpellDockSide.Inline).ToArray();
                foreach(var group in external)
                {
                    // Identical copied edge groups become one shared placement; distinct groups survive.
                    string Shape(SpellDockGroup g)=>System.Text.Json.JsonSerializer.Serialize(g with { Id="" });
                    if(groups.Any(g=>Shape(g)==Shape(group))) continue;
                    var value=group;
                    if(groups.Any(g=>g.Id==value.Id) || bars.Any(b=>(b.DockGroups ?? []).Any(g=>g.Side==SpellDockSide.Inline && g.Id==value.Id)))
                        value=value with { Id="outer-"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id+":"+group.Id)))[..24].ToLowerInvariant() };
                    groups.Add(value);
                }
                if(external.Length>0) { bars[index]=bars[index] with { DockGroups=bars[index].DockGroups!.Where(g=>g.Side==SpellDockSide.Inline).ToArray() };changed=true; }
            }
            if(c.DockGroups is null || !groups.SequenceEqual(c.DockGroups)) { changed=true;return c with { DockGroups=groups.ToArray() }; }
            return c;
        }).ToArray();
        return changed?library with { Overlays=bars,Containers=containers }:library;
    }
    internal static SpellOverlayDefinition Editable(SpellOverlayLibrary library,string id)
    {
        var bar=library.Overlays.Single(b=>b.Id==id);var c=library.Containers?.FirstOrDefault(c=>c.BarIds.Contains(id));
        return c is null?bar:Project(bar,c,Array.IndexOf(c.BarIds,id));
    }
    internal static SpellOverlayLibrary ReplaceDocks(SpellOverlayLibrary library,SpellOverlayDefinition edited)
    {
        var container=library.Containers?.FirstOrDefault(c=>c.BarIds.Contains(edited.Id));
        if(container is null) return library with { Overlays=library.Overlays.Select(b=>b.Id==edited.Id?b with { DockGroups=edited.DockGroups }:b).ToArray() };
        return library with
        {
            Overlays=library.Overlays.Select(b=>b.Id==edited.Id?b with { DockGroups=edited.DockGroups?.Where(g=>g.Side==SpellDockSide.Inline).ToArray() }:b).ToArray(),
            Containers=library.Containers!.Select(c=>c.Id==container.Id?c with { DockGroups=edited.DockGroups?.Where(g=>g.Side!=SpellDockSide.Inline).ToArray() ?? [] }:c).ToArray()
        };
    }
    internal static void Validate(SpellOverlayLibrary library)
    {
        if (library.Containers is not { } containers) return;
        if (containers.Length > 128) throw new InvalidDataException("Use up to 128 spell bar containers.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var c in containers)
        {
            if (c is null || string.IsNullOrWhiteSpace(c.Id) || c.Id.Length>60 || !ids.Add(c.Id) || string.IsNullOrWhiteSpace(c.Name)
                || c.Name.Length>60 || c.Name.Any(char.IsControl) || c.BarIds is null || c.BarIds.Length>128
                || !double.IsFinite(c.Scale) || c.Scale is < .5 or > 2 || !double.IsFinite(c.X) || !double.IsFinite(c.Y)
                || c.X is < 0 or > 1 || c.Y is < 0 or > 1 || c.FreePosition is { } p && (Math.Abs((long)p.X)>100000 || Math.Abs((long)p.Y)>100000))
                throw new InvalidDataException("Choose a valid container name and placement.");
            SpellDockRules.Validate(c.DockGroups);
            if(c.DockGroups?.Any(g=>g.Side==SpellDockSide.Inline)==true) throw new InvalidDataException("Inline buttons belong to a character column.");
            foreach(var id in c.BarIds)
                if (id is null || !library.Overlays.Any(b=>b.Id==id) || !placed.Add(id))
                    throw new InvalidDataException("Each saved spell bar can be placed in one container. Remove its existing placement before moving it.");
            if (c.Screens is { } screens && (screens.Length>64 || screens.Any(s=>s is null || string.IsNullOrWhiteSpace(s.ScreenId)
                || s.ScreenId.Length>512 || s.Position is null || !double.IsFinite(s.Position.X) || !double.IsFinite(s.Position.Y)
                || s.Position.X is <0 or >1 || s.Position.Y is <0 or >1)
                || screens.Select(s=>s.ScreenId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=screens.Length))
                throw new InvalidDataException("Invalid container monitor placement.");
        }
    }
}
