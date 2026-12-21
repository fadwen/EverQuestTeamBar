namespace TeamBar;

// This layout is independent of the resolver for targets. Unsupported builds
// must never disable ordinary target overlays or previously recorded shortcuts.
internal sealed class AbilityReader
{
    internal const string SupportedBuild = "ff93933b39a37643d39c8a4f79a01c87298591456586b12fba8e30947ec1cd43";
    private readonly Func<ulong,int,byte[]> read;
    private readonly ulong image;
    private readonly Identity.Snapshot owner;
    private readonly long now;
    internal AbilityReader(Func<ulong,int,byte[]> read, ulong image, Identity.Snapshot owner, long now)
    { this.read = read; this.image = image; this.owner = owner; this.now = now; }

    internal static AbilitySnapshot Capture(DetectedClient client, SpellNames names, bool includeAAs)
    {
        const string unavailable = "Ability data unavailable for this EQ build or character.";
        if (client.UserAssigned || client.ClientChannel != "Live" || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return new([], unavailable);
        try
        {
            using var session = new IdentityResolver.Session(client.ProcessId, client.StartedUtcTicks, MemoryFeature.SpellBarData);
            var memory = session.Memory;
            if (session.Resolved.Hash != SupportedBuild || session.Layout.PlayerRoot != 0xecc0c8 ||
                !string.Equals(client.ExecutablePath, memory.Path, StringComparison.OrdinalIgnoreCase)) return new([], unavailable);
            var id = Identity.Decode(memory.Read, memory.Base, session.Layout);
            if (id.Character.Name != client.Character.Name || id.Character.ClassId != client.Character.ClassId) return new([], unavailable);
            var reader = new AbilityReader(memory.Read, memory.Base, id, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            var sources = new List<AbilityAction>();
            string? problem = null;
            var gems = memory.Read(id.Profile + 0x14b0, 56);
            try { sources.AddRange(reader.Gems(gems, names)); }
            catch (Exception e) when (GroupCommandRunner.ReadFailure(e)) { problem = "Spell gems unavailable."; }
            if (includeAAs)
            {
                try { sources.AddRange(reader.AlternateAbilities(client, memory.Path)); }
                catch (Exception e) when (GroupCommandRunner.ReadFailure(e)) { problem = "AA list unavailable."; }
            }
            var bindings = GroupHotbutton.Read(client);
            if (includeAAs && bindings.Problem is null)
                bindings = bindings with { Pages = HotbarPages.Read(session) };
            var keys = new AbilityKeys(bindings);
            if (!gems.SequenceEqual(memory.Read(id.Profile + 0x14b0, 56)) ||
                Identity.Decode(memory.Read, memory.Base, session.Layout) != id) return new([], "Character or gems changed.");
            session.Verify();
            return new(sources.Select(keys.Bind).ToArray(), problem);
        }
        catch (Exception e) when (GroupCommandRunner.ReadFailure(e)) { return new([], unavailable); }
    }

    private ulong Pointer(ulong address, bool optional = false)
    {
        ulong p = BitConverter.ToUInt64(read(address, 8));
        if (optional && p == 0) return 0;
        if (p is < 65536 or >= 0x800000000000 || p % 8 != 0) throw new InvalidDataException("Invalid ability table.");
        return p;
    }
    private int Number(ulong address) => BitConverter.ToInt32(read(address, 4));

    internal AbilityAction[] Gems(byte[] ids, SpellNames names)
    {
        var expires = read(owner.Player + 0x2c4, 56);
        var global = BitConverter.ToUInt32(read(owner.Player + 0x630, 4));
        var linked = read(owner.Profile + 0x5088, 25 * 4);
        var clock = Pointer(image + 0xecc198);
        uint tick = BitConverter.ToUInt32(read(clock + 0x16c, 4));
        if (tick == 0 || Pointer(image + 0xecc198) != clock) throw new InvalidDataException("Game clock unavailable.");
        var result = new List<AbilityAction>();
        for (int i = 0; i < 14; i++)
        {
            int id = BitConverter.ToInt32(ids, i * 4);
            if (id <= 0 || names.Records?.GetValueOrDefault(id) is not { } spell) continue;
            int? seconds = null;
            if (spell.ReuseGroup is >= 0 and <= 24)
            {
                uint until = spell.ReuseGroup == 0 ? 0 : BitConverter.ToUInt32(linked, 4 * spell.ReuseGroup);
                seconds = GemSeconds(tick, BitConverter.ToUInt32(expires, i * 4), global, until, now);
            }
            result.Add(new(id, spell.Name, i + 1, null, "", seconds));
        }
        return result.ToArray();
    }

    internal static int? GemSeconds(uint tick, uint eta, uint global, uint linked, long now)
    {
        // Millisecond deadlines use a wrapping client clock. Linked timers
        // instead store an absolute Unix time in seconds.
        long Left(uint value) => value == 0 ? 0 : Math.Max(0, unchecked((int)(value - tick)));
        long seconds = Math.Max((Math.Max(Left(eta), Left(global)) + 999) / 1000, linked - now);
        return seconds > 86400 ? null : (int)seconds;
    }

    internal sealed record Rank(int Activation, int Name, int Duration, int Group);
    private sealed record Catalog(long Start, ulong Profile, ulong Manager, byte[] List, Rank[] Entries);
    private static readonly Dictionary<int, Catalog> catalogs = [];
    private static readonly Dictionary<string, (DateTime Stamp, Dictionary<int,string> Names)> aaNames = new(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<int,string> Names(string executable)
    {
        var file = new FileInfo(Path.Combine(Path.GetDirectoryName(executable)!, "dbstr_us.txt"));
        if (!file.Exists || file.Length > 128 * 1024 * 1024) throw new InvalidDataException("Missing AA names.");
        lock (aaNames)
        {
            if (aaNames.TryGetValue(file.FullName, out var prior) && prior.Stamp == file.LastWriteTimeUtc) return prior.Names;
            var names = new Dictionary<int,string>();
            foreach (var line in File.ReadLines(file.FullName))
            {
                int end = line.IndexOf('^');
                if (end <= 0 || !line.AsSpan(end).StartsWith("^1^") || !int.TryParse(line.AsSpan(0, end), out int id)) continue;
                string name = line.Split('^', 4)[2].Trim();
                if (name.Length is > 0 and <= 255 && !name.Any(char.IsControl)) names[id] = name;
            }
            if (aaNames.Count >= 8) aaNames.Clear();
            aaNames[file.FullName] = (file.LastWriteTimeUtc, names);
            return names;
        }
    }

    private AbilityAction[] AlternateAbilities(DetectedClient client, string path)
    {
        var names = Names(path);
        ulong manager = Pointer(image + 0xe1c320);
        byte[] list = read(owner.Profile + 0x1b64, 300 * 12);
        Catalog? catalog;
        lock (catalogs) catalog = catalogs.GetValueOrDefault(client.ProcessId);
        if (catalog is null || catalog.Start != client.StartedUtcTicks || catalog.Profile != owner.Profile ||
            catalog.Manager != manager || !list.SequenceEqual(catalog.List))
        {
            catalog = new(client.StartedUtcTicks, owner.Profile, manager, list, ReadRanks(manager, list));
            lock (catalogs)
            {
                if (catalogs.Count >= 16) catalogs.Clear();
                catalogs[client.ProcessId] = catalog;
            }
        }
        var timers = read(owner.Profile + 0x527c, 100 * 4);
        Dictionary<int,long>? reductions;
        try { reductions = Reductions(); }
        catch (Exception e) when (GroupCommandRunner.ReadFailure(e)) { reductions = null; }
        if (Pointer(image + 0xe1c320) != manager || !list.SequenceEqual(read(owner.Profile + 0x1b64, list.Length)))
            throw new InvalidDataException("AA list changed.");
        return catalog.Entries.Where(r => names.ContainsKey(r.Name)).Select(r => new AbilityAction(r.Activation, names[r.Name], 0, null, "",
            r.Group is < 0 or >= 100 || reductions is null ? null :
            AASeconds(BitConverter.ToUInt32(timers, 4*r.Group), r.Duration, reductions.GetValueOrDefault(r.Activation), now))).ToArray();
    }

    internal static int? AASeconds(uint used, int duration, long reduction, long now)
    {
        if (used == uint.MaxValue) used = 0; // No activation recorded for this timer.
        if (duration is <= 0 or > 604800 || reduction < 0 || reduction >= duration || used > now + 10) return null;
        return (int)Math.Max(0, used + (long)duration - reduction - now);
    }

    internal Rank[] ReadRanks(ulong manager, byte[] list)
    {
        ulong table = Pointer(manager + 0x248), buckets = Pointer(table);
        int size = Number(table + 8);
        if (size is < 5 or > 1000000) throw new InvalidDataException("Invalid AA catalog.");
        var entries = new List<Rank>();
        for (int offset = 0; offset < list.Length; offset += 12)
        {
            int key = BitConverter.ToInt32(list, offset);
            if (key is <= 0 or > 1000000) continue;
            ulong node = Pointer(buckets + 8UL * (uint)(key % size), true);
            for (int n = 0; n < 12 && node != 0; n++, node = Pointer(node + 16, true))
            {
                if (Number(node) != key) continue;
                byte[] data = read(Pointer(node + 8), 0x88);
                int activation = BitConverter.ToInt32(data, 32), duration = BitConverter.ToInt32(data, 128);
                if (activation is <= 0 or > 1000000 || duration is <= 0 or > 604800 || BitConverter.ToInt32(data, 0x68) != 1) break;
                ulong p = BitConverter.ToUInt64(data, 0x70);
                if (p is >= 65536 and < 0x800000000000 && p % 4 == 0)
                    entries.Add(new(activation, BitConverter.ToInt32(data, 16), duration, Number(p)));
                break;
            }
        }
        if (Pointer(manager + 0x248) != table || Pointer(table) != buckets || Number(table + 8) != size)
            throw new InvalidDataException("AA catalog changed.");
        return entries.GroupBy(r => r.Activation).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
    }

    internal Dictionary<int,long> Reductions()
    {
        var result = new Dictionary<int,long>();
        // Reuse-time reductions are keyed by activation number, not rank ID.
        foreach (ulong offset in new ulong[] { 0, 16, 32 })
        {
            ulong effects = Pointer(owner.Pc + 0x29e0 + offset, true);
            if (effects == 0) continue;
            int length = Number(effects + 8);
            if (length is < 1 or > 100000) throw new InvalidDataException("Invalid effect table.");
            ulong link = Pointer(effects) + 8UL * (uint)(264 % length);
            ulong next = offset == 16 ? 24UL : 40UL;
            for (int n = 0; ; n++)
            {
                ulong node = Pointer(link, true);
                if (node == 0) break;
                if (n >= 100) throw new InvalidDataException("Invalid effect chain.");
                if (Number(node) == 264)
                {
                    int activation = Number(node + next - 8);
                    result[activation] = checked(result.GetValueOrDefault(activation) + BitConverter.ToInt64(read(node + 8, 8)));
                }
                link = node + next;
            }
        }
        return result;
    }
}
