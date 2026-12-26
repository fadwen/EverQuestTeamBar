namespace TeamBar;

// A saved action can have many recipients. Its optional display follows one
// explicit character and ability, without changing routing or blocking a sequence.
internal sealed record ButtonCooldown(string Character, SpellTargetKind Target, int Id, string Name)
{
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Character) || Character.Length > 64 || Character.Any(char.IsControl)
            || string.IsNullOrWhiteSpace(Name) || Name.Length > 255 || Name.Any(char.IsControl) ||
            Id is < 1 or > 1_000_000 || Target is not (SpellTargetKind.Cooldown or SpellTargetKind.AlternateAbility or SpellTargetKind.Item))
            throw new InvalidDataException("Choose a character and a spell, AA or item for the reuse timer.");
    }

    internal SpellWatch Watch() => new(Id, Name, Target);
    internal const string CountdownColor = "#FFBD82", ReadyBackground = "#103926", ReadyStroke = "#71F5A4";
    internal static string IconText(int? seconds) => seconds switch
    {
        null => "?", 0 => "", >= 3600 => $"{seconds / 3600}h", >= 60 => $"{seconds / 60}m", _ => $"{seconds}s"
    };
}

internal static class ButtonCooldownCatalog
{
    private static DetectedClient[] Clients() => GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)
        ? Identity.Discover(feature: MemoryFeature.SpellBarData).Clients.Where(c => !c.UserAssigned && c.ClientChannel == "Live").ToArray() : [];

    internal static string[] Characters() => Clients().GroupBy(c => c.Character.Name, StringComparer.OrdinalIgnoreCase)
        .Where(g => g.Count() == 1).Select(g => g.Key).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static AbilitySnapshot Read(string character) =>
        Clients().Where(c => c.Character.Name.Equals(character, StringComparison.OrdinalIgnoreCase)).ToArray() is [var client]
            ? AbilityReader.Capture(client, SpellNameCatalog.ReadForClient(client), includeAAs: true, includeItems: true)
            : new([], "Connect one matching character and enable game-data reading.");

    // Called on a worker. Group watches by character so adding a button does
    // not multiply inventory reads. A dock can supply its existing captures.
    internal static Dictionary<ButtonCooldown,int?> Sample(ButtonCooldown[] timers, DetectedClient[] clients,
        Dictionary<string,AbilitySnapshot>? existing = null)
    {
        var result = new Dictionary<ButtonCooldown,int?>();
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return result;
        foreach (var group in timers.GroupBy(t => t.Character, StringComparer.OrdinalIgnoreCase))
        {
            if (clients.Where(c => c.Character.Name.Equals(group.Key, StringComparison.OrdinalIgnoreCase)).ToArray() is not [var client]) continue;
            try
            {
                var names = SpellNameCatalog.ReadForClient(client);
                var snapshot = existing?.GetValueOrDefault(group.Key) ?? AbilityReader.Capture(client, names,
                    group.Any(t => t.Target == SpellTargetKind.AlternateAbility), group.Any(t => t.Target == SpellTargetKind.Item));
                foreach (var timer in group)
                    result[timer] = SpellOverlayClickRules.Match(snapshot, names, timer.Watch())?.Seconds;
            }
            catch (Exception e) when (GroupCommandRunner.ReadFailure(e)) { /* Unknown until the next successful reading. */ }
        }
        return result;
    }
}
