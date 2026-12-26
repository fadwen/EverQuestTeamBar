using System.Text.Json;
namespace TeamBar;

// Sender projections keep their original, independently checked input routes.
// Only placement order and appearance belong to the column.
internal sealed record DockAction(string Key, int Index, SpellWatch? Ability, SpellDockGroup? Group, ButtonPlacement? Placement)
{
    internal bool VisibleFor(SpellTargetKind target) => Ability is null || Ability.TimerOnly ||
        (target != SpellTargetKind.Cooldown && (Ability.Target == SpellTargetKind.Either || Ability.Target == target));
    internal OverlayButtonView DisplayView(StandaloneButton? saved) => Ability?.View ?? SavedView(Placement?.View, saved);
    internal static OverlayButtonView SavedView(OverlayButtonView? placement, StandaloneButton? saved)
    {
        var view = placement ?? saved?.View ?? OverlayButtonView.Compact;
        return view == OverlayButtonView.IconOnly && EqIconArtwork.Shared.Get(saved?.Icon) is null &&
            OverlayButtonIcons.Glyph(saved?.Icon).Length == 0 ? OverlayButtonView.Compact : view;
    }
    internal OverlayButtonView View(StandaloneButton? saved) => Ability?.View ?? Placement?.View ?? saved?.View ?? OverlayButtonView.Compact;
}
internal static class ActionDocks
{
    internal static SpellWatch Identify(SpellWatch w) => w.ActionId is null ? w with { ActionId = Guid.NewGuid().ToString("N") } : w;
    internal static string ButtonKey(string group, string button) => $"b:{group}:{button}";
    internal static DockAction[] Items(SpellOverlayDefinition bar)
    {
        var items = bar.Spells.Select((w,i) => new DockAction("a:" + (w.ActionId ?? i.ToString()),i,w,null,null))
            .OrderByDescending(x=>x.Ability!.TimerOnly).ToList();
        foreach (var group in bar.DockGroups ?? [])
            if (group.Side == SpellDockSide.Inline)
                foreach (var p in group.PositionedLayout.OrderBy(p => p.Row).ThenBy(p => p.Column))
                    items.Add(new(ButtonKey(group.Id,p.ButtonId),-1,null,group,p));
        if (bar.ActionOrder is null) return items.ToArray();
        var order = bar.ActionOrder.Select((key,i) => (key,i)).ToDictionary(p=>p.key,p=>p.i);
        return items.OrderBy(x => order.GetValueOrDefault(x.Key,int.MaxValue)).ToArray();
    }
    internal static SpellOverlayDefinition Move(SpellOverlayDefinition bar, string key, int to)
    {
        var keys = Items(bar).Select(x=>x.Key).ToList();
        if (!keys.Remove(key) || to < 0 || to > keys.Count) throw new InvalidOperationException("Reopen the column to refresh its actions.");
        keys.Insert(to,key);
        return bar with { ActionOrder = keys.ToArray() };
    }
    // Reorder the visible slots, keeping the other target's exclusive actions in their original slots.
    internal static SpellOverlayDefinition MoveVisible(SpellOverlayDefinition bar, SpellTargetKind target, string key, int to)
    {
        var all = Items(bar);
        var keys = all.Where(a => a.VisibleFor(target)).Select(a => a.Key).ToList();
        int from = keys.IndexOf(key);
        if (from < 0 || to < 0 || to >= keys.Count || from == to) return bar;
        keys.RemoveAt(from);
        keys.Insert(to, key);
        int next = 0;
        return bar with { ActionOrder = all.Select(a => a.VisibleFor(target) ? keys[next++] : a.Key).ToArray() };
    }
    internal static SpellOverlayDefinition SetView(SpellOverlayDefinition bar, DockAction item, OverlayButtonView view)
    {
        var updated = item.Ability is not null
        ? bar with { Spells = bar.Spells.Select((w,i)=>i==item.Index ? w with { View=view } : w).ToArray() }
        : bar with { DockGroups = bar.DockGroups!.Select(g=>g.Id==item.Group!.Id
            ? g.WithLayout(g.Layout.Select(p=>p.ButtonId==item.Placement!.ButtonId ? p with { View=view } : p).ToArray()) : g).ToArray() };
        return updated.ActionOrder is null && item.Placement is not null
            ? updated with { ActionOrder = Items(updated).Select(x => x.Key).ToArray() } : updated;
    }

