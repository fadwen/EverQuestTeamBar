using System.Text.Json;

// A button owns its mappings and visibility. It has no bar ID or bar membership.
internal sealed record StandaloneButton(int Version, string Id, string Label, CharacterProfile[] Characters,
    PersonaProfile[] Personas, ButtonRule[] Rules, TargetSelector[] ShowFor, string? FollowCharacterId = null, bool Floating = true
    )
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? GroupAction { get; init; }
    // Null includes newly connected characters. An explicit empty list means manual Assist only.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? RepeatAssistCharacters { get; init; }
    // Null pins the active character when the repeat starts. A single click always uses the active character.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RepeatAssistLeader { get; init; }
    internal bool ReceivesRepeatedAssist(string name) => Preset == TeamBar.GroupCommand.Assist &&
        (RepeatAssistCharacters is null || RepeatAssistCharacters.Contains(name, StringComparer.OrdinalIgnoreCase));
    internal bool CanRepeat => Preset is not { } command || command == TeamBar.GroupCommand.Assist;
    // Older buttons allowed holding by default. New editors opt in explicitly.
    // A keyboard shortcut to toggle repeat is independent of the mouse gesture.
    public bool AllowRepeat { get; init; } = true;
    internal bool CanRepeatOnHold => CanRepeat && AllowRepeat;
    internal TeamBar.GroupCommand? Preset => GroupAction is null ? null : TeamBar.GroupCommand.FromTrigger(GroupAction)
        ?? throw new InvalidDataException("Unknown group action.");
    public TeamBar.OverlayButtonView View { get; init; } = TeamBar.OverlayButtonView.Compact;
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TeamBar.SpellAlternative? TrackedEffect { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TeamBar.ButtonCooldown? Cooldown { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public TargetRequirement TargetRequirement { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StopOnTargetChange { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RestoreHotbarPages { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RepeatInterval? RepeatInterval { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; init; }
    internal string ManagementName => TeamBar.OverlayButtonIcons.ManagementName(Label, Icon, Rules.FirstOrDefault()?.Key);
    [System.Text.Json.Serialization.JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }
    internal TeamButton AsTeamButton() => new(Id, Label, Rules)
    {
        TargetRequirement = TargetRequirement, StopOnTargetChange = StopOnTargetChange,
        RestoreHotbarPages = RestoreHotbarPages, AllowRepeat = CanRepeatOnHold, RepeatInterval = RepeatInterval
    };
    internal TeamDefinition AsTeam() => new(1, Characters, Personas, Preset is not null ? [] : [AsTeamButton()]);
}
internal sealed record SavedButton(string Path, StandaloneButton Value, byte[] Bytes);

internal static class StandaloneButtons
{
    internal static string DirectoryFor(string profile) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(profile))!, "buttons");
    internal static string PathFor(string profile, string id)
    {
        if (id.Length is < 1 or > 40 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')) throw new InvalidDataException("Invalid button ID.");
        return Path.Combine(DirectoryFor(profile), id + ".json");
    }
    internal static string[] DefinitionPaths(string profile)
    {
        string directory = DirectoryFor(profile);
        if (!Directory.Exists(directory)) return [];
        return Directory.GetFiles(directory, "*.json").Where(p => !new[] { ".bar-position.json", ".screen-positions.json", ".windows.json" }
            .Any(suffix => p.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))).Order().ToArray();
    }
    internal static SavedButton[] Load(string profile)
    {
        var paths = DefinitionPaths(profile);
        var buttons = paths.Select(path =>
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (System.Text.Json.Nodes.JsonNode.Parse(bytes) is not System.Text.Json.Nodes.JsonObject)
                throw new InvalidDataException("Empty standalone button.");
            var value = JsonSerializer.Deserialize<StandaloneButton>(bytes, Program.Json);
            if (value is null) return null; // A legacy loop-control button has no one-tap action.
            Validate(value);
            if (!string.Equals(Path.GetFullPath(path), PathFor(profile, value.Id), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A standalone button's file name must match its ID.");
            return new SavedButton(path, value, bytes);
        }).OfType<SavedButton>().ToArray();
        return buttons;
    }
    internal static void Validate(StandaloneButton value)
    {
        value.Cooldown?.Validate();
        if (value.TrackedEffect is { } effect && (effect.SpellId is <1 or >1000000 || string.IsNullOrWhiteSpace(effect.Name) || effect.Name.Length>255))
            throw new InvalidDataException("Choose a valid effect to track.");
        if (value.View is not (TeamBar.OverlayButtonView.Compact or TeamBar.OverlayButtonView.SpellList)) throw new InvalidDataException("Choose compact or spell list button view.");
        if (value.Version != 1 || value.ShowFor is null || value.ShowFor.Length > 32) throw new InvalidDataException("Invalid standalone button visibility.");
        if (value.Preset is not null && (value.Rules is not { Length: 0 } ||
            value.TargetRequirement != TargetRequirement.Any || value.StopOnTargetChange || value.RestoreHotbarPages))
            throw new InvalidDataException("Group buttons use the shared command settings.");
        if (!value.CanRepeat && value.RepeatInterval is not null)
            throw new InvalidDataException($"{value.Preset!.Name} runs once and cannot repeat.");
        if (value.Preset == TeamBar.GroupCommand.Assist)
            ActionSequenceSettings.ValidateRepeatInterval(value.RepeatInterval);
        Routing.Validate(value.AsTeam(), [], requireClients: false);
        if (value.RepeatAssistLeader is { } leader && (value.Preset != TeamBar.GroupCommand.Assist ||
            !value.Characters.Any(c => c.Name.Equals(leader, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Choose a saved character to lead repeated Assist.");
        if (value.RepeatAssistCharacters is { } names)
        {
            var remaining = value.Characters.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (value.Preset != TeamBar.GroupCommand.Assist || names.Any(name => !remaining.Remove(name)))
                throw new InvalidDataException("Choose each saved character at most once for repeated Assist.");
        }
        AnchorPositions.ValidateCharacter(value.FollowCharacterId, value.Characters);
        var selectors = new HashSet<string>();
        foreach (var selector in value.ShowFor)
        {
            if (selector is null || !selectors.Add(TeamEditing.SelectorKey(selector))) throw new InvalidDataException("Remove duplicate visibility conditions.");
            if (selector.Audience is not null) throw new InvalidDataException("Team recipients cannot be used as visibility conditions.");
            if (selector.PersonaId is not null)
            {
                var persona = value.Personas.SingleOrDefault(p => string.Equals(p.Id, selector.PersonaId, StringComparison.OrdinalIgnoreCase));
                if (persona?.Class is null || selector.CharacterId is not null || selector.Class is not null) throw new InvalidDataException("Visibility needs a class-specific persona.");
            }
            else if (selector.CharacterId is not null)
            {
                if (!value.Characters.Any(c => c.Id.Equals(selector.CharacterId, StringComparison.OrdinalIgnoreCase))
                    || selector.Class is not null && !Identity.Classes.Any(c => TeamEditing.ClassKey(c) == TeamEditing.ClassKey(selector.Class)))
                    throw new InvalidDataException("Choose a saved character and valid persona class for visibility.");
            }
            else if (selector.Class is null || !Identity.Classes.Any(c => TeamEditing.ClassKey(c) == TeamEditing.ClassKey(selector.Class)))
                throw new InvalidDataException("Choose a character, class or named persona for visibility.");
        }
    }
    internal static bool Visible(StandaloneButton value, DetectedClient[] clients) => value.ShowFor.Length == 0 || value.ShowFor.Any(selector =>
    {
        if (selector.PersonaId is null)
        {
            string? name = selector.CharacterId is null ? null : value.Characters.Single(c => c.Id.Equals(selector.CharacterId, StringComparison.OrdinalIgnoreCase)).Name;
            return clients.Any(c => (name is null || c.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                && (selector.Class is null || TeamEditing.ClassKey(c.Character.Class) == TeamEditing.ClassKey(selector.Class)));
        }
        var persona = value.Personas.Single(p => string.Equals(p.Id, selector.PersonaId, StringComparison.OrdinalIgnoreCase));
        var character = value.Characters.Single(c => string.Equals(c.Id, persona.CharacterId, StringComparison.OrdinalIgnoreCase));
        return clients.Any(c => string.Equals(c.Character.Name, character.Name, StringComparison.OrdinalIgnoreCase) && TeamEditing.ClassKey(c.Character.Class) == TeamEditing.ClassKey(persona.Class!));
    });
    internal static RoutedTap[] Resolve(StandaloneButton value, DetectedClient[] clients)
    {
        var team = TeamEditing.MergeDetected(value.AsTeam(), clients);
        // A preset describes the connected roster for display and click validation.
        // Only the group runner can turn this intent into physical input.
        if (value.Preset is { } command)
            return clients.Select(c => new RoutedTap(c.ProcessId, c.Character.Class, c.Character.Name, command.Title, 0)
                { GroupAction = command.Trigger, RepeatInterval = value.RepeatInterval }).ToArray();
        return Routing.Resolve(team, value.Id, TeamEditing.Bind(team, clients));
    }
    internal static RoutingConflict[] Conflicts(StandaloneButton value, DetectedClient[] clients)
    {
        var team = TeamEditing.MergeDetected(value.AsTeam(), clients);
        return Routing.Conflicts(team, TeamEditing.Bind(team, clients));
    }
    internal static ButtonMapping Display(StandaloneButton value, DetectedClient[] clients)
    {
        var team = TeamEditing.MergeDetected(value.AsTeam(), clients);
        if (value.Preset is { } command)
        {
            TargetMapping[] hints = value.CanRepeatOnHold && value.RepeatAssistLeader is { } leader
                ? [new("Click", "Assist the character you’re playing"), new("Hold", "Assist " + leader)]
                : [new(command.Title, "Active EQ window")];
            return new(value.Id, value.Label, hints) { Icon = value.Icon, SingleClick = !value.CanRepeatOnHold };
        }
        return Routing.DisplayButton(team, value.Id, TeamEditing.Bind(team, clients)) with { Icon = value.Icon };
    }
    internal static void CheckUnchanged(string path, byte[]? expected)
    {
        byte[]? actual = File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (expected is null ? actual is not null : actual is null || !expected.SequenceEqual(actual))
            throw new IOException("This button changed in another editor. Reopen configuration before saving it.");
    }
    internal static byte[] Save(string path, StandaloneButton value, byte[]? expected)
    {
        Validate(value); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        CheckUnchanged(path, expected); WindowLayouts.SaveJson(path, value);
        byte[] bytes = File.ReadAllBytes(path); TeamBar.SavedInputSettings.NotifySaved(path); return bytes;
    }
    internal static void Remove(string path, byte[]? expected)
    {
        if (expected is null) return;
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        CheckUnchanged(path, expected);
        // Retain a recoverable copy when the user removes a saved button.
        string archive = Path.Combine(Path.GetDirectoryName(path)!, "removed"); Directory.CreateDirectory(archive);
        File.Move(path, Path.Combine(archive, Path.GetFileNameWithoutExtension(path) + "-" + Guid.NewGuid().ToString("N") + ".json"));
        TeamBar.SavedInputSettings.NotifySaved(path);
    }
}
