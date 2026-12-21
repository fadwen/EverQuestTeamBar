using W=System.Windows;
using D=System.Drawing;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly HashSet<string> editingContainers=[];
    private readonly Dictionary<(string Container,string? Before),SpellContainerSlotWindow> containerSlots=[];
    private readonly Dictionary<string,D.Rectangle> emptyContainerBounds=[];
    private bool syncingContainerEdit;
    private SpellOverlayDefinition[] lastColumnDefinitions=[];
    private Dictionary<string,GameFrame?> lastColumnFrames=[];
    private void ContainerEditingChanged(SpellOverlayWindow owner,bool editing)
    {
        if(syncingContainerEdit || owner.ButtonEditorOverlayId is not {} id) return;
        var container=containers.FirstOrDefault(c=>c.BarIds.Contains(id));if(container is null) return;
        if(editing) editingContainers.Add(container.Id);else { editingContainers.Remove(container.Id);EndContainerBarDrag(); }
        syncingContainerEdit=true;
        try { foreach(var bar in container.BarIds) if(floating.TryGetValue(bar,out var window)) window.SetContainerEditing(editing); }
        finally { syncingContainerEdit=false; }
        var active=ActiveBars().Where(d=>floating.ContainsKey(d.Id) && lastColumnFrames.ContainsKey(d.Id)).ToArray();
        PlaceCharacterColumns(active,lastColumnFrames);
    }
    private void CloseContainerSlots()
    {
        columnWidthEdit=null;
        EndContainerBarDrag();emptyContainerBounds.Clear();
        foreach(var slot in containerSlots.Values) slot.Close();containerSlots.Clear();editingContainers.Clear();
        lastColumnDefinitions=[];lastColumnFrames=[];
        columnOffsets.Clear();columnSizes.Clear();
    }
    private void PruneContainerSlots(SpellOverlayDefinition[] active)
    {
        PruneColumnPlacements(active);
        var visible=active.Select(b=>b.ColumnGroup).OfType<string>().ToHashSet();
        visible.UnionWith(containers.Where(c=>c.Enabled && c.BarIds.Length==0 && emptyContainerBounds.ContainsKey(c.Id)).Select(c=>c.Id));
        editingContainers.IntersectWith(visible);
        foreach(var id in emptyContainerBounds.Keys.Where(id=>!visible.Contains(id)).ToArray()) emptyContainerBounds.Remove(id);
        foreach(var key in containerSlots.Keys.Where(k=>!visible.Contains(k.Container)).ToArray()) { containerSlots[key].Close();containerSlots.Remove(key); }
    }
    private void PlaceContainerSlot(SpellBarContainer container,string? before,string label,D.Rectangle bounds,
        HashSet<(string Container,string? Before)> live)
    {
        var key=(container.Id,before);live.Add(key);
        if(!containerSlots.TryGetValue(key,out var slot))
        {
            slot=new(FloatingThemes.ForApplication(preferences.Load()).Selected,label,
                owner=>OpenFloatingBarPicker(owner,container.Id,before,owner.LocationLabel));containerSlots.Add(key,slot);
            slot.ConfigureBarDrop(data=>CanDropContainerBar(data,container.Id),data=>DropContainerBar(data,container.Id,before));
            slot.Done.Click+=(_,_)=>
            {
                editingContainers.Remove(container.Id);emptyContainerBounds.Remove(container.Id);EndContainerBarDrag();
                foreach(var remove in containerSlots.Keys.Where(k=>k.Container==container.Id).ToArray()) { containerSlots[remove].Close();containerSlots.Remove(remove); }
            };
        }
        slot.SetLocation(label);slot.Done.Visibility=container.BarIds.Length==0?W.Visibility.Visible:W.Visibility.Collapsed;
        slot.Place(bounds);
    }
    private void PlaceEmptyContainerSlots(HashSet<(string Container,string? Before)> live)
    {
        foreach(var container in containers.Where(c=>c.Enabled && c.BarIds.Length==0 && editingContainers.Contains(c.Id)))
            if(emptyContainerBounds.TryGetValue(container.Id,out var bounds)) PlaceContainerSlot(container,null,"Empty container · "+container.Name,bounds,live);
    }
    private void OpenFloatingBarPicker(SpellContainerSlotWindow owner,string containerId,string? before,string label)
    {
        if(!editingContainers.Contains(containerId)) return;
        var container=containers.Single(c=>c.Id==containerId);
        var choices=definitions.Where(b=>!container.BarIds.Contains(b.Id)).OrderBy(b=>b.EditorName)
            .Select(b=>(Bar:b,From:containers.FirstOrDefault(c=>c.BarIds.Contains(b.Id))?.Name)).ToArray();
        var expected=container.BarIds.ToArray();
        var sources = choices.ToDictionary(c => c.Bar.Id, c => containers.FirstOrDefault(dock => dock.BarIds.Contains(c.Bar.Id))?.Id);
        owner.ShowPicker(OverlayButtonEditor.CreateSpellBarPicker(FloatingThemes.ForApplication(preferences.Load()).Selected,label,choices,
            id =>
            {
                var source = containers.FirstOrDefault(c => c.BarIds.Contains(id));
                if (!sources.TryGetValue(id, out var expectedSource) || source?.Id != expectedSource)
                    throw new InvalidDataException("This column moved. Reopen the picker.");
                if (source?.BarIds.Length == 1)
                {
                    var column = definitions.Single(b => b.Id == id);
                    if (!ConfirmColumnMove(owner.Picker ?? owner,
                        new("Move the last column?", column.EditorName, $"Moving it to {container.Name} leaves {source.Name} empty. Use Duplicate column in Action Docks to keep both placements.", "move"))) return;
                    if (!containers.Contains(source)) throw new InvalidDataException("This column moved. Reopen the picker.");
                }
                InsertFloatingBar(containerId, before, id, expected);
            }));
    }
    private void InsertFloatingBar(string containerId,string? before,string barId,string[] expected)
    {
        if(!editingContainers.Contains(containerId)) throw new InvalidDataException("Pencil editing ended. Open the sample again.");
        var current=containers.SingleOrDefault(c=>c.Id==containerId);
        if(current is null || !current.BarIds.SequenceEqual(expected)) throw new InvalidDataException("This container changed. Close this picker and choose the position again.");
        if(!definitions.Any(b=>b.Id==barId)) throw new InvalidDataException("This saved bar was removed. Reopen the picker.");
        if(!FlushAutoSave()) throw new IOException("Finish saving the current settings before adding this bar.");
        var ids=current.BarIds.ToList();int index=before is null?ids.Count:ids.IndexOf(before);
        if(index<0 || ids.Contains(barId)) throw new InvalidDataException("This position changed. Reopen the picker.");
        ids.Insert(index,barId);
        var updated=containers.Select(c=>c.Id==containerId?c with { BarIds=ids.ToArray() }:c with { BarIds=c.BarIds.Where(id=>id!=barId).ToArray() }).ToArray();
        var library=SpellContainers.Normalize(DraftLibrary() with { Containers=updated });
        // Publish one validated save before changing the visible layout.
        PersistLibrary(library, savedBytes, includesDraft: true); RestoreSavedDraft();
        emptyContainerBounds.Remove(containerId);
        if(!review) ReconcileSaved();
    }
}
