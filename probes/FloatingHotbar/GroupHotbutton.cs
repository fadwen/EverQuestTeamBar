using System.Text.RegularExpressions;

namespace TeamBar;

// A discovery result is valid for one read only. Never persist an inferred key
// across persona changes, hotbar edits, or different EQ installations.
internal sealed record GroupHotbutton(string? Key, string Detail)
{
    // A null key can also mean the saved binding is ambiguous or unreadable.
    // Only a confirmed absence is eligible for a typed command.
    internal bool MissingHotkey { get; init; }
    internal sealed record Placement(int Bar, int Page, int Button, string Label, int Lines);
    internal Placement? Slot { get; private init; }
    internal sealed record PageSwitch(int OriginalPage, string SelectKey, string RestoreKey);
    internal PageSwitch? Switch { get; private init; }
    internal bool SameAction(GroupHotbutton other) => Key != null && Key == other.Key && Slot == other.Slot &&
        SocialName == other.SocialName && SocialContent == other.SocialContent;
    internal string? SocialName { get; private init; }
    private static readonly Regex Button = new(@"^PAGE([1-9][0-9]?)BUTTON([1-9]|1[012])(NAME|LINE[0-9]+)?$");
    // Record equality also checks the commands if EQ saves an edit between
    // targeting the leader and pressing the hotbutton. Keep them out of status text.
    private string? SocialContent { get; init; }

    internal sealed record SavedBindings(string[] Character, string[] Settings, string? Problem = null)
    {
        internal HotbarPages? Pages { get; init; }
        internal (string Name, int Code)[] Keys => EqKeyMap.Effective(Settings, EqKeyMap.Entries(Character));
        internal string? LastTargetKey() => Problem is null ? ResolveKey(Keys, "KEYMAPPING_TOGGLETWOTARGETS_") : null;
        // EQ saves this key only after the player changes it. An unbound or shared key is null.
        internal string? InviteKey()
        {
            const string prefix = "KEYMAPPING_INVITE_FOLLOW_";
            const int ctrlI = 0x20000017;
            if (Problem is not null) return null;
            (string Name, int Code)[] keys = Keys;
            return ResolveKey(keys.Any(k => k.Name == prefix + "1") ? keys : [.. keys, (prefix + "1", ctrlI)], prefix);
        }
        internal string? PageKey(int bar, int page) => Problem is null ? DirectPageKey(Keys, bar, page) : null;

        internal GroupHotbutton Find(GroupCommand command) => Problem is null
            ? Resolve(command, Character, Settings, Pages) : new(null, Problem);
    }

    internal static GroupHotbutton Find(GroupCommand command, DetectedClient client) => ReadForGroup(client).Find(command);

    internal static SavedBindings ReadForGroup(DetectedClient client)
    {
        var bindings = Read(client);
        return bindings.Problem == null ? bindings with { Pages = HotbarPages.Capture(client) } : bindings;
    }

    // One snapshot feeds both settings grids. Finish reading and close both files
    // even when a particular command has no matching social.
    internal static SavedBindings Read(DetectedClient client)
    {
        if (client.UserAssigned || client.ClientChannel != "Live" || client.Character.ClassId is < 1 or > 16 ||
            string.IsNullOrWhiteSpace(client.ExecutablePath)) return new([], [], "Connect a verified EQ character.");
        try
        {
            string folder = Path.GetDirectoryName(client.ExecutablePath)!;
            var files = EqKeyMap.PersonaFiles(folder, client.Character).Take(2).ToArray();
            if (files.Length != 1) return new([], [], files.Length == 0
                ? "No saved EQ file for this persona." : "Multiple servers match this persona. Set an override.");
            return new(File.ReadAllLines(files[0]), File.ReadAllLines(Path.Combine(folder, "eqclient.ini")));
        }
        catch (Exception e) when (GroupCommandRunner.ReadFailure(e))
        { return new([], [], "Couldn’t read EQ’s saved hotbuttons or keys."); }
    }

