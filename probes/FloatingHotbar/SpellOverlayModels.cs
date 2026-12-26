using System.Text.Json;
using System.Text.Json.Serialization;
namespace TeamBar;

internal enum OverlayButtonView { Compact, SpellList, IconOnly }

internal enum SpellTargetKind { Npc, Player, Either, Cooldown, AlternateAbility, Item }
internal enum SpellCasterKind { Mine, Anyone }
internal enum SlowTracking { Slow, LanguidBite }
internal sealed record SpellAlternative(int SpellId, string Name, int? IconId = null);
internal sealed record OverlayDesktopPosition(int X, int Y);
internal sealed record SpellWatch(int SpellId, string Name, SpellTargetKind Target = SpellTargetKind.Npc,
    SpellCasterKind Caster = SpellCasterKind.Mine, bool ShowMissing = true, int? IconId = null, bool ExpandTriggered = true,
    string[]? PersonaClasses = null, string? ClickKey = null, SpellAlternative[]? Alternatives = null, string? Alias = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RepeatInterval? RepeatInterval { get; init; }
    // Existing saved actions predate the switch and always supported long presses.
    public bool AllowRepeat { get; init; } = true;
    public bool AutoKey { get; init; }
    // A manual choice without a recorded key is inert, even after a reload.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ManualKeyPending { get; init; }
    // Keep an inactive binding separate so a passive timer cannot send it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PausedManualKey { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ActionId { get; init; }
    public bool ShowCooldown { get; init; } = true;
    public bool ShowCompactName { get; init; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? HiddenEffects { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SlowTracking? TrackSlow { get; init; }
    // Preserve passive timer preferences without hiding the button needed to cast or reapply a spell.
    [JsonIgnore] internal bool ShowWhenMissing => HasAction || ManualKeyPending || ShowMissing;
    [JsonIgnore] internal bool TimerOnly => Target is SpellTargetKind.Cooldown or SpellTargetKind.AlternateAbility or SpellTargetKind.Item;
    [JsonIgnore] internal bool HasAction => AutoKey || ClickKey is not null;
    [JsonIgnore] internal string KeyLabel => AutoKey ? "Auto" : ClickKey ?? (ManualKeyPending ? "Choose a key" : "Display only");
    public OverlayButtonView View { get; init; } = OverlayButtonView.SpellList;
    [JsonIgnore] public string DisplayName => string.IsNullOrWhiteSpace(Alias) ? Name : Alias.Trim();
}
internal sealed record SpellOverlayDefinition(string Id, string Name, string Character, SpellWatch[] Spells,
    bool Enabled = true, double X = .75, double Y = .2, int Width = 390, double Opacity = .94,
    ScreenPosition[]? Screens = null, bool Locked = true, double Scale = 1, string? PersonaClass = null, SpellDockGroup[]? DockGroups = null,
    bool FollowCharacterWindow = true, OverlayDesktopPosition? FreePosition = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? ActionOrder { get; init; }
    [JsonIgnore] internal bool TightSpacing { get; init; }
    public string? ColumnGroup { get; init; }
    public int ColumnOrder { get; init; }
    // A missing filter preserves the original single-class format. An empty list is an explicit Any class.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? VisibleClasses { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseDockNameplates { get; init; }
    public bool ShowNameplateResources { get; init; } = true;
    // Read older columns with separate toggles. Only the combined setting is saved.
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
    private bool ShowTargetName { get; init; } = true;
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWriting)]
    private bool ShowTargetHealth { get; init; } = true;
    private bool? targetNameplate;
    public bool ShowTargetNameplate
    {
        get => targetNameplate ?? (ShowTargetName || ShowTargetHealth);
        init => targetNameplate = value;
    }
    [JsonIgnore] internal string PersonaLabel => VisibleClasses switch
    {
        [] => "Any class",
        { } classes => string.Join(", ", classes),
        _ => PersonaClass ?? ""
    };
    public string CharacterPersona => PersonaLabel.Length == 0 ? Character : $"{Character} · {PersonaLabel}";
    [JsonIgnore] public string EditorName => string.IsNullOrWhiteSpace(Name) ? (!string.IsNullOrWhiteSpace(Character) ? CharacterPersona : "Unnamed column") : Name;
    internal bool MatchesPersona(string? value) => VisibleClasses switch
    {
        null => PersonaClass is null || string.Equals(PersonaClass, value, StringComparison.OrdinalIgnoreCase),
        [] => Identity.Classes.Contains(value, StringComparer.OrdinalIgnoreCase),
        _ => VisibleClasses.Contains(value, StringComparer.OrdinalIgnoreCase)
    };
    [JsonIgnore] internal bool HasClickMappings => Spells.Any(s => s.HasAction) || DockGroups?.Any(g => g.ButtonIds.Length > 0) == true;
}
// Only editor inputs are saved during setup. Drafts have no active placements, actions or identifiers.
internal sealed record DockSetupColumn(string Character, string Name, string[] Personas);

