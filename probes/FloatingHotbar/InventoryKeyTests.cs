namespace TeamBar;

internal static class InventoryKeyTests
{
    internal static void Run(Action<bool, string> check)
    {
        var folder = Directory.CreateTempSubdirectory("TeamBar-Inventory-");
        string settings = Path.Combine(folder.FullName, "eqclient.ini");
        string persona = Path.Combine(folder.FullName, "Elm_test_BER.ini");
        string other = Path.Combine(folder.FullName, "Elm_second_BER.ini");
        var client = new DetectedClient(1, 1, 1, 0, new("Elm", 16, 130))
            { ExecutablePath = Path.Combine(folder.FullName, "eqgame.exe") };
        const string primary = "KEYMAPPING_INVENTORY_1=", alternate = "KEYMAPPING_INVENTORY_2=";
        static void Save(string path, params string[] rows) => File.WriteAllLines(path, ["[KeyMaps]", .. rows]);
        InventoryKey Read() => InventoryKey.Read(client);
        try
        {
            Save(settings, "KEYMAPPING_TOGGLE_INV_BAGS_1=44");
            check(Read().Key is null, "A missing persona cannot imply the Inventory default.");
            File.WriteAllLines(persona, ["[Defaults]", "Example=1"]);
            var inferred = Read();
            check(inferred is { Key: "I", IsDefault: true }, "Bag toggles are separate from the inferred Inventory key.");
            Save(settings, "KEYMAPPING_HOT1_1_1=23");
            check(Read().Key is null, "A saved shortcut on I blocks the inferred default.");
            Save(settings, primary + 23, alternate + (0x10000000 | InputKeys.Scan("I")));
            check(Read() is { Key: "I", IsDefault: false } saved && saved != inferred,
                "An explicit primary takes priority and is distinguishable from the same inferred key.");
            Save(persona, primary + 0);
            check(Read().Key == "Alt+I", "A persona can clear the primary and inherit the alternate.");
            Save(persona, primary + 0, alternate + 0);
            check(Read().Key is null, "Explicitly unbound Inventory never falls back to I.");
            Save(persona, primary + 44, "KEYMAPPING_HOT1_1_1=44");
            check(Read().Key == "Alt+I", "An alternate remains usable when the primary collides.");
            Save(persona, primary + 44, "KEYMAPPING_HOT1_1_1=44", alternate + 0);
            check(Read().Key is null, "Only a unique Inventory shortcut is safe.");
            Save(persona, primary + 44, primary + 23);
            check(Read().Key is null, "Duplicate persona rows are ambiguous.");
            Save(persona, primary + "bad");
            check(Read().Key is null, "Invalid Inventory values cannot select a guessed key.");
            Save(persona, primary + 44);
            var changed = Read();
            Save(persona, primary + 23);
            check(changed.Key == "Z" && changed != Read(), "An edited binding invalidates the earlier selection.");
            Save(other, primary + 44);
            check(Read().Key is null, "Ambiguous servers cannot select an Inventory key.");
            File.Delete(other);
            File.WriteAllText(settings, "");
            check(Read().Key is null, "A truncated EQ settings file blocks Inventory.");
            File.Delete(settings);
            check(Read().Key is null, "Missing EQ settings cannot authorize a tap.");
        }
        finally
        {
            File.Delete(other);
            File.Delete(persona);
            File.Delete(settings);
            folder.Delete();
        }
    }
}
