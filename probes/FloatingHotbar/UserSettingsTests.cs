using System.Text.Json;
using System.Text.Json.Nodes;
using W = System.Windows;
using M = System.Windows.Media;

namespace TeamBar;

internal static class UserSettingsTests
{
    internal static void Run(string path)
    {
        static void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
        if (File.Exists(path)) throw new IOException("Settings test output must be new.");
        var store = new LocalUserSettingsStore(path);
        Check(store.Load().Theme == AppearanceTheme.Dark && !File.Exists(path), "Missing preferences should default to dark without writing.");
        store.Save(new() { Theme = AppearanceTheme.Light });
        Check(new LocalUserSettingsStore(path).Load().Theme == AppearanceTheme.Light, "Theme was not remembered by a new store.");
        File.WriteAllText(path, """{"version":2,"sharing":{"enabled":true,"keys":["Ctrl+G","1"]}}""");
        Check(store.Load().Sharing is { Mode: KeySharingMode.WhiteListOnly, Keys: ["Ctrl+G", "1"], Blacklist: [] },
            "Pre-mode preferences stay on their original white list.");
        store.SaveSharing(store.Load().Sharing with { Mode = KeySharingMode.AllExceptBlacklist, Blacklist = ["Shift+F"] });
        Check(new LocalUserSettingsStore(path).Load().Sharing is
            { Mode: KeySharingMode.AllExceptBlacklist, Keys: ["Ctrl+G", "1"], Blacklist: ["Shift+F"] },
            "The selected mode and both key lists survive restart.");
        Check(!store.Load().MouseSharing.Enabled && store.Load().MouseSharing.ShowCursors,"Older profiles default mouse sharing off.");
        store.SaveMouseSharing(new MouseSharing {Enabled=true,ShowCursors=false,Excluded=["Fellwort"]});
        store.SaveSharing(store.Load().Sharing with {Enabled=false});
        store.Save(new() {Theme=AppearanceTheme.Dark});
        var restoredMouse=new LocalUserSettingsStore(path).Load();
        Check(restoredMouse.MouseSharing is {Enabled:true,ShowCursors:false} && !restoredMouse.MouseSharing.Includes("fellwort") &&
            !restoredMouse.Sharing.Enabled,"Mouse settings survive restart and unrelated preference updates independently.");
        const string legacyPreferences = "{\"Version\":1,\"theme\":\"light\",\"AllowGameMemoryReading\":true,\"EnableDataCollection\":true,\"stopLoopsOnEscape\":true,\"StopLoopsOnEscape\":false,\"pauseLoopsOnEscape\":true,\"PauseLoopsOnEscape\":false,\"futurePreference\":{\"keep\":true}}";
        File.WriteAllText(path, legacyPreferences);
        var legacy = store.Load();
        Check(legacy is { Version: 2, EnableScreenDetection: true, EnableSpellBarData: true, EnableDataCollection: true }
            && legacy.Extra!.Count == 1 && legacy.Extra["futurePreference"].GetProperty("keep").GetBoolean()
            && File.ReadAllText(path) == legacyPreferences,
            "Loading duplicate-case retired preferences must preserve unknown data and effective permissions without changing the source file.");
        store.Save(new() { Theme = AppearanceTheme.Dark });
        Check(store.Load().Extra!["futurePreference"].GetProperty("keep").GetBoolean(), "Saving appearance dropped unrelated settings.");
        Check(!File.ReadAllText(path).Contains("stopLoopsOnEscape", StringComparison.OrdinalIgnoreCase)
            && !File.ReadAllText(path).Contains("pauseLoopsOnEscape", StringComparison.OrdinalIgnoreCase),
            "Saving appearance retained an obsolete loop preference.");
        Check(!store.Load().SpellOverlaysLoaded && !store.Load().UnpinOverlaysWhenInactive, "Older settings preserve the existing overlay visibility behavior.");
        var oldOverlayPreferences = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        oldOverlayPreferences.Remove("unpinOverlaysWhenInactive");
        oldOverlayPreferences["hideOverlaysWhenInactive"] = true;
        File.WriteAllText(path, oldOverlayPreferences.ToJsonString());
        Check(store.Load().UnpinOverlaysWhenInactive, "The earlier beta preference enables focus-based pinning after upgrade.");
        store.SaveSpellOverlaysLoaded(true);
        store.SaveUnpinOverlaysWhenInactive(true);
        var reopened = new LocalUserSettingsStore(path);
        Check(reopened.Load().SpellOverlaysLoaded, "Loaded spell overlays must survive a new settings store.");
        store.Save(new() { Theme = AppearanceTheme.Light });
        Check(reopened.Load().SpellOverlaysLoaded && reopened.Load().UnpinOverlaysWhenInactive,
            "Saving an older settings draft must preserve overlay startup and automatic visibility preferences.");
        string shortcutProfile = Path.Combine(Path.GetDirectoryName(path)!, "team.json");
        string prefix = KeyboardShortcuts.ProfilePrefix(shortcutProfile);
        var shortcutChoices = KeyboardShortcuts.Choices(shortcutProfile, new(1, [], [], [new("test", "Fixture button", [])]), []);
        var action = shortcutChoices.Single(c => c.IsButton && c.Label.StartsWith("Run ", StringComparison.Ordinal));
        var keys = store.UpdateKeyboardBindings(existing => KeyboardShortcuts.Change(existing, prefix,
            new(KeyboardShortcuts.Master, "shift + ctrl + F9"), shortcutChoices));
        Check(keys.Single().Chord == "Ctrl+Shift+F9", "The shortcut store normalizes multi-modifier chords.");
        try
        {
            store.UpdateKeyboardBindings(existing => KeyboardShortcuts.Change(existing, prefix,
                new(action.Id, "Ctrl+Shift+F9"), shortcutChoices));
            throw new InvalidOperationException("A duplicate shortcut was accepted.");
        }
        catch (InvalidDataException error)
        {
            Check(error.Message.Contains("Fixture button") && error.Message.Contains("Toggle keyboard shortcuts"),
                "Conflicts identify both shortcut actions.");
        }
        store.UpdateKeyboardBindings(existing => KeyboardShortcuts.Change(existing, prefix,
            new(action.Id, "Ctrl+F9", true), shortcutChoices));
        Check(reopened.Load().KeyboardBindings is [_, { Chord: "Ctrl+F9", PassThrough: true }],
            "A different exact modifier combination may be assigned and survives reopening settings.");
        store.UpdateKeyboardBindings(existing => KeyboardShortcuts.Change(existing, prefix, new(action.Id, ""), shortcutChoices));
        Check(reopened.Load().KeyboardBindings is [{ Action: KeyboardShortcuts.Master }], "Clearing a shortcut only clears its own action.");
        store.SaveSharing(new() { Enabled = true, Keys = ["Shift+Alt+1"], Excluded = ["Elm"], ShowIndicator = false, ShowCharacterIcons = true, AllowToggleInChat = true });
        Check(reopened.Load().Sharing is { Enabled: true, Keys: ["Shift+Alt+1"], Excluded: ["Elm"], ShowIndicator: false, ShowCharacterIcons: true, AllowToggleInChat: true } &&
            reopened.Load().KeyboardBindings.Length == 1, "Pass-through options survive reopening without replacing shortcuts.");
        var previous = JsonNode.Parse(File.ReadAllText(path))!;
        previous["sharing"]!["shareInChat"] = false;
        File.WriteAllText(path, previous.ToJsonString());
        var updatedSharing = reopened.Load().Sharing;
        Check(updatedSharing.Enabled && updatedSharing.Shares("Shift+Alt+1") && !updatedSharing.Includes("Elm"),
            "The retired chat filter does not change the saved key list or participation.");
        store.SaveSharing(new());
        Check(!File.ReadAllText(path).Contains("shareInChat", StringComparison.OrdinalIgnoreCase), "Retired chat option was saved.");
        reopened.SaveSpellOverlaysLoaded(false);
        Check(!store.Load().SpellOverlaysLoaded && store.Load().Theme == AppearanceTheme.Light
            && store.Load().Extra!["futurePreference"].GetProperty("keep").GetBoolean(),
            "Hiding overlays must preserve appearance and unknown settings.");

        foreach (bool memory in new[] { false, true })
        foreach (bool collection in new[] { false, true })
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new
            {
                version = 1, allowGameMemoryReading = memory, enableDataCollection = collection,
                spellOverlaysLoaded = true, futurePreference = new { keep = 42 }
            }));
            var migrated = store.Load();
            Check(migrated.EnableScreenDetection == memory && migrated.EnableSpellBarData == memory &&
                migrated.EnableDataCollection == (memory && collection), "Migration must retain each previously effective permission.");
            store.Save(new() { Theme = AppearanceTheme.Light });
            using var written = JsonDocument.Parse(File.ReadAllText(path));
            var saved = written.RootElement;
            Check(saved.GetProperty("version").GetInt32() == 2 && !saved.TryGetProperty("allowGameMemoryReading", out _) &&
                saved.GetProperty("enableScreenDetection").GetBoolean() == memory &&
                saved.GetProperty("enableSpellBarData").GetBoolean() == memory &&
                saved.GetProperty("enableDataCollection").GetBoolean() == (memory && collection) &&
                saved.GetProperty("spellOverlaysLoaded").GetBoolean() && saved.GetProperty("futurePreference").GetProperty("keep").GetInt32() == 42,
                "Saving appearance must persist the migrated permissions, preserve spell startup and unknown fields, and retire the old gate.");
        }

        File.WriteAllText(path, "{\"version\":2,\"enableScreenDetection\":false,\"enableSpellBarData\":false,\"enableDataCollection\":false,\"stopLoopsOnEscape\":true,\"StopLoopsOnEscape\":false,\"PauseLoopsOnEscape\":true,\"pauseLoopsOnEscape\":false}");
        var stale = reopened.Load();
        Check(stale is { EnableScreenDetection: false, EnableSpellBarData: false, EnableDataCollection: false },
            "Retired duplicate-case preferences in a current file cannot enable memory-reading permissions.");
        store.SaveScreenDetection(true);
        reopened.SaveDataCollection(true);
        store.SaveSpellBarData(true);
        reopened.Save(stale with { Theme = AppearanceTheme.Light });
        Check(store.Load() is { EnableScreenDetection: true, EnableSpellBarData: true, EnableDataCollection: true },
            "Two preference stores and a stale theme draft must preserve independently enabled features.");
        reopened.SaveScreenDetection(false);
        store.SaveDataCollection(false);
        Check(reopened.Load() is { EnableScreenDetection: false, EnableSpellBarData: true, EnableDataCollection: false },
            "Disabling features from different stores must preserve the remaining permission.");

        foreach (string invalid in new[] { "{", "{\"version\":3,\"theme\":\"dark\"}", "{\"version\":1,\"theme\":\"unknown\"}" })
        {
            File.WriteAllText(path, invalid); bool rejected = false;
            try { store.Save(new() { Theme = AppearanceTheme.Light }); }
            catch (Exception error) when (error is JsonException or InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(path) == invalid, "Unreadable or newer preferences must not be overwritten.");
        }
        File.WriteAllText(path, "{\"version\":1,\"theme\":\"dark\"}");
        var preview = new MemoryUserSettingsStore(store.Load()); preview.Save(new() { Theme = AppearanceTheme.Light });
        FloatingThemeTests.Run(path + ".floating.json");
        Check(store.Load().Theme == AppearanceTheme.Dark, "Review-mode appearance should not modify persisted preferences.");
        foreach (var theme in Enum.GetValues<AppearanceTheme>())
        {
            var resources = new W.ResourceDictionary(); ThemePalette.Apply(resources, theme);
            foreach (var (foreground, background) in new[] { ("Text", "AppBackground"), ("Text", "Surface"), ("Muted", "Surface"), ("OnAccent", "Accent"), ("KeyText", "KeySurface"), ("WarningText", "WarningSurface"), ("Error", "AppBackground"), ("PreviewWarning", "PreviewSurface") })
            {
                var a = ((M.SolidColorBrush)resources[foreground]).Color; var b = ((M.SolidColorBrush)resources[background]).Color;
                double first = Luminance(a), second = Luminance(b), contrast = (Math.Max(first, second) + .05) / (Math.Min(first, second) + .05);
                Check(contrast >= 4.5, $"{theme} {foreground}/{background} contrast is too low: {contrast:F2}.");
            }
        }
    }
    private static double Luminance(M.Color color)
    {
        static double Linear(byte channel) { double c = channel / 255d; return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4); }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }
    internal sealed class FailingStore(UserSettings settings) : IUserSettingsStore
    {
        public UserSettings Load() => settings;
        public void Save(UserSettings value) => throw new IOException("Simulated settings write failure.");
        public void SaveSpellOverlaysLoaded(bool loaded) => throw new IOException("Simulated settings write failure.");
        public void SaveRestoreAfterFollow(bool enabled) => throw new IOException("Simulated settings write failure.");
        public void SaveUnpinOverlaysWhenInactive(bool enabled) => throw new IOException("Simulated settings write failure.");
        public void SaveSharing(KeySharing sharing) => throw new IOException();
        public void SaveMouseSharing(MouseSharing sharing) => throw new IOException();
        public void SavePassThroughLink(bool linked) => throw new IOException();
        public ShortcutBinding[] UpdateKeyboardBindings(Func<ShortcutBinding[], ShortcutBinding[]> update) => throw new IOException("Simulated settings write failure.");
        public void SaveScreenDetection(bool enabled) => throw new IOException("Simulated settings write failure.");
        public void SaveSpellBarData(bool enabled) => throw new IOException("Simulated settings write failure.");
        public void SaveDataCollection(bool enabled) => throw new IOException("Simulated settings write failure.");


        public void SaveFloating(FloatingAppearance value, FloatingAppearance expected) => throw new IOException("Simulated settings write failure.");
    }
}
