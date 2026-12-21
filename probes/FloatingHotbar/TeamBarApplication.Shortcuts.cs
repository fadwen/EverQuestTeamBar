using C = System.Windows.Controls;
using I = System.Windows.Input;
using W = System.Windows;

namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private KeyboardShortcutListener? shortcutListener;
    private bool keyboardShortcutsEnabled = true, buttonShortcutsEnabled = true;

    internal void SetKeyboardBindings(ShortcutBinding[] bindings, KeySharing sharing)
    {
        shortcutGeneration++;
        keySharing = sharing;
        RefreshSharingIndicator();
        groupKeys = bindings.Where(b => GroupCommand.IsOverride(b.Action)).ToArray();
        bindings = PassThroughSettings.Triggers(bindings).Where(b => !GroupCommand.IsOverride(b.Action) && !KeyboardShortcuts.IsForward(b.Action)).Concat(sharing.Bindings()).ToArray();
        if (shortcutListener is null && bindings.Length == 0) return;
        shortcutListener ??= new(application.Dispatcher, CanUseShortcut, RunShortcut, CheckShortcutFocus,
            (binding, focus) => keySharing.AllowsShortcut(binding, focus), ForwardEdge, StopSharedKeys, PulseSharedKeys, ReleaseSharedModifiers);
        shortcutListener.Configure(bindings);
    }

    internal static bool MatchesToggleWindow(DetectedClient expected, GameSession actual) =>
        expected.ClientChannel == "Live" && !expected.UserAssigned && actual.Installation?.Channel == "Live" &&
        actual.ProcessId == expected.ProcessId && actual.StartedUtcTicks == expected.StartedUtcTicks && actual.Window == expected.Window;

    private static nint ShortcutWindow(ShortcutBinding binding, nint foreground, AppInputSession? session) =>
        GroupCommand.FromTrigger(binding.Action) != null || session != null && binding.Action.StartsWith(session.ShortcutProfilePrefix, StringComparison.Ordinal)
            ? (nint)GameViewWindows.InputRoot(foreground.ToInt64()) : foreground;

    private Task<ShortcutFocus> CheckShortcutFocus(ShortcutBinding binding, nint foreground)
    {
        if (GetWindowThreadProcessId(foreground, out uint owner) == 0) return Task.FromResult(ShortcutFocus.Blocked);
        // Team Bar text boxes and recorders are already handled by CanUseShortcut.
        if (owner == Environment.ProcessId) return Task.FromResult(ShortcutFocus.Game);
        var session = AppInputSession.Current;
        var window = ShortcutWindow(binding, foreground, session);
        var client = session?.ShortcutClients.FirstOrDefault(c => c.Window == window.ToInt64() && c.ProcessId == owner);
        bool toggle = KeyboardShortcuts.IsSharingToggle(binding.Action);
        if (toggle) client ??= AppInputSession.LoadingToggleWindow(foreground, owner);
        if (client == null) return Task.FromResult(ShortcutFocus.Blocked);
        bool localToggle = toggle && !client.UserAssigned;
        return Task.Run(() =>
        {
            try
            {
                if (Native.GetForegroundWindow() != foreground) return ShortcutFocus.Blocked;
                // Check window and process ownership off the low-level keyboard hook.
                // A local switch survives a sender rebuild for the same EQ instance.
                if (localToggle && !MatchesToggleWindow(client, ClientSessions.ReadWindow(client.ProcessId)))
                    return ShortcutFocus.Blocked;
                var focus = EqUiChatReader.ReadShortcutFocus(client, localToggle);
                return (localToggle || AppInputSession.Current == session) && Native.GetForegroundWindow() == foreground &&
                    GetWindowThreadProcessId(foreground, out uint currentOwner) != 0 && currentOwner == owner
                    ? focus : ShortcutFocus.Blocked;
            }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
            {
                application.Dispatcher.BeginInvoke(() => ReportKey("EQ shortcuts paused · " + error.Message));
                return ShortcutFocus.Blocked;
            }
        });
    }

    private bool CanUseShortcut(ShortcutBinding binding, nint foreground)
    {
        if (disposed || exiting || EqUiInputPause.Active || foreground == 0 ||
            GetWindowThreadProcessId(foreground, out uint owner) == 0) return false;
        var session = AppInputSession.Current;
        bool teamBarActive = owner == Environment.ProcessId;
        if (!teamBarActive && session?.OwnsShortcutWindow(ShortcutWindow(binding, foreground, session), owner) != true &&
            !(KeyboardShortcuts.IsSharingToggle(binding.Action) && AppInputSession.LoadingToggleWindow(foreground, owner) != null))
            return false;
        if (teamBarActive && (setups.Values.Any(w => w.IsRecordingKeyboardShortcut) ||
            SpellOverlayManagerWindow.CurrentManager?.RecordingStandaloneSpellKey == true ||
            I.Keyboard.FocusedElement is C.Primitives.TextBoxBase or C.PasswordBox or C.ComboBox ||
            application.Windows.OfType<OverlayButtonEditor>().Any(w => w.IsActive))) return false;
        if (binding.Action == KeyboardShortcuts.Master) return true;
        if (!keyboardShortcutsEnabled) return false;
        if (binding.Action is KeyboardShortcuts.Buttons or KeyboardShortcuts.Sharing or KeyboardShortcuts.MouseSharing) return true;
        if (KeyboardShortcuts.IsSwitch(binding.Action)) return session is { Ready: true };
        if (KeyboardShortcuts.IsForward(binding.Action))
            return !teamBarActive && keySharing.Enabled && session is { SharingReady: true };
        if (binding.Action == KeyboardShortcuts.Overlays) return GameDataAccess.IsEnabled(MemoryFeature.SpellBarData);
        if (GroupCommand.FromTrigger(binding.Action) != null)
            return !teamBarActive;
        return buttonShortcutsEnabled && session is { Ready: true } &&
            binding.Action.StartsWith(session.ShortcutProfilePrefix, StringComparison.Ordinal);
    }

    internal string KeyboardShortcutStatus => !keyboardShortcutsEnabled ? "Keyboard shortcuts paused"
        : (buttonShortcutsEnabled ? "Keyboard shortcuts ready" : "Saved-button shortcuts paused") +
          (keySharing.Enabled ? " · Key pass-through on" : "") +
          (mouseSharing.Enabled ? " · Mouse sharing on" : "");

    private void RunShortcut(ShortcutBinding binding)
    {
        try
        {
            if (binding.Action == KeyboardShortcuts.Master)
            {
                keyboardShortcutsEnabled = !keyboardShortcutsEnabled;
                if (!keyboardShortcutsEnabled)
                {
                    shortcutListener?.ResetSharing();
                    AppInputSession.Current?.CancelShortcutRepeats();
                }
                ShowShortcutStatus();
            }
            else if (KeyboardShortcuts.IsSharingToggle(binding.Action))
            {
                var latest = preferences.Load();
                if (binding.Action == KeyboardShortcuts.Sharing)
                    preferences.SaveSharing(latest.Sharing with { Enabled = !keySharing.Enabled });
                else preferences.SaveMouseSharing(latest.MouseSharing with { Enabled = !mouseSharing.Enabled });
                ApplyPassThroughSettings(preferences.Load());
                ShowShortcutStatus();
            }
            else if (KeyboardShortcuts.IsSwitch(binding.Action)) _ = SwitchCharacter(binding.Action);
            else if (binding.Action == KeyboardShortcuts.Buttons)
            {
                buttonShortcutsEnabled = !buttonShortcutsEnabled;
                if (!buttonShortcutsEnabled) AppInputSession.Current?.CancelShortcutRepeats();
                ShowShortcutStatus();
            }
            else if (binding.Action == KeyboardShortcuts.Overlays)
            {
                if (SpellOverlayManagerWindow.CurrentManager is { } manager) manager.ToggleFromKeyboard();
                else SpellOverlayManagerWindow.Open(restore: true);
            }
            else if (GroupCommand.FromTrigger(binding.Action) is { } command)
                GroupShortcut(command, (nint)GameViewWindows.InputRoot(Native.GetForegroundWindow().ToInt64()));
            else if (AppInputSession.Current is { } session)
                UpdateInputStatus(session.RunButtonShortcut(binding.Action), session.Profile);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
        { UpdateInputStatus(error.Message); }
    }

    private void ShowShortcutStatus()
    {
        shortcutGeneration++;
        RefreshSharingIndicator();
        foreach (var setup in setups.Values) setup.ShowKeyboardShortcutStatus(KeyboardShortcutStatus);
        tray.ShowBalloonTip(2500, "Team Bar shortcuts", KeyboardShortcutStatus, System.Windows.Forms.ToolTipIcon.Info);
    }
}
