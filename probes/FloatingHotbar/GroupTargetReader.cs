namespace TeamBar;

internal sealed record PartyMember(string Name, uint SpawnId);
internal sealed record GroupSnapshot(ObservedZone Zone, PartyMember Self, PartyMember[] Members, ObservedTarget? Target)
{
    internal int Slot(PartyMember leader) => Array.IndexOf(Members, leader) + 1;
    internal bool Targets(PartyMember leader) => Target is { RawType: 0 } player &&
        player.SpawnId == leader.SpawnId && player.Name == leader.Name;
}

// Group membership by name, for characters who may be solo or in different zones.
// Leader is null when the character is solo or the leader could not be verified.
internal sealed record GroupMembership(string Name, string[] Others, string? Leader, ObservedTarget? Target)
{
    internal bool Includes(string name) => Others.Contains(name, StringComparer.OrdinalIgnoreCase);
}

internal static class GroupTargetReader
{
    // Only this Live build has validated group/member layouts. Resolve spawn,
    // player, zone and target fields with the ordinary target reader.
    internal const string SupportedHash = "ff93933b39a37643d39c8a4f79a01c87298591456586b12fba8e30947ec1cd43";
    private const ulong GroupField = 0x2ef8, GroupTable = 0x94aa08, MemberTable = 0x94a9d0;

    internal static GroupSnapshot Capture(DetectedClient expected) => Capture(expected, (reader, layout, group, player, state) =>
        group == 0 ? throw new InvalidDataException("No group.") : Decode(reader, layout, group, player, state));

    internal static GroupMembership CaptureMembership(DetectedClient expected) => Capture(expected, DecodeMembership);

    private static T Capture<T>(DetectedClient expected,
        Func<ObservedSurfaceReader, TargetMemoryLayout, ulong, ulong, TargetState, T> decode)
    {
        if (expected.UserAssigned || expected.ClientChannel != "Live" || expected.BuildSha256 != SupportedHash)
            throw new InvalidDataException("Group reading requires a verified, supported Live character.");
        using var session = new TargetLayoutResolver.Session(expected.ProcessId, expected.StartedUtcTicks, MemoryFeature.SpellBarData);
        var memory = session.Memory;
        if (session.Resolved.Image.Hash != SupportedHash ||
            !MemoryReader.MatchesExecutablePath(expected.ExecutablePath ?? "", memory.Path))
            throw new InvalidDataException("EQ installation changed.");
        var snapshot = ObservedSurfaceReader.Stable(() =>
        {
            var state = TargetDecoder.Decode(memory.Read, memory.Base, session.Target);
            var local = Identity.Decode(memory.Read, memory.Base, session.Target.Identity);
            if (state.Character != local.Character || local.Character.Name != expected.Character.Name ||
                local.Character.ClassId != expected.Character.ClassId)
                throw new InvalidDataException("Character or persona changed.");
            var reader = new ObservedSurfaceReader(memory.Read, memory.Base);
            ulong group = reader.U64(local.Pc + GroupField);
            if (group != 0 && reader.U64(ObservedSurfaceReader.Pointer(group)) != memory.Base + GroupTable)
                throw new InvalidDataException("Group unavailable.");
            var result = decode(reader, session.Target, group, local.Player, state);
            if (reader.U64(local.Pc + GroupField) != group) throw new InvalidDataException("Group changed.");
            return result;
        });
        session.Verify();
        return snapshot;
    }

    // EQ can keep an empty group object after the character leaves a group.
    internal static GroupMembership DecodeMembership(ObservedSurfaceReader reader, TargetMemoryLayout layout,
        ulong group, ulong player, TargetState state)
    {
        if (group == 0 || reader.Read(group + 8, 6 * 8).All(b => b == 0))
            return new(state.Character.Name, [], null, state.Target);
        var snapshot = Decode(reader, layout, group, player, state);
        return new(snapshot.Self.Name, snapshot.Members.Select(m => m.Name).ToArray(), Leader(reader, group), state.Target);
    }

