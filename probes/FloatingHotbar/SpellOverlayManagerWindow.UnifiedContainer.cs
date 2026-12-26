using D=System.Drawing;
namespace TeamBar;
public partial class SpellOverlayManagerWindow
{
    private void ReconcileColumnOwners(ColumnGroupLayout[] groups)
    {
        var hosts=new Dictionary<string,SpellOverlayWindow>();
        var owners=new Dictionary<SpellOverlayWindow,SpellOverlayWindow>();
        foreach(var group in groups)
        {
            if(group.Container is not { DockGroups: not null } container) continue;
            var visible=group.Visible;
            if(group.Host is not { } hostBar) continue;
            var host=floating[hostBar.Id];hosts[container.Id]=host;
            foreach(var bar in visible.Where(b => b.Id != hostBar.Id)) owners[floating[bar.Id]]=host;
        }
        // Only detach relationships that changed. Detaching unchanged members lets a
        // resized host cover them before placement runs, even when their bounds are unchanged.
        // Release changed links together before reparenting, preventing cycles on host swaps.
        foreach(var window in floating.Values)
            if(window.Owner is SpellOverlayWindow owner && !ReferenceEquals(owner,owners.GetValueOrDefault(window))) window.ReleaseContainerOwner();
        foreach(var pair in containerSlots)
            if(pair.Value.Owner is SpellOverlayWindow owner && !ReferenceEquals(owner,hosts.GetValueOrDefault(pair.Key.Container))) pair.Value.Owner=null;
    }

    private void PlaceUnifiedContainer(SpellBarContainer container,SpellOverlayDefinition[] visible,SpellOverlayDefinition hostBar,GameFrame anchor,bool editing,
        HashSet<(string Container,string? Before)> liveSlots)
    {
        // The first visible column remains the placement anchor even if another
        // column supplies the window and target context for the shared controls.
        var root=visible[0];var host=floating[hostBar.Id];
        foreach(var bar in visible) floating[bar.Id].ConfigureUnified(container.Name,bar.Id==hostBar.Id);
        var inner=visible.ToDictionary(b=>b.Id,b=>floating[b.Id].MeasureInnerColumn(b));
        var widths=new List<double>();var indices=new Dictionary<string,int>();var slots=new List<(int Index,string? Before,string Label)>();
        bool reordering=editing && activeContainerBarDrag?.ContainerId==container.Id;
        if(reordering) { slots.Add((widths.Count,root.Id,"Before "+root.EditorName));widths.Add(SpellContainerSlotWindow.StripWidth); }
        foreach(var bar in visible)
        {
            if(bar!=visible[0] && !reordering) widths.Add(SpellOverlayWindow.ColumnGap);
            indices[bar.Id]=widths.Count;widths.Add(inner[bar.Id].Width);
            if(editing && (reordering || bar==visible[^1]))
            {
                int next=Array.IndexOf(visible,bar)+1;var after=next<visible.Length?visible[next]:null;
                slots.Add((widths.Count,after?.Id,after is null?"After "+bar.EditorName:"Before "+after.EditorName));widths.Add(SpellContainerSlotWindow.StripWidth);
            }
        }
        host.ArrangeInnerColumns(widths.ToArray(),Math.Max(inner.Values.Max(v=>v.Height),editing?220:0),indices[hostBar.Id]);
        var natural=host.ColumnNaturalSize(hostBar);
        var areas=ReadDesktopAreas();
        var area=root.FollowCharacterWindow?anchor.Area:SpellOverlayLayout.DesktopFrame(root.FreePosition is {} p?new(p.X,p.Y):anchor.Area.Location,areas).Area;
        double fit=Math.Min(1,Math.Min((double)area.Width/natural.Width,(double)area.Height/natural.Height));
        var size=new D.Size(Math.Max(1,(int)(natural.Width*fit)),Math.Max(1,(int)(natural.Height*fit)));
        var origin=root.FollowCharacterWindow?AnchorPositions.Resolve(new(root.Character,new(root.X,root.Y),root.Screens ?? []),size,anchor)
            :root.FreePosition is {} free?new D.Point(free.X,free.Y):AnchorPositions.Project(new(root.X,root.Y),size,area);
        var moving=visible.FirstOrDefault(b=>floating[b.Id].ColumnGestureActive);
        if(moving is not null)
        {
            var offset=columnOffsets.GetValueOrDefault(moving.Id);var point=floating[moving.Id].ColumnBounds.Location;
            origin=new(point.X-offset.X,point.Y-offset.Y);
        }
        origin=PreviewColumnOrigin(container.Id,origin);
        origin=WindowLayouts.Clamp(origin,size,[area]);
        host.PlaceColumn(hostBar,anchor,new(origin,size));
        columnOffsets[hostBar.Id]=D.Point.Empty;columnSizes[hostBar.Id]=size;
        foreach(var bar in visible.Where(b => b.Id != hostBar.Id))
        {
            var bounds=host.InnerSlotBounds(indices[bar.Id]);
            // Keep the same scale as the host; extra row space belongs to its shared background.
            bounds.Height=Math.Max(1,(int)Math.Round(inner[bar.Id].Height*bounds.Width/inner[bar.Id].Width));
            var window=floating[bar.Id];window.KeepAboveContainer(host);window.PlaceColumn(bar,anchor,bounds);
            columnOffsets[bar.Id]=new(bounds.X-origin.X,bounds.Y-origin.Y);columnSizes[bar.Id]=size;
        }
        foreach(var slot in slots)
        {
            PlaceContainerSlot(container,slot.Before,slot.Label,host.InnerSlotBounds(slot.Index),liveSlots);
            containerSlots[(container.Id,slot.Before)].Owner=host;
            if(reordering) containerSlots[(container.Id,slot.Before)].ShowDropHint(true);
        }
    }
}
