using W = System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly W.Threading.DispatcherTimer autoSaveTimer = new() { Interval = ActionEditor.AutoSaveDelay };
    private readonly W.Threading.DispatcherTimer savedLabelTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool overlaysHidden;
    private bool savedRefreshPending;
    private bool onlySetupChanged;
    private int savedRefreshRetryMilliseconds = 500;
    private string? saveFailure, refreshFailure;

    private void InitializeAutoSave()
    {
        autoSaveTimer.Tick += (_, _) => FlushAutoSave();
        savedLabelTimer.Tick += (_, _) => SaveLabel("");
    }

    private void SaveLabel(string text)
    {
        savedLabelTimer.Stop();
        if (review || closed) return;
        if (SaveFeedback.Text != text)
        {
            SaveFeedback.Text = text;
            SaveFeedback.Visibility = text.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
            SaveFeedback.SetResourceReference(W.Controls.TextBlock.ForegroundProperty, saveFailure is null && text != "Unsaved" ? "Accent" : "Error");
        }
        if (text == "Saved") savedLabelTimer.Start();
    }

    // Retain a failed draft across navigation, polling and unrelated successful
    // layout writes. Only committing that draft (or explicitly discarding it)
    // can remove its warning. The display refresh has its own retry lifecycle.
    private T PersistChange<T>(Func<T> write, bool includesDraft = false)
    {
        T result;
        try { result = write(); }
        catch (Exception error)
        {
            if (!review && (includesDraft || !dirty || saveFailure is null))
            {
                string reason = error switch
                {
                    UnauthorizedAccessException => "Check write access to the Team Bar settings folder and try again.",
                    IOException when (error.HResult & 0xffff) is 32 or 33 =>
                        "The settings file is in use. Close the other editor and try again.",
                    IOException when (error.HResult & 0xffff) is 39 or 112 =>
                        "Free some disk space and try again.",
                    _ => error.Message
                };
                saveFailure = "Changes not saved. " + reason;
                SaveLabel(dirty ? "Unsaved" : "Failed");
                Status("");
            }
            throw;
        }
        if (includesDraft) dirty = false;
        if (!review && !dirty)
        {
            saveFailure = null;
            SaveLabel("Saved");
            Status("");
        }
        return result;
    }

    private void PersistLibrary(SpellOverlayLibrary library, byte[]? expected, bool includesDraft = false)
    {
        savedBytes = PersistChange(() => SpellOverlayStore.Save(path, library, expected), includesDraft);
        savedLibrary = library;
    }

    private void PersistDraft(int? version = null)
    {
        (savedLibrary, savedBytes) = PersistChange(() =>
        {
            if (upgradeBlocked) throw new IOException("Reopen Action Docks to finish upgrading your settings.");
            var library = DraftLibrary();
            if (version is int value) library = library with { Version = value };
            return (library, SpellOverlayStore.Save(path, library, savedBytes));
        }, includesDraft: true);
    }

    private void DiscardEditorChanges()
    {
        CloseAttached();
        if (dirty) RestoreSavedDraft();
        saveFailure = null;
        SaveLabel("");
        Status("");
    }

    private void ScheduleAutoSave()
    {
        if (review || closed) return;
        if (saveFailure is null) SaveLabel("Saving…");
        autoSaveTimer.Interval = ActionEditor.AutoSaveDelay;
        autoSaveTimer.Stop(); autoSaveTimer.Start();
    }
    internal bool FlushAutoSave()
    {
        autoSaveTimer.Stop();
        if (closed) return true;
        if (review) return FlushAttached();
        if (dirty)
        {
            try { PersistDraft(); }
            catch { return false; } // PersistChange already reported the failure and retained the draft.
            // Saving a name or class in an unfinished dock does not affect running overlays.
            if (!onlySetupChanged)
            {
                savedRefreshPending = true;
                savedRefreshRetryMilliseconds = 500;
            }
        }
        // A placement edit needs the latest saved layout revision.
        if (!FlushAttached()) return false;
        if (!savedRefreshPending) return true;
        try
        {
            // Adopt migrated outer groups so a later draft cannot reintroduce their old per-bar copies.
            if(!definitions.SequenceEqual(savedLibrary.Overlays) || !containers.SequenceEqual(savedLibrary.Containers ?? [])) RestoreSavedDraft();
            if (!overlaysHidden) ReconcileSaved();
            savedRefreshPending = false; savedRefreshRetryMilliseconds = 500;
            autoSaveTimer.Interval = ActionEditor.AutoSaveDelay;
            refreshFailure = null;
            Status("");
        }
        catch (Exception error)
        {
            // Persistence has succeeded. Retry adoption without rewriting the file or
            // telling the user to discard edits that are already safely on disk.
            refreshFailure = "Changes saved. " + (!exiting && !closed ? "Retrying the display refresh. " : "Reopen Action Docks to refresh. ")
                + error.Message;
            Status("");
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
