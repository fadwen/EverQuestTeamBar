using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TeamBar;

internal sealed class KeyboardShortcutListener : IDisposable
{
    private sealed record Press(ShortcutBinding Binding, nint Foreground, bool Consumed);
    private readonly DispatcherTimer releaseTimer;
    private readonly HookCallback callback;
    private readonly Func<ShortcutBinding, nint, bool> eligible;
    private readonly Action<ShortcutBinding> execute;
    private readonly Dictionary<int, Press> pressed = [];
    private Dictionary<(int Scan, int Modifiers), ShortcutBinding[]> bindings = [];
    private (Press Press, long Deadline)? awaitingRelease;
    private nint hook;

    internal KeyboardShortcutListener(Dispatcher dispatcher, Func<ShortcutBinding, nint, bool> eligible,
        Action<ShortcutBinding> execute)
    {
        this.eligible = eligible;
        this.execute = execute;
        releaseTimer = new(DispatcherPriority.Input, dispatcher) { Interval = TimeSpan.FromMilliseconds(20) };
        releaseTimer.Tick += (_, _) => DispatchReleased();
        callback = OnKeyboard;
    }

    internal void Configure(ShortcutBinding[] choices)
    {
        var next = choices.GroupBy(binding =>
        {
            var chord = SpellOverlayKey.Parse(binding.Chord);
            return (chord.Scan, chord.Modifiers);
        }).ToDictionary(group => group.Key, group =>
        {
            var global = group.Where(binding => !KeyboardShortcuts.IsButton(binding.Action)).ToArray();
            return global.Length > 0 ? global : group.ToArray();
        });
        if (next.Count > 0 && hook == 0)
        {
            hook = SetWindowsHookExW(13, callback, GetModuleHandleW(null), 0);
            if (hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not start keyboard shortcuts.");
        }
        bindings = next;
        ClearPending();
        if (next.Count == 0 && pressed.Count == 0) Unhook();
    }

    private nint OnKeyboard(int code, nint message, nint data)
    {
        if (code == 0)
        {
            var key = Marshal.PtrToStructure<KeyEvent>(data);
            // SendInput and other injected events cannot trigger these bindings.
            if ((key.Flags & 0x12) == 0)
            {
                int scan = (int)key.Scan | ((key.Flags & 1) == 0 ? 0 : 0x80);
                if ((key.Flags & 0x80) != 0)
                {
                    if (pressed.Remove(scan, out var press))
                    {
                        if (press.Foreground == Native.GetForegroundWindow())
                        {
                            awaitingRelease = (press, Environment.TickCount64 + 3000);
                            releaseTimer.Start();
                        }
                        if (press.Consumed) return 1;
                    }
                }
                else if (pressed.TryGetValue(scan, out var held))
                {
                    if (held.Consumed && held.Foreground == Native.GetForegroundWindow()) return 1;
                }
                else if (bindings.TryGetValue((scan, Modifiers()), out var matches) && !Down(0x5b) && !Down(0x5c) &&
                    !Down((int)key.VirtualKey))
                {
                    nint foreground = Native.GetForegroundWindow();
                    ShortcutBinding? selected = null;
                    foreach (var candidate in matches)
                    {
                        if (!eligible(candidate, foreground)) continue;
                        if (selected is not null) { selected = null; break; }
                        selected = candidate;
                    }
                    if (selected is not null)
                    {
                        bool consume = !selected.PassThrough;
                        pressed.Add(scan, new(selected, foreground, consume));
                        if (consume) return 1;
                    }
                }
            }
        }
        return CallNextHookEx(0, code, message, data);
    }

    private void DispatchReleased()
    {
        if (awaitingRelease is not { } pending) { ClearPending(); return; }
        var press = pending.Press;
        if (Environment.TickCount64 >= pending.Deadline || press.Foreground != Native.GetForegroundWindow() ||
            !eligible(press.Binding, press.Foreground) || !bindings.Values.Any(group => group.Contains(press.Binding)))
        { ClearPending(); return; }
        // The existing game sender needs physically neutral modifiers. Wait for
        // release so a trigger chord cannot alter the mapped key in the game.
        if ((KeyboardShortcuts.IsButton(press.Binding.Action) || GroupCommand.FromTrigger(press.Binding.Action) != null)
            && Modifiers() != 0) return;
        ClearPending();
        execute(press.Binding);
    }

    private void ClearPending()
    {
        awaitingRelease = null;
        releaseTimer.Stop();
        if (bindings.Count == 0 && pressed.Count == 0) Unhook();
    }

    private void Unhook()
    {
        if (hook != 0) UnhookWindowsHookEx(hook);
        hook = 0;
    }

    public void Dispose()
    {
        ClearPending();
        pressed.Clear();
        Unhook();
    }

    private static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
    private static int Modifiers() => (Down(0x10) ? 1 : 0) | (Down(0x11) ? 2 : 0) | (Down(0x12) ? 4 : 0);
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyEvent { internal uint VirtualKey, Scan, Flags, Time; internal nuint ExtraInfo; }
    private delegate nint HookCallback(int code, nint message, nint data);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookExW(int type, HookCallback callback, nint module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
}
