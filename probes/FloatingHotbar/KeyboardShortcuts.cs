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
    // Invites are typed because they name each character. There is no social to detect or override.
    internal static readonly GroupCommand Invite = new("Invite", "invite-sender", "invite-key:");
    internal static readonly GroupCommand[] All = [Follow, Assist, Invite];
    internal static GroupCommand? FromTrigger(string action) => Array.Find(All, c => c.Trigger == action);
    internal static bool IsOverride(string action) => Follow.OwnsKey(action) || Assist.OwnsKey(action);

    internal string ButtonLabel => Name + " me";
    internal string ButtonIcon => this == Follow ? "follow" : this == Invite ? "flag" : "target";
    internal string ButtonHint => this == Assist
        ? "Click to assist the character you’re playing."
        : this == Invite ? "Click once to invite your other connected characters to the group of the character you’re playing."
        : $"{Title} · Click once from the active EQ window. Uses Settings → Keyboard Shortcuts.";
    internal string HintFor(StandaloneButton button)
    {
        if (this != Assist || !button.CanRepeatOnHold) return ButtonHint;
        return ButtonHint + " Hold to keep assisting " + (button.RepeatAssistLeader ?? "that character across EQ windows") + ".";
    }
    internal string Slash => "/" + Name.ToLowerInvariant();
    internal string TypedInput => Slash + " + Enter";
    internal string DeliveryHint => this == Invite
        ? "Characters already in the group are skipped. The others clear their target and accept with EQ’s Invite/Follow key. Every character’s EQ chat must be clear."
        : $"Team Bar uses each character’s hotkey. If none is assigned, it types {Slash} and presses Enter when EQ chat is clear.";
    internal string SocialExample => this == Invite ? "/invite Oak\n/invite Elm" : this == Assist ? Slash + "\n/attack on\n/disc Ceremonial Bloodletting" : Slash;
    internal string Title => this == Invite ? "Invite all to sender" : "All " + Name.ToLowerInvariant() + " sender";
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
    internal const string MouseSharing = "toggle-mouse-sharing";
    internal static bool IsSharingToggle(string action) => action is Sharing or MouseSharing;
    internal const string Sharing = "toggle-key-sharing", Forward = "share-key:", Switch = "switch-character:";
    internal static string SwitchTo(string name) => Switch + name.ToUpperInvariant();
    internal static ShortcutChoice[] ButtonChoices(string prefix, string id, string name) =>
        [new(prefix + "run:" + RepeatActionKeys.Saved(id), "Activate " + name, true),
         new(prefix + "repeat:" + RepeatActionKeys.Saved(id), "Toggle repeat for " + name, true)];
    internal static bool IsSwitch(string action) => action.StartsWith(Switch, StringComparison.Ordinal);
    internal static bool IsForward(string action) => action.StartsWith(Forward, StringComparison.Ordinal);
    private const string ButtonPrefix = "button:";
    internal static readonly IReadOnlyDictionary<int, string> KeysByScan = InputKeys.Names.ToDictionary(InputKeys.Scan);

    internal static string ProfilePrefix(string profile) => ButtonPrefix +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(profile).ToUpperInvariant()))) + ":";

    internal static bool IsButton(string action) => action.StartsWith(ButtonPrefix, StringComparison.Ordinal);

    internal static bool Applies(string action, string prefix) =>
        action is Master or Buttons or Overlays or Sharing or MouseSharing || IsSwitch(action) || GroupCommand.FromTrigger(action) != null || action.StartsWith(prefix, StringComparison.Ordinal);

    internal static readonly ShortcutChoice[] PageChoices =
    [
        new(Master, "Toggle keyboard shortcuts"),
        new(Buttons, "Toggle saved-button shortcuts"),
        new(Overlays, "Toggle action docks"),
        new(Sharing, "Toggle key pass-through"),
        new(MouseSharing, "Toggle mouse sharing"),
        new(GroupCommand.Follow.Trigger, GroupCommand.Follow.Title),
        new(GroupCommand.Assist.Trigger, GroupCommand.Assist.Title),
        new(GroupCommand.Invite.Trigger, GroupCommand.Invite.Title)
    ];

    internal static ShortcutChoice[] Choices(string profile, TeamDefinition team, SavedButton[] buttons)
    {
        string prefix = ProfilePrefix(profile);
        var choices = new List<ShortcutChoice>(PageChoices);
        foreach (var (id, name) in team.Buttons.Select(b => (RepeatActionKeys.Team(b.Id), string.IsNullOrWhiteSpace(b.Label) ? b.Id : b.Label))
            .Concat(buttons.Where(b => b.Value.CanRepeat).Select(b => (RepeatActionKeys.Saved(b.Value.Id), b.Value.ManagementName))))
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
        // Global controls must not shadow a shortcut in any profile.
        // Saved buttons in different profiles can still reuse a chord.
        bool global = !IsButton(choice.Action);
        if (GroupCommand.IsOverride(choice.Action) && chord.Modifiers == 0 && chord.Scan is >= 0x3b and <= 0x40)
            throw new InvalidDataException("Use a different EQ hotbutton key. F1–F6 are reserved for targeting.");
        var clash = next.FirstOrDefault(b => !GroupCommand.IsOverride(choice.Action) && !GroupCommand.IsOverride(b.Action) &&
            !(IsSharingToggle(choice.Action) && IsSharingToggle(b.Action)) &&
            (global || Applies(b.Action, prefix)) &&
            SpellOverlayKey.Parse(b.Chord) == chord);
        if (clash is not null)
            throw new InvalidDataException($"{canonical} is already assigned to {Label(clash.Action)}. Clear it before assigning {Label(choice.Action)}.");
        next.Add(choice with { Chord = canonical, PassThrough = !GroupCommand.IsOverride(choice.Action) });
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
