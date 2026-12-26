using System.Text;

namespace TeamBar;

internal enum ShortcutFocus { Blocked, Game, Chat, Loading }

// Read-only evidence for the reviewed Live image. A future image is rejected
// until its chat focus, edit storage and rectangle code have been revalidated.
// This does not grant arbitrary pointer reads or remote execution to the caller.
internal sealed class EqUiChatReader : IDisposable
{
    internal const string SupportedHash = "ff93933b39a37643d39c8a4f79a01c87298591456586b12fba8e30947ec1cd43";
    private readonly IdentityResolver.Session session;
    private readonly DetectedClient expected;
    private readonly (uint Rva, byte[] Bytes)[] evidence;
    private const uint ChatManagerRoot = 0xf60e10, WindowManagerRoot = 0xf75910,
        ChatVtable = 0xa132e8, EditVtable = 0xb0a900;
    internal sealed record Snapshot(DetectedClient Client, ulong Focus, bool OtherTextInputFocused,
        bool HasDraft, EqUiLayoutCommand.ChatInput Input)
    {
        internal bool ChatFocused { get; init; }
    }

    internal EqUiChatReader(DetectedClient client) : this(client, toggleOnly: false) { }

    private EqUiChatReader(DetectedClient client, bool toggleOnly)
    {
        expected = client;
        session = toggleOnly ? IdentityResolver.Session.ForWindowFocus(client.ProcessId, client.StartedUtcTicks)
            : new(client.ProcessId, client.StartedUtcTicks, MemoryFeature.ScreenDetection);
        try
        {
            if (session.Resolved.Hash != SupportedHash)
                throw new InvalidDataException("Chat focus has not been validated for this EQ build.");
            // CW_ChatInput constructor/member, chat-window array iteration,
            // edit construction/text storage, focus setter and cached clipping.
            evidence = new (uint, int)[] { (0x3ce780, 0x9e), (0x3ce840, 0x1b1), (0x3ceaba, 0x12),
                (0x617a63, 0x76), (0x5daa10, 0x48), (0x5e0de0, 0x81), (0x5d6f00, 0x141),
                (0x5d550, 0x25), (0x6193a0, 0x40), (0x5dd47b, 0x92),
                (0x5dd740, 0xd5), (0x5dea84, 0x2a), (0x5dec08, 0x32) }
                .Select(item => (item.Item1, session.Resolved.FileBytes(item.Item1, item.Item2))).ToArray();
            VerifyCode();
        }
        catch { session.Dispose(); throw; }
    }

    private void VerifyCode()
    {
        session.Verify();
        if (session.Memory.U64(session.Memory.Base + 0xda46a8) != session.Memory.Base + WindowManagerRoot)
            throw new InvalidDataException("The running EQ window-manager reference changed.");
        foreach (var item in evidence)
            if (!session.Memory.Read(session.Memory.Base + item.Rva, item.Bytes.Length).AsSpan().SequenceEqual(item.Bytes))
                throw new InvalidDataException("The running chat-control code differs from the reviewed EQ image.");
        // Both vtables must still refer to the reviewed functions after ASLR.
        foreach (uint table in new[] { ChatVtable, EditVtable })
        {
            var disk = session.Resolved.FileBytes(table, 0x300);
            var live = session.Memory.Read(session.Memory.Base + table, disk.Length);
            for (int offset = 0; offset < disk.Length; offset += 8)
            {
                ulong entry = BitConverter.ToUInt64(disk, offset);
                if (entry < 0x140000000 || entry - 0x140000000 >= session.Resolved.ImageSize
                    || BitConverter.ToUInt64(live, offset) != session.Memory.Base + entry - 0x140000000)
                    throw new InvalidDataException("The running chat-control type differs from the reviewed EQ image.");
            }
        }
    }

    internal bool IsHovered(ulong input, int clientX, int clientY)
    {
        VerifyCode();
        var memory = session.Memory;
        ulong windows = Pointer(memory.U64(memory.Base + WindowManagerRoot));
        byte[] fields = memory.Read(windows + 0xa0, 0x50);
        // The native mouse dispatcher records its exact hit-test result at b0
        // and the client mouse point at e4/e8. Native WindowFromPoint alone
        // cannot detect a merchant/dialog covering the chat inside EQ.
        bool hovered = MatchesHover(fields, input, clientX, clientY);
        return hovered && memory.U64(memory.Base + WindowManagerRoot) == windows
            && memory.Read(windows + 0xa0, fields.Length).AsSpan().SequenceEqual(fields);
    }

