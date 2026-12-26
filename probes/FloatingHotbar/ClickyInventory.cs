namespace TeamBar;

internal sealed record ClickyItem(int Id, string Name, int Icon, int SpellId, int RecastTime, int RecastType,
    uint LastCastTime = 0);

// Look up intrinsic clicks in the same verified spell-bar session as the timers.
// No inventory capture, export, or retained per-process item pointers.
internal static class ClickyInventory
{
    internal static ClickyItem[] Read(IdentityResolver.Session session, Identity.Snapshot id)
    {
        var memory = session.Memory;
        if (session.Resolved.Hash != AbilityReader.SupportedBuild ||
            Identity.Decode(memory.Read, memory.Base, session.Layout) != id)
            throw new InvalidDataException("Item actions are unavailable for this client.");
        var surface = CollectionLayoutResolver.ForImage(session.Resolved).Require(CollectorCapability.Inventory);
        surface.VerifyLoaded(memory.Read, memory.Base);
        var items = Decode(memory.Read, memory.Base, id.Profile, surface.Inventory, surface.Definition, id.Pc);
        if (Identity.Decode(memory.Read, memory.Base, session.Layout) != id)
            throw new InvalidDataException("Character changed during item lookup.");
        return items;
    }

    internal static ClickyItem[] Decode(Func<ulong, int, byte[]> read, ulong image, ulong profile,
        InventoryMemoryLayout layout, ItemDefinitionLayout definition, ulong pc = 0)
    {
        const int firstBag = 23, cursor = 35, click = 0x220, itemType = 0xe9, pack = 1;
        // Specific to the supported ability build. The activated-items ring
        // belongs to the PC, separate from the profile's carried inventory.
        const int activatedRing = 0x1600, activatedType = 37, lastCast = 0x104;
        var r = new ObservedSurfaceReader(read, image, 2 * 1024 * 1024);
        var item = layout.Item;
        if (item.Vtable is not ulong table || item.PreferredDefinition is not ulong preferred ||
            item.InstanceId > 0x400 || preferred > 0x400 || item.Definition > 0x400)
            throw new InvalidDataException("Unsupported item layout.");

        // Batch the instance fields in one read and the definition through the
        // first spell's recast type in another. Only clickies and packs need a
        // second identity check. Avoid full item/augment decoding on each tick.
        int size = Math.Max(lastCast + 4, (int)Math.Max(item.InstanceId + 4, Math.Max(item.Definition, preferred) + 8));
        (int Id, ulong Definition, uint LastCast) Instance(ulong address)
        {
            byte[] data = r.Read(address, size);
            int id = BitConverter.ToInt32(data, (int)item.InstanceId);
            if (BitConverter.ToUInt64(data) != image + table || id is < 1 or > 10_000_000)
                throw new InvalidDataException("Invalid inventory item.");
            ulong pointer = BitConverter.ToUInt64(data, (int)preferred);
            if (pointer == 0) pointer = BitConverter.ToUInt64(data, (int)item.Definition);
            return (id, ObservedSurfaceReader.Pointer(pointer), BitConverter.ToUInt32(data, lastCast));
        }

        var visited = new HashSet<ulong>();
        var found = new List<ClickyItem>();
        void Visit(ulong address, int depth, bool ring = false)
        {
            byte[] header = r.Read(address, 0x21);
            uint slots = BitConverter.ToUInt32(header), capacity = BitConverter.ToUInt32(header, 0x18);
            ulong length = BitConverter.ToUInt64(header, 0x10);
            if (ring && slots == 0 && length == 0 && capacity == 0 && BitConverter.ToUInt64(header, 8) == 0) return;
            bool inventory = !ring && depth == 0;
            if (slots > (ring ? 500 : 64) || length > slots || capacity < length || capacity > (ring ? 512 : 64) ||
                BitConverter.ToUInt32(header, 4) != (ring ? activatedType : 0) || header[0x20] != depth ||
                (inventory && (slots != cursor + 1 || length != slots)))
                throw new InvalidDataException("Unsupported inventory container.");
            if (length == 0) return;
            ulong array = ObservedSurfaceReader.Pointer(BitConverter.ToUInt64(header, 8));
            int count = inventory ? cursor : (int)length;
            byte[] pointers = r.Read(array, count * 16);
            for (int slot = 0; slot < count; ++slot)
            {
                ulong pointer = BitConverter.ToUInt64(pointers, slot * 16);
                if (pointer == 0) continue;
                if (!visited.Add(ObservedSurfaceReader.Pointer(pointer)))
                    throw new InvalidDataException("Duplicate inventory pointer.");
                var before = Instance(pointer);
                byte[] data = r.Read(before.Definition, click + 0x1c);
                if (BitConverter.ToInt32(data, definition.ItemId) != before.Id)
                    throw new InvalidDataException("Inventory definition changed.");
                int spell = BitConverter.ToInt32(data, click);
                bool bag = inventory && slot >= firstBag && data[itemType] == pack;
                if (spell is not (0 or -1))
                {
                    int icon = BitConverter.ToInt32(data, definition.IconId);
                    if (spell is < 1 or > 1_000_000 || icon is < 0 or > 10_000_000)
                        throw new InvalidDataException("Invalid item action.");
                    found.Add(new(before.Id, ObservedSurfaceReader.Text(data, definition.Name, 64), icon,
                        spell, BitConverter.ToInt32(data, click + 0x14), BitConverter.ToInt32(data, click + 0x18), before.LastCast));
                }
                else if (!bag) continue;
                if (bag) Visit(pointer + layout.ChildContainer, 1);
                if (Instance(pointer) != before)
                    throw new InvalidDataException("Inventory item changed during lookup.");
            }
            r.Unchanged(array, pointers);
            r.Unchanged(address, header);
        }
        Visit(ObservedSurfaceReader.Pointer(profile) + layout.ProfileContainer, 0);
        if (pc != 0) Visit(ObservedSurfaceReader.Pointer(pc) + activatedRing, 0, ring: true);
        // Drop conflicting definitions, but keep distinct per-instance timers.
        // Picking just the first copy could make an item look ready too early.
        return found.Distinct().GroupBy(i => i.Id)
            .Where(g => g.Select(i => i with { LastCastTime = 0 }).Distinct().Count() == 1)
            .SelectMany(g => g).ToArray();
    }
}
