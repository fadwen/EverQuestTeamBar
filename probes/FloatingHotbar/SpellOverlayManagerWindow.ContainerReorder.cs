using W=System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private const string ContainerDragFormat="TeamBar.SavedSpellBarMove";
    private sealed record ContainerBarDrag(string ContainerId,string BarId,string[] Expected,SpellOverlayWindow Owner);
    private ContainerBarDrag? activeContainerBarDrag;
    private W.DataObject BeginContainerBarDrag(SpellOverlayWindow owner)
    {
        if(!owner.ContainerEditing || owner.ButtonEditorOverlayId is not {} id) throw new InvalidDataException("Open pencil mode before moving a bar.");
        var container=containers.Single(c=>c.BarIds.Contains(id));
        if(!editingContainers.Contains(container.Id)) throw new InvalidDataException("Pencil editing ended.");
        foreach(var slot in containerSlots.Values) slot.Picker?.Close();
        activeContainerBarDrag=new(container.Id,id,container.BarIds.ToArray(),owner);
        RefreshContainerDragSlots();
        return new(ContainerDragFormat,activeContainerBarDrag);
    }
    private bool CanDropContainerBar(W.IDataObject data,string containerId)
    {
        var drag=activeContainerBarDrag;
        return drag is not null && drag.ContainerId==containerId && drag.Owner.IsVisible && drag.Owner.ContainerEditing
            && editingContainers.Contains(containerId) && data.GetDataPresent(ContainerDragFormat)
            && ReferenceEquals(data.GetData(ContainerDragFormat),drag)
            && containers.Any(c=>c.Id==containerId && c.BarIds.SequenceEqual(drag.Expected));
    }
    private void EndContainerBarDrag()
    {
        bool wasDragging=activeContainerBarDrag is not null;
        activeContainerBarDrag=null;foreach(var slot in containerSlots.Values) slot.ShowDropHint(false);
        if(wasDragging) RefreshContainerDragSlots();
    }
    private void RefreshContainerDragSlots()
    {
        if(closed) return;
        var active=ActiveBars().Where(d=>floating.ContainsKey(d.Id) && lastColumnFrames.ContainsKey(d.Id)).ToArray();
        PlaceCharacterColumns(active,lastColumnFrames);
    }
    private void StartContainerBarDrag(SpellOverlayWindow owner,W.DependencyObject source)
    {
        try
        {
            var data=BeginContainerBarDrag(owner);var container=activeContainerBarDrag!.ContainerId;
            W.QueryContinueDragEventHandler guard=(_,e)=> { if(!CanDropContainerBar(data,container) || e.EscapePressed) { e.Action=W.DragAction.Cancel;e.Handled=true; } };
            W.DragDrop.AddQueryContinueDragHandler(source,guard);
            try { W.DragDrop.DoDragDrop(source,data,W.DragDropEffects.Move); }
            finally { W.DragDrop.RemoveQueryContinueDragHandler(source,guard); }
        }
        catch(Exception error) { owner.ShowContainerEditError(error.Message); }
        finally { EndContainerBarDrag(); }
    }
    private bool DropContainerBar(W.IDataObject data,string containerId,string? before)
    {
        if(!CanDropContainerBar(data,containerId)) return false;
        var drag=activeContainerBarDrag!;
        try
        {
            if(before==drag.BarId) return true;
            var ids=drag.Expected.Where(id=>id!=drag.BarId).ToList();int index=before is null?ids.Count:ids.IndexOf(before);
            if(index<0) throw new InvalidDataException("This position changed. Drag the bar again.");
            ids.Insert(index,drag.BarId);SaveFloatingBarOrder(containerId,drag.Expected,ids.ToArray());return true;
        }
        catch(Exception error) { drag.Owner.ShowContainerEditError(error.Message);return false; }
        finally { EndContainerBarDrag(); }
    }
    private void RemoveFloatingContainerBar(SpellOverlayWindow owner)
    {
        if(!owner.ContainerEditing || owner.ButtonEditorOverlayId is not {} id) return;
        try
        {
            var container=containers.Single(c=>c.BarIds.Contains(id));
            SaveFloatingBarOrder(container.Id,container.BarIds,container.BarIds.Where(b=>b!=id).ToArray());
        }
        catch(Exception error) { owner.ShowContainerEditError(error.Message); }
    }
    private void SaveFloatingBarOrder(string containerId,string[] expected,string[] ids)
    {
        if(!editingContainers.Contains(containerId)) throw new InvalidDataException("Pencil editing ended.");
        var current=containers.SingleOrDefault(c=>c.Id==containerId);
        if(current is null || !current.BarIds.SequenceEqual(expected)) throw new InvalidDataException("The container changed. Try editing it again.");
        if(ids.SequenceEqual(expected)) return;
        var emptyBounds=containerSlots.Where(p=>p.Key.Container==containerId).OrderBy(p=>p.Value.Bounds.Left).Select(p=>p.Value.Bounds).FirstOrDefault();
        if(!FlushAutoSave()) throw new IOException("Finish saving settings before changing this dock.");
        var library=DraftLibrary() with { Containers=containers.Select(c=>c.Id==containerId?c with { BarIds=ids }:c).ToArray() };
        savedBytes=SpellOverlayStore.Save(path,library,savedBytes);savedLibrary=library;dirty=false;RestoreContainers();
        if(ids.Length==0 && !emptyBounds.IsEmpty) emptyContainerBounds[containerId]=emptyBounds;
        if(!review) ReconcileSaved();
        var active=ActiveBars().Where(d=>floating.ContainsKey(d.Id) && lastColumnFrames.ContainsKey(d.Id)).ToArray();
        PlaceCharacterColumns(active,lastColumnFrames);
        Status(ids.Length<expected.Length?"Bar removed from container · saved spells and buttons kept":"Columns reordered");
    }
}