    // Both display options belong to each placement, even when the action is shared.
    private static SpellWatch WithLocalView(SpellWatch action, SpellWatch placement) =>
        action with { View = placement.View, ShowCompactName = placement.ShowCompactName };

    internal static SpellOverlayDefinition Sync(SpellOverlayDefinition bar, SpellOverlayDefinition source)
    {
        var shared = source.Spells.Where(w=>w.ActionId!=null).ToDictionary(w=>w.ActionId!);
        if (!bar.Spells.Any(w=>w.ActionId!=null && shared.ContainsKey(w.ActionId))) return bar;
        return bar with { Spells=bar.Spells.Select(w=>w.ActionId!=null && shared.TryGetValue(w.ActionId,out var current)
            ? WithLocalView(current, w) : w).ToArray() };
    }
    internal static SpellOverlayLibrary Compose(SpellOverlayLibrary saved, SpellOverlayLibrary draft)
    {
        draft=SpellContainers.Normalize(draft);
        if (saved.ActionButtons is null) return draft;
        var registry=saved.ActionButtons.ToDictionary(w=>w.ActionId!);
        var bars=draft.Overlays.Select(bar=>
        {
            if (bar.Spells.Any(w=>w.ActionId is null)) bar=bar with { Spells=bar.Spells.Select(Identify).ToArray() };
            if (bar.ActionOrder is { } order)
            {
                var keys=Items(bar).Select(x=>x.Key).ToArray();
                if(!keys.SequenceEqual(order)) bar=bar with { ActionOrder=keys };
            }
            foreach(var w in bar.Spells) registry[w.ActionId!]=WithLocalView(w, registry.GetValueOrDefault(w.ActionId!) ?? w);
            return bar;
        }).ToArray();
        return draft with { Overlays=bars, ActionButtons=registry.Values.ToArray() };
    }
    internal static (SpellOverlayLibrary Library, byte[]? Bytes) Migrate(string path, SpellOverlayLibrary library, byte[]? original)
    {
        if (library.ActionButtons is not null && library.Containers is not null) return (library,original);
        var next=Compose(library with { ActionButtons=library.ActionButtons ?? [] },
            library with { Version=3, Containers=SpellContainers.From(library) });
        SpellOverlayStore.Validate(next);
        var bytes=SpellOverlayStore.WithEditLock(path,original,()=>
        {
            if (original is not null)
            {
                using var backup=new FileStream(path+".before-action-docks-"+Guid.NewGuid().ToString("N")+".json",FileMode.CreateNew,FileAccess.Write);
                backup.Write(original); backup.Flush(true);
            }
            return SpellOverlayStore.WriteLocked(path,next);
        });
        return (next,bytes);
    }
    internal static void Validate(SpellOverlayLibrary library)
    {
        foreach(var bar in library.Overlays)
            if (bar.ActionOrder is { } order && (order.Length>4096 || order.Any(k=>string.IsNullOrEmpty(k)||k.Length>160)
                || order.Distinct().Count()!=order.Length)) throw new InvalidDataException("Invalid action order.");
        if (library.ActionButtons is not { } actions) return;
        var registry=new Dictionary<string,SpellWatch>();
        foreach(var action in actions)
        {
            if(action?.ActionId is not { Length: >0 and <=64 } id || !registry.TryAdd(id,action)
                || action.HiddenEffects?.Any(x=>x<=0) == true) throw new InvalidDataException("Invalid or duplicate action button.");
        }
        var used=new HashSet<string>();
        foreach(var w in library.Overlays.SelectMany(b=>b.Spells))
        {
            if(w.ActionId is null || !registry.TryGetValue(w.ActionId,out var action) ||
                (w != action && JsonSerializer.Serialize(WithLocalView(w, action))!=JsonSerializer.Serialize(action)))
                throw new InvalidDataException("A linked action changed. Refresh the dock before saving.");
            used.Add(w.ActionId);
        }
        foreach(var w in actions.Where(w=>!used.Contains(w.ActionId!)))
            SpellOverlayStore.Validate(new(3,[new("library","Library","Character",[w],PersonaClass:"Cleric")]) { Containers=[] });
    }
}