internal sealed record SpellOverlayLibrary(int Version, SpellOverlayDefinition[] Overlays)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, DockSetupColumn[]>? DockSetups { get; init; }
    public SpellBarContainer[]? Containers { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SpellWatch[]? ActionButtons { get; init; }
}
internal sealed record WatchedSpellRow(int Priority, SpellWatch Rule, string State, int? RemainingMilliseconds, int? IconId,
    WatchedSpellRow[]? Children = null, string? CasterName = null, string? MatchedSpellName = null)
{
    internal AbilityAction? Action { get; init; }
    internal string? EffectiveKey => Rule.AutoKey ? Action?.AutomaticKey : Rule.ClickKey;
    internal string? SourceToken => Rule.HasAction ? Action?.Identity : null;
    public int? DisplayPriority { get; init; }
    public int HiddenParts { get; init; }
    public string Name => Rule.DisplayName;
    public bool Missing => State == "Missing" || Children?.Any(c => c.Missing) == true;
    // Parts hidden by an active-only timer still count, so a partly missing group is never applied.
    public bool Applied => Children is { } children ? HiddenParts == 0 && children.All(c => c.State == "Active") : State == "Active";
    // A single selected effect supplies the cast button's timer. A second effect
    // hidden only because it is missing must still count toward the group.
    public string Time => HiddenParts == 0 && Children is [var only] ? only.Time
        : Children is { } children ? children.Any(c => c.Missing) ? $"{children.Count(c => c.Missing)} missing"
        : children.Any(c => c.State != "Active") ? "Check caster"
        : HiddenParts > 0 ? $"{children.Length} of {children.Length + HiddenParts} active" : $"{children.Length} active"
        : RemainingMilliseconds is not { } ms ? State : ms < 0 ? "No timer"
        : ms >= 3600000 ? $"{ms / 3600000}h {ms / 60000 % 60:00}m {ms / 1000 % 60:00}s" : $"{ms / 60000}:{ms / 1000 % 60:00}";
}
internal enum SpellTargetDisplay { Name, None, Status }
internal sealed record SpellOverlayState(string Target, string Message, WatchedSpellRow[] Rows)
{
    internal Dictionary<int,WatchedSpellRow> Tracked { get; init; } = [];
    public SpellTargetDisplay TargetDisplay { get; init; }
    public double? TargetHealthPercent { get; init; }
    public string? CharacterClass { get; init; }
    public double? CharacterHealthPercent { get; init; }
    public double? CharacterManaPercent { get; init; }
    public double? CharacterEndurancePercent { get; init; }
}

