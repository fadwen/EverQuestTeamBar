namespace TeamBar;
public partial class SpellOverlayManagerWindow
{
    private sealed record ColumnWidthEdit(SpellOverlayWindow Owner,string Id,string Container,string[] Members,int Width,double StartX,double Factor,byte[]? Bytes,
        bool Left,System.Drawing.Point Origin)
    { internal int Preview=Width; }
    private ColumnWidthEdit? columnWidthEdit;
    private bool BeginFloatingColumnWidth(SpellOverlayWindow owner,double screenX,bool left=false)
    {
        try
        {
            if(!owner.ContainerEditing || !owner.IsVisible || owner.ButtonEditorOverlayId is not {} id) return false;
            if(!FlushAutoSave()) throw new IOException("Finish saving settings before resizing this column.");
            var container=containers.Single(c=>c.BarIds.Contains(id));
            if(!editingContainers.Contains(container.Id)) return false;
            var bar=savedLibrary.Overlays.Single(b=>b.Id==id);
            foreach(var slot in containerSlots.Values) slot.Picker?.Close();
            var origin=owner.ColumnBounds.Location;var offset=columnOffsets.GetValueOrDefault(id);origin.Offset(-offset.X,-offset.Y);
            columnWidthEdit=new(owner,id,container.Id,container.BarIds.ToArray(),bar.Width,screenX,owner.ColumnWidthPixelsPerDip,savedBytes,left,origin);
            return true;
        }
        catch(Exception error) { owner.ShowContainerEditError(error.Message);return false; }
    }
    private static int ResizedColumnWidth(int width, double localDelta, bool left) =>
        (int)Math.Clamp(Math.Round(width + (left ? -localDelta : localDelta)), 260, 700);
    private void MoveFloatingColumnWidth(SpellOverlayWindow owner,double screenX)
    {
        if(columnWidthEdit is not {} edit || !ReferenceEquals(owner,edit.Owner) || !double.IsFinite(screenX)) return;
        int width=ResizedColumnWidth(edit.Width,(screenX-edit.StartX)/edit.Factor,edit.Left);
        if(width==edit.Preview) return;edit.Preview=width;RedrawColumnWidths();
    }
    private System.Drawing.Point PreviewColumnOrigin(string container,System.Drawing.Point origin) =>
        columnWidthEdit is { Left:true } edit && edit.Container==container
            ? new(edit.Origin.X+(int)Math.Round((edit.Width-edit.Preview)*edit.Factor),edit.Origin.Y) : origin;
    private SpellOverlayDefinition[] PreviewColumnWidths(SpellOverlayDefinition[] configured)
    {
        if(columnWidthEdit is not {} edit) return configured;
        if(!edit.Owner.ContainerEditing || !editingContainers.Contains(edit.Container) || !configured.Any(b=>b.Id==edit.Id))
        { columnWidthEdit=null;return configured; }
        return configured.Select(b=>b.Id==edit.Id?b with { Width=edit.Preview }:b).ToArray();
    }
    private void EndFloatingColumnWidth(SpellOverlayWindow owner,bool canceled)
    {
        if(columnWidthEdit is not {} edit || !ReferenceEquals(owner,edit.Owner)) return;
        columnWidthEdit=null;
        try
        {
            if(canceled || edit.Preview==edit.Width) return;
            if(!owner.ContainerEditing || !owner.IsVisible || !editingContainers.Contains(edit.Container)
                || !containers.Any(c=>c.Id==edit.Container && c.BarIds.SequenceEqual(edit.Members)) || dirty
                || savedLibrary.Overlays.Single(b=>b.Id==edit.Id).Width!=edit.Width
                || !(savedBytes ?? []).SequenceEqual(edit.Bytes ?? []))
                    throw new InvalidDataException("The bar changed while resizing. Drag its border again.");
            var library=savedLibrary with { Overlays=savedLibrary.Overlays.Select(b=>b.Id==edit.Id?b with { Width=edit.Preview }:b).ToArray() };
            if(edit.Left)
            {
                var container=library.Containers!.Single(c=>c.Id==edit.Container);
                var members=lastColumnDefinitions.Where(b=>b.ColumnGroup==edit.Container).OrderBy(b=>b.ColumnOrder).ToArray();
                var first=members.First(b=>lastColumnFrames.GetValueOrDefault(b.Id) is not null);
                var point=floating[first.Id].ColumnBounds.Location;
                var frame=lastColumnFrames.GetValueOrDefault(members[0].Id) ?? lastColumnFrames[first.Id]!;
                var projected=SpellContainers.Project(library.Overlays.Single(b=>b.Id==edit.Id),container,Array.IndexOf(container.BarIds,edit.Id));
                var change=container.FollowCharacterWindow
                    ? new SpellOverlayLayoutChange(Frame:frame,Position:SpellOverlayLayout.Position(point,columnSizes[first.Id],frame))
                    : new SpellOverlayLayoutChange(FreePosition:new(point.X,point.Y));
                var moved=change.Apply(projected);
                library=library with { Containers=library.Containers!.Select(c=>c.Id==container.Id
                    ? c with { FreePosition=moved.FreePosition,X=moved.X,Y=moved.Y,Screens=moved.Screens } : c).ToArray() };
            }
            PersistLibrary(library, edit.Bytes); RestoreSavedDraft();
            generation++;applied=ActiveBars();
            if(!review) ReconcileSaved();
        }
        catch(Exception error) { owner.ShowContainerEditError(error.Message); }
        finally
        {
            // Capture loss can occur inside a hide/layout callback. Redraw after that callback completes.
            Dispatcher.BeginInvoke(new Action(()=> { if(!closed) RedrawColumnWidths(); }));
        }
    }
    private void RedrawColumnWidths()
    {
        var active=ActiveBars().Where(b=>floating.ContainsKey(b.Id) && lastColumnFrames.ContainsKey(b.Id)).ToArray();
        PlaceCharacterColumns(active,lastColumnFrames);
    }
}
