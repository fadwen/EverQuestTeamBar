using System.Text.RegularExpressions;

namespace TeamBar;

// A source is the ability being activated. Several watched effects can share it.
// Never persist a discovered binding or a sample of the timer in a button.
internal sealed record AbilityAction(int Id, string Name, int Gem, string? Key, string Binding, int? Seconds)
{
    internal bool IsAA => Gem == 0;
    internal bool OnCooldown => Seconds > 0;
    internal string Identity => $"{Gem}/{Id}/{Binding}";
    internal string Description => $"{Name} · {Binding}" + (Key is null ? "" : $" · {Key}");
    internal string Countdown => Seconds switch
    {
        null => "Unknown", 0 => "Ready", >= 3600 => $"{Seconds / 3600}h {Seconds / 60 % 60:00}m",
        _ => $"{Seconds / 60}:{Seconds % 60:00}"
    };
}

internal sealed record AbilitySnapshot(AbilityAction[] Sources, string? Problem = null)
{
    internal AbilityAction? Find(SpellWatch rule, SpellOverlayCatalog? catalog)
    {
        if (rule.Target == SpellTargetKind.AlternateAbility)
            return Unique(Sources.Where(s => s.IsAA && s.Id == rule.SpellId));
        var spells = Sources.Where(s => !s.IsAA).ToArray();
        var direct = spells.Where(s => s.Id == rule.SpellId || catalog?.SameRankFamily(rule.SpellId, s.Id) == true).ToArray();
        if (direct.Length != 0 || rule.TimerOnly || catalog is null) return Unique(direct);
        return Unique(spells.Where(s => catalog.CastsEffect(s.Id, rule.SpellId)));
    }
    private static AbilityAction? Unique(IEnumerable<AbilityAction> possible) =>
        possible.Take(2).ToArray() is [var one] ? one : null;
}

internal sealed class AbilityKeys
{
    private readonly (string Name, int Code)[] keys;
    private readonly string? problem;
    private readonly List<(int Bar, int Page, int Slot, int? Activation)> slots = [];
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
            // E0..119 are socials. Direct AA buttons use 120 + the activation
            // number and no social label. A social can also run other commands.
            var fields = entry.Value.Split(',');
            int? activation = fields.Length >= 5 && fields[0].StartsWith('E') &&
                int.TryParse(fields[0].AsSpan(1), out int index) && index > 120 &&
                string.IsNullOrWhiteSpace(fields[4]) ? index - 120 : null;
            slots.Add((number, int.Parse(slot.Groups[1].Value), int.Parse(slot.Groups[2].Value), activation));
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
            if (code is >= 0x10000002 and <= 0x1000000b && prefix != $"KEYMAPPING_CAST{code - 0x10000001}_" &&
                !keys.Any(k => k.Name == $"KEYMAPPING_CAST{code - 0x10000001}_1")) continue;
            return chord;
        }
        return null;
    }

    internal AbilityAction Bind(AbilityAction action)
    {
        if (problem is not null) return action with { Binding = problem };
        if (action.IsAA)
        {
            var matches = slots.Where(s => s.Activation == action.Id).ToArray();
            var found = new List<AbilityAction>();
            foreach (var s in matches)
            {
                if (slots.Count(t => s.Bar == t.Bar && t.Slot == s.Slot) != 1) continue;
                var key = Explicit($"KEYMAPPING_HOT{s.Bar}_{s.Slot}_");
                if (key is not null) found.Add(action with { Key = key, Binding = $"Hotbar {s.Bar} · page {s.Page} · button {s.Slot}" });
            }
            return found.Count == 1 ? found[0] : action with { Binding = matches.Length == 0
                ? "No direct AA button saved" : "No unique saved AA shortcut" };
        }
        int gem = action.Gem;
        string prefix = $"KEYMAPPING_CAST{gem}_";
        if (Explicit(prefix) is { } saved) return action with { Key = saved, Binding = $"Gem {gem} · saved" };
        if (gem is >= 1 and <= 10 && !keys.Any(k => k.Name == prefix + "1" || k.Code == 0x10000001 + gem))
            return action with { Key = $"Alt+{gem % 10}", Binding = $"Gem {gem} · inferred default" };
        return action with { Binding = $"Gem {gem} · no unique saved shortcut" };
    }
}
