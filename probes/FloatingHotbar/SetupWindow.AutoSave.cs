using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SetupWindow
{
    private readonly W.Threading.DispatcherTimer autoSaveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private bool libraryChanged;
    private bool savedInputRefreshPending;
    private bool incompleteSave;
    private int inputRefreshRetryMilliseconds = 500;
    internal Action<string, TeamDefinition, SavedButton[]> PublishSavedInput = (profile, team, buttons) =>
    {
        AppInputSession.UpdateSavedConfiguration(profile, team, buttons);
        SpellOverlayManagerWindow.CurrentManager?.ButtonsChanged();
    };
    private void InitializeAutoSave()
    {
        autoSaveTimer.Tick += (_, _) => FlushAutoSave();
        Closed += (_, _) => autoSaveTimer.Stop();
    }
    private void ScheduleAutoSave()
    {
        if (review || closed) return;
        incompleteSave = false;
        autoSaveTimer.Interval = TimeSpan.FromMilliseconds(500);
        autoSaveTimer.Stop(); autoSaveTimer.Start();
    }
    // Saves each complete button independently so an unfinished new button
    // cannot block changes to an existing one. Invalid drafts stay in the editor.
    internal bool FlushAutoSave()
    {
        autoSaveTimer.Stop();
        if (review || closed) return true;

        if (applying || refreshing) { ScheduleAutoSave(); return false; }
        var errors = new List<string>(); bool written = libraryChanged;

        foreach (var draft in standaloneDrafts.Where(d => d.Dirty))
        {
            try
            {
                SaveStandaloneDraft(draft); written = true;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
            { errors.Add(draft.ManagementName + ": " + e.Message); }
        }
        if (changed || written)
        {
            try { Save(includeClients: false); written = true; libraryChanged = false; }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { errors.Add(e.Message); }
        }
        if (written) { savedInputRefreshPending = true; inputRefreshRetryMilliseconds = 500; }
        string? refreshError = null;
        if (savedInputRefreshPending)
        {
            try
            {
                // Read the last committed group definitions, never an incomplete draft.
                PublishSavedInput(profilePath, TeamEditing.Load(profilePath), StandaloneButtons.Load(profilePath));
                savedInputRefreshPending = false; inputRefreshRetryMilliseconds = 500;
            }
            catch (Exception e)
            {
                refreshError = "Changes saved. Live update pending; retrying: " + e.Message;
                autoSaveTimer.Interval = TimeSpan.FromMilliseconds(inputRefreshRetryMilliseconds);
                inputRefreshRetryMilliseconds = Math.Min(5000, inputRefreshRetryMilliseconds * 2);
                autoSaveTimer.Start();
            }
        }
        incompleteSave = errors.Count > 0;
        UpdatePreview();
        SaveState.Text = errors.Count > 0 ? "Incomplete changes not saved" : savedInputRefreshPending ? "Changes saved · live update pending" : "";
        SaveState.SetResourceReference(C.TextBlock.ForegroundProperty, errors.Count == 0 && !savedInputRefreshPending ? "Success" : "Unsaved");
        ReviewDraftControl.Visibility = errors.Count > 0 && (changed || standaloneDrafts.Any(d => d.Dirty)) ? W.Visibility.Visible : W.Visibility.Collapsed;
        Status(errors.Count == 0 ? refreshError ?? ""
            : string.Join(" ", errors) + (refreshError is null ? "" : " " + refreshError), errors.Count > 0 || savedInputRefreshPending);
        if (!incompleteSave && !savedInputRefreshPending) TryConnectFloating();
        return errors.Count == 0;
    }
}

