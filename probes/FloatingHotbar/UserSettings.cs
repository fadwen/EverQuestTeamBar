using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TeamBar;

internal enum AppearanceTheme { Dark, Light }
internal sealed record UserSettings
{
    public int Version { get; init; } = 2;
    public AppearanceTheme Theme { get; init; } = AppearanceTheme.Dark;
    public FloatingAppearance Floating { get; init; } = new();
    public bool SpellOverlaysLoaded { get; init; }
    public bool RestoreAfterFollow { get; init; }
    public bool UnpinOverlaysWhenInactive { get; init; }
    public KeySharing Sharing { get; init; } = new();
    public MouseSharing MouseSharing { get; init; } = new();
    public bool LinkPassThroughs { get; init; }
    public ShortcutBinding[] KeyboardBindings { get; init; } = [];
    public bool EnableScreenDetection { get; init; }
    public bool EnableSpellBarData { get; init; }
    public bool EnableDataCollection { get; init; }
    internal bool IsEnabled(MemoryFeature feature) => feature switch
    {
        MemoryFeature.ScreenDetection => EnableScreenDetection,
        MemoryFeature.SpellBarData => EnableSpellBarData,
        MemoryFeature.DataCollection => EnableDataCollection,
        _ => throw new ArgumentOutOfRangeException(nameof(feature))
    };
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IconGameDirectory { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ScreenGameDirectory { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EqShortcut { get; init; }


    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
}

// Personal preferences are independent of team profiles; an account-backed store can implement this later.
internal interface IUserSettingsStore
{
    UserSettings Load();
    void Save(UserSettings settings);


    void SaveFloating(FloatingAppearance appearance, FloatingAppearance expected);
    void SaveSpellOverlaysLoaded(bool loaded);
    void SaveRestoreAfterFollow(bool enabled);
    void SaveUnpinOverlaysWhenInactive(bool enabled);
    void SaveSharing(KeySharing sharing);
    void SaveMouseSharing(MouseSharing sharing);
    void SavePassThroughLink(bool linked);
    ShortcutBinding[] UpdateKeyboardBindings(Func<ShortcutBinding[], ShortcutBinding[]> update);
    void SaveScreenDetection(bool enabled);
    void SaveSpellBarData(bool enabled);
    void SaveDataCollection(bool enabled);
}

internal sealed class LocalUserSettingsStore(string path) : IUserSettingsStore
{
    internal static string DefaultPath => Path.Combine(InstalledAppData.DataDirectory, "user-settings.json");
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        Converters =
        {
            new JsonStringEnumConverter<AppearanceTheme>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<KeySharingMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };
    internal static void Validate(UserSettings settings)
    {
        if (settings.Version != 2 || !Enum.IsDefined(settings.Theme)) throw new InvalidDataException("This preferences file needs a newer version of Team Bar.");
        FloatingThemes.Validate(settings.Floating);
        KeyboardShortcuts.Validate(settings.KeyboardBindings);
        KeySharing.Validate(settings.Sharing);
        MouseSharing.Validate(settings.MouseSharing);
    }
    public UserSettings Load()
    {
        if (!File.Exists(path)) return new();
        var source = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidDataException("The preferences file must contain a settings object.");
        // Old preferences can contain both camel-case and Pascal-case copies of
        // retired loop settings. Drop those before case-insensitive lookup, which
        // would otherwise reject their duplicate names before migration can run.
        var json = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
        foreach (var (name, value) in source)
            if (!name.Equals("stopLoopsOnEscape", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("pauseLoopsOnEscape", StringComparison.OrdinalIgnoreCase))
                json.Add(name, value?.DeepClone());
        // Version 1 used one gate for detection and spells, and required that same
        // gate in addition to the collection checkbox before collection could read.
        if (!json.TryGetPropertyValue("version", out var version) || version is JsonValue number && number.TryGetValue<int>(out int v) && v == 1)
        {
            bool memory = json["allowGameMemoryReading"]?.Deserialize<bool>() ?? false;
            bool collection = json["enableDataCollection"]?.Deserialize<bool>() ?? false;
            json["version"] = 2;
            json["enableScreenDetection"] = memory;
            json["enableSpellBarData"] = memory;
            json["enableDataCollection"] = memory && collection;
        }
        json.Remove("allowGameMemoryReading");
        if (!json.ContainsKey("unpinOverlaysWhenInactive") && json["hideOverlaysWhenInactive"] is { } previousOverlayPreference)
            json["unpinOverlaysWhenInactive"] = previousOverlayPreference.DeepClone();
        json.Remove("hideOverlaysWhenInactive");
        var settings = json.Deserialize<UserSettings>(Options)!;
        Validate(settings);
        return PassThroughSettings.Normalize(settings);
    }
    public void Save(UserSettings settings) => Update(latest => latest with { Theme = settings.Theme });
    public void SaveSpellOverlaysLoaded(bool loaded) => Update(latest => latest with { SpellOverlaysLoaded = loaded });
    public void SaveRestoreAfterFollow(bool enabled) => Update(latest => latest with { RestoreAfterFollow = enabled });
    public void SaveUnpinOverlaysWhenInactive(bool enabled) => Update(latest => latest with { UnpinOverlaysWhenInactive = enabled });
    public ShortcutBinding[] UpdateKeyboardBindings(Func<ShortcutBinding[], ShortcutBinding[]> update)
    {
        ShortcutBinding[] result = [];
        Update(latest => latest with { KeyboardBindings = result = update(latest.KeyboardBindings) });
        return result;
    }
    public void SaveSharing(KeySharing sharing) => Update(latest => PassThroughSettings.Keys(latest, sharing));
    public void SaveMouseSharing(MouseSharing sharing) => Update(latest => PassThroughSettings.Mouse(latest, sharing));
    public void SavePassThroughLink(bool linked) => Update(latest => latest with { LinkPassThroughs = linked });
    public void SaveScreenDetection(bool enabled) => Update(latest => latest with { EnableScreenDetection = enabled });
    public void SaveSpellBarData(bool enabled) => Update(latest => latest with { EnableSpellBarData = enabled });
    public void SaveDataCollection(bool enabled) => Update(latest => latest with { EnableDataCollection = enabled });
    internal void SaveIconDirectory(string directory) => Update(latest => latest with { IconGameDirectory = directory });
    internal void SaveEqShortcut(string path)
    {
        EqDesktopShortcuts.FromShortcut(path);
        Update(latest => latest with { EqShortcut = Path.GetFullPath(path) });
    }
    internal void SaveScreenDirectory(string directory) => Update(latest => latest with { ScreenGameDirectory = ScreenInstallation.Validate(directory) });


    public void SaveFloating(FloatingAppearance appearance, FloatingAppearance expected) => Update(latest =>
    {
        if (!SameFloating(latest.Floating, expected)) throw new IOException("Floating preferences changed in another window. Reopen Settings to load the latest version.");
        return latest with { Floating = appearance };
    });
    internal static bool SameFloating(FloatingAppearance a, FloatingAppearance b) => JsonSerializer.Serialize(a) == JsonSerializer.Serialize(b);
    private void Update(Func<UserSettings, UserSettings> update)
    {
        string destination = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var fileLock = new FileStream(destination + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        // Preserve fields a future version may add, including changes saved by another open window.
        var updated = update(Load()); Validate(updated);
        var settings = PassThroughSettings.Normalize(updated);
        string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(stream, settings, Options); stream.Flush(true); }
            File.Move(temp, destination, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal sealed class MemoryUserSettingsStore(UserSettings? initial = null) : IUserSettingsStore
{
    private UserSettings value = PassThroughSettings.Normalize(initial ?? new());
    public UserSettings Load() => value;
    public void SavePassThroughLink(bool linked) => value = PassThroughSettings.Normalize(value with { LinkPassThroughs = linked });
    public void SaveMouseSharing(MouseSharing sharing) {MouseSharing.Validate(sharing);value=PassThroughSettings.Mouse(value,sharing);}
    public void Save(UserSettings settings) { LocalUserSettingsStore.Validate(settings); value = value with { Theme = settings.Theme }; }
    public void SaveSpellOverlaysLoaded(bool loaded) => value = value with { SpellOverlaysLoaded = loaded };
    public void SaveRestoreAfterFollow(bool enabled) => value = value with { RestoreAfterFollow = enabled };
    public void SaveUnpinOverlaysWhenInactive(bool enabled) => value = value with { UnpinOverlaysWhenInactive = enabled };
    public ShortcutBinding[] UpdateKeyboardBindings(Func<ShortcutBinding[], ShortcutBinding[]> update)
    {
        var result = update(value.KeyboardBindings);
        KeyboardShortcuts.Validate(result);
        value = PassThroughSettings.Normalize(value with { KeyboardBindings = result });
        return result;
    }
    public void SaveSharing(KeySharing sharing) { KeySharing.Validate(sharing); value = PassThroughSettings.Keys(value, sharing); }
    public void SaveScreenDetection(bool enabled) => value = value with { EnableScreenDetection = enabled };
    public void SaveSpellBarData(bool enabled) => value = value with { EnableSpellBarData = enabled };
    public void SaveDataCollection(bool enabled) => value = value with { EnableDataCollection = enabled };


    public void SaveFloating(FloatingAppearance appearance, FloatingAppearance expected)
    {
        if (!LocalUserSettingsStore.SameFloating(value.Floating, expected)) throw new IOException("Floating preferences changed in another window. Reopen Settings to load the latest version.");
        FloatingThemes.Validate(appearance); value = value with { Floating = appearance };
    }
}
