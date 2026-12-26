namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // The embedded spell tab receives keyboard messages on the settings window.
    private ShortcutRecorder? standaloneRecorder;
    private ShortcutRecorder SpellRecorder => settingsOwner?.KeyRecorder ?? (standaloneRecorder ??= new(this));
    internal bool RecordingStandaloneSpellKey => standaloneRecorder?.IsBusy == true;

    private void CancelSpellRecording() => AbilityPanel.CancelRecording();
    private void OpenOverlaySettings(string id)
    {
        ReopenSettings();
        SelectPreviewColumn(id);
    }
}
