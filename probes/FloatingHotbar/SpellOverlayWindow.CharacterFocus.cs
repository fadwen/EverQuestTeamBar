using W = System.Windows;
using M = System.Windows.Media;
using D = System.Drawing;
using I = System.Windows.Input;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private DetectedClient? characterFocusClient;
    private DateTimeOffset characterFocusObservedAt;
    private Func<SpellOverlayDefinition, DetectedClient, Task<string?>>? focusCharacter;
    private bool characterFocusBusy, characterFocusHovered;
    private string? characterFocusError;
    private string characterBadgeClassName = "Class unavailable";
    private (string Accent, bool Highlighted)? characterBadgePaint;
    private sealed record CharacterFocusDefinition(string Id, string Character, string? PersonaClass, bool Enabled, bool Locked, int Width, double Scale);
    private sealed record CharacterFocusPress(DetectedClient Client, CharacterFocusDefinition Definition, W.Rect Bounds, nint Foreground);
    private CharacterFocusPress? characterFocusPress;
    private CharacterFocusBadgeWindow? characterFocusWindow;
    private bool arrangingCharacterFocusWindow;
    internal W.Window? CharacterFocusInputWindow => characterFocusWindow;
    internal Func<DateTimeOffset> CharacterFocusClock = () => DateTimeOffset.UtcNow;
    internal Func<nint> CharacterFocusForeground = Native.GetForegroundWindow;

    internal Func<SpellOverlayDefinition, DetectedClient, Task<string?>>? FocusCharacter
    {
        get => focusCharacter;
        set { if (focusCharacter == value) return; CancelCharacterFocus(); focusCharacter = value; UpdateInputMode(); }
    }

    private static CharacterFocusDefinition FocusDefinition(SpellOverlayDefinition definition) =>
        new(definition.Id, definition.Character, definition.PersonaLabel, definition.Enabled, definition.Locked, definition.Width, definition.Scale);

    private bool CharacterFocusFresh => CharacterFocusClock() - characterFocusObservedAt is var age && age >= TimeSpan.Zero && age < TimeSpan.FromSeconds(2);
    private bool CharacterFocusSurface => IsVisible && !editingButtons && !CanEdit && edit is null && !characterFocusBusy && focusCharacter is not null
        && characterFocusClient is { } client && currentDefinition is { Enabled: true, Locked: true } definition
        && string.Equals(definition.Character, client.Character.Name, StringComparison.OrdinalIgnoreCase)
        && definition.MatchesPersona(client.Character.Class) && CharacterFocusFresh;

    internal void SetCharacterFocusClient(DetectedClient? client, TargetCapture? capture)
    {
        DetectedClient? next = null;
        if (client is not null && capture is not null && !client.UserAssigned && client.ClientChannel == "Live" && capture.ClientChannel == "Live"
            && client.Character.ClassId >= 1 && client.Character.ClassId <= Identity.Classes.Length
            && string.Equals(client.BuildSha256, capture.BuildSha256, StringComparison.OrdinalIgnoreCase)
            && client.ProcessId > 0 && client.StartedUtcTicks > 0 && client.Window != 0
            && client.ProcessId == capture.ProcessId && client.StartedUtcTicks == capture.ProcessStartedUtcTicks
            && string.Equals(client.Character.Name, capture.CharacterName, StringComparison.OrdinalIgnoreCase))
        {
            int index = Array.FindIndex(Identity.Classes, name => name.Equals(capture.CharacterClass, StringComparison.OrdinalIgnoreCase));
            // A persona can change in the same process before discovery refreshes.
            // The current verified capture supplies the class for the focus request.
            if (index >= 0) next = client with { Character = client.Character with { ClassId = index + 1 } };
        }
        if (characterFocusClient != next)
        {
            CancelCharacterFocus(); characterFocusError = null;
        }
        characterFocusClient = next;
        characterFocusObservedAt = next is null ? default : capture!.ObservedAtUtc;
        if (!CharacterFocusSurface) CancelCharacterFocus();
        UpdateInputMode();
    }

    private void InitializeCharacterFocus()
    {
        classBadge.MouseEnter += (_, _) => SetCharacterFocusHover(true);
        classBadge.MouseLeave += (_, _) => SetCharacterFocusHover(false);
        LocationChanged += (_, _) => { CancelCharacterFocus(); RefreshCharacterFocusRegion(); };
        SizeChanged += (_, _) => { CancelCharacterFocus(); RefreshCharacterFocusRegion(); };
        LayoutUpdated += (_, _) => RefreshCharacterFocusRegion();
    }

    private void SetCharacterFocusHover(bool hovering)
    {
        characterFocusHovered = hovering;
        if (hovering) UpdateCharacterFocusAppearance(); else CancelCharacterFocus();
    }

    private W.Rect CharacterFocusBounds()
    {
        if (!IsVisible || W.PresentationSource.FromVisual(classBadge) is null || classBadge.ActualWidth <= 0 || classBadge.ActualHeight <= 0) return W.Rect.Empty;
        var top = classBadge.PointToScreen(new(0, 0));
        var bottom = classBadge.PointToScreen(new(classBadge.ActualWidth, classBadge.ActualHeight));
        return new(top, bottom);
    }

    private bool CharacterFocusHit(D.Point screen) => CharacterFocusSurface && CharacterFocusBounds().Contains(new W.Point(screen.X, screen.Y));
    private D.Rectangle CharacterFocusRegion()
    {
        var bounds = CharacterFocusBounds();
        return !CharacterFocusSurface || bounds.IsEmpty ? D.Rectangle.Empty
            : D.Rectangle.FromLTRB((int)Math.Ceiling(bounds.Left), (int)Math.Ceiling(bounds.Top), (int)Math.Floor(bounds.Right), (int)Math.Floor(bounds.Bottom));
    }

    private void RefreshCharacterFocusRegion()
    {
        if (characterFocusPress is { } pressed && (!CharacterFocusSurface || CharacterFocusBounds() != pressed.Bounds
            || currentDefinition is null || FocusDefinition(currentDefinition) != pressed.Definition)) CancelCharacterFocus();
        if (arrangingCharacterFocusWindow) return;
        arrangingCharacterFocusWindow = true;
        try
        {
            var bounds = CharacterFocusRegion();
            if (!CharacterFocusSurface || bounds.Width <= 0 || bounds.Height <= 0)
            {
                characterFocusWindow?.HideWhenIdle(); return;
            }
            if (characterFocusWindow is null)
            {
                var input = new CharacterFocusBadgeWindow(this, NativeCharacterFocusMouse, SetCharacterFocusHover);
                characterFocusWindow = input;
                input.Closed += (_, _) => { if (ReferenceEquals(characterFocusWindow, input)) characterFocusWindow = null; };
            }
            characterFocusWindow.SetHint(classBadge.ToolTip?.ToString() ?? characterBadgeClassName,
                "Bring " + currentDefinition!.Character + " to front");
            characterFocusWindow.Place(bounds);
        }
        finally { arrangingCharacterFocusWindow = false; }
    }

    private void CloseCharacterFocusWindow()
    {
        var input = characterFocusWindow; characterFocusWindow = null; input?.Close();
    }

    private bool CharacterFocusInputHealthy => characterFocusWindow is { IsVisible: true, InputHealthy: true };

    private void CancelCharacterFocus()
    {
        characterFocusPress = null;
        UpdateCharacterFocusAppearance();
    }

    private void UpdateCharacterFocusAppearance()
    {
        bool available = CharacterFocusSurface;
        bool highlighted = available && (characterFocusHovered || characterFocusPress is not null);
        if (characterBadgePaint != (theme.Accent, highlighted))
        {
            characterBadgePaint = (theme.Accent, highlighted);
            var accent = (M.Color)M.ColorConverter.ConvertFromString(theme.Accent);
            classBadge.Background = new M.SolidColorBrush(M.Color.FromArgb(highlighted ? (byte)55 : (byte)28, accent.R, accent.G, accent.B));
            classBadge.BorderBrush = new M.SolidColorBrush(M.Color.FromArgb(highlighted ? (byte)210 : (byte)120, accent.R, accent.G, accent.B));
        }
        classBadge.Opacity = characterFocusPress is null ? 1 : .7;
        classBadge.Cursor = available ? I.Cursors.Hand : CanEdit ? I.Cursors.SizeAll : I.Cursors.Arrow;
        string className = characterBadgeClassName;
        string? detail = characterFocusError ?? (available ? "Bring " + currentDefinition!.Character + " to front" : null);
        // Disconnected columns are click-through. Their independent focus
        // badge can still expose the full reason when the footer is hidden.
        if (available && HasClickMappings && sendClick != null && !clickConnected)
            detail += "\n" + ClickRegistrationStatus.Message;
        classBadge.ToolTip = className + (detail is null ? "" : "\n" + detail);
        W.Automation.AutomationProperties.SetHelpText(classBadge, detail ?? className);
        characterFocusWindow?.SetHint(classBadge.ToolTip.ToString()!, detail ?? className);
    }

    private async void NativeCharacterFocusMouse(int message, D.Point screen) => await RouteCharacterFocusMouse(message, screen);

    // Only the native badge input surface enters this path. Spell hooks never
    // request focus, and focus never changes target, sender or repeat state.
    private async Task<bool> RouteCharacterFocusMouse(int message, D.Point screen)
    {
        bool hit = CharacterFocusHit(screen);
        bool owned = characterFocusPress is not null;
        if (message == 0x200)
        {
            if (owned && (!hit || CharacterFocusBounds() != characterFocusPress!.Bounds)) CancelCharacterFocus();
            return owned;
        }
        if (message is not (0x201 or 0x202)) return false;
        if (message == 0x201)
        {
            CancelCharacterFocus();
            if (!hit) return false;
            CancelSpellClick();
            if (!CharacterFocusInputHealthy || currentDefinition is null || characterFocusClient is null) return true;
            characterFocusError = null;
            characterFocusPress = new(characterFocusClient, FocusDefinition(currentDefinition), CharacterFocusBounds(), CharacterFocusForeground());
            UpdateCharacterFocusAppearance();
            return true;
        }
        var pressed = characterFocusPress;
        CancelCharacterFocus();
        if (pressed is null) return hit;
        if (!hit || !CharacterFocusInputHealthy || currentDefinition is not { } definition || focusCharacter is not { } focus
            || pressed.Client != characterFocusClient || pressed.Definition != FocusDefinition(definition)
            || pressed.Bounds != CharacterFocusBounds() || pressed.Foreground != CharacterFocusForeground()) return true;
        characterFocusBusy = true;
        UpdateCharacterFocusAppearance();
        RefreshCharacterFocusRegion();
        string? result;
        try { result = await focus(definition, pressed.Client); }
        catch (Exception error) { result = error.Message; }
        characterFocusBusy = false;
        if (pressed.Client == characterFocusClient && currentDefinition is not null && pressed.Definition == FocusDefinition(currentDefinition))
            characterFocusError = result;
        if (IsVisible) UpdateInputMode(); else UpdateCharacterFocusAppearance();
        return true;
    }
}
