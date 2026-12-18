using C = System.Windows.Controls;
using I = System.Windows.Input;
using W = System.Windows;

namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private KeyboardShortcutListener? shortcutListener;
    private bool keyboardShortcutsEnabled = true, buttonShortcutsEnabled = true;

    internal void SetKeyboardBindings(ShortcutBinding[] bindings)
    {
        groupKeys = bindings.Where(b => GroupCommand.IsOverride(b.Action)).ToArray();
        bindings = bindings.Where(b => !GroupCommand.IsOverride(b.Action)).ToArray();
        if (shortcutListener is null && bindings.Length == 0) return;
        shortcutListener ??= new(application.Dispatcher, CanUseShortcut, RunShortcut);
        shortcutListener.Configure(bindings);
    }

    private bool CanUseShortcut(ShortcutBinding binding, nint foreground)
    {
        if (disposed || exiting || EqUiInputPause.Active || foreground == 0 ||
            GetWindowThreadProcessId(foreground, out uint owner) == 0) return false;
        var session = AppInputSession.Current;
        bool teamBarActive = owner == Environment.ProcessId;
        if (!teamBarActive && session?.OwnsShortcutWindow(foreground, owner) != true) return false;
        if (teamBarActive && (setups.Values.Any(w => w.IsRecordingKeyboardShortcut) ||
            SpellOverlayManagerWindow.CurrentManager?.RecordingStandaloneSpellKey == true ||
            I.Keyboard.FocusedElement is C.Primitives.TextBoxBase or C.PasswordBox or C.ComboBox ||
            application.Windows.OfType<OverlayButtonEditor>().Any(w => w.IsActive))) return false;
        if (binding.Action == KeyboardShortcuts.Master) return true;
        if (!keyboardShortcutsEnabled) return false;
        if (binding.Action == KeyboardShortcuts.Buttons) return true;
        if (binding.Action == KeyboardShortcuts.Overlays) return GameDataAccess.IsEnabled(MemoryFeature.SpellBarData);
        if (GroupCommand.FromTrigger(binding.Action) != null)
            return !teamBarActive;
        return buttonShortcutsEnabled && session is { Ready: true } &&
            binding.Action.StartsWith(session.ShortcutProfilePrefix, StringComparison.Ordinal);
    }

    internal string KeyboardShortcutStatus => !keyboardShortcutsEnabled ? "Keyboard shortcuts paused"
        : buttonShortcutsEnabled ? "Keyboard shortcuts ready" : "Saved-button shortcuts paused";

    private void RunShortcut(ShortcutBinding binding)
    {
        try
        {
            if (binding.Action == KeyboardShortcuts.Master)
            {
                keyboardShortcutsEnabled = !keyboardShortcutsEnabled;
                if (!keyboardShortcutsEnabled) AppInputSession.Current?.CancelShortcutRepeats();
                ShowShortcutStatus();
            }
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
                GroupShortcut(command, Native.GetForegroundWindow());
            else if (AppInputSession.Current is { } session)
                UpdateInputStatus(session.RunButtonShortcut(binding.Action), session.Profile);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
        { UpdateInputStatus(error.Message); }
    }

    private void ShowShortcutStatus()
    {
        foreach (var setup in setups.Values) setup.ShowKeyboardShortcutStatus(KeyboardShortcutStatus);
        tray.ShowBalloonTip(2500, "Team Bar shortcuts", KeyboardShortcutStatus, System.Windows.Forms.ToolTipIcon.Info);
    }
}
