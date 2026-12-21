using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TeamBar;

internal sealed partial class KeyboardShortcutListener : IDisposable
{
    private sealed record Press(ShortcutBinding Binding, (int Scan, int Modifiers) Key, nint Foreground, Task<ShortcutFocus>? AtPress, long Order)
    {
        internal Task<ShortcutFocus>? BeforeDispatch;
        internal bool CancelShortcut;
        internal ShortcutBinding? Forward;
        internal bool Shared;
        internal int VirtualKey;
    }
    private readonly Func<ShortcutBinding, nint, Task<ShortcutFocus>> readFocus;
    private readonly Func<ShortcutBinding, ShortcutFocus, bool> allowed;
    private readonly DispatcherTimer releaseTimer;
    private readonly HookCallback callback;
    private readonly Func<ShortcutBinding, nint, bool> eligible;
    private readonly Action<ShortcutBinding> execute;
    private readonly Dictionary<int, Press> pressed = [];
    private Dictionary<(int Scan, int Modifiers), ShortcutBinding[]> bindings = [];
    private readonly List<(Press Press, long Deadline)> pendingKeys = [];
    private long pressOrder;
    private readonly Queue<(Press Press, bool Down, long Time)> edges = [];
    private readonly Dictionary<int, Press> shared = [];
    private readonly Action<ShortcutBinding, nint, bool> sendEdge;
    private readonly Action stopSharing, pulse;
    private long nextPulse;
    private int sharedModifiers;
    private readonly Action<int> releaseModifiers;
    private nint hook;

    internal KeyboardShortcutListener(Dispatcher dispatcher, Func<ShortcutBinding, nint, bool> eligible,
        Action<ShortcutBinding> execute, Func<ShortcutBinding, nint, Task<ShortcutFocus>> readFocus,
        Func<ShortcutBinding, ShortcutFocus, bool> allowed,
        Action<ShortcutBinding, nint, bool> sendEdge, Action stopSharing, Action pulse, Action<int> releaseModifiers)
    {
        this.sendEdge = sendEdge;
        this.stopSharing = stopSharing;
        this.pulse = pulse;
        this.releaseModifiers = releaseModifiers;
        this.readFocus = readFocus;
        this.allowed = allowed;
        this.eligible = eligible;
        this.execute = execute;
        releaseTimer = new(DispatcherPriority.Input, dispatcher) { Interval = TimeSpan.FromMilliseconds(8) };
        releaseTimer.Tick += (_, _) => DispatchReleased(Native.GetForegroundWindow(), Modifiers());
        callback = OnKeyboard;
    }

    private static Dictionary<(int Scan, int Modifiers), ShortcutBinding[]> Index(ShortcutBinding[] choices) =>
        choices.GroupBy(binding =>
        {
            var chord = SpellOverlayKey.Parse(binding.Chord);
            return (chord.Scan, chord.Modifiers);
        }).ToDictionary(group => group.Key, group => group.ToArray());

