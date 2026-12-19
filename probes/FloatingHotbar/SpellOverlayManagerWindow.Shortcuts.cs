using W = System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // The embedded spell tab receives keyboard messages on the settings window.
    private ShortcutRecorder? standaloneRecorder;
    private ShortcutRecorder SpellRecorder => settingsOwner?.KeyRecorder ?? (standaloneRecorder ??= new(this));
    internal bool RecordingStandaloneSpellKey => standaloneRecorder?.IsBusy == true;

    private void CancelSpellRecording()
    {
        var recorder = settingsOwner?.KeyRecorder ?? standaloneRecorder;
        if (recorder?.Current?.Button == RecordSpellKey) recorder?.Stop();
    }

    private void RecordSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        if (loading || WatchList.SelectedItem is not SpellWatchChoice choice || !CurrentChoice(choice)) return;
        SpellRecorder.Start(RecordSpellKey, chord => SetSpellKey(choice, chord));
    }

    private void ChooseSpellKey_Chosen(string chord)
    {
        CancelSpellRecording();
        if (WatchList.SelectedItem is SpellWatchChoice choice) SetSpellKey(choice, chord);
    }

    private void ClearSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        CancelSpellRecording();
        if (WatchList.SelectedItem is SpellWatchChoice choice) SetSpellKey(choice, null);
    }

    private void AutoSpellKey_Click(object sender, W.RoutedEventArgs e)
    {
        CancelSpellRecording();
        if (WatchList.SelectedItem is SpellWatchChoice choice)
            SetSpellKey(choice, null, AutoSpellKey.IsChecked == true);
    }

    private void SetSpellKey(SpellWatchChoice choice, string? chord, bool automatic = false)
    {
        if (loading || !ReferenceEquals(WatchList.SelectedItem, choice) || !CurrentChoice(choice) || choice.Rule.ClickKey == chord && choice.Rule.AutoKey == automatic) return;
        var rules = selected!.Spells.ToArray();
        rules[choice.Index] = choice.Rule with { ClickKey = chord, AutoKey = automatic };
        Replace(selected with { Spells = rules });
        RefreshRules(choice.Index);
    }

    private void Alias_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (!initialized || loading || selected is null || CurrentRuleIndex < 0) return;
        int index = CurrentRuleIndex;
        var spells = selected.Spells.ToArray();
        spells[index] = spells[index] with { Alias = string.IsNullOrWhiteSpace(SpellAlias.Text) ? null : SpellAlias.Text };
        Replace(selected with { Spells = spells });
        // Refresh the list label without resetting the alias text box's caret.
        RefreshRules(index);
    }
    private void OpenOverlaySettings(string id)
    {
        ReopenSettings();
        ShowBarEditor();
        if (definitions.FirstOrDefault(d => d.Id == id) is { } definition) OverlayList.SelectedItem = definition;
    }
}
