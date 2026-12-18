using C = System.Windows.Controls;
using I = System.Windows.Input;
using Interop = System.Windows.Interop;
using W = System.Windows;

namespace TeamBar;

// Listen on the window hosting the controls. WPF handles navigation and system
// keys before ordinary KeyDown, so capture their physical scans before translation.
internal sealed class ShortcutRecorder
{
    private readonly W.Window owner;
    private readonly HashSet<int> heldKeys = [];
    internal sealed record KeyRecording(C.Button Button, object? Original, Action<string> Save, Action? Restore, ShortcutChoice? Choice);
    internal KeyRecording? Current { get; private set; }
    internal bool IsBusy => Current is not null || heldKeys.Count > 0;

    internal ShortcutRecorder(W.Window owner)
    {
        this.owner = owner;
        Interop.ComponentDispatcher.ThreadFilterMessage += FilterShortcutRecording;
        owner.Deactivated += (_, _) => { Stop(); heldKeys.Clear(); };
        owner.Closed += (_, _) =>
        {
            Interop.ComponentDispatcher.ThreadFilterMessage -= FilterShortcutRecording;
            Stop();
        };
    }

    internal void Start(C.Button button, Action<string> save, Action? restore = null, ShortcutChoice? choice = null)
    {
        bool cancel = Current?.Button == button;
        Stop();
        if (cancel) return;
        Current = new(button, button.Content, save, restore, choice);
        button.IsVisibleChanged += RecordingVisibilityChanged;
        button.LostKeyboardFocus += RecordingFocusLost;
        button.SetCurrentValue(C.ContentControl.ContentProperty, "Press shortcut…");
        button.Focus();
    }

    private void RecordingFocusLost(object sender, I.KeyboardFocusChangedEventArgs e) => Stop();

    private void RecordingVisibilityChanged(object sender, W.DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false) Stop();
    }

    internal void Stop()
    {
        if (Current is not { } recording) return;
        Current = null;
        recording.Button.IsVisibleChanged -= RecordingVisibilityChanged;
        recording.Button.LostKeyboardFocus -= RecordingFocusLost;
        recording.Button.SetCurrentValue(C.ContentControl.ContentProperty, recording.Original);
        recording.Restore?.Invoke();
    }

    private void FilterShortcutRecording(ref Interop.MSG message, ref bool handled)
    {
        if (handled || !owner.IsActive || !IsBusy ||
            message.hwnd != new Interop.WindowInteropHelper(owner).Handle) return;
        if (message.message is not (0x100 or 0x101 or 0x104 or 0x105)) return;
        handled = ConsumeKey(message.message, (int)message.wParam, message.lParam.ToInt64(), I.Keyboard.Modifiers);
    }

    internal bool ConsumeKey(int message, int vk, long detail, I.ModifierKeys mods)
    {
        int scan = (int)(detail >> 16 & 255);
        if ((detail & (1L << 24)) != 0) scan |= 128;
        if (message is 0x101 or 0x105) return heldKeys.Remove(scan) || Current is not null;
        if (Current is not { } recording) return heldKeys.Contains(scan);
        heldKeys.Add(scan);
        if (vk is 0x10 or 0x11 or 0x12 or >= 0xa0 and <= 0xa5 || (detail & (1L << 30)) != 0) return true;
        if (!KeyboardShortcuts.KeysByScan.TryGetValue(scan, out var key) || mods.HasFlag(I.ModifierKeys.Windows))
        {
            recording.Button.SetCurrentValue(C.ContentControl.ContentProperty, "Try another key…");
            return true;
        }
        int mask = (mods.HasFlag(I.ModifierKeys.Shift) ? 1 : 0) | (mods.HasFlag(I.ModifierKeys.Control) ? 2 : 0)
            | (mods.HasFlag(I.ModifierKeys.Alt) ? 4 : 0);
        Complete(SpellOverlayKey.Format(key, mask));
        return true;
    }

    internal void Complete(string chord)
    {
        if (Current is not { } recording) return;
        Stop();
        recording.Save(chord);
    }
}