    // The leader pointer follows the six rows. Trust it only when it is one of them.
    private static string? Leader(ObservedSurfaceReader reader, ulong group)
    {
        var rows = reader.Read(group + 8, 7 * 8);
        ulong leader = BitConverter.ToUInt64(rows, 6 * 8);
        if (leader == 0 || !Enumerable.Range(0, 6).Any(i => BitConverter.ToUInt64(rows, i * 8) == leader)) return null;
        string name = MemberName(reader, leader);
        reader.Unchanged(group + 8, rows);
        return name;
    }

    private static string MemberName(ObservedSurfaceReader reader, ulong member)
    {
        ulong text = ObservedSurfaceReader.Pointer(reader.U64(member + 8));
        int length = reader.I32(text + 8);
        if (length is < 1 or > 63) throw new InvalidDataException("Invalid group name.");
        return ObservedSurfaceReader.Text(reader.Read(text + 0x18, length + 1), 0, length + 1);
    }

    internal static GroupSnapshot Decode(ObservedSurfaceReader reader, TargetMemoryLayout layout,
        ulong group, ulong player, TargetState state)
    {
        // Slot zero is self on every client. EQ compacts occupied rows in the
        // group window. Keep out-of-zone members in that count, even when their
        // spawn is unavailable. The separate leader pointer is not a seventh row.
        var slots = reader.Read(group + 8, 6 * 8);
        var members = new List<PartyMember>();
        PartyMember? self = null;
        for (int i = 0; i < 6; i++)
        {
            ulong member = BitConverter.ToUInt64(slots, i * 8);
            if (member == 0) continue;
            if (reader.U64(ObservedSurfaceReader.Pointer(member)) != reader.Image + MemberTable)
                throw new InvalidDataException("Unrecognized group member.");
            string name = MemberName(reader, member);
            ulong spawn = reader.U64(member + 0x58);
            uint id = 0;
            if (spawn != 0 && reader.U64(ObservedSurfaceReader.Pointer(spawn)) == reader.Image + layout.SpawnVtable &&
                reader.Read(spawn + layout.Identity.PlayerType, 1)[0] == 0 &&
                ObservedSurfaceReader.Text(reader.Read(spawn + layout.DisplayName, 64), 0, 64) == name)
                id = unchecked((uint)reader.I32(spawn + layout.SpawnId));
            if (i == 0)
            {
                if (spawn != player || id == 0 || name != state.Character.Name)
                    throw new InvalidDataException("Group identity changed.");
                self = new(name, id);
            }
            else members.Add(new(name, id));
        }
        reader.Unchanged(group + 8, slots);
        if (self is null || members.Any(m => m.Name == self.Name) ||
            members.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != members.Count)
            throw new InvalidDataException("Group order could not be verified.");
        return new(state.Zone, self, members.ToArray(), state.Target);
    }

    internal static string PartyKey(DetectedClient client, int slot)
    {
        string folder = Path.GetDirectoryName(client.ExecutablePath!)!;
        string[] settings = File.ReadAllLines(Path.Combine(folder, "eqclient.ini"));
        // A manual hotbutton override can be used with ambiguous server names.
        // Only allow the targeting key if every possible persona file agrees.
        string? key = null;
        foreach (string path in EqKeyMap.PersonaFiles(folder, client.Character))
            key = PartyKey(settings, slot, File.ReadLines(path));
        return key ?? PartyKey(settings, slot);
    }

    internal static string PartyKey(IEnumerable<string> lines, int slot, IEnumerable<string>? persona = null)
    {
        if (slot is < 1 or > 5) throw new InvalidDataException("Invalid group position.");
        string expected = $"F{slot + 1}";
        int expectedScan = InputKeys.Scan(expected);
        foreach (var (name, code) in EqKeyMap.Effective(lines, EqKeyMap.Entries(persona ?? [])))
        {
            bool primary = name == $"KEYMAPPING_PARTY{slot}_1";
            bool alternate = name == $"KEYMAPPING_PARTY{slot}_2";
            bool mapped = code == expectedScan;
            if (primary && !mapped || !primary && !alternate && mapped)
                throw new InvalidDataException($"Check EQ’s {expected} binding for party member {slot}.");
        }
        return expected;
    }
}