internal static class SpellOverlayRules
{
    internal static SpellOverlayState Evaluate(SpellOverlayDefinition definition, TargetCapture? capture, string? error = null,
        SpellOverlayCatalog? catalog = null)
    {
        var result = EvaluateCore(definition, capture, error, catalog);
        bool matches = error is null && capture is not null
            && capture.CharacterName.Equals(definition.Character, StringComparison.OrdinalIgnoreCase)
            && definition.MatchesPersona(capture.CharacterClass);
        var resources = matches ? capture!.CharacterResources : null;
        if (matches && definition.Spells.Any(s => s.TimerOnly))
        {
            var timers = definition.Spells.Select((s,i) => (s,i)).Where(p => p.s.TimerOnly &&
                (p.s.PersonaClasses is null || p.s.PersonaClasses.Contains(capture!.CharacterClass, StringComparer.OrdinalIgnoreCase)))
                .Select(p => p.s.TrackSlow != null && capture is { Target.RawType: 1 } && MyTargetSpells.Matches(capture)
                    ? MatchSlow(capture, p.s, p.i + 1, catalog)
                    : new WatchedSpellRow(p.i + 1, p.s, "Cooldown", null, p.s.IconId));
            result = result with { Rows = timers.Concat(result.Rows).Select((row,i) => row with { DisplayPriority = i + 1 }).ToArray() };
        }
        return result with {
            TargetDisplay = !matches ? SpellTargetDisplay.Status : capture!.Target is null ? SpellTargetDisplay.None : SpellTargetDisplay.Name,
            CharacterClass = matches ? capture!.CharacterClass : null,
            TargetHealthPercent = matches && capture!.Target is not null ? capture.TargetHealthPercent : null,
            CharacterHealthPercent = ValidPercent(resources?.HealthPercent),
            CharacterManaPercent = ValidPercent(resources?.ManaPercent),
            CharacterEndurancePercent = ValidPercent(resources?.EndurancePercent) };
    }
    private static double? ValidPercent(double? value) => value is >= 0 and <= 100 ? value : null;
    // Key sequences specify an effect on the target directly. Match its ranks without treating it as the cast spell.
    internal static Dictionary<int, WatchedSpellRow> EvaluateTrackedEffects(SpellOverlayDefinition definition,
        TargetCapture capture, SpellOverlayCatalog? catalog) =>
        EvaluateCore(definition, capture, null, catalog, directEffects: true).Rows.ToDictionary(r => r.Rule.SpellId);

