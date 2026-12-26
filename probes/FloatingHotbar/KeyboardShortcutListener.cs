using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TeamBar;

internal enum ShortcutIgnoreReason
{
    Ineligible, FocusChanged, Chat, Loading, FocusUnavailable, Cancelled, TimedOut, Reconfigured, QueueFull, MissingRelease,
    SenderUnavailable, LayoutChange, Editing, ShortcutsPaused, ButtonsPaused, NeedsGame, NeedsSpellData,
    NeedsDetection, SwitchTarget, AmbiguousTarget, ActivationFailed, ActionBusy, NoReceiver, GroupUnavailable,
    GroupChanged, ButtonUnavailable, ActionFailed, ListenerUnavailable
}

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
    internal Action<nint>? GameKeyPressed { get; init; }
    // May run on the keyboard hook. Defer diagnostics and filter source windows in the app.
    internal Action<ShortcutBinding, nint, ShortcutIgnoreReason>? Ignored { get; init; }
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
        if (next.Count > 0 && hook == 0) RegisterListener();
        ResetSharing();
        bindings = next;
        foreach (var press in pressed.Values) Ignore(press, ShortcutIgnoreReason.Reconfigured);
        foreach (var pending in pendingKeys) Ignore(pending.Press, ShortcutIgnoreReason.Reconfigured);
        pressed.Clear();
        ClearPending();
        if (next.Count == 0 && pressed.Count == 0) Unhook();
    }

    private void RegisterListener()
    {
        // A stalled listener can disappear without invalidating our stored
        // handle. Keep the existing registration if the new one fails.
        var replacement = SetWindowsHookExW(13, callback, GetModuleHandleW(null), 0);
        if (replacement == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not start keyboard shortcuts.");
        var old = hook;
        hook = replacement;
        if (old != 0 && old != replacement) UnhookWindowsHookEx(old);
    }

    internal void RefreshRegistration()
    {
        if (bindings.Count > 0) RegisterListener();
    }

    internal void SenderClosed()
    {
        ResetSharing();
        // A gesture intended for the old sender must never reach its replacement.
        // Keep local switches, toggles and overlay visibility independent.
        static bool UsesSender(Press press) => GroupCommand.FromTrigger(press.Binding.Action) != null ||
            KeyboardShortcuts.IsButton(press.Binding.Action) || KeyboardShortcuts.IsForward(press.Binding.Action);
        foreach (var press in pressed.Values.Where(UsesSender).ToArray())
        {
            pressed.Remove(press.Key.Scan);
            Ignore(press, ShortcutIgnoreReason.SenderUnavailable);
        }
        pendingKeys.RemoveAll(item =>
        {
            if (!UsesSender(item.Press)) return false;
            Ignore(item.Press, ShortcutIgnoreReason.SenderUnavailable);
            return true;
        });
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
                if (press.Foreground != foreground) Ignore(press, ShortcutIgnoreReason.FocusChanged);
                else if (press.AtPress != null) Enqueue(press);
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
        if (down((int)key.VirtualKey)) return;
        if (pressed.TryGetValue(scan, out var stale))
        {
            // The low-level callback sees the state before this edge. A fresh
            // down after a missed up must not complete the previous shortcut.
            if (stale.VirtualKey == 0 || stale.VirtualKey != (int)key.VirtualKey) return;
            pressed.Remove(scan);
            if (stale.Shared) QueueEdge(stale, false);
            else stale.Forward = null; // Discard a queued down still waiting for focus.
            Ignore(stale, ShortcutIgnoreReason.MissingRelease);
        }
        if (down(0x5b) || down(0x5c)) return;
        bindings.TryGetValue((scan, modifiers), out var matches);
        // Only a new physical gameplay key can select the character. Ignore
        // shortcut chords, their modifiers and synthetic key deliveries.
        if (GameKeyPressed != null && key.VirtualKey is not (0x10 or 0x11 or 0x12 or 0x5b or 0x5c or >= 0xa0 and <= 0xa5) &&
            !(key.VirtualKey == 9 && (modifiers & 4) != 0) &&
            (matches == null || Array.TrueForAll(matches, b => KeyboardShortcuts.IsForward(b.Action))))
            GameKeyPressed(foreground);
        if (matches == null) return;
        var selected = KeySharing.Select(matches, candidate => eligible(candidate, foreground));
        if (Ignored != null && (selected == null || KeyboardShortcuts.IsForward(selected.Action)))
        {
            foreach (var binding in matches)
                if (!KeyboardShortcuts.IsForward(binding.Action))
                    Ignored(binding, foreground, ShortcutIgnoreReason.Ineligible);
        }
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
            if (press.Forward == null) { edges.Dequeue(); continue; }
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

    private void Ignore(Press press, ShortcutIgnoreReason reason)
    {
        if (press.AtPress != null) Ignored?.Invoke(press.Binding, press.Foreground, reason);
    }

    private static ShortcutIgnoreReason FocusReason(ShortcutFocus focus) => focus switch
    {
        ShortcutFocus.Chat => ShortcutIgnoreReason.Chat,
        ShortcutFocus.Loading => ShortcutIgnoreReason.Loading,
        _ => ShortcutIgnoreReason.FocusUnavailable
    };

    private void Enqueue(Press press)
    {
        if (pendingKeys.Count >= 32) { Ignore(press, ShortcutIgnoreReason.QueueFull); return; }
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
        void Drop(ShortcutIgnoreReason reason)
        {
            pendingKeys.RemoveAt(0);
            Ignore(press, reason);
        }
        if (press.CancelShortcut) { Drop(ShortcutIgnoreReason.Cancelled); return; }
        if (Environment.TickCount64 >= pending.Deadline) { Drop(ShortcutIgnoreReason.TimedOut); return; }
        if (press.Foreground != foreground) { Drop(ShortcutIgnoreReason.FocusChanged); return; }
        if (!bindings.TryGetValue(press.Key, out var current) || !current.Contains(press.Binding))
        { Drop(ShortcutIgnoreReason.Reconfigured); return; }
        var binding = press.Binding;
        var atPress = press.AtPress!;
        if (!atPress.IsCompleted) return;
        if (!atPress.IsCompletedSuccessfully) { Drop(ShortcutIgnoreReason.FocusUnavailable); return; }
        if (!allowed(binding, atPress.Result)) { Drop(FocusReason(atPress.Result)); return; }
        if (!eligible(binding, press.Foreground)) { Drop(ShortcutIgnoreReason.Ineligible); return; }
        // The shortcut's main key has been released. Recheck chat before
        // dispatch and let each recipient handle its own modifier conflicts.
        press.BeforeDispatch ??= readFocus(binding, foreground);
        if (!press.BeforeDispatch.IsCompleted) return;
        pendingKeys.RemoveAt(0);
        if (!press.BeforeDispatch.IsCompletedSuccessfully) { Ignore(press, ShortcutIgnoreReason.FocusUnavailable); return; }
        var after = press.BeforeDispatch.Result;
        if (after == atPress.Result || KeyboardShortcuts.IsSharingToggle(binding.Action) &&
            (atPress.Result is ShortcutFocus.Loading or ShortcutFocus.Game) &&
            (after is ShortcutFocus.Loading or ShortcutFocus.Game) && allowed(binding, after))
            execute(binding);
        else Ignore(press, allowed(binding, after) ? ShortcutIgnoreReason.FocusChanged : FocusReason(after));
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

    internal static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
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
