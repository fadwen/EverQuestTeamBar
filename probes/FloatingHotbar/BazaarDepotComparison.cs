using System.Globalization;

namespace TeamBar;

internal sealed record BazaarDepotRow(int ListingIndex, int ItemId, string Name, int Quantity,
    long PriceCopper, string? TraderName, int? DepotQuantity, CollectionItem[]? Collections = null)
{
    public string Key => $"{ListingIndex}:{ItemId}:{TraderName}";
    public string CollectionDisplay => CollectionProgressReader.Display(Collections);
    public string PriceDisplay => BazaarDepotComparison.FormatPrice(PriceCopper);
    public string DepotQuantityDisplay => DepotQuantity?.ToString("N0", CultureInfo.CurrentCulture) ?? "—";
}

internal sealed record BazaarDepotComparisonResult(BazaarDepotRow[] Rows, bool BazaarAvailable,
    bool DepotAvailable, string Message);

// A missing item means zero only in a fresh, complete depot from the same
// observing character. A failed read must never turn unknown stock into a bargain.
internal static class BazaarDepotComparison
{
    internal static readonly TimeSpan Freshness = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FutureTolerance = TimeSpan.FromSeconds(2);
    private const int MaximumRows = 20_000;

    internal static bool TryStockThreshold(string text, out int? threshold)
    {
        threshold = null;
        text = text.Trim();
        if (text.Length == 0) return true;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value <= 0) return false;
        threshold = value;
        return true;
    }

    internal static BazaarDepotRow[] FilterByDepotStock(BazaarDepotRow[] rows, int? threshold) => threshold is > 0
        ? rows.Where(row => row.DepotQuantity is null || row.DepotQuantity < threshold).ToArray()
        : rows;

    internal static BazaarDepotComparisonResult Compare(BazaarCapture? bazaar, CollectionDepotCapture? depot,
        DateTimeOffset now, string? bazaarError = null, string? depotError = null, bool readingsActive = true)
    {
        BazaarDepotComparisonResult Unavailable(string message) => new([], false, false, message);
        if (!readingsActive) return Unavailable("Current readings are unavailable. Resume reading to compare depot stock.");
        if (bazaarError is not null) return Unavailable("Bazaar reading is unavailable. Waiting for a successful refresh.");
        if (bazaar is not { IsOpen: true }) return Unavailable("Open the Bazaar search window in EverQuest.");
        if (!bazaar.Complete) return Unavailable("Waiting for the Bazaar search results to finish loading…");
        if (!Fresh(bazaar.ObservedAtUtc, now)) return Unavailable("Waiting for fresh Bazaar search results.");
        if (!ValidContext(bazaar.ClientChannel, bazaar.BuildSha256, bazaar.CharacterName, bazaar.CharacterClass)
            || !ValidBazaarRows(bazaar))
            return Unavailable("The Bazaar search results could not be verified. Waiting for a new reading.");

        string? problem = DepotProblem(bazaar, depot, now, depotError);
        var stock = problem is null ? depot!.Items.ToDictionary(item => item.ItemId, item => item.Quantity) : null;
        var rows = bazaar.Items.Select(item => new BazaarDepotRow(item.ListingIndex, item.ItemId, item.Name,
            item.Quantity, item.PriceCopper, item.TraderName, stock is null ? null : stock.GetValueOrDefault(item.ItemId))).ToArray();
        return new(rows, true, problem is null, problem ??
            "Current depot quantities. Zero means no copies in this depot.");
    }

    private static bool Fresh(DateTimeOffset observedAt, DateTimeOffset now)
    {
        var age = now - observedAt;
        return age >= -FutureTolerance && age <= Freshness;
    }

    private static bool ValidContext(string channel, string build, string character, string characterClass) =>
        channel == "Live" && build is { Length: 64 } && build.All(char.IsAsciiHexDigit)
        && !string.IsNullOrWhiteSpace(character) && !string.IsNullOrWhiteSpace(characterClass);

    private static bool ValidBazaarRows(BazaarCapture capture)
    {
        if (capture.Items is null || capture.Items.Length > MaximumRows || capture.ReportedResultCount != capture.Items.Length)
            return false;
        var indices = new HashSet<int>();
        return capture.Items.All(item => item is not null && item.ListingIndex >= 0 && indices.Add(item.ListingIndex)
            && item.ItemId > 0 && !string.IsNullOrWhiteSpace(item.Name) && item.Quantity > 0 && item.PriceCopper >= 0);
    }

    private static string? DepotProblem(BazaarCapture bazaar, CollectionDepotCapture? depot,
        DateTimeOffset now, string? depotError)
    {
        if (depotError is not null) return "Depot reading is unavailable. Quantities stay unknown until a successful refresh.";
        if (depot is not { IsOpen: true }) return "Open Collection Depot on the same character to see owned quantities.";
        if (!depot.Complete) return "Waiting for the complete depot to load. Owned quantities are unknown.";
        if (!Fresh(depot.ObservedAtUtc, now)) return "Waiting for fresh depot contents. Owned quantities are unknown.";
        if (!ValidContext(depot.ClientChannel, depot.BuildSha256, depot.CharacterName, depot.CharacterClass)
            || !StringComparer.Ordinal.Equals(bazaar.CharacterName, depot.CharacterName)
            || !StringComparer.Ordinal.Equals(bazaar.CharacterClass, depot.CharacterClass)
            || !StringComparer.Ordinal.Equals(bazaar.ClientChannel, depot.ClientChannel)
            || !StringComparer.OrdinalIgnoreCase.Equals(bazaar.BuildSha256, depot.BuildSha256))
            return "The Bazaar and depot readings must come from the same character and client. Owned quantities are unknown.";
        if (depot.Items is null || depot.Items.Length > MaximumRows || depot.ReportedItemCount != depot.Items.Length)
            return "The complete depot could not be verified. Owned quantities are unknown.";
        var ids = new HashSet<int>();
        if (depot.Items.Any(item => item is null || item.ItemId <= 0 || !ids.Add(item.ItemId)
            || item.Quantity <= 0 || string.IsNullOrWhiteSpace(item.Name)))
            return "The complete depot could not be verified. Owned quantities are unknown.";
        return null;
    }

    // One platinum is 1,000 copper. Decimal arithmetic keeps sub-platinum
    // prices exact and lets the grid sort the underlying integer amount.
    internal static string FormatPrice(long copper, CultureInfo? culture = null)
    {
        if (copper < 0) throw new ArgumentOutOfRangeException(nameof(copper));
        return (copper / 1000m).ToString("#,0.###", culture ?? CultureInfo.CurrentCulture) + " pp";
    }
}
