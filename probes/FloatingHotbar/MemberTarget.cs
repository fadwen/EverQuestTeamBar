namespace TeamBar;

// A reserved action label keeps the existing per-persona rule format. The slot
// and spawn identity are resolved at execution time and never saved in a profile.
internal sealed record MemberTarget(PartyMember Member, ObservedZone Zone, uint Self, int Slot, long Deadline)
{
    internal const string Prefix = "Target ";
    internal static string? Name(string key)
    {
        if (key is null || !key.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        string name = key[Prefix.Length..];
        if (name.Length is < 1 or > 30 || !name.All(char.IsAsciiLetter))
            throw new InvalidDataException("Select a valid group member.");
        return name;
    }

    internal sealed record Decision(MemberTarget? Expected, RoutedTap? Select = null, string? Error = null, bool Confirmed = false);
    internal static Decision Evaluate(RoutedTap action, GroupSnapshot group, MemberTarget? previous,
        long now, Func<int,string> partyKey)
    {
        // A following key must still have the confirmed target, even after a pause.
        bool checking = action.TargetMember is null;
        string? name = action.TargetMember ?? previous?.Member.Name;
        var matches = group.Members.Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches is not [{ SpawnId: > 0 } member] || member.SpawnId == group.Self.SpawnId)
            return new(null, Error: "Group member unavailable.");
        int slot = group.Slot(member);
        if (previous is not null && (previous.Zone != group.Zone || previous.Member != member ||
            previous.Self != group.Self.SpawnId || previous.Slot != slot))
            return new(null, Error: "Group changed.");
        var expected = previous ?? new MemberTarget(member, group.Zone, group.Self.SpawnId, slot, now + 950);
        if (!checking && previous is not null && now >= previous.Deadline)
            return new(null, Error: "Group target unconfirmed.");
        if (group.Targets(member)) return new(expected, Confirmed: true);
        if (checking) return new(null, Error: "Group target changed.");
        if (previous is not null) return new(previous);
        var chord = SpellOverlayKey.Parse(partyKey(slot));
        return new(expected, action with { TargetMember = null, Key = chord.Key, Scan = chord.Scan, Modifiers = chord.Modifiers });
    }
}
