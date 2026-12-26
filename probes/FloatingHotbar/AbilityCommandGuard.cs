namespace TeamBar;

// Automatic item, AA and group commands use this guard. The player's own Type text
// steps can intentionally type in an open chat and retain their Enter option.
internal sealed class AbilityCommandGuard(DetectedClient client, TypeTextStep command)
{
    internal enum Result { Allow, Wait, Busy, Changed, Unavailable }
    private ulong? edit;
    private long lastKey;
    internal int EnterIndex => command.Text.Length + 1;
    internal static string Message(Result result) => result switch
    {
        Result.Busy => "Command skipped · close EQ chat and other text fields, and clear any unsent draft.",
        Result.Unavailable => "Command skipped · could not verify EQ chat. Check Screen Detection and Spell Bar Data.",
        _ => "Command cancelled · check the character’s chat for unfinished text before trying again."
    };

    internal Result Check(int index, long now)
    {
        if (!GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection) || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return Result.Unavailable;
        try
        {
            using var reader = new EqUiChatReader(client);
            return Observe(reader.Read(index == 1 ? null : edit), index, now);
        }
        catch (Exception e) when (GroupCommandRunner.ReadFailure(e))
        {
            return index == 1 ? Result.Unavailable : Result.Changed;
        }
    }

    // EQ can acknowledge a released key one frame before updating the edit.
    // Wait only for the preceding character. Never resend it, clear a draft,
    // or submit a partial command. Do not retain or log a player's chat text.
    internal Result Observe(EqUiChatReader.Snapshot snapshot, int index, long now)
    {
        if (index < 1 || index > EnterIndex || !Identity.Same(client, snapshot.Client)) return Result.Changed;
        if (index == 1)
        {
            edit = null;
            if (snapshot.OtherTextInputFocused || snapshot.ChatFocused || snapshot.Focus == snapshot.Input.Address ||
                snapshot.HasDraft || snapshot.Input.Text.Length != 0) return Result.Busy;
            lastKey = now;
            return Result.Allow;
        }
        if (snapshot.OtherTextInputFocused || now - lastKey > 1800) return Result.Changed;
        bool focused = snapshot.Input.Address != 0 && snapshot.Focus == snapshot.Input.Address;
        if (!focused)
            return index == 2 && !snapshot.HasDraft && !snapshot.ChatFocused && now - lastKey < 750
                ? Result.Wait : Result.Changed;
        edit ??= snapshot.Input.Address;
        if (snapshot.Input.Address != edit) return Result.Changed;
        ReadOnlySpan<char> text = snapshot.Input.Text;
        if (!text.SequenceEqual(command.Text.AsSpan(0, index - 1)))
            return now - lastKey < 750 && text.SequenceEqual(command.Text.AsSpan(0, index - 2)) ? Result.Wait : Result.Changed;
        lastKey = now;
        return Result.Allow;
    }
}