    internal void Configure(ShortcutBinding[] choices)
    {
        var next = Index(choices);
        if (next.Count > 0 && hook == 0)
        {
            hook = SetWindowsHookExW(13, callback, GetModuleHandleW(null), 0);
            if (hook == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not start keyboard shortcuts.");
        }
        ResetSharing();
        bindings = next;
        pressed.Clear();
        ClearPending();
        if (next.Count == 0 && pressed.Count == 0) Unhook();
    }

    private nint OnKeyboard(int code, nint message, nint data)
    {
        if (code == 0)
        {
            var key = Marshal.PtrToStructure<KeyEvent>(data);
            Observe(key, Native.GetForegroundWindow(), Modifiers(), Down);
        }
        // Never consume the key. EQ must receive both edges, including Shift+F in chat.
        return CallNextHookEx(0, code, message, data);
    }

    private void Observe(KeyEvent key, nint foreground, int modifiers, Func<int, bool> down)
    {
        if ((key.Flags & 0x12) != 0) return; // Ignore injected input.
        int scan = (int)key.Scan | ((key.Flags & 1) == 0 ? 0 : 0x80);
        if ((key.Flags & 0x80) != 0)
        {
            if (pressed.Remove(scan, out var press))
            {
                if (press.Forward != null) QueueEdge(press, false);
                if (press.AtPress != null && press.Foreground == foreground) Enqueue(press);
            }
            return;
        }
        // Enter and Escape may close chat before a shortcut focus check completes.
        // Cancel shortcut actions only. Previously typed keys still need to arrive in order.
        if (scan is 0x1c or 0x9c or 0x01 && !down((int)key.VirtualKey))
        {
            foreach (var prior in pressed.Values) prior.CancelShortcut = true;
            foreach (var prior in pendingKeys) prior.Press.CancelShortcut = true;
        }
        if (pressed.ContainsKey(scan) || !bindings.TryGetValue((scan, modifiers), out var matches) ||
            down(0x5b) || down(0x5c) || down((int)key.VirtualKey)) return;
        var selected = KeySharing.Select(matches, candidate => eligible(candidate, foreground));
        if (selected is null) return;
        // Only commands need chat focus. Physical transitions are dispatched
        // off the keyboard hook, independently of the ordinary action scheduler.
        var atPress = KeyboardShortcuts.IsForward(selected.Action) ? null : readFocus(selected, foreground);
        var next = new Press(selected, (scan, modifiers), foreground, atPress, ++pressOrder)
        {
            VirtualKey = (int)key.VirtualKey,
            Forward = matches.FirstOrDefault(b => KeyboardShortcuts.IsForward(b.Action) && eligible(b, foreground))
        };
        pressed.Add(scan, next);
        if (next.Forward != null) QueueEdge(next, true);
    }

    private void QueueEdge(Press press, bool down)
    {
        if (edges.Count >= 128) { overflow = true; return; }
        edges.Enqueue((press, down, Environment.TickCount64));
        releaseTimer.Start();
    }

    private bool overflow;
    internal void ResetSharing()
    {
        overflow = false;
        sharedModifiers = 0;
        edges.Clear();
        shared.Clear();
        foreach (var press in pressed.Values) press.Forward = null;
        stopSharing();
    }

    private void DispatchEdges(nint foreground, int modifiers)
    {
        long now = Environment.TickCount64;
        if (overflow || shared.Values.Any(p => p.Foreground != foreground || !eligible(p.Forward!, foreground)))
        { ResetSharing(); return; }
        while (edges.TryPeek(out var edge))
        {
            var press = edge.Press;
            if (press.Foreground != foreground || now - edge.Time > 350 || !eligible(press.Forward!, foreground))
            { ResetSharing(); return; }
            if (edge.Down && shared.Count == 0 && pendingKeys.Count != 0 &&
                pendingKeys[0].Press.Order < press.Order) return;
            // An assigned shortcut takes precedence unless it is paused in chat.
            if (edge.Down && press.AtPress is { } task)
            {
                if (!task.IsCompleted) return;
                if (!task.IsCompletedSuccessfully || task.Result != ShortcutFocus.Chat || allowed(press.Binding, task.Result))
                { edges.Dequeue(); continue; }
            }
            edges.Dequeue();
            if (edge.Down)
            {
                shared.Add(press.Key.Scan, press);
                press.Shared = true;
                sharedModifiers |= press.Key.Modifiers;
            }
            else if (!press.Shared || !shared.Remove(press.Key.Scan)) continue;
            sendEdge(press.Forward!, foreground, edge.Down);
        }
        if (shared.Count == 0) { sharedModifiers = 0; return; }
        if ((sharedModifiers & ~modifiers) != 0)
        {
            sharedModifiers &= modifiers;
            releaseModifiers(modifiers);
        }
        if (now < nextPulse) return;
        nextPulse = now + 100;
        // Recover from a lost key-up without keeping a receiver held.
        if (shared.Values.Any(p => p.VirtualKey != 0 && !Down(p.VirtualKey))) ResetSharing();
        else pulse();
    }

    private void Enqueue(Press press)
    {
        if (pendingKeys.Count >= 32) return;
        int index = pendingKeys.FindIndex(item => item.Press.Order > press.Order);
        pendingKeys.Insert(index < 0 ? pendingKeys.Count : index, (press, Environment.TickCount64 + 3000));
        releaseTimer.Start();
    }

    private void DispatchReleased(nint foreground, int modifiers)
    {
        DispatchEdges(foreground, modifiers);
        if (pendingKeys.Count == 0)
        {
            if (edges.Count == 0 && shared.Count == 0) ClearPending();
            return;
        }
        var pending = pendingKeys[0];
        var press = pending.Press;
        if (Environment.TickCount64 >= pending.Deadline || press.Foreground != foreground ||
            !bindings.TryGetValue(press.Key, out var current) ||
            !current.Contains(press.Binding))
        { pendingKeys.RemoveAt(0); return; }
        var binding = press.Binding;
        var atPress = press.AtPress!;
        if (!atPress.IsCompleted) return;
        if (!atPress.IsCompletedSuccessfully || press.CancelShortcut ||
            !allowed(binding, atPress.Result) || !eligible(binding, press.Foreground))
        { pendingKeys.RemoveAt(0); return; }
        if ((KeyboardShortcuts.IsButton(binding.Action) || GroupCommand.FromTrigger(binding.Action) != null)
            && modifiers != 0) { press.BeforeDispatch = null; return; }
        // Chat might also have opened while the chord was held. Recheck after
        // the modifier wait, without blocking the dispatcher or reordering taps.
        press.BeforeDispatch ??= readFocus(binding, foreground);
        if (!press.BeforeDispatch.IsCompleted) return;
        pendingKeys.RemoveAt(0);
        if (!press.BeforeDispatch.IsCompletedSuccessfully) return;
        var after = press.BeforeDispatch.Result;
        if (after == atPress.Result || KeyboardShortcuts.IsSharingToggle(binding.Action) &&
            (atPress.Result is ShortcutFocus.Loading or ShortcutFocus.Game) &&
            (after is ShortcutFocus.Loading or ShortcutFocus.Game) && allowed(binding, after))
            execute(binding);
    }

    private void ClearPending()
    {
        pendingKeys.Clear();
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
        ResetSharing();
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
