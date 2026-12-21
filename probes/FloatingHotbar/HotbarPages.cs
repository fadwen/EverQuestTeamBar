namespace TeamBar;

// EQ stores all pages in the persona INI. The bar's selected page is live
// state, indexed independently of the page on which a social was created.
internal sealed class HotbarPages
{
    private const int Bars = 11;
    private const string SupportedBuild = "ff93933b39a37643d39c8a4f79a01c87298591456586b12fba8e30947ec1cd43";
    // This Live build uses the same zero-based byte for both page labels
    // and the twelve buttons. Page up/down wraps between 0 and 9.
    private const ulong Selection = 0xed3bd0 + 0x287f1;
    private readonly int?[] selected = new int?[Bars];
    private HotbarPages() { }
    internal int? Selected(int bar) => bar is >= 1 and <= Bars ? selected[bar - 1] : null;

    internal static HotbarPages FromReadings(byte[] before, byte[] after)
    {
        var result = new HotbarPages();
        if (before.Length != Bars || after.Length != Bars) return result;
        for (int i = 0; i < Bars; i++)
            if (before[i] < 10 && before[i] == after[i]) result.selected[i] = before[i] + 1;
        return result;
    }

    // A missing layout keeps the existing saved-only rules. Once a layout is
    // supported, a failed or changing read cannot authorize a guessed page.
    internal static HotbarPages? Read(IdentityResolver.Session session)
    {
        if (session.Resolved.Hash != SupportedBuild) return null;
        try
        {
            var memory = session.Memory;
            return FromReadings(memory.Read(memory.Base + Selection, Bars), memory.Read(memory.Base + Selection, Bars));
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return new(); }
    }

    internal static HotbarPages? Capture(DetectedClient client)
    {
        if (client.BuildSha256 != SupportedBuild || client.UserAssigned || client.ClientChannel != "Live" ||
            !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return null;
        try
        {
            using var session = new IdentityResolver.Session(client.ProcessId, client.StartedUtcTicks, MemoryFeature.SpellBarData);
            if (session.Resolved.Hash != SupportedBuild ||
                !MemoryReader.MatchesExecutablePath(client.ExecutablePath ?? "", session.Memory.Path)) return new();
            var pages = Read(session);
            session.Verify();
            return Identity.Same(client, Identity.Read(session.Memory, session.Layout, "Live", session.Resolved.Hash)) ? pages : new();
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { return new(); }
    }
}