    internal static GroupHotbutton Resolve(GroupCommand command, IEnumerable<string> character, IEnumerable<string> settings,
        HotbarPages? pages = null)
    {
        var socials = new Dictionary<int, List<string>>();
        var names = new Dictionary<int, string>();
        var slots = new List<(int Bar, int Page, int Button, string Data)>();
        var persona = EqKeyMap.Entries(character).ToArray();
        foreach (var (section, field, value) in persona)
        {
            var match = Button.Match(field);
            if (!match.Success || value.Length == 0) continue;
            int page = int.Parse(match.Groups[1].Value), button = int.Parse(match.Groups[2].Value);
            if (section == "[SOCIALS]")
            {
                int id = (page - 1) * 12 + button - 1;
                if (match.Groups[3].Value == "NAME") names[id] = value;
                if (match.Groups[3].Value.StartsWith("LINE", StringComparison.Ordinal))
                {
                    if (!socials.TryGetValue(id, out var commands)) socials[id] = commands = [];
                    commands.Add(value);
                }
            }
            else if (!match.Groups[3].Success && section.StartsWith("[HOTBUTTONS", StringComparison.Ordinal) &&
                     section.EndsWith(']'))
            {
                int bar = section == "[HOTBUTTONS]" ? 1 : int.TryParse(section[11..^1], out int n) ? n : 0;
                if (bar is >= 1 and <= 11) slots.Add((bar, page, button, value));
            }
        }
        string slash = command.Slash;
        var generic = socials.Where(s => s.Value.Contains(slash, StringComparer.OrdinalIgnoreCase))
            .ToDictionary(s => s.Key, s => s.Value);
        if (generic.Count == 0) return new(null, $"No saved social has {slash} on a line by itself.") { MissingHotkey = true };
        var keys = EqKeyMap.Effective(settings, persona);
        var plain = new List<GroupHotbutton>();
        var combined = new List<GroupHotbutton>();
        var issues = new List<GroupHotbutton>();
        foreach (var slot in slots)
        {
            // EQ saves the zero-based social index in the E reference. Require a
            // social label to exclude unlabeled abilities, but allow renamed buttons.
            var fields = slot.Data.Split(',');
            if (fields.Length < 5 || !fields[0].StartsWith('E') || !int.TryParse(fields[0].AsSpan(1), out int id) ||
                !generic.TryGetValue(id, out var commands) || string.IsNullOrWhiteSpace(fields[4])) continue;
            string location = $"Hotbar {slot.Bar}, page {slot.Page}, button {slot.Button}";
            GroupHotbutton Result(string? key, string detail) => new(key, detail)
            {
                Slot = new(slot.Bar, slot.Page, slot.Button, fields[4].Trim(), commands.Count),
                SocialName = names.GetValueOrDefault(id),
                SocialContent = $"{id}\n{string.Join('\n', commands)}"
            };
            int? selected = pages?.Selected(slot.Bar);
            // A slot's keyboard assignment applies to every page. With no key on
            // that slot, typing doesn't need a page change or page shortcuts.
            var prefix = $"KEYMAPPING_HOT{slot.Bar}_{slot.Button}_";
            bool Unbound(string name) => keys.Where(k => k.Name == name).ToArray() is [] or [{ Code: 0 }];
            if (Unbound(prefix + "1") && Unbound(prefix + "2") &&
                slots.Count(s => s.Bar == slot.Bar && s.Page == slot.Page && s.Button == slot.Button) == 1)
            {
                issues.Add(Result(null, $"Found {slash} on {location}. {MissingButtonKey(slot.Bar, slot.Button)}")
                    with { MissingHotkey = true });
                continue;
            }
            PageSwitch? change = null;
            if (pages != null && selected != slot.Page)
            {
                if (selected is not int original)
                {
                    issues.Add(Result(null, $"Found {slash} on {location}. The active page could not be verified."));
                    continue;
                }
                var select = DirectPageKey(keys, slot.Bar, slot.Page);
                var restore = DirectPageKey(keys, slot.Bar, original);
                if (select is null || restore is null)
                {
                    issues.Add(Result(null, $"Found {slash} on {location}. Page {original} is active. {MissingPageKey(slot.Bar, select is null ? slot.Page : original)}"));
                    continue;
                }
                change = new(original, select, restore);
            }
            if (slots.Count(s => s.Bar == slot.Bar && s.Button == slot.Button && (selected == null || s.Page == slot.Page)) != 1)
            {
                issues.Add(Result(null, $"Found {slash} on {location}. " + (selected == null
                    ? "Another page uses this slot and the active page is unknown." : "This page has conflicting slot entries.")));
                continue;
            }
            string? chord = DirectButtonKey(keys, slot.Bar, slot.Button);
            if (chord is null)
            {
                issues.Add(Result(null, $"Found {slash} on {location}. {MissingButtonKey(slot.Bar, slot.Button)}"));
                continue;
            }
            bool single = commands.Count == 1;
            string action = single ? slash : $"Runs the entire social, including {slash}";
            string route = change == null ? chord : $"{change.SelectKey} → {chord} → {change.RestoreKey}";
            (single ? plain : combined).Add(Result(chord, $"{route} · {location} · {action}") with { Switch = change });
        }
        var options = plain.Count > 0 ? plain : combined;
        if (options.Any(x => x.Switch is null)) options.RemoveAll(x => x.Switch is not null);
        return options.Count switch
        {
            0 when issues.Count == 0 => new(null, $"Found a {slash} social. Place it on a hotbar in EQ.")
                { MissingHotkey = true, SocialName = generic.Count == 1 ? names.GetValueOrDefault(generic.Keys.Single()) : null },
            0 when issues.Count == 1 => issues[0],
            0 => new(null, string.Join(" ", issues.Select(i => i.Detail))) { MissingHotkey = issues.All(i => i.MissingHotkey) },
            1 => options[0],
            _ => new(null, $"Multiple bound {slash} buttons. Set an override.")
        };
    }

