namespace TeamBar;

internal sealed record CollectionItem(string Expansion, string Collection, bool Collected);
internal sealed record CollectionProgress(string Path, DateTime WrittenUtc, string[] Expansions,
    IReadOnlyDictionary<string, CollectionItem[]> Items)
{
    internal CollectionItem[] Find(string name) => Items.TryGetValue(name.Trim(), out var found) ? found : [];
}

// /outputfile achievements writes "Expansion: Category" headers, then achievements
// and their parts indented by tabs and led by C, I or L. YoDP also contains collectible sets.
internal static class CollectionProgressReader
{
    internal const string Suffix = "-Achievements.txt";

    // Exports carry the server, so one name can match several characters. Never guess.
    internal static string[] Find(string installation, string character) => Directory.Exists(installation)
        ? Directory.GetFiles(installation, character + "_*" + Suffix).Where(path => MatchesClientExport(path, installation, character)).Order().ToArray()
        : [];
    internal static bool MatchesClientExport(string path, string installation, string character) =>
        string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)), Path.GetFullPath(installation), StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(path).StartsWith(character + "_", StringComparison.OrdinalIgnoreCase)
        && Path.GetFileName(path).EndsWith(Suffix, StringComparison.OrdinalIgnoreCase);

    private static InvalidDataException Incomplete() => new("The achievements export is incomplete. Run /outputfile achievements again.");

    internal static CollectionProgress Load(string path)
    {
        // Refuse concurrent writers and a partial last line. Keep the handle only for the read.
        DateTime written;
        string text;
        using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var reader = new StreamReader(file, System.Text.Encoding.Latin1))
        {
            written = File.GetLastWriteTimeUtc(path);
            text = reader.ReadToEnd();
            if (!text.EndsWith('\n') || File.GetLastWriteTimeUtc(path) != written) throw Incomplete();
        }
        return Parse(path, written, text.Split('\n').Select(line => line.TrimEnd('\r')));
    }

    internal static CollectionProgress Parse(string path, DateTime writtenUtc, IEnumerable<string> lines)
    {
        const string darkpaw = "Year of Darkpaw";
        string? expansion = null, collection = null;
        var expansions = new List<string>();
        var achievements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = new List<(string Name, CollectionItem Item)>();
        var group = new List<(string Name, bool Collected)>();
        int sectionStart = 0;

        void FinishGroup()
        {
            if (collection is null || expansion is null) return;
            if (group.Count == 0) throw Incomplete();
            // Events: YoDP mixes eight-piece zone collections with single-task achievements
            // and multi-step key awards. Only the collections have both the zone and eight parts.
            if (expansion != darkpaw || (collection.Contains(" (") && collection.EndsWith(')') && group.Count == 8))
            {
                achievements.Add(collection);
                foreach (var part in group)
                    parts.Add((part.Name, new(expansion, collection, part.Collected)));
            }
            collection = null;
            group.Clear();
        }

        void FinishSection()
        {
            FinishGroup();
            if (expansion is not null && parts.Count == sectionStart) throw Incomplete();
            sectionStart = parts.Count;
        }

        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            int tab = line.IndexOf('\t');
            if (tab < 0)
            {
                FinishSection();
                int colon = line.LastIndexOf(": ", StringComparison.Ordinal);
                if (expansion is not null && colon < 1) throw Incomplete();
                expansion = line == "Events: YoDP" ? darkpaw
                    : colon > 0 && line[(colon + 2)..].Trim() == "Collections" ? line[..colon].Trim() : null;
                if (expansion is not null && !expansions.Contains(expansion)) expansions.Add(expansion);
                continue;
            }
            if (expansion is null) continue;
            if (line[..tab] is not ("C" or "I" or "L")) throw new InvalidDataException("The achievements export has an unsupported status.");
            bool part = line.Length > tab + 1 && line[tab + 1] == '\t';
            string text = line[(tab + (part ? 2 : 1))..];
            int end = text.IndexOf('\t');
            string name = (end < 0 ? text : text[..end]).Trim();
            if (name.Length == 0) throw Incomplete();
            if (!part) { FinishGroup(); collection = name; }
            else if (collection is null) throw Incomplete();
            else group.Add((name, line[0] == 'C'));
        }
        // EQ continues into another category after the collection rows. Even a clean
        // newline in the middle of that block is not proof the export finished.
        if (expansion is not null) throw Incomplete();
        if (expansions.Count == 0) throw new InvalidDataException("The achievements export has no collections.");
        // Meta collections list other collections as parts. Those are never items.
        var items = parts.Where(part => !achievements.Contains(part.Name))
            .GroupBy(part => part.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(part => part.Item).ToArray(), StringComparer.OrdinalIgnoreCase);
        if (items.Count == 0) throw Incomplete();
        return new(path, writtenUtc, expansions.ToArray(), items);
    }

    internal static string Display(CollectionItem[]? items) => items switch
    {
        null => "",
        [] => "—",
        _ when items.Where(item => !item.Collected).Select(item => item.Collection).Distinct().ToArray() is { Length: > 0 } missing
            => "Missing · " + string.Join(", ", missing),
        _ => "Collected",
    };

    // Unknown progress keeps every listing, so a missing or older export never hides a needed item.
    internal static bool Applies(CollectionProgress? progress, bool enabled, string? expansion) =>
        enabled && progress is not null && (expansion is null || progress.Expansions.Contains(expansion));
    internal static BazaarDepotRow[] FilterMissing(BazaarDepotRow[] rows, CollectionProgress? progress, bool enabled, string? expansion) =>
        !Applies(progress, enabled, expansion) ? rows
        : rows.Where(row => row.Collections?.Any(item => !item.Collected && (expansion is null || item.Expansion == expansion)) == true).ToArray();
}