    private static SpellOverlayState EvaluateCore(SpellOverlayDefinition definition, TargetCapture? capture, string? error,
        SpellOverlayCatalog? catalog, bool directEffects = false)
    {
        if (error is not null) return new("Reading unavailable", error, []);
        if (capture is null) return new("Waiting for character", "Waiting for a verified reading", []);
        if (!string.Equals(capture.CharacterName, definition.Character, StringComparison.OrdinalIgnoreCase))
            return new("Character changed", "Waiting for the configured character", []);
        if (!definition.MatchesPersona(capture.CharacterClass))
            return new("Persona changed", "Waiting for the configured class", []);
        if (capture.Target is null) return new("No target", "Select a target in EverQuest", []);
        if (!MyTargetSpells.Matches(capture)) return new(capture.Target.Name, "Waiting for target spell data", []);
        var personaRules = definition.Spells.Select((r, i) => (Rule: r, Priority: i + 1)).Where(r =>
            r.Rule.PersonaClasses is null || r.Rule.PersonaClasses.Contains(capture.CharacterClass, StringComparer.OrdinalIgnoreCase)).ToArray();
        var rules = personaRules.Where(r => !r.Rule.TimerOnly && capture.Target.RawType is 0 or 1 && (r.Rule.Target == SpellTargetKind.Either
            || (r.Rule.Target == SpellTargetKind.Player ? capture.Target.RawType == 0 : capture.Target.RawType == 1))).ToArray();
        var rows = new List<WatchedSpellRow>();
        foreach (var (rule, priority) in rules)
        {
            if (rule.TrackSlow != null && capture.Target.RawType == 1)
            {
                var tracked = MatchSlow(capture, rule, priority, catalog);
                if (!tracked.Missing || rule.ShowWhenMissing) rows.Add(tracked);
                continue;
            }
            if (rule.Alternatives is { Length: > 0 } alternatives)
            {
                var options = new[] { new SpellAlternative(rule.SpellId, rule.Name, rule.IconId) }.Concat(alternatives)
                    .Select(option => MatchOption(rule, priority, option)).ToArray();
                // The OR rule is satisfied by any complete option. Prefer the option
                // that remains complete longest, with saved option order breaking ties.
                var result = options.Where(r => r.State == "Active").OrderByDescending(Lifetime).FirstOrDefault()
                    ?? options.FirstOrDefault(r => r.State != "Missing") ?? options[0];
                if (!result.Missing || rule.ShowWhenMissing)
                    rows.Add(result with { Rule = rule, IconId = result.State == "Missing" ? rule.IconId : result.IconId });
                continue;
            }
            // ExpandTriggered is retained in saved files for compatibility. Cast spells always use verified effects.
            var plan = directEffects ? null : catalog?.Resolve(rule.SpellId);
            if (plan?.Error is { } problem) { rows.Add(new(priority, rule, problem, null, rule.IconId)); continue; }
            if (plan?.Children.Length > 0)
            {
                var families = plan.SelectedEffects(rule);
                var children = families.Select(child => Match(rule with { SpellId = child.SpellIds[0], Name = child.Name,
                    IconId = child.Icon, Alias = null }, priority, child.SpellIds)).OfType<WatchedSpellRow>().ToArray();
                var group = new WatchedSpellRow(priority, rule, "Group", null, rule.IconId, children)
                    { HiddenParts = families.Length - children.Length };
                if (children.Length > 0) rows.Add(group.Applied ? group with { CasterName = Casters(children), MatchedSpellName = Names(children) } : group);
            }
            else if (Match(rule, priority, catalog?.MatchingSpellIds(rule.SpellId) ?? [rule.SpellId]) is { } row) rows.Add(row);
        }
        WatchedSpellRow MatchOption(SpellWatch rule, int priority, SpellAlternative option)
        {
            var optionRule = rule with { SpellId = option.SpellId, Name = option.Name, IconId = option.IconId,
                Alternatives = null, ShowMissing = true, Alias = null };
            if (catalog is null)
                return new(priority, optionRule, "Spell data unavailable", null, option.IconId);
            var plan = catalog.Resolve(option.SpellId);
            if (plan.Error is { } problem) return new(priority, optionRule, problem, null, option.IconId);
            if (plan.Children.Length > 0)
            {
                // Missing children must participate even when the top-level rule hides
                // missing rows; one present child cannot satisfy a compound option.
                var children = plan.Children.Select(child => MatchPresentOrMissing(capture, optionRule with {
                    SpellId = child.SpellIds[0], Name = child.Name, IconId = child.Icon }, priority, child.SpellIds)).ToArray();
                if (children.All(c => c.State == "Active"))
                    return new(priority, optionRule, "Active", children.OrderBy(Lifetime).First().RemainingMilliseconds,
                        option.IconId, CasterName: Casters(children), MatchedSpellName: Names(children));
                var unresolved = children.FirstOrDefault(c => c.State is not ("Active" or "Missing"));
                return new(priority, optionRule, unresolved?.State ?? "Missing", null, option.IconId);
            }
            return MatchPresentOrMissing(capture, optionRule, priority, catalog.MatchingSpellIds(option.SpellId));
        }
        WatchedSpellRow? Match(SpellWatch rule, int priority, int[] spellIds)
        {
            var row = MatchPresentOrMissing(capture, rule, priority, spellIds);
            return row.Missing && !rule.ShowWhenMissing ? null : row;
        }
        return new(capture.Target.Name, personaRules.Length == 0 ? $"No watched spells for your {capture.CharacterClass} persona"
            : rules.Length == 0 ? "No watched spells for this target type"
            : rows.Count == 0 ? "No watched spells currently present" : "Your configured spell order",
            rows.Select(row => row with { DisplayPriority = Array.FindIndex(rules, r => r.Priority == row.Priority) + 1 }).ToArray());
    }
    private static WatchedSpellRow MatchSlow(TargetCapture capture, SpellWatch rule, int priority, SpellOverlayCatalog? catalog)
    {
        // Only change which duration we read. The original AA or spell still owns the
        // button, icon, shortcut, cooldown, target checks and repeat behavior.
        if (catalog?.SlowEffect(rule) is not { } slow) return new(priority, rule, "Unknown", null, rule.IconId);
        var effect = rule.TrackSlow == SlowTracking.LanguidBite ? catalog.LanguidBiteEffect() : slow;
        if (effect == null) return new(priority, rule, "Unknown", null, rule.IconId);
        return MatchPresentOrMissing(capture, rule, priority, catalog.MatchingSpellIds(effect.SpellId)) with { IconId = rule.IconId };
    }
    private static WatchedSpellRow MatchPresentOrMissing(TargetCapture capture, SpellWatch rule, int priority, int[] spellIds)
    {
        var candidates = capture.Buffs!.Effects.Where(e => spellIds.Contains(e.SpellId)).ToArray();
        var matching = candidates.Where(e => rule.Caster == SpellCasterKind.Anyone
            || string.Equals(e.CasterName, capture.CharacterName, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(e => e.RemainingMilliseconds < 0 ? int.MaxValue : e.RemainingMilliseconds).FirstOrDefault();
        if (matching is not null) return new(priority, rule, "Active", matching.RemainingMilliseconds, matching.IconId ?? rule.IconId,
            CasterName: Known(matching.CasterName), MatchedSpellName: Known(matching.SpellName) ?? rule.Name);
        var unknown = candidates.FirstOrDefault(e => string.IsNullOrWhiteSpace(e.CasterName));
        if (rule.Caster == SpellCasterKind.Mine && unknown is not null)
            return new(priority, rule, "Caster unknown", null, unknown.IconId ?? rule.IconId,
                MatchedSpellName: Known(unknown.SpellName) ?? rule.Name);
        return new(priority, rule, "Missing", null, rule.IconId);
    }
    private static string? Known(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    private static long Lifetime(WatchedSpellRow row) => row.RemainingMilliseconds is { } ms ? ms < 0 ? long.MaxValue : ms : 0;
    private static string? Casters(WatchedSpellRow[] rows) => rows.Any(r => r.CasterName is null) ? null
        : string.Join(", ", rows.Select(r => r.CasterName).Distinct(StringComparer.OrdinalIgnoreCase));
    private static string Names(WatchedSpellRow[] rows) =>
        string.Join(" + ", rows.Select(r => r.MatchedSpellName ?? r.Name).Distinct(StringComparer.OrdinalIgnoreCase));
}

internal static class SpellOverlayStore
{
    internal const int MaxAlternatives = 12;
    internal const int MaxOverlays = 128;
    internal static string DefaultPath => Path.Combine(Path.GetDirectoryName(LocalUserSettingsStore.DefaultPath)!, "spell-overlays.json");
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
    internal static void Validate(SpellOverlayLibrary library)
    {
        if (library.Version is not (1 or 2 or 3) || library.Overlays is null || library.Overlays.Length > MaxOverlays)
            throw new InvalidDataException($"Use up to {MaxOverlays} spell bars.");
        if (library.DockSetups is { } drafts)
        {
            // An empty key identifies the one new dock. Other keys belong to previously saved empty docks.
            if (drafts.Count > 129) throw new InvalidDataException("Too many unfinished docks.");
            foreach (var (key, columns) in drafts)
            {
                var characters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (key.Length > 64 || columns is null || columns.Length is 0 or > MaxOverlays ||
                    columns.Any(c => c is null || string.IsNullOrWhiteSpace(c.Character) || c.Character.Length > 30 ||
                        c.Character.Any(char.IsControl) || !characters.Add(c.Character) || c.Name is null or { Length: > 60 } ||
                        c.Personas is null || c.Personas.Length > Identity.Classes.Length ||
                        c.Personas.Any(p => !Identity.Classes.Contains(p, StringComparer.OrdinalIgnoreCase)) ||
                        c.Personas.Distinct(StringComparer.OrdinalIgnoreCase).Count() != c.Personas.Length))
                    throw new InvalidDataException("Check the characters and personas in the unfinished dock.");
            }
        }
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var overlay in library.Overlays)
        {
            if (overlay is not null && (overlay.ColumnGroup is { } columnGroup && (columnGroup.Length is < 1 or > 60 || columnGroup.Any(char.IsControl))
                || overlay.ColumnOrder is < 0 or > 127))
                throw new InvalidDataException("Choose a column group name up to 60 characters and a position from 1 to 128.");
            if (overlay is null || string.IsNullOrWhiteSpace(overlay.Id) || overlay.Id.Length > 64 || !ids.Add(overlay.Id)
                || overlay.Name is null or { Length: > 60 } || string.IsNullOrWhiteSpace(overlay.Character)
                || overlay.Character.Length > 30 || overlay.Spells is null || overlay.Spells.Length > 24
                || !ValidPosition(overlay.X, overlay.Y) || overlay.Width is < 260 or > 700
                || !double.IsFinite(overlay.Opacity) || overlay.Opacity is < .35 or > 1
                || !double.IsFinite(overlay.Scale) || overlay.Scale is < .5 or > 2)
                throw new InvalidDataException("Each overlay needs a character, up to 24 spells, and valid placement. Its optional name can be up to 60 characters.");
            if ((library.Version >= 2 || overlay.PersonaClass is not null)
                && !Identity.Classes.Contains(overlay.PersonaClass, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose a class for each spell bar.");
            if (overlay.VisibleClasses is { } visible && (library.Version < 2 || visible.Length > Identity.Classes.Length
                || visible.Any(c => !Identity.Classes.Contains(c, StringComparer.OrdinalIgnoreCase))
                || visible.Distinct(StringComparer.OrdinalIgnoreCase).Count() != visible.Length
                || visible.Length > 0 && !visible.Contains(overlay.PersonaClass, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidDataException("Choose valid personas or Any class for each column.");
            var spells = new HashSet<(int, SpellTargetKind)>();
            SpellDockRules.Validate(overlay.DockGroups);
            foreach (var rule in overlay.Spells)
            {
                if (library.Version >= 2 && rule?.PersonaClasses is not null)
                    throw new InvalidDataException("Class belongs to the spell bar, not individual spells.");
                if (rule is null || rule.SpellId is < 1 or > 1000000 || string.IsNullOrWhiteSpace(rule.Name) || rule.Name.Length > 255
                    || !Enum.IsDefined(rule.Target) || !Enum.IsDefined(rule.Caster) || !Enum.IsDefined(rule.View)
                    || rule.IconId is < 0 || rule.IconId >= (rule.Target == SpellTargetKind.Item ? 65536 : 9216)
                    || rule.PersonaClasses is { } classes && (classes.Length is < 1 or > 16
                        || classes.Any(c => !Identity.Classes.Contains(c, StringComparer.OrdinalIgnoreCase))
                        || classes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != classes.Length)
                    || !spells.Add((rule.SpellId, rule.Target))) throw new InvalidDataException("Choose valid spells and at least one class for persona-specific rules; avoid duplicate spell/target entries.");
                if (rule.TrackSlow is { } timer && (!Enum.IsDefined(timer) || rule.Target == SpellTargetKind.Item))
                    throw new InvalidDataException("Choose a valid timer for this slow.");
                if (rule.AutoKey && rule.ClickKey is not null || rule.ManualKeyPending && rule.HasAction
                    || rule.PausedManualKey != null && (rule.HasAction || rule.ManualKeyPending)
                    || rule.TimerOnly && rule.Alternatives is { Length: > 0 })
                    throw new InvalidDataException("Choose one shortcut mode and use alternative spells only for target effects.");
                if (rule.ClickKey is not null) SpellOverlayKey.Parse(rule.ClickKey);
                if (rule.PausedManualKey is not null) SpellOverlayKey.Parse(rule.PausedManualKey);
                ActionSequenceSettings.ValidateRepeatInterval(rule.RepeatInterval);
                if (rule.Alias is { } alias && (alias.Length > 80 || alias.Any(char.IsControl)))
                    throw new InvalidDataException("Spell aliases may contain up to 80 characters on one line.");
                if (rule.Alternatives is { } alternatives)
                {
                    var optionIds = new HashSet<int> { rule.SpellId };
                    if (alternatives.Length > MaxAlternatives || alternatives.Any(option => option is null
                        || option.SpellId is < 1 or > 1000000 || string.IsNullOrWhiteSpace(option.Name) || option.Name.Length > 255
                        || option.IconId is < 0 or >= 9216 || !optionIds.Add(option.SpellId)))
                        throw new InvalidDataException($"Choose up to {MaxAlternatives} valid alternatives without duplicate spell IDs in a watched rule.");
                }
            }
            if (overlay.Screens is { } screens && (screens.Length > 64 || screens.Any(s => s is null || string.IsNullOrWhiteSpace(s.ScreenId)
                || s.ScreenId.Length > 512 || s.Position is null || !ValidPosition(s.Position.X, s.Position.Y))
                || screens.Select(s => s.ScreenId).Distinct(StringComparer.OrdinalIgnoreCase).Count() != screens.Length))
                throw new InvalidDataException("Invalid monitor placement.");
            if (overlay.FreePosition is { } desktop && (desktop.X is < -100000 or > 100000 || desktop.Y is < -100000 or > 100000))
                throw new InvalidDataException("Invalid desktop placement.");
        }
        SpellContainers.Validate(library);
        ActionDocks.Validate(library);
    }
    private static bool ValidPosition(double x, double y) => double.IsFinite(x) && double.IsFinite(y) && x is >= 0 and <= 1 && y is >= 0 and <= 1;
    internal static (SpellOverlayLibrary Library, byte[]? Bytes) Load(string path)
    {
        if (!File.Exists(path)) return (new(1, []), null);
        if (new FileInfo(path).Length > 16 * 1024 * 1024) throw new InvalidDataException("Overlay library is too large.");
        var bytes = File.ReadAllBytes(path);
        var library = JsonSerializer.Deserialize<SpellOverlayLibrary>(bytes, Json) ?? throw new InvalidDataException("Empty overlay library.");
        Validate(library); library=SpellContainers.Normalize(library);Validate(library);return (library, bytes);
    }
    internal static byte[] Save(string path, SpellOverlayLibrary library, byte[]? expected)
    {
        return WithEditLock(path, expected, () => WriteLocked(path, library));
    }
    internal static T WithEditLock<T>(string path, byte[]? expected, Func<T> edit)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var actual = File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (expected is null ? actual is not null : actual is null || !expected.SequenceEqual(actual))
            throw new IOException("The spell overlay changed in another editor. Reopen it before saving.");
        return edit();
    }
    internal static byte[] WriteLocked(string path, SpellOverlayLibrary library)
    {
        library=SpellContainers.Normalize(library);
        Validate(library);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(library, Json);
        if(bytes.Length>16*1024*1024) throw new InvalidDataException("Action library exceeds 16 MB. Remove unused actions before saving.");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { using (var stream = new FileStream(temp, FileMode.CreateNew)) { stream.Write(bytes); stream.Flush(true); } File.Move(temp, path, true); }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        SavedInputSettings.NotifySaved(path);
        return bytes;
    }
}
