namespace TeamBar;

internal sealed record InventoryKey(string? Key, string Detail, bool IsDefault = false)
{
    // INVENTORY is the EQ window command. OPEN_INV_BAGS and TOGGLE_INV_BAGS
    // are separate commands and must never be used as substitutes.
    private const string Primary = "KEYMAPPING_INVENTORY_1", Alternate = "KEYMAPPING_INVENTORY_2";

    // Read the selected installation and persona afresh on every check. The
    // sender can compare the result to the one displayed before dispatch.
    internal static InventoryKey Read(DetectedClient client)
    {
        var files = GroupHotbutton.Read(client);
        if (files.Problem is { } problem) return new(null, problem.StartsWith("Multiple servers", StringComparison.Ordinal)
            ? "More than one server matches this persona. Team Bar can’t safely choose a key file." : problem);
        if (!Readable(files.Settings) || !Readable(files.Character))
            return new(null, "EQ’s saved key settings are incomplete. Refresh after EQ finishes saving.");

        var keys = EqKeyMap.Effective(files.Settings, EqKeyMap.Entries(files.Character));
        var bindings = keys.Where(k => k.Name is Primary or Alternate).ToArray();
        if (bindings.Length == 0)
            return keys.Any(k => k.Code == InputKeys.Scan("I"))
                ? new(null, "Another EQ command uses I. Assign a unique Inventory key in EQ.")
                : new("I", "Inventory · inferred EQ default", true);

        if (bindings.Any(k => k.Code < 0) || bindings.DistinctBy(k => k.Name).Count() != bindings.Length)
            return new(null, "The saved Inventory bindings are invalid or duplicated. Check EQ’s Keys settings.");
        if (bindings.All(k => k.Code == 0))
            return new(null, "Inventory is unbound. Assign a key in EQ’s Keys settings.");

        foreach (var name in new[] { Primary, Alternate })
        {
            int code = bindings.FirstOrDefault(k => k.Name == name).Code;
            if (code > 0 && keys.Count(k => k.Code == code) == 1 && GroupHotbutton.Decode(code) is { } key)
                return new(key, name == Primary ? "Inventory · saved primary key" : "Inventory · saved alternate key");
        }
        return new(null, "Inventory has no unique supported shortcut. Check EQ’s Keys settings.");
    }

    // A truncated file or malformed key row must not look like an omitted default.
    private static bool Readable(string[] lines)
    {
        bool section = false, keyMap = false;
        foreach (var line in lines)
        {
            string text = line.Trim();
            if (text.StartsWith('['))
            {
                if (!text.EndsWith(']')) return false;
                section = true;
                keyMap = text.Equals("[KeyMaps]", StringComparison.OrdinalIgnoreCase);
            }
            else if (text.StartsWith("KEYMAPPING_", StringComparison.OrdinalIgnoreCase) &&
                     (!keyMap || !text.Contains('='))) return false;
        }
        return section;
    }
}