    internal static bool MatchesHover(byte[] fields, ulong input, int clientX, int clientY) => fields.Length == 0x50
        && input != 0 && BitConverter.ToUInt64(fields) == 0 && BitConverter.ToUInt64(fields, 0x10) == input
        && BitConverter.ToInt32(fields, 0x44) == clientX && BitConverter.ToInt32(fields, 0x48) == clientY;

    // Check only the focused control. Keyboard shortcuts never need to read a chat draft.
    internal static ShortcutFocus ReadShortcutFocus(DetectedClient client, bool toggleOnly = false)
    {
        using var reader = new EqUiChatReader(client, toggleOnly);
        var memory = reader.session.Memory;
        ulong root = memory.U64(memory.Base + WindowManagerRoot);
        if (toggleOnly && root == 0)
        {
            // No text control can be active when the window manager is absent.
            // Require a stable loading state, never a generic focus-read failure.
            reader.session.Verify();
            return memory.U64(memory.Base + WindowManagerRoot) == 0 ? ShortcutFocus.Loading : ShortcutFocus.Blocked;
        }
        ulong windows = Pointer(root);
        ulong focus = memory.U64(windows + 0x98);
        var result = ShortcutFocus.Game;
        if (focus != 0 && memory.U64(Pointer(focus)) == memory.Base + EditVtable)
        {
            // Verify both directions of the chat-window/input relationship.
            // Other edit boxes (search, quantity, etc.) never opt into sharing.
            ulong chat = Pointer(memory.U64(focus + 0x140));
            result = memory.U64(chat) == memory.Base + ChatVtable && memory.U64(chat + 0x2d8) == focus
                && reader.Visible(focus)
                ? ShortcutFocus.Chat : ShortcutFocus.Blocked;
        }
        if (memory.U64(memory.Base + WindowManagerRoot) != windows || memory.U64(windows + 0x98) != focus)
            throw new InvalidDataException("EQ text focus changed.");
        reader.session.Verify();
        return result;
    }

    internal Snapshot Read(ulong? selected)
    {
        VerifyCode();
        var memory = session.Memory;
        var identity = Identity.Read(memory, session.Layout, "Live", session.Resolved.Hash) with { ExecutablePath = memory.Path };
        if (!Identity.Same(expected, identity) || identity.UserAssigned)
            throw new InvalidDataException("The selected character or persona changed.");
        ulong manager = Pointer(memory.U64(memory.Base + ChatManagerRoot));
        ulong windows = Pointer(memory.U64(memory.Base + WindowManagerRoot));
        ulong focus = memory.U64(windows + 0x98);
        int count = memory.I32(manager + 0x224);
        if (count is < 1 or > 32) throw new InvalidDataException("EQ chat windows are not ready.");
        var inputs = new List<EqUiLayoutCommand.ChatInput>();
        var knownInputs = new HashSet<ulong>();
        bool hasDraft = false;
        byte[] slots = memory.Read(manager + 0x120, count * 8);
        for (int index = 0; index < count; index++)
        {
            ulong chat = BitConverter.ToUInt64(slots, index * 8);
            if (chat == 0) continue;
            Pointer(chat);
            if (memory.U64(chat) != memory.Base + ChatVtable)
                throw new InvalidDataException("An unrecognized chat window is open.");
            ulong edit = Pointer(memory.U64(chat + 0x2d8));
            if (memory.U64(edit) != memory.Base + EditVtable || memory.U64(edit + 0x140) != chat || !knownInputs.Add(edit))
                throw new InvalidDataException("A chat input changed or has an unsupported type.");
            string text = ReadText(memory.Read, memory.U64(edit + 0x280));
            if (text.Length != 0) hasDraft = true;
            // A hidden, disabled or invalidated clipping rectangle is never a
            // click target. Text is still checked so a hidden draft is preserved.
            if (!Visible(edit) || !Visible(chat) || memory.Read(edit + 0x1c6, 1)[0] != 0
                || memory.Read(edit + 0x3d3, 1)[0] != 1) continue;
            var rect = memory.Read(edit + 0x180, 16);
            int left = BitConverter.ToInt32(rect), top = BitConverter.ToInt32(rect, 4),
                right = BitConverter.ToInt32(rect, 8), bottom = BitConverter.ToInt32(rect, 12);
            if (left < 0 || top < 0 || right > 32768 || bottom > 32768 || right - left < 12 || bottom - top < 6) continue;
            if (memory.Read(edit + 0x1c6, 1)[0] != 0 || !memory.Read(edit + 0x180, 16).AsSpan().SequenceEqual(rect)
                || memory.U64(chat + 0x2d8) != edit || ReadText(memory.Read, memory.U64(edit + 0x280)) != text)
                throw new InvalidDataException("The chat input moved or changed during reading.");
            inputs.Add(new(edit, left, top, right, bottom, text));
        }
        var input = selected is { } wanted ? inputs.SingleOrDefault(i => i.Address == wanted)
            : inputs.FirstOrDefault(i => i.Address == focus) ?? inputs.FirstOrDefault();
        if (input is null) throw new InvalidDataException("No visible, stable EQ chat input is available. Restore the game window and an empty chat input, then try again.");
        bool otherEdit = focus != 0 && !knownInputs.Contains(focus) && memory.U64(Pointer(focus)) == memory.Base + EditVtable;
        if (memory.U64(memory.Base + ChatManagerRoot) != manager || memory.U64(memory.Base + WindowManagerRoot) != windows
            || memory.U64(windows + 0x98) != focus || memory.I32(manager + 0x224) != count
            || !memory.Read(manager + 0x120, slots.Length).AsSpan().SequenceEqual(slots))
            throw new InvalidDataException("EQ chat focus changed during reading.");
        session.Verify();
        if (!Identity.Same(identity, Identity.Read(memory, session.Layout, "Live", session.Resolved.Hash)))
            throw new InvalidDataException("The selected character changed during chat reading.");
        return new(identity, focus, otherEdit, hasDraft, input) { ChatFocused = knownInputs.Contains(focus) };
    }

