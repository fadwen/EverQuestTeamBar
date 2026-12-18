using W = System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly W.Threading.DispatcherTimer autoSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool overlaysHidden;
    private bool savedRefreshPending;
    private int savedRefreshRetryMilliseconds = 500;
    private void InitializeAutoSave() => autoSaveTimer.Tick += (_, _) => FlushAutoSave();
    private void ScheduleAutoSave()
    {
        if (review || closed) return;
        autoSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
        autoSaveTimer.Stop(); autoSaveTimer.Start();
    }
    internal bool FlushAutoSave()
    {
        autoSaveTimer.Stop();
        if (review || closed) return true;
        if (dirty && upgradeBlocked)
        { Status("Reopen Action Docks to finish upgrading your settings.",true); return false; }
        if (dirty)
        {
            try
            {
                var library = DraftLibrary();
                savedBytes = SpellOverlayStore.Save(path, library, savedBytes); savedLibrary = library; dirty = false;
                savedRefreshPending = true; savedRefreshRetryMilliseconds = 500;
            }
            catch (Exception error)
            {
                Status("Changes not saved: " + error.Message + " Your last saved settings are still in use.", true);
                return false;
            }
        }
        if (!savedRefreshPending) return true;
        try
        {
            // Adopt migrated outer groups so a later draft cannot reintroduce their old per-bar copies.
            if(!definitions.SequenceEqual(savedLibrary.Overlays) || !containers.SequenceEqual(savedLibrary.Containers ?? [])) RestoreSavedDraft();
            if (!overlaysHidden) ReconcileSaved();
            savedRefreshPending = false; savedRefreshRetryMilliseconds = 500;
            autoSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
            Status("");
        }
        catch (Exception error)
        {
            // Persistence has succeeded. Retry adoption without rewriting the file or
            // telling the user to discard edits that are already safely on disk.
            Status("Changes saved. Display refresh pending; retrying: " + error.Message, true);
            if (!exiting && !closed)
            {
                autoSaveTimer.Interval = TimeSpan.FromMilliseconds(savedRefreshRetryMilliseconds);
                savedRefreshRetryMilliseconds = Math.Min(5000, savedRefreshRetryMilliseconds * 2);
                autoSaveTimer.Start();
            }
        }
        return true;
    }
    // Keep existing HWNDs and input registrations. Typing an alias should not
    // close and recreate every overlay or restart the native input host.
    private void ReconcileSaved()
    {
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
        var next = ActiveBars();
        // Resolve fallible preferences before changing the existing windows.
        var appearance = FloatingThemes.ForApplication(preferences.Load());
        generation++;
        var removed=floating.Where(p=>!next.Any(d=>d.Id==p.Key)).Select(p=>p.Value).ToHashSet();
        // Closing a WPF owner also closes its owned windows. Release only dependents
        // of removed hosts; ordinary saves must not disturb the live container stack.
        foreach(var window in floating.Values.Where(w=>w.Owner is SpellOverlayWindow owner && removed.Contains(owner))) window.ReleaseContainerOwner();
        foreach(var slot in containerSlots.Values.Where(s=>s.Owner is SpellOverlayWindow owner && removed.Contains(owner))) slot.Owner=null;
        foreach (string id in floating.Keys.Where(id => !next.Any(d => d.Id == id)).ToArray())
        {
            floating[id].Close(); floating.Remove(id); clickRegistrations.Remove(id);
        }
        foreach (var definition in next)
            if (!floating.ContainsKey(definition.Id)) floating.Add(definition.Id, CreateFloatingOverlay(appearance.Selected));
        applied = next; UpdateOverlayControls(); nextClickCheck = DateTime.MinValue;
        PruneContainerSlots(next);
        RememberLoaded(applied.Length > 0);
        _ = Poll();
    }
    internal async void ButtonsChanged()
    {
        if (closed || review) return;
        await RefreshDockLibrary();
        if (!closed) { nextClickCheck = DateTime.MinValue; await Poll(); }
    }
}
