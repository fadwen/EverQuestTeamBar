using System.Text.RegularExpressions;

namespace TeamBar;

// A source is the ability being activated. Several watched effects can share it.
// Never persist a discovered binding or a sample of the timer in a button.
internal sealed record AbilityAction(int Id, string Name, int Gem, string? Key, string Binding, int? Seconds)
{
    internal bool IsAA => Gem == 0;
    internal bool IsItem => Gem == -1;
    internal bool IsSpell => Gem > 0;
    // Only the binding resolver may authorize the command path. An ambiguous,
    // stale or unreadable shortcut is different from an unassigned one.
    internal bool CanUseCommand { get; init; }
    internal bool AmbiguousItemName { get; init; }
    internal TypeTextStep? Command
    {
        get
        {
            if (Key != null || !CanUseCommand || Id is < 1 or > 1_000_000) return null;
            if (IsAA) return new(FormattableString.Invariant($"/alt activate {Id}"), true);
            if (!IsItem || AmbiguousItemName || string.IsNullOrWhiteSpace(Name) || Name != Name.Trim() ||
                Name.Length > TypeTextStep.MaxLength - 11 ||
                Name.Any(c => c is < ' ' or > '~' or '"' or '\\' or '%' or ';' or '/')) return null;
            return new($"/useitem \"{Name}\"", true);
        }
    }
    // Only a mode label crosses the click pipe. Build the actual text again
    // from the recipient's live item name or AA activation number.
    internal string? AutomaticKey => Key ?? (Command is null ? null : IsItem ? "/useitem" : "/alt activate");
    internal int Icon { get; init; }
    internal SpellTargetKind Kind => IsItem ? SpellTargetKind.Item : IsAA ? SpellTargetKind.AlternateAbility : SpellTargetKind.Cooldown;
    internal bool OnCooldown => Seconds > 0;
    internal string Identity => $"{Gem}/{Id}/{Binding}";
    internal string Countdown => FormatCountdown(Seconds);
    internal static string FormatCountdown(int? seconds) => seconds switch
    {
        null => "Unknown", 0 => "Ready", >= 3600 => $"{seconds / 3600}h {seconds / 60 % 60:00}m",
        _ => $"{seconds / 60}:{seconds % 60:00}"
    };
}

internal sealed record AbilitySnapshot(AbilityAction[] Sources, string? Problem = null)
{
    // Ownership alone does not imply that the bleed has landed on the target.
    internal bool HasLanguidBite { get; init; }
    internal AbilityAction? Find(SpellWatch rule, SpellOverlayCatalog? catalog) =>
        Matches(rule, catalog) is [var one] ? one : null;

    // The editor needs to distinguish zero candidates from more than one.
    // Keep the same direct/rank/trigger priority as the click and timer paths.
    private AbilityAction[] Matches(SpellWatch rule, SpellOverlayCatalog? catalog)
    {
        if (rule.Target is SpellTargetKind.AlternateAbility or SpellTargetKind.Item)
            return Sources.Where(s => s.Kind == rule.Target && s.Id == rule.SpellId).Take(2).ToArray();
        var spells = Sources.Where(s => s.IsSpell).ToArray();
        var direct = spells.Where(s => s.Id == rule.SpellId || catalog?.SameRankFamily(rule.SpellId, s.Id) == true).ToArray();
        if (direct.Length != 0 || rule.TimerOnly || catalog is null) return direct;
        return spells.Where(s => catalog.CastsEffect(s.Id, rule.SpellId)).Take(2).ToArray();
    }

    internal string EditorHint(SpellWatch rule, SpellOverlayCatalog? catalog, Action<string>? showKey = null)
    {
        static string Chord(string key) => key.Replace("+", " + ", StringComparison.Ordinal);
        var matches = Matches(rule, catalog);
        var source = matches is [var one] ? one : null;
        string origin = source is null || source.Id == rule.SpellId ? ""
            : catalog?.SameRankFamily(rule.SpellId, source.Id) == true
                ? $"\nMemorized rank · {source.Name}" : $"\nTriggered by {source.Name}";
        // A detected shortcut is never the effective shortcut of a manual or display-only action.
        if (!rule.AutoKey)
            return (rule.ClickKey is { } key ? $"Manual · {Chord(key)}" : "Display only · No key is sent.") + origin;
        if (source?.Key is { } detected)
        {
            string location = source.IsSpell ? $"Spell gem {source.Gem}" : source.Binding;
            string note = source.Binding.EndsWith(AbilityKeys.InferredDefault, StringComparison.Ordinal) ? $" ({AbilityKeys.InferredDefault})" : "";
            if (showKey is null) return $"Automatic · {location} · {Chord(detected)}{note}{origin}";
            showKey(Chord(detected));
            return $"{location}{note}{origin}";
        }
        if (source?.Command is { } command)
            return $"Automatic · No assigned shortcut\nTeam Bar types {command.Text} and presses Enter when EQ chat is clear.";
        bool aa = rule.Target == SpellTargetKind.AlternateAbility, item = rule.Target == SpellTargetKind.Item;
        string reason = matches.Length > 1 ? (item ? "Multiple item copies match" : aa ? "Multiple matching AAs" : "Multiple spell gems match")
            : source is not null ? source.Binding
            : Problem is not null && !Sources.Any(a => a.IsAA == aa && a.IsItem == item) ? Problem
            : item ? "Item unavailable on this character" : aa ? "No matching AA for this persona" : "No matching memorized spell";
        return $"Automatic · {reason.TrimEnd('.')}.{origin}\nSelect Manual to Record a shortcut or use Choose a key.";
    }
}