    private bool Visible(ulong window)
    {
        var memory = session.Memory;
        var seen = new HashSet<ulong>();
        for (int depth = 0; window != 0 && depth < 12; depth++)
        {
            Pointer(window);
            if (!seen.Add(window) || memory.Read(window + 0x24c, 1)[0] != 1) return false;
            window = memory.U64(window + 0x140);
        }
        return window == 0;
    }

    internal DetectedClient VerifyClient()
    {
        VerifyCode();
        var identity = Identity.Read(session.Memory, session.Layout, "Live", session.Resolved.Hash)
            with { ExecutablePath = session.Memory.Path };
        if (!Identity.Same(expected, identity) || identity.UserAssigned)
            throw new InvalidDataException("The selected character or persona changed.");
        session.Verify();
        return identity;
    }

    internal static string ReadText(Func<ulong, int, byte[]> read, ulong address)
    {
        if (address == 0) return "";
        Pointer(address);
        byte[] header = read(address, 24);
        int capacity = BitConverter.ToInt32(header, 4), length = BitConverter.ToInt32(header, 8), encoding = BitConverter.ToInt32(header, 12);
        if (encoding is < 0 or > 1 || length is < 0 or > 512 || capacity is < 1 or > 65536)
            throw new InvalidDataException("EQ chat text has an unsupported representation.");
        int stride = encoding == 1 ? 2 : 1, bytes = checked((length + 1) * stride);
        if (capacity < bytes) throw new InvalidDataException("EQ chat text storage is incomplete.");
        byte[] content = read(address + 24, bytes);
        if (content[^1] != 0 || stride == 2 && content[^2] != 0 || !read(address, 24).AsSpan().SequenceEqual(header))
            throw new InvalidDataException("EQ chat text changed during reading.");
        // Preserve every non-ASCII draft as nonempty; never normalize it into a
        // generated command or display the player's private draft in an error.
        return (stride == 2 ? Encoding.Unicode : Encoding.Latin1).GetString(content, 0, length * stride);
    }

    private static ulong Pointer(ulong value) => MemoryReader.Pointer(value) && (value & 7) == 0
        ? value : throw new InvalidDataException("EQ chat controls are unavailable or changing.");
    public void Dispose() => session.Dispose();
}
