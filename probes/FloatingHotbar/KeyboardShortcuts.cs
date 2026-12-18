using System.Security.Cryptography;
using System.Text;

namespace TeamBar;

internal sealed record ShortcutBinding(string Action, string Chord, bool PassThrough = false);
internal sealed record ShortcutChoice(string Id, string Label, bool IsButton = false);

// Only the trigger is a desktop shortcut. EQ keys are outgoing per-character
// bindings and may be reused independently by different characters or actions.
internal sealed record GroupCommand(string Name, string Trigger, string KeyPrefix)
{
    internal static readonly GroupCommand Follow = new("Follow", "follow-sender", "follow-key:");
    internal static readonly GroupCommand Assist = new("Assist", "assist-sender", "assist-key:");
    internal static GroupCommand? FromTrigger(string action) =>
        action == Follow.Trigger ? Follow : action == Assist.Trigger ? Assist : null;
    internal static bool IsOverride(string action) => Follow.OwnsKey(action) || Assist.OwnsKey(action);

    internal string ButtonLabel => Name + " me";
    internal string ButtonIcon => this == Follow ? "follow" : "target";
    internal string ButtonHint => $"{Title} · Click once from the active EQ window. Uses Settings → Keyboard Shortcuts.";
    internal string Slash => "/" + Name.ToLowerInvariant();
    internal string Title => "All " + Name.ToLowerInvariant() + " sender";
    internal bool OwnsKey(string action) => action.StartsWith(KeyPrefix, StringComparison.Ordinal);
    internal string KeyId(string name, string? persona) => KeyPrefix + name.ToUpperInvariant() + ":" + (persona ?? "*");
    internal string? Key(IEnumerable<ShortcutBinding> bindings, CharacterIdentity character)
    {
        string? Find(string? persona) => bindings.FirstOrDefault(b => b.Action == KeyId(character.Name, persona))?.Chord;
        return Find(character.Class) ?? Find(null);
    }
}

internal static class KeyboardShortcuts
{
    internal const string Master = "keyboard-control", Buttons = "button-shortcuts", Overlays = "spell-overlays";
    private const string ButtonPrefix = "button:";
    internal static readonly IReadOnlyDictionary<int, string> KeysByScan = InputKeys.Names.ToDictionary(InputKeys.Scan);

    internal static string ProfilePrefix(string profile) => ButtonPrefix +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(profile).ToUpperInvariant()))) + ":";

    internal static bool IsButton(string action) => action.StartsWith(ButtonPrefix, StringComparison.Ordinal);

    internal static bool Applies(string action, string prefix) =>
        action is Master or Buttons or Overlays || GroupCommand.FromTrigger(action) != null || action.StartsWith(prefix, StringComparison.Ordinal);

    internal static readonly ShortcutChoice[] PageChoices =
    [
        new(Master, "Toggle keyboard shortcuts"),
        new(Buttons, "Toggle saved-button shortcuts"),
        new(Overlays, "Toggle spell overlays"),
        new(GroupCommand.Follow.Trigger, GroupCommand.Follow.Title),
        new(GroupCommand.Assist.Trigger, GroupCommand.Assist.Title)
    ];

    internal static ShortcutChoice[] Choices(string profile, TeamDefinition team, SavedButton[] buttons)
    {
        string prefix = ProfilePrefix(profile);
        var choices = new List<ShortcutChoice>(PageChoices);
        foreach (var (id, name) in team.Buttons.Select(b => (RepeatActionKeys.Team(b.Id), string.IsNullOrWhiteSpace(b.Label) ? b.Id : b.Label))
            .Concat(buttons.Where(b => b.Value.GroupAction is null).Select(b => (RepeatActionKeys.Saved(b.Value.Id), b.Value.ManagementName))))
        {
            choices.Add(new(prefix + "run:" + id, "Run " + name, true));
            choices.Add(new(prefix + "repeat:" + id, "Toggle repeat for " + name, true));
        }
        return choices.ToArray();
    }

    internal static ShortcutBinding[] Change(ShortcutBinding[] existing, string prefix, ShortcutBinding choice,
        IReadOnlyList<ShortcutChoice> choices)
    {
        var next = existing.Where(b => b.Action != choice.Action).ToList();
        if (choice.Chord.Length == 0) return next.ToArray();
        var chord = SpellOverlayKey.Parse(choice.Chord);
        string canonical = SpellOverlayKey.Format(chord.Key, chord.Modifiers);
        string Label(string id) => choices.FirstOrDefault(c => c.Id == id)?.Label ?? "a saved shortcut";
        // The global controls take priority over saved-button bindings.
        // Saved buttons in different profiles can still reuse a chord.
        bool global = !IsButton(choice.Action);
        if (GroupCommand.IsOverride(choice.Action) && chord.Modifiers == 0 && chord.Scan is >= 0x3b and <= 0x40)
            throw new InvalidDataException("Use a different EQ hotbutton key. F1–F6 are reserved for targeting.");
        var clash = next.FirstOrDefault(b => !GroupCommand.IsOverride(choice.Action) && !GroupCommand.IsOverride(b.Action) &&
            (global ? !IsButton(b.Action) : Applies(b.Action, prefix)) &&
            SpellOverlayKey.Parse(b.Chord) == chord);
        if (clash is not null)
            throw new InvalidDataException($"{canonical} is already assigned to {Label(clash.Action)}. Clear it before assigning {Label(choice.Action)}.");
        next.Add(choice with { Chord = canonical, PassThrough = IsButton(choice.Action) && choice.PassThrough });
        return next.ToArray();
    }

    internal static void Validate(ShortcutBinding[] bindings)
    {
        if (bindings is not { Length: <= 2048 } || bindings.Any(b => b is null ||
            b.Action is not { Length: > 0 and <= 160 } || b.Action.Any(char.IsControl) ||
            b.Chord is not { Length: > 0 and <= 48 }) ||
            bindings.Select(b => b.Action).Distinct(StringComparer.Ordinal).Count() != bindings.Length)
            throw new InvalidDataException("Invalid keyboard shortcut settings.");
        foreach (var binding in bindings) SpellOverlayKey.Parse(binding.Chord);
    }
}