internal sealed class AbilityKeys
{
    internal const string InferredDefault = "inferred default";
    // EQ omits unchanged defaults from its saved key maps, including gems 11–14.
    private static readonly string[] DefaultGemKeys = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "[", "]"];
    private static readonly int[] DefaultGemCodes = DefaultGemKeys.Select(k => 0x10000000 | InputKeys.Scan(k)).ToArray();
    private readonly (string Name, int Code)[] keys;
    private readonly string? problem;
    private readonly List<(int Bar, int Page, int Slot, int? Activation, int? Item)> slots = [];
    private readonly HashSet<(SpellTargetKind, int)> unselected = [];
    private static readonly Regex Hotbar = new(@"^\[HOTBUTTONS(\d{0,2})\]$");
    private static readonly Regex Slot = new(@"^PAGE([1-9]\d?)BUTTON([1-9]|1[012])$");

    internal AbilityKeys(GroupHotbutton.SavedBindings files)
    {
        problem = files.Problem;
        var persona = EqKeyMap.Entries(files.Character).ToArray();
        keys = EqKeyMap.Effective(files.Settings, persona);
        foreach (var entry in persona)
        {
            var bar = Hotbar.Match(entry.Section);
            if (!bar.Success || !int.TryParse(bar.Groups[1].Value is "" ? "1" : bar.Groups[1].Value, out int number)
                || number is < 1 or > 11) continue;
            var slot = Slot.Match(entry.Name);
            if (!slot.Success) continue;
            int page = int.Parse(slot.Groups[1].Value);
            // E0..119 are socials. Direct AA buttons use 120 + the activation
            // number and no social label. A social can also run other commands.
            var fields = entry.Value.Split(',');
            int? activation = fields.Length >= 5 && fields[0].StartsWith('E') &&
                int.TryParse(fields[0].AsSpan(1), out int index) && index > 120 &&
                string.IsNullOrWhiteSpace(fields[4]) ? index - 120 : null;
            // M is a direct inventory item and U an activated key ring link. Do
            // not guess by label, icon, social text or a numbered equipment slot.
            int? item = fields.Length >= 5 && fields[0] is "M0" or "U0" or "U-1" &&
                int.TryParse(fields[3], out int itemId) && itemId > 0 ? itemId : null;
            // Without a page reader, keep every placement for the existing ambiguity check.
            // With one, only a confirmed page may contribute slots, including non-AA conflicts.
            if (files.Pages is { } pages && pages.Selected(number) != page)
            {
                if (activation is int id) unselected.Add((SpellTargetKind.AlternateAbility,id));
                if (item is int link) unselected.Add((SpellTargetKind.Item,link));
                continue;
            }
            slots.Add((number, page, int.Parse(slot.Groups[2].Value), activation, item));
        }
    }

    private string? Explicit(string prefix)
    {
        foreach (var suffix in new[] { "1", "2" })
        {
            var found = keys.Where(k => k.Name == prefix + suffix).ToArray();
            if (found is not [{ Code: > 0 }]) continue;
            int code = found[0].Code;
            if (keys.Count(k => k.Code == code) != 1 || GroupHotbutton.Decode(code) is not string chord) continue;
            // A saved hotkey may shadow an implicit gem shortcut.
            int defaultGem = Array.IndexOf(DefaultGemCodes, code) + 1;
            if (defaultGem > 0 && prefix != $"KEYMAPPING_CAST{defaultGem}_" &&
                !keys.Any(k => k.Name == $"KEYMAPPING_CAST{defaultGem}_1")) continue;
            return chord;
        }
        return null;
    }

    internal AbilityAction Bind(AbilityAction action)
    {
        if (problem is not null) return action with { Key = null, CanUseCommand = false, Binding = problem };
        if (!action.IsSpell)
        {
            string kind = action.IsItem ? "item" : "AA";
            var matches = slots.Where(s => (action.IsItem ? s.Item : s.Activation) == action.Id).ToArray();
            bool inactive = unselected.Contains((action.Kind,action.Id));
            if (matches.Length == 0)
                return action with { Key = null, CanUseCommand = !inactive, Binding = inactive
                    ? $"No confirmed active hotbar page for this {kind}" : $"No direct {kind} button saved" };
            var found = new List<AbilityAction>();
            bool unbound = !inactive;
            foreach (var s in matches)
            {
                if (slots.Count(t => s.Bar == t.Bar && t.Slot == s.Slot) != 1) { unbound = false; continue; }
                string slotPrefix = $"KEYMAPPING_HOT{s.Bar}_{s.Slot}_";
                if (keys.Any(k => (k.Name == slotPrefix + "1" || k.Name == slotPrefix + "2") && k.Code != 0)) unbound = false;
                var key = Explicit(slotPrefix);
                if (key is not null) found.Add(action with { Key = key, Binding = $"Hotbar {s.Bar} · page {s.Page} · button {s.Slot}" });
            }
            return found.Count == 1 ? found[0] : action with { Key = null, CanUseCommand = unbound, Binding = $"No unique saved {kind} shortcut" };
        }
        int gem = action.Gem;
        string prefix = $"KEYMAPPING_CAST{gem}_";
        if (Explicit(prefix) is { } saved) return action with { Key = saved, Binding = $"Gem {gem} · saved" };
        if (gem >= 1 && gem <= DefaultGemKeys.Length && !keys.Any(k => k.Name == prefix + "1" || k.Code == DefaultGemCodes[gem - 1]))
            return action with { Key = $"Alt+{DefaultGemKeys[gem - 1]}", Binding = $"Gem {gem} · {InferredDefault}" };
        return action with { Binding = $"Gem {gem} · no unique saved shortcut" };
    }
}
