using C = System.Windows.Controls;
using I = System.Windows.Input;
using W = System.Windows;

namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private KeyboardShortcutListener? shortcutListener;
    private bool keyboardShortcutsEnabled = true, buttonShortcutsEnabled = true;

    internal void SenderClosed() => shortcutListener?.SenderClosed();
    internal void RefreshKeyboardListener()
    {
        if (exiting || disposed) return;
        try { shortcutListener?.RefreshRegistration(); }
        catch (System.ComponentModel.Win32Exception error)
        {
            ReportKey(error.Message);
            RecordIgnoredShortcut(KeyboardShortcuts.Master, ShortcutIgnoreReason.ListenerUnavailable);
        }
    }

    internal void SetKeyboardBindings(ShortcutBinding[] bindings, KeySharing sharing)
    {
        shortcutGeneration++;
        keySharing = sharing;
        RefreshSharingIndicator();
        groupKeys = bindings.Where(b => GroupCommand.IsOverride(b.Action)).ToArray();
        bindings = PassThroughSettings.Triggers(bindings).Where(b => !GroupCommand.IsOverride(b.Action) && !KeyboardShortcuts.IsForward(b.Action)).Concat(sharing.Bindings()).ToArray();
        if (shortcutListener is null && bindings.Length == 0) return;
        shortcutListener ??= new(application.Dispatcher, CanUseShortcut, RunShortcut, CheckShortcutFocus,
            (binding, focus) => keySharing.AllowsShortcut(binding, focus), ForwardEdge, StopSharedKeys, PulseSharedKeys, ReleaseSharedModifiers)
        {
            Ignored = QueueIgnoredShortcut,
            GameKeyPressed = window =>
            {
                if (AppInputSession.Current is { } session && GetWindowThreadProcessId(window, out uint pid) != 0)
                    session.NoteCharacterSelection(window, (int)pid);
            }
        };
        shortcutListener.Configure(bindings);
    }

    internal static bool MatchesToggleWindow(DetectedClient expected, GameSession actual) =>
        expected.ClientChannel == "Live" && !expected.UserAssigned && actual.Installation?.Channel == "Live" &&
        actual.ProcessId == expected.ProcessId && actual.StartedUtcTicks == expected.StartedUtcTicks && actual.Window == expected.Window;

    private static nint ShortcutWindow(ShortcutBinding binding, nint foreground, AppInputSession? session) =>
        GroupCommand.FromTrigger(binding.Action) != null || KeyboardShortcuts.IsSwitch(binding.Action) ||
            session != null && binding.Action.StartsWith(session.ShortcutProfilePrefix, StringComparison.Ordinal)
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
        bool localSwitch = KeyboardShortcuts.IsSwitch(binding.Action);
        if (toggle) client ??= AppInputSession.LoadingToggleWindow(foreground, owner);
        if (client == null && !localSwitch) return Task.FromResult(ShortcutFocus.Blocked);
        bool localToggle = toggle && client is { UserAssigned: false };
        return Task.Run(() =>
        {
            try
            {
                if (Native.GetForegroundWindow() != foreground) return ShortcutFocus.Blocked;
                // Check window and process ownership off the low-level keyboard hook.
                // A local switch survives a sender rebuild for the same EQ instance.
                // A window switch needs a verified source and destination but
                // never uses the input sender. Keep both chat checks in place.
                var source = localSwitch ? ReadSwitchSource((int)owner, window, Identity.Read) : client;
                if (source == null || localToggle && !MatchesToggleWindow(source, ClientSessions.ReadWindow(source.ProcessId)))
                    return ShortcutFocus.Blocked;
                var focus = EqUiChatReader.ReadShortcutFocus(source, localToggle);
                return (localSwitch || localToggle || AppInputSession.Current == session) && Native.GetForegroundWindow() == foreground &&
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

    private bool CanUseShortcut(ShortcutBinding binding, nint foreground) => ShortcutBlock(binding, foreground) == null;

    private ShortcutIgnoreReason? ShortcutBlock(ShortcutBinding binding, nint foreground)
    {
        if (disposed || exiting || foreground == 0 || GetWindowThreadProcessId(foreground, out uint owner) == 0)
            return ShortcutIgnoreReason.FocusUnavailable;
        if (EqUiInputPause.Active) return ShortcutIgnoreReason.LayoutChange;
        var session = AppInputSession.Current;
        bool teamBarActive = owner == Environment.ProcessId;
        bool localSwitch = KeyboardShortcuts.IsSwitch(binding.Action);
        if (!teamBarActive && localSwitch)
        {
            if (!ClientSessions.IsEverQuestWindow(ShortcutWindow(binding, foreground, session))) return ShortcutIgnoreReason.Ineligible;
        }
        else if (!teamBarActive && session?.OwnsShortcutWindow(ShortcutWindow(binding, foreground, session), owner) != true &&
            !(KeyboardShortcuts.IsSharingToggle(binding.Action) && AppInputSession.LoadingToggleWindow(foreground, owner) != null))
            return ShortcutIgnoreReason.SenderUnavailable;
        if (teamBarActive && (setups.Values.Any(w => w.IsRecordingKeyboardShortcut) ||
            SpellOverlayManagerWindow.CurrentManager?.RecordingStandaloneSpellKey == true ||
            I.Keyboard.FocusedElement is C.Primitives.TextBoxBase or C.PasswordBox or C.ComboBox ||
            application.Windows.OfType<OverlayButtonEditor>().Any(w => w.IsActive))) return ShortcutIgnoreReason.Editing;
        if (binding.Action == KeyboardShortcuts.Master) return null;
        if (!keyboardShortcutsEnabled) return ShortcutIgnoreReason.ShortcutsPaused;
        if (binding.Action is KeyboardShortcuts.Buttons or KeyboardShortcuts.Sharing or KeyboardShortcuts.MouseSharing) return null;
        if (localSwitch) return GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection) ? null : ShortcutIgnoreReason.NeedsDetection;
        if (KeyboardShortcuts.IsForward(binding.Action))
            return !teamBarActive && keySharing.Enabled && session is { SharingReady: true } ? null : ShortcutIgnoreReason.Ineligible;
        if (binding.Action == KeyboardShortcuts.Overlays)
            return GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) ? null : ShortcutIgnoreReason.NeedsSpellData;
        if (GroupCommand.FromTrigger(binding.Action) != null)
            return teamBarActive ? ShortcutIgnoreReason.NeedsGame : null;
        if (!buttonShortcutsEnabled) return ShortcutIgnoreReason.ButtonsPaused;
        if (session is not { Ready: true }) return ShortcutIgnoreReason.SenderUnavailable;
        return binding.Action.StartsWith(session.ShortcutProfilePrefix, StringComparison.Ordinal) ? null : ShortcutIgnoreReason.Ineligible;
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
                UpdateInputStatus(session.RunButtonShortcut(binding.Action, reason => RecordIgnoredShortcut(binding.Action, reason)), session.Profile);
            else RecordIgnoredShortcut(binding.Action, ShortcutIgnoreReason.SenderUnavailable);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
        {
            RecordIgnoredShortcut(binding.Action, ShortcutIgnoreReason.ActionFailed);
            UpdateInputStatus(error.Message);
        }
    }

    private void ShowShortcutStatus()
    {
        shortcutGeneration++;
        RefreshSharingIndicator();
        foreach (var setup in setups.Values) setup.ShowKeyboardShortcutStatus(KeyboardShortcutStatus);
        tray.ShowBalloonTip(2500, "Team Bar shortcuts", KeyboardShortcutStatus, System.Windows.Forms.ToolTipIcon.Info);
    }
}
