using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private KeySharing keySharing = new();
    private int shortcutGeneration, switchRequest;
    private W.Window? sharingIndicator;
    private AppInputSession? sharingSession;
    private nint sharingWindow;
    private DetectedClient[] sharingRoster = [];
    private readonly Dictionary<int, RoutedTap[]> heldRecipients = [];
    internal bool HasHeldSharedKeys => heldRecipients.Count != 0;

    // Only the dispatcher reads the live pass-through roster. If Windows
    // cannot confirm focus, retain the foreground protections.
    internal string? ButtonInputBlock(DetectedClient client, RoutedTap tap, bool restoringPage = false)
    {
        var window = Native.GetForegroundWindow();
        long root = GameViewWindows.InputRoot(window.ToInt64());
        bool foreground = root == 0 || root == client.Window ||
            GetWindowThreadProcessId(window, out uint pid) == 0 || pid == client.ProcessId;
        return ButtonInputBlock(tap, foreground, heldRecipients.Values, KeyboardShortcutListener.Down, restoringPage);
    }

    internal static string? ButtonInputBlock(RoutedTap tap, bool foreground, IEnumerable<RoutedTap[]> held,
        Func<int, bool> down, bool restoringPage = false)
    {
        if (foreground && restoringPage)
            for (int key = 1; key < 256; key++)
                if (down(key)) return "input on the receiving window";
        if (down(0x5b) || down(0x5c) || foreground && (down(0x10) || down(0x11) || down(0x12))) return "modifier held";
        if (InputKeys.Held(tap.Scan, down)) return restoringPage ? "page key held" : "mapped key held";
        if (held.Any(batch => batch.Any(t => t.ProcessId == tap.ProcessId && (t.Scan == tap.Scan || t.Modifiers != 0))))
            return "conflicting pass-through input";
        return null;
    }

    private void RefreshSharingIndicator()
    {
        RefreshCharacterIcons();
        if (!keyboardShortcutsEnabled || !keySharing.Enabled || !keySharing.ShowIndicator)
        {
            sharingIndicator?.Hide();
            return;
        }
        if (sharingIndicator == null)
        {
            var badge = new C.Border
            {
                CornerRadius = new(6), Padding = new(11, 5, 11, 5),
                Background = new M.SolidColorBrush(M.Color.FromRgb(22, 42, 49)),
                BorderBrush = M.Brushes.MediumAquamarine, BorderThickness = new(1),
                Child = new C.TextBlock { Text = "Key pass-through: enabled", Foreground = M.Brushes.Aquamarine,
                    FontWeight = W.FontWeights.SemiBold }
            };
            var window = new W.Window
            {
                Title = "Team Bar key pass-through", WindowStyle = W.WindowStyle.None,
                ResizeMode = W.ResizeMode.NoResize, AllowsTransparency = true, Background = M.Brushes.Transparent,
                SizeToContent = W.SizeToContent.WidthAndHeight, ShowActivated = false, ShowInTaskbar = false,
                Top = W.SystemParameters.WorkArea.Top + 12, Left = W.SystemParameters.WorkArea.Left + 12,
                Content = badge
            };
            badge.MouseLeftButtonDown += (_, _) => window.DragMove();
            window.Closing += (_, args) => { if (!disposed && !exiting) { args.Cancel = true; window.Hide(); } };
            window.Closed += (_, _) => sharingIndicator = null;
            sharingIndicator = window;
        }
        sharingIndicator.Topmost = OverlayTopmost;
        if (!sharingIndicator.IsVisible) sharingIndicator.Show();
    }

    private void ReportKey(string message)
    {
        if (disposed || exiting) return;
        foreach (var setup in setups.Values) setup.ShowKeyboardShortcutStatus(message);
    }

    internal static DetectedClient? ReadSwitchSource(int pid, nint window, Func<int, DetectedClient> read)
    {
        var source = read(pid);
        return source is { UserAssigned: false, ClientChannel: "Live", StartedUtcTicks: > 0 } &&
            window != 0 && source.Window == window.ToInt64() && source.ProcessId == pid ? source : null;
    }

    // Resolve by character name on each intentional switch, independently of
    // any stale sender roster. Recheck the exact new session before activation.
    internal static (DetectedClient? Target, ShortcutIgnoreReason? Problem) ResolveSwitchTarget(
        string action, DetectedClient[] clients, Func<DetectedClient, DetectedClient> verify)
    {
        var target = KeySharing.FindCharacter(clients, action, out bool ambiguous);
        if (target == null) return (null, ambiguous ? ShortcutIgnoreReason.AmbiguousTarget : ShortcutIgnoreReason.SwitchTarget);
        var actual = verify(target);
        if (actual.ProcessId <= 0 || actual.StartedUtcTicks <= 0 || actual.Window == 0 || !Identity.SameCharacterSession(target, actual))
            return (null, ShortcutIgnoreReason.SwitchTarget);
        return (actual, null);
    }

    private async Task SwitchCharacter(string action, Func<DetectedClient[]>? discover = null,
        Func<DetectedClient, DetectedClient>? verify = null, Func<nint>? foreground = null,
        Func<nint, int, bool>? activate = null)
    {
        foreground ??= Native.GetForegroundWindow;
        activate ??= GameViewWindows.FocusForPreviewClick;
        int request = ++switchRequest, generation = shortcutGeneration;
        nint original = foreground();
        long started = Environment.TickCount64;
        void Skip(ShortcutIgnoreReason reason)
        {
            if (disposed || exiting) return;
            RecordIgnoredShortcut(action, reason);
            if (request == switchRequest) ReportKey(IgnoreExplanation(reason));
        }
        try
        {
            var (actual, problem) = await Task.Run(() =>
                ResolveSwitchTarget(action, discover?.Invoke() ?? Identity.Discover().Clients, verify ?? ClientSessions.Verify));
            if (disposed || exiting || request != switchRequest) return;
            if (generation != shortcutGeneration) { Skip(ShortcutIgnoreReason.Reconfigured); return; }
            if (original == 0 || original != foreground()) { Skip(ShortcutIgnoreReason.FocusChanged); return; }
            if (Environment.TickCount64 - started > 1500) { Skip(ShortcutIgnoreReason.TimedOut); return; }
            if (EqUiInputPause.Active) { Skip(ShortcutIgnoreReason.LayoutChange); return; }
            if (!GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection)) { Skip(ShortcutIgnoreReason.NeedsDetection); return; }
            if (actual == null) { Skip(problem ?? ShortcutIgnoreReason.SwitchTarget); return; }
            if (original.ToInt64() != actual.Window && !activate((nint)actual.Window, actual.ProcessId))
            { Skip(ShortcutIgnoreReason.ActivationFailed); return; }
            var session = AppInputSession.Current;
            if (session?.ShortcutClients.Any(c => Identity.SameCharacterSession(c, actual)) == true)
                session.NoteCharacterSelection((nint)actual.Window, actual.ProcessId);
            else AppInputSession.RequestShortcutRefresh();
            ReportKey("Switched to " + actual.Character.Name);
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { Skip(ShortcutIgnoreReason.SwitchTarget); }
    }

    private bool SameSharingSession() =>
        sharingSession is { SharingReady: true } session && session == AppInputSession.Current &&
        !disposed && !exiting && !EqUiInputPause.Active && keyboardShortcutsEnabled && keySharing.Enabled &&
        GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection) &&
        sharingWindow == Native.GetForegroundWindow() &&
        sharingRoster.Length == session.ShortcutClients.Length &&
        sharingRoster.All(c => session.ShortcutClients.Any(next => Identity.SameCharacterSession(c, next)));

    private void StopSharedKeys()
    {
        sharingSession?.SendSharedCommand("share-stop");
        sharingSession = null;
        sharingRoster = [];
        heldRecipients.Clear();
    }

    private void ReleaseSharedModifiers(int modifiers)
    {
        if (heldRecipients.Count == 0) return;
        if (!SameSharingSession() || !sharingSession!.SendSharedCommand("share-modifiers " + modifiers))
        {
            StopSharedKeys();
            return;
        }
        // Keep the local conflict check in sync with the sender when the
        // modifier is released before the shared movement key.
        ApplySharedModifierRelease(heldRecipients.Values, modifiers);
    }

    internal static void ApplySharedModifierRelease(IEnumerable<RoutedTap[]> held, int mask)
    {
        foreach (var batch in held)
            for (int i = 0; i < batch.Length; i++)
                if ((batch[i].Modifiers & ~mask) != 0)
                    batch[i] = batch[i] with { Modifiers = batch[i].Modifiers & mask };
    }

    private void PulseSharedKeys()
    {
        if (heldRecipients.Count > 0 && (!SameSharingSession() || !sharingSession!.SendSharedCommand("share-live")))
            StopSharedKeys();
    }

    private void ForwardEdge(ShortcutBinding binding, nint window, bool down)
    {
        if (sharingSession != null && !SameSharingSession()) StopSharedKeys();
        if (sharingSession == null)
        {
            if (!down || AppInputSession.Current is not { SharingReady: true } session) return;
            sharingWindow = window;
            sharingSession = session;
            sharingRoster = session.ShortcutClients.ToArray();
        }
        if (!SameSharingSession() || window != sharingWindow) { StopSharedKeys(); return; }
        var key = SpellOverlayKey.Parse(binding.Chord);
        RoutedTap[] recipients;
        if (down)
        {
            var plan = keySharing.Plan(sharingRoster, window.ToInt64(), binding.Chord);
            if (plan.Taps.Length == 0) { ReportKey(plan.Status); return; }
            recipients = plan.Taps;
            heldRecipients[key.Scan] = recipients;
        }
        else if (!heldRecipients.Remove(key.Scan, out recipients!)) return;

        int source = sharingRoster.Single(c => c.Window == window.ToInt64()).ProcessId;
        string command = FormattableString.Invariant($"share {source} {key.Scan} {key.Modifiers} {(down ? 1 : 0)} ") +
            string.Join(" ", recipients.Select(t => t.ProcessId));
        if (!sharingSession.SendSharedCommand(command))
        {
            StopSharedKeys();
            ReportKey("Key pass-through interrupted · check the sender connection.");
            return;
        }
        if (down) FlashCharacterIcons(sharingRoster, window, recipients);
    }
}
