namespace TeamBar;
public partial class SpellOverlayManagerWindow
{
    private SpellOverlayDefinition SaveSharedDockLayout(SpellOverlayDefinition original,SpellOverlayLayoutChange change)
    {
        if(!FlushAutoSave()) throw new IOException("Finish saving settings before changing these buttons.");
        var current=SpellContainers.Editable(savedLibrary,original.Id);
        if(current.Locked && change.GroupScale is not null) throw new InvalidDataException("Unlock the container before resizing its buttons.");
        var updated=change.Apply(current);
        var before = savedLibrary;
        var library=SpellContainers.ReplaceDocks(before,updated);
        PersistLibrary(library, savedBytes); RestoreSavedDraft();
        if (change.ButtonMove != null) RecordActionUndo(before, savedLibrary);
        generation++;applied=ActiveBars();
        foreach(var bar in applied) if(floating.TryGetValue(bar.Id,out var window)) window.AcceptColumnLayout(bar);
        return updated;
    }
    private void OpenFloatingContainerSettings(string barId)
    {
        var container=containers.FirstOrDefault(c=>c.BarIds.Contains(barId));
        if(container is null) { OpenOverlaySettings(barId);return; }
        ReopenSettings();selectedContainerId=container.Id;ShowContainerEditor();
    }
}