    internal static string? DirectButtonKey((string Name, int Code)[] keys, int bar, int button) =>
        bar is >= 1 and <= 11 && button is >= 1 and <= 12 ? ResolveKey(keys, $"KEYMAPPING_HOT{bar}_{button}_") : null;

    // EQ can bind the same page key to several bars. Send it once and
    // verify the requested bar. Button and target actions still need unique keys.
    internal static string? DirectPageKey((string Name, int Code)[] keys, int bar, int page) =>
        HotbarPageStep.Valid(bar, page) ? ResolveKey(keys, $"KEYMAPPING_HOTPAGE{bar}_{page}_", allowShared: true) : null;

    internal const string ShortcutPrompt = "Assign an EQ shortcut for hotbar";
    internal static string MissingPageKey(int bar, int page) => $"{ShortcutPrompt} {bar}, page {page}.";
    internal static string MissingButtonKey(int bar, int button) =>
        $"{ShortcutPrompt} {bar}, button {button}. Use a key reserved for that button.";

    private static string? ResolveKey((string Name, int Code)[] keys, string prefix, bool allowShared = false)
    {
        foreach (var suffix in new[] { "1", "2" })
        {
            var name = prefix + suffix;
            var matches = keys.Where(k => k.Name == name).ToArray();
            if (matches is [{ Code: > 0 }] && (allowShared || keys.Count(k => k.Code == matches[0].Code) == 1) &&
                Decode(matches[0].Code) is string key) return key;
        }
        return null;
    }

    internal static string? Decode(int code)
    {
        int scan = code & 0xff;
        if ((code & 0x0fffff00) != 0 || !KeyboardShortcuts.KeysByScan.TryGetValue(scan, out var key)) return null;
        int modifiers = ((code & 0x40000000) != 0 ? 1 : 0) | ((code & 0x20000000) != 0 ? 2 : 0) |
            ((code & 0x10000000) != 0 ? 4 : 0);
        if (modifiers == 0 && scan is >= 0x3b and <= 0x40) return null;
        return SpellOverlayKey.Format(key, modifiers);
    }
}
