using System.Text;

namespace TeamBar;

internal static class ClickyInventoryTests
{
    // Synthetic inventory only. Any read of an augment or the cursor fails.
    internal static void Run()
    {
        const ulong image = 0x140000000, profile = 0x30000000, slots = 0x31000000, bagSlots = 0x32000000;
        const ulong worn = 0x40000000, pack = 0x41000000, loose = 0x42000000, copy = 0x43000000, inert = 0x44000000;
        const ulong pc = 0x50000000, ring = pc + 0x1600, ringSlots = 0x51000000, chest = 0x52000000;
        const ulong def = 0x800;
        var layout = InventoryMemoryLayout.December;
        var blocks = new Dictionary<ulong, byte[]>();
        static void Int(byte[] data, int offset, int value) => BitConverter.GetBytes(value).CopyTo(data, offset);
        static void Ptr(byte[] data, int offset, ulong value) => BitConverter.GetBytes(value).CopyTo(data, offset);
        void Container(ulong address, ulong array, int count, byte depth)
        {
            var data = blocks[address] = new byte[0x28];
            Int(data, 0, count);
            Ptr(data, 8, array);
            Int(data, 0x10, count);
            Int(data, 0x18, count);
            data[0x20] = depth;
            blocks[array] = new byte[16 * count];
        }
        void Item(ulong pointer, int id, int spell, int reuse, int group, bool preferred = false)
        {
            var instance = blocks[pointer] = new byte[0x140];
            Ptr(instance, 0, image + 0x91dac0);
            Int(instance, 0x38, id);
            Ptr(instance, 0x118, preferred ? 0xdead0000 : pointer + def);
            if (preferred) Ptr(instance, 0x48, pointer + def);
            var data = blocks[pointer + def] = new byte[0x640];
            Encoding.ASCII.GetBytes("Item " + id).CopyTo(data, 0);
            Int(data, 0xb8, id);
            Int(data, 0xc4, 550);
            Int(data, 0x220, spell);
            Int(data, 0x234, reuse);
            Int(data, 0x238, group);
        }
        Container(profile + 0x20, slots, 36, 0);
        Ptr(blocks[slots], 0, worn);
        Ptr(blocks[slots], 22 * 16, inert);
        Ptr(blocks[slots], 23 * 16, copy);
        Ptr(blocks[slots], 34 * 16, pack);
        Ptr(blocks[slots], 35 * 16, 0xdead0000);
        Item(worn, 10, 50, 90, 4, preferred: true);
        Item(inert, 20, -1, 0, 0);
        Item(copy, 10, 50, 90, 4);
        Item(pack, 30, 0, 0, 0);
        blocks[pack + def][0xe9] = 1;
        Container(pack + 0xd8, bagSlots, 64, 1);
        Ptr(blocks[bagSlots], 63 * 16, loose);
        Item(loose, 40, 60, 120, -1);

        byte[] Read(ulong address, int count) => blocks[address][..count];
        ClickyItem[] Decode() => ClickyInventory.Decode(Read, image, profile, layout, ItemDefinitionLayout.Live);
        static void Check(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Item action lookup assertion failed.");
        }
        static void Reject(Action action)
        {
            try { action(); } catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Accepted an invalid item action snapshot.");
        }
        Check(Decode() is [var equipped, var inBag] && equipped == new ClickyItem(10, "Item 10", 550, 50, 90, 4)
            && inBag == new ClickyItem(40, "Item 40", 550, 60, 120, -1));
        Int(blocks[copy], 0x104, 12345);
        Check(Decode() is [{ Id: 10, LastCastTime: 0 }, { Id: 10, LastCastTime: 12345 }, { Id: 40 }]);
        ClickyItem[] WithRing() => ClickyInventory.Decode(Read, image, profile, layout, ItemDefinitionLayout.Live, pc);
        blocks[ring] = new byte[0x28];
        Check(WithRing().SequenceEqual(Decode()));
        Container(ring, ringSlots, 500, 0);
        Int(blocks[ring], 4, 37);
        Ptr(blocks[ringSlots], 499 * 16, chest);
        Item(chest, 70886, 6394, 300, 7);
        Int(blocks[chest], 0x104, 1798059999);
        Check(WithRing() is [.., var ringItem] &&
            ringItem == new ClickyItem(70886, "Item 70886", 550, 6394, 300, 7, 1798059999));
        Int(blocks[ring], 4, 36);
        Reject(() => WithRing());
        Int(blocks[ring], 4, 37);
        Int(blocks[chest + def], 0xc4, -1);
        Reject(() => WithRing());
        Int(blocks[chest + def], 0xc4, 550);
        Int(blocks[ring], 0x18, 513);
        Reject(() => WithRing());
        Int(blocks[ring], 0x18, 500);
        Int(blocks[ring], 0, 501);
        Reject(() => WithRing());
        Int(blocks[copy + def], 0x238, 5);
        Check(Decode() is [{ Id: 40 }]);
        Int(blocks[loose + def], 0xb8, 41);
        Reject(() => Decode());
        Int(blocks[loose + def], 0xb8, 40);
        int reads = 0;
        byte[] Moving(ulong address, int count)
        {
            var result = Read(address, count);
            if (address == bagSlots && ++reads == 2) Ptr(result, 63 * 16, 0);
            return result;
        }
        Reject(() => ClickyInventory.Decode(Moving, image, profile, layout, ItemDefinitionLayout.Live));
        Ptr(blocks[bagSlots], 63 * 16, worn);
        Reject(() => Decode());
        Ptr(blocks[bagSlots], 63 * 16, loose);
        Ptr(blocks[worn], 0, image + 0x1234);
        Reject(() => Decode());
        Ptr(blocks[worn], 0, image + 0x91dac0);
        Check(Decode() is [{ Id: 40 }]);
        Int(blocks[pack + 0xd8], 0, 65);
        Reject(() => Decode());
    }
}
