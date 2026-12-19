namespace TeamBar;

internal static class CollectionProgressTests
{
    internal static string[] Fixture =>
    [
        "General: Advancement",
        "C\t5 Alternate Advancement Points",
        "C\t\tSpend 5 Alternate Advancement Points",
        "General: Vanity",
        "I\tFigurine Collector's Chest",
        "I\t\tCollect a Reaper Plushie.",
        "I\t\t(Optional) Collect a Temple Torchiere.",
        "Shattering of Ro: Collections",
        "I\tOld Trinkets",
        "C\t\tShared Curio",
        "I\t\tCracked Idol",
        "Favors of Fortune: Collections",
        "I\tLovely Baubles",
        "I\t\tTainted Love",
        "C\t\tBroken Hearts",
        "I\tTainted Love",
        "I\t\tDead Rose\t0/1",
        "I\t\tPoisoned Chocolate\t0/1",
        "C\t\tShared Curio",
        "C\tBroken Hearts",
        "C\t\tDear John Letter",
        "L\tSealed Away",
        "L\t\tLocked Relic",
        "Favors of Fortune: Hunter",
        "I\tAmaranth Hunter",
        "I\t\tA Hunted Name",
    ];

    internal static void Run(string output)
    {
        var checks = new List<string>();
        void Check(bool value, string name)
        { if (!value) throw new InvalidOperationException(name); checks.Add(name); }
        var written = new DateTime(2026, 12, 18, 18, 11, 31, DateTimeKind.Utc);
        var progress = CollectionProgressReader.Parse("Fixture_server-Achievements.txt", written, Fixture);
        Check(progress.Expansions.SequenceEqual(["Shattering of Ro", "Favors of Fortune"]),
            "Only Collections categories are read, in the export's own order.");
        Check(progress.Find("Dead Rose") is [{ Expansion: "Favors of Fortune", Collection: "Tainted Love", Collected: false }]
            && progress.Find("Dear John Letter") is [{ Collected: true }] && progress.Find(" dead rose ").Length == 1,
            "Collection parts keep their collection, expansion and status, ignoring progress counts, spacing and case.");
        Check(progress.Find("Locked Relic") is [{ Collected: false }], "Locked parts are items that are still missing.");
        Check(progress.Find("Tainted Love").Length == 0 && progress.Find("Broken Hearts").Length == 0
            && progress.Find("Spend 5 Alternate Advancement Points").Length == 0 && progress.Find("A Hunted Name").Length == 0
            && progress.Find("Collect a Reaper Plushie.").Length == 0 && progress.Find("Temple Torchiere").Length == 0
            && progress.Find("(Optional) Collect a Temple Torchiere.").Length == 0,
            "Meta-collection parts and achievements outside Collections, such as vanity sentences, never count as items.");
        Check(progress.Find("Shared Curio").Length == 2 && progress.Find("Shared Curio").All(item => item.Collected),
            "An item used by more than one collection keeps every collection it belongs to.");
        Check(CollectionProgressReader.Display(null) == "" && CollectionProgressReader.Display([]) == "—"
            && CollectionProgressReader.Display(progress.Find("Dead Rose")) == "Missing · Tainted Love"
            && CollectionProgressReader.Display(progress.Find("Shared Curio")) == "Collected",
            "The Collection column distinguishes no export, non-collection items, missing items and collected items.");
        var rows = new[] { "Dead Rose", "Dear John Letter", "Plain Sword", "Cracked Idol" }
            .Select((name, index) => new BazaarDepotRow(index, 100 + index, name, 1, 1_000, "Trader", null, progress.Find(name))).ToArray();
        Check(CollectionProgressReader.FilterMissing(rows, progress, true, null).Select(row => row.Name).SequenceEqual(["Dead Rose", "Cracked Idol"])
            && CollectionProgressReader.FilterMissing(rows, progress, true, "Favors of Fortune").Select(row => row.Name).SequenceEqual(["Dead Rose"]),
            "Missing filters keep only uncollected items, optionally for one expansion.");
        Check(CollectionProgressReader.FilterMissing(rows, null, true, "Favors of Fortune").Length == rows.Length
            && CollectionProgressReader.FilterMissing(rows, progress, false, null).Length == rows.Length,
            "Without an export, or with All listings, nothing is hidden.");
        Check(CollectionProgressReader.FilterMissing(rows, progress, true, "Night of Shadows").Length == rows.Length
            && !CollectionProgressReader.Applies(progress, true, "Night of Shadows") && CollectionProgressReader.Applies(progress, true, "Favors of Fortune"),
            "An expansion the export does not list is unknown, so nothing is hidden.");
        var eventProgress = CollectionProgressReader.Parse("Fixture", written,
            ["Events: YoDP", "C\tYear of Darkpaw Tasks", "C\t\tBroken Key of Steam", "C\t\tOasis of Steam",
             "C\tBroken Key of Steam (Steamfont Mountains)", "C\t\tBroken Key of Steam",
             "I\tBloodied Chess Set (Butcherblock Mountains)", "I\t\tA Bloodied Bishop Chess Piece\t0/1",
             "C\t\tA Bloodied Chess Board", "I\t\tCase", "I\t\tKing", "I\t\tKnight", "I\t\tPawn", "I\t\tQueen", "I\t\tRook", "Events: Holiday"]);
        var bishop = rows[0] with { Collections = eventProgress.Find("A Bloodied Bishop Chess Piece") };
        Check(eventProgress.Items.Count == 8 && eventProgress.Find("Broken Key of Steam").Length == 0
            && eventProgress.Find("A Bloodied Chess Board") is [{ Collected: true }]
            && CollectionProgressReader.FilterMissing([bishop], eventProgress, true, null).Length == 1
            && CollectionProgressReader.FilterMissing([bishop], eventProgress, true, "Year of Darkpaw").Length == 1,
            "Year of Darkpaw includes missing chess pieces and excludes tasks, keys and meta achievements.");

        foreach (string[] bad in new string[][] {
            ["General: Advancement"], ["Favors of Fortune: Collections", "X\tUnknown status"],
            ["Favors of Fortune: Collections"], ["Favors of Fortune: Collections", "I\tTainted Love"],
            ["Favors of Fortune: Collections", "I\t\tOrphan item"],
            [.. Fixture, "New: Collections", "I\tCut off", "I\t\tFirst item"],
            [.. Fixture, "New: Collections", "I\tCut off"], [.. Fixture, "New: Collections"] })
        {
            bool rejected = false;
            try { CollectionProgressReader.Parse("bad", written, bad); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "An export without collections or with an unknown status is rejected instead of hiding listings.");
        }
        string folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, "collection-progress-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string older = Path.Combine(folder, "Fixture_oldserver-Achievements.txt"), newer = Path.Combine(folder, "Fixture_server-Achievements.txt");
            File.WriteAllLines(older, Fixture); File.WriteAllLines(newer, Fixture);
            File.WriteAllLines(Path.Combine(folder, "Fixtures_server-Achievements.txt"), Fixture);
            File.SetLastWriteTimeUtc(older, written.AddDays(-1)); File.SetLastWriteTimeUtc(newer, written);
            File.SetLastWriteTimeUtc(Path.Combine(folder, "Fixtures_server-Achievements.txt"), written.AddDays(1));
            Check(CollectionProgressReader.Find(folder, "Fixture").SequenceEqual([older, newer]) && CollectionProgressReader.Find(folder, "Nobody").Length == 0
                && CollectionProgressReader.Find(Path.Combine(folder, "missing"), "Fixture").Length == 0,
                "Every server's export for exactly this character is found, never one whose name only starts the same, so the window can refuse to guess.");
            Check(CollectionProgressReader.MatchesClientExport(newer, folder, "fixture")
                && !CollectionProgressReader.MatchesClientExport(Path.Combine(folder, "Fixtures_server-Achievements.txt"), folder, "Fixture")
                && !CollectionProgressReader.MatchesClientExport(Path.Combine(folder, "missing", "Fixture_server-Achievements.txt"), folder, "Fixture")
                && !CollectionProgressReader.MatchesClientExport(Path.Combine(folder, "Fixture_server-Inventory.txt"), folder, "Fixture"),
                "A chosen export must be this character's achievements file from the selected game's folder.");
            Check(CollectionProgressReader.Load(newer) is { WrittenUtc: var loaded } loadedProgress && loaded == written
                && loadedProgress.Find("Dead Rose").Length == 1, "Loading records the export's write time for refresh checks.");
            using (File.Open(newer, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                bool locked = false;
                try { CollectionProgressReader.Load(newer); } catch (IOException) { locked = true; }
                Check(locked, "Never filter on an export that EQ still has open for writing.");
            }
            File.WriteAllText(newer, string.Join("\n", Fixture));
            bool truncated = false;
            try { CollectionProgressReader.Load(newer); } catch (InvalidDataException) { truncated = true; }
            Check(truncated, "An unfinished final line prevents the export from hiding listings.");
        }
        finally { Directory.Delete(folder, true); }
        CollectorFormat.WriteNew(output, new { passed = true, checks, gameInputSent = false, processMemoryRead = false });
    }
}
