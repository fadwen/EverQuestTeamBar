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
            manager.Replace(manager.selected! with { Name = "Persisted rename" });
            preferences.FailReads = true;
            check(manager.FlushAutoSave() && !manager.dirty && manager.savedRefreshPending,
                "A post-save refresh failure preserves the successful save and a pending runtime refresh.");
            check(SpellOverlayStore.Load(path).Library.Overlays.Single().Name == "Persisted rename"
                && manager.StatusLabel.Text.StartsWith("Changes saved.", StringComparison.Ordinal),
                "A committed rename is reported as saved even when display preferences cannot be read.");
            byte[] bytes = File.ReadAllBytes(path);
            var timestamp = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, timestamp);
            check(manager.FlushAutoSave() && manager.savedRefreshPending && manager.autoSaveTimer.IsEnabled,
                "A clean saved draft still retries a failed runtime refresh with a scheduled backoff.");
            preferences.FailReads = false;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            while (manager.savedRefreshPending) await Task.Delay(20, timeout.Token);
            check(!manager.autoSaveTimer.IsEnabled && !manager.dirty && manager.StatusLabel.Text.StartsWith("All changes saved", StringComparison.Ordinal)
                && File.ReadAllBytes(path).SequenceEqual(bytes) && File.GetLastWriteTimeUtc(path) == timestamp,
                "Automatic refresh recovery clears pending state without rewriting the saved library.");

            manager.Replace(manager.selected! with { Name = "Conflicting draft" });
            var external = SpellOverlayStore.Load(path);
            SpellOverlayStore.Save(path, external.Library with { Overlays = [external.Library.Overlays[0] with { Name = "External rename" }] }, external.Bytes);
            check(!manager.FlushAutoSave() && manager.dirty && manager.StatusLabel.Text.StartsWith("Changes not saved", StringComparison.Ordinal)
                && SpellOverlayStore.Load(path).Library.Overlays.Single().Name == "External rename",
                "A real persistence conflict remains unsaved and preserves the external file.");
            manager.dirty = false;
        }
        finally { preferences.FailReads = false; manager.exiting = true; manager.Close(); }
    }
}
