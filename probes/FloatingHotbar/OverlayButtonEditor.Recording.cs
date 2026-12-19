using C = System.Windows.Controls;
using I = System.Windows.Input;
using Interop = System.Windows.Interop;

namespace TeamBar;

internal partial class OverlayButtonEditor
{
    private sealed record RecordingTarget(C.Button Button, object? Original, Action<string> Save);

    private static readonly Dictionary<int, string> PhysicalKeys = InputKeys.Names.ToDictionary(InputKeys.Scan);
    private readonly HashSet<int> consumedKeys = [];
    private RecordingTarget? recording;
    private nint editorHandle;
    private bool Recording => recording is not null;

    private void BeginRecording(C.Button button, Action<string> save)
    {
        bool cancel = recording?.Button == button;
        StopRecording();
        if (cancel) return;
        Error("");
        recording = new(button, button.Content, save);
        button.IsVisibleChanged += RecordingVisibilityChanged;
        button.LostKeyboardFocus += RecordingFocusLost;
        button.Focus();
        button.SetCurrentValue(C.ContentControl.ContentProperty, "Press key…");
        button.BringIntoView();
    }

    private void RecordingVisibilityChanged(object sender, System.Windows.DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is false) StopRecording();
    }

    // Typing elsewhere in the editor, such as in Choose a key, must not record.
    private void RecordingFocusLost(object sender, I.KeyboardFocusChangedEventArgs e) => StopRecording();

    private void StopRecording()
    {
        if (recording is not { } target) return;
        recording = null;
        target.Button.IsVisibleChanged -= RecordingVisibilityChanged;
        target.Button.LostKeyboardFocus -= RecordingFocusLost;
        target.Button.SetCurrentValue(C.ContentControl.ContentProperty, target.Original);
    }

    private void AttachRecorder(object? sender, EventArgs e)
    {
        editorHandle = new Interop.WindowInteropHelper(this).Handle;
        // WPF translates Tab and system keys before normal control KeyDown. Read
        // the message at that stage, exclusively for this editor's own HWND.
        Interop.ComponentDispatcher.ThreadFilterMessage += FilterRecordingKey;
        Closed += (_, _) => Interop.ComponentDispatcher.ThreadFilterMessage -= FilterRecordingKey;
    }
    private void FilterRecordingKey(ref Interop.MSG msg, ref bool handled)
    {
        if (handled || msg.hwnd != editorHandle || !IsActive || (!Recording && consumedKeys.Count == 0)) return;
        switch (msg.message)
        {
            case 0x0100: case 0x0104: // WM_KEYDOWN, WM_SYSKEYDOWN
            case 0x0101: case 0x0105: // WM_KEYUP, WM_SYSKEYUP
                handled = ConsumeKey(msg.message, (int)msg.wParam, msg.lParam.ToInt64(), I.Keyboard.Modifiers);
                break;
            case 0x0102: case 0x0103: case 0x0106: case 0x0107: // char and dead-char messages
                handled = true;
                break;
        }
    }

    private bool ConsumeKey(int message, int virtualKey, long detail, I.ModifierKeys modifiers)
    {
        int scan = (int)(detail >> 16 & 0xff);
        if ((detail & (1L << 24)) != 0) scan |= 0x80; // extended Enter, arrows and other keypad distinctions
        if (message is 0x0101 or 0x0105) return consumedKeys.Remove(scan) || Recording;
        if (recording is not { } row) return consumedKeys.Contains(scan);
        consumedKeys.Add(scan);
        if ((detail & (1L << 30)) != 0 || virtualKey is 0x10 or 0x11 or 0x12 or >= 0xa0 and <= 0xa5) return true;
        if (!PhysicalKeys.TryGetValue(scan, out string? name) || modifiers.HasFlag(I.ModifierKeys.Windows))
        {
            Error("Choose a supported key, optionally with Ctrl, Shift or Alt.");
            return true;
        }
        int mask = (modifiers.HasFlag(I.ModifierKeys.Shift) ? 1 : 0) | (modifiers.HasFlag(I.ModifierKeys.Control) ? 2 : 0)
            | (modifiers.HasFlag(I.ModifierKeys.Alt) ? 4 : 0);
        Error(""); StopRecording();
        row.Save(SpellOverlayKey.Format(name, mask));
        return true;
    }
}
