using C = System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private sealed class RefreshFailureSettings : IUserSettingsStore
    {
        private readonly MemoryUserSettingsStore inner = new();
        internal bool FailReads;
        public UserSettings Load() => FailReads ? throw new IOException("Synthetic preference refresh failure") : inner.Load();
        public void Save(UserSettings value) => inner.Save(value);
        public void SaveFloating(FloatingAppearance value, FloatingAppearance expected) => inner.SaveFloating(value, expected);
        public void SaveSpellOverlaysLoaded(bool value) => inner.SaveSpellOverlaysLoaded(value);
        public void SaveRestoreAfterFollow(bool value) => inner.SaveRestoreAfterFollow(value);
        public void SaveUnpinOverlaysWhenInactive(bool value) => inner.SaveUnpinOverlaysWhenInactive(value);
        public void SaveSharing(KeySharing sharing) => inner.SaveSharing(sharing);
        public void SavePassThroughLink(bool linked) => inner.SavePassThroughLink(linked);
        public void SaveMouseSharing(MouseSharing sharing) => inner.SaveMouseSharing(sharing);
        public ShortcutBinding[] UpdateKeyboardBindings(Func<ShortcutBinding[], ShortcutBinding[]> update) => inner.UpdateKeyboardBindings(update);
        public void SaveScreenDetection(bool value) => inner.SaveScreenDetection(value);
        public void SaveSpellBarData(bool value) => inner.SaveSpellBarData(value);
        public void SaveDataCollection(bool value) => inner.SaveDataCollection(value);
    }

    private static async Task TestAutoSaveRefreshFailure(Action<bool, string> check)
    {
        using var access = GameDataAccess.FixtureScope(true);
        string folder = Path.Combine(Path.GetTempPath(), "team-bar-save-refresh-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "overlays.json");
        var bar = SpellOverlayTests.Fixture().Definition with { Enabled = false, PersonaClass = "Shaman" };
        SpellOverlayStore.Save(path, SpellContainers.Normalize(new(3, [bar])), null);
        var preferences = new RefreshFailureSettings();
        var manager = new SpellOverlayManagerWindow(path, userSettings: preferences);
        manager.DiscoverCharacters = () => throw new InvalidOperationException("Save fixture must not discover a game.");
        manager.CaptureTarget = (_, _) => throw new InvalidOperationException("Save fixture must not read a game.");
        try
        {
            manager.SelectPreviewColumn(bar.Id);
            manager.Replace(manager.selected! with { Name = "Persisted rename" });
            check(manager.SaveFeedback.Text == "Saving…" && manager.SaveFeedback.Visibility == System.Windows.Visibility.Visible
                && !manager.savedLabelTimer.IsEnabled && manager.autoSaveTimer.IsEnabled,
                "Editing shows short saving feedback during the existing autosave delay.");
            preferences.FailReads = true;
            check(manager.FlushAutoSave() && !manager.dirty && manager.savedRefreshPending,
                "A post-save refresh failure preserves the successful save and a pending runtime refresh.");
            check(SpellOverlayStore.Load(path).Library.Overlays.Single().Name == "Persisted rename"
                && manager.SaveFeedback.Text == "Saved" && manager.savedLabelTimer.IsEnabled
                && manager.StatusLabel.Text.StartsWith("Changes saved.", StringComparison.Ordinal),
                "A committed rename is reported as saved even when display preferences cannot be read.");
            var warning = manager.StatusLabel.Text;
            manager.Status("Waiting for a character");
            manager.Status("");
            check(manager.StatusLabel.Text == warning, "Discovery and selection messages leave a pending refresh warning intact.");
            byte[] bytes = File.ReadAllBytes(path);
            var timestamp = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, timestamp);
            check(manager.FlushAutoSave() && manager.savedRefreshPending && manager.autoSaveTimer.IsEnabled,
                "A clean saved draft still retries a failed runtime refresh with a scheduled backoff.");
            preferences.FailReads = false;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (manager.savedRefreshPending || manager.savedLabelTimer.IsEnabled) await Task.Delay(20, timeout.Token);
            check(!manager.autoSaveTimer.IsEnabled && !manager.dirty && manager.StatusLabel.Visibility == System.Windows.Visibility.Collapsed
                && manager.SaveFeedback.Visibility == System.Windows.Visibility.Collapsed
                && File.ReadAllBytes(path).SequenceEqual(bytes) && File.GetLastWriteTimeUtc(path) == timestamp,
                "The saved label expires and automatic refresh recovery clears pending state without rewriting the saved library.");

            manager.Replace(manager.selected! with { Name = "Conflicting draft" });
            var external = SpellOverlayStore.Load(path);
            SpellOverlayStore.Save(path, external.Library with { Overlays = [external.Library.Overlays[0] with { Name = "External rename" }] }, external.Bytes);
            check(!manager.FlushAutoSave() && manager.dirty && manager.StatusLabel.Text.StartsWith("Changes not saved", StringComparison.Ordinal)
                && manager.StatusLabel.Text.Contains("Reopen") && manager.SaveFeedback.Text == "Unsaved"
                && SpellOverlayStore.Load(path).Library.Overlays.Single().Name == "External rename",
                "A real persistence conflict remains unsaved and preserves the external file.");
            var conflict = manager.StatusLabel.Text;
            manager.OpenContainerSettings(manager.containers.Single());
            manager.SelectPreviewColumn(bar.Id);
            manager.Status("Reading unavailable", true);
            manager.Dirty();
            check(manager.StatusLabel.Text == conflict && manager.SaveFeedback.Text == "Unsaved"
                && !manager.savedLabelTimer.IsEnabled && manager.dirty,
                "Selection, other messages and another scheduled save cannot dismiss a failed draft.");
            File.WriteAllBytes(path, bytes); // Simulate the other editor restoring the original revision.
            manager.PersistLibrary(manager.savedLibrary, manager.savedBytes);
            check(manager.dirty && manager.SaveFeedback.Text == "Unsaved" && manager.StatusLabel.Text == conflict,
                "A separate layout save cannot report that the pending editor draft was saved.");
            check(manager.FlushAutoSave() && !manager.dirty && manager.SaveFeedback.Text == "Saved"
                && manager.StatusLabel.Visibility == System.Windows.Visibility.Collapsed
                && SpellOverlayStore.Load(path).Library.Overlays.Single().Name == "Conflicting draft",
                "Only a successful draft write clears the conflict and starts a fresh saved confirmation.");
            var currentDock = manager.containers.Single().Id;
            manager.OpenContainerSettings(manager.containers.Single());
            check(!manager.containerList.Items.OfType<SharedGroupsLink>().Any() && !manager.dirty,
                "A dock with no shared buttons has no edge rows.");
            manager.ChangeContainer(manager.SelectedContainer! with { DockGroups = SpellDockTests.Groups().Take(1).ToArray() });
            check(manager.FlushAutoSave() &&
                SpellOverlayStore.Load(path).Library.Containers!.Single().DockGroups is { Length: 1 },
                "The new shared group saves before reopening.");
            manager.containerList.SelectedItem = manager.containerList.Items.OfType<SharedGroupsLink>().Single();
            manager.RestoreSavedDraft();
            check(manager.SelectedContainer?.Id == currentDock && manager.selected is null && manager.selectedEdge == SpellDockSide.Bottom &&
                manager.containerList.SelectedItem is SharedGroupsLink { Name: "Bottom Dock" } && manager.SelectedDock?.Id == "support",
                "Adopting a saved library keeps the selected edge and group.");
            var groupId = manager.SelectedDock!.Id;
            manager.OpenContainerSettings(manager.SelectedContainer!);
            manager.containerBody.Children.OfType<C.CheckBox>().Single().IsChecked = false;
            manager.containerBody.Children.OfType<C.ComboBox>().Single().SelectedIndex = 0;
            manager.containerBody.Children.OfType<C.TextBox>().Single().Text = "Party dock";
            check(manager.autoSaveTimer.IsEnabled && manager.FlushAutoSave() &&
                SpellOverlayStore.Load(path).Library.Containers!.Single() is
                    { Name: "Party dock", Enabled: false, FollowCharacterWindow: false, DockGroups: [var retained] }
                && retained.Id == groupId,
                "Changing visibility, placement and dock name together autosaves all three and retains shared controls.");
        }
        finally { preferences.FailReads = false; manager.exiting = true; manager.Close(); }
    }
}
