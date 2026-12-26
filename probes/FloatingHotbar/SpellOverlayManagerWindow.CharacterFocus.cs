namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<DetectedClient, DetectedClient> VerifyCharacterFocusClient = expected =>
        ClientSessions.Verify(expected, MemoryFeature.SpellBarData);
    internal Func<nint, int, bool> ActivateCharacterFocusWindow = GameViewWindows.FocusForPreviewClick;
    internal Func<nint> ReadCharacterFocusForeground = Native.GetForegroundWindow;
    internal Func<long> CharacterFocusClock = () => Environment.TickCount64;
    private int characterFocusRequest;

    private string? CharacterFocusUnavailable(SpellOverlayDefinition original, DetectedClient expected)
    {
        if (closed || exiting || review || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return "Character switching is unavailable while spell-bar reading is off or this overlay is closing.";
        var active = applied.Where(definition => definition.Id == original.Id).Take(2).ToArray();
        if (active.Length != 1 || !active[0].Enabled
            || !string.Equals(active[0].Character, original.Character, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(active[0].PersonaLabel, original.PersonaLabel, StringComparison.OrdinalIgnoreCase))
            return "This spell bar changed. Click its current class badge again.";
        if (expected.UserAssigned)
            return "Character switching needs a verified character reading; a manually assigned window is not enough.";
        if (expected.ProcessId <= 0 || expected.StartedUtcTicks <= 0 || expected.Window == 0
            || expected.ClientChannel != "Live" || expected.Character.ClassId < 1 || expected.Character.ClassId > Identity.Classes.Length
            || !string.Equals(expected.Character.Name, active[0].Character, StringComparison.OrdinalIgnoreCase)
            || !active[0].MatchesPersona(expected.Character.Class))
            return "The character or persona no longer matches this spell bar. Wait for its next reading.";
        var matches = detected.Where(client => string.Equals(client.Character.Name, active[0].Character,
            StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        if (matches.Length != 1)
            return matches.Length == 0 ? "This character is not currently loaded." : "More than one game window matches this character.";
        // Target polling can observe a persona before the slower discovery
        // roster. Keep its session identity, then verify the current class below.
        if (!Identity.SameCharacterSession(matches[0], expected))
            return "The character's game session changed. Wait for its next reading.";
        return null;
    }

    private async Task<string?> FocusCharacterWindow(SpellOverlayDefinition original, DetectedClient expected)
    {
        int request = ++characterFocusRequest, version = generation;
        if (CharacterFocusUnavailable(original, expected) is { } unavailable) return unavailable;
        try
        {
            long requestedAt = CharacterFocusClock();
            nint originalForeground = ReadCharacterFocusForeground();
            // Identity verification may read the client; keep that work off the
            // dispatcher. Activation stays on the UI continuation of this click.
            var verify = VerifyCharacterFocusClient;
            var currentClient = await Task.Run(() => verify(expected));
            if (request != characterFocusRequest || version != generation)
                return "Character switching was cancelled because the overlay or a newer selection changed.";
            if (CharacterFocusUnavailable(original, expected) is { } changed) return changed;
            long elapsed = CharacterFocusClock() - requestedAt;
            if (elapsed < 0 || elapsed >= 2000)
                return "Character switching took too long to verify. Click the class badge again.";
            if (ReadCharacterFocusForeground() != originalForeground)
                return "Character switching was cancelled because another window became active.";
            if (!Identity.Same(expected, currentClient) || expected.UserAssigned != currentClient.UserAssigned)
                return "The character's game session or persona changed. Wait for its next reading.";
            if (!ActivateCharacterFocusWindow((nint)currentClient.Window, currentClient.ProcessId))
                return "Windows could not activate this character. Restore its game window and close any open dialog, then try again.";
            AppInputSession.Current?.NoteCharacterSelection((nint)currentClient.Window, currentClient.ProcessId);
            return null;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException
            or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            return "Could not switch to this character: " + error.Message;
        }
    }
}
