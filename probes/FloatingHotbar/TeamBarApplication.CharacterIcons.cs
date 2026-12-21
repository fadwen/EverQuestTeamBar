using System.Windows.Threading;

namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private readonly Dictionary<int, PassThroughIcon> characterIcons = [];
    private DispatcherTimer? characterIconTimer;
    private AppInputSession? iconSession;
    private bool characterIconRefreshPending;

    private void OnVisibleTilesChanging(object? sender, EventArgs args) => InvalidateCharacterIcons();

    private void InvalidateCharacterIcons()
    {
        if (characterIcons.Count == 0 || characterIconRefreshPending || exiting || disposed) return;
        // Drop old hit targets before changing seats. Resolve the final assignment
        // after the synchronous layout operation, including a possible rollback.
        characterIconRefreshPending = true;
        application.Dispatcher.InvokeAsync(() =>
        {
            characterIconRefreshPending = false;
            RefreshCharacterIcons();
        }, DispatcherPriority.Render);
        foreach (var icon in characterIcons.Values)
        {
            try { icon.Present(false, false); }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { ReportKey(error.Message); }
        }
    }

    private void RefreshCharacterIcons()
    {
        if (!keySharing.ShowCharacterIcons || exiting || disposed) { StopCharacterIcons(); return; }
        if (characterIconTimer == null)
        {
            characterIconTimer = new(DispatcherPriority.Background, application.Dispatcher)
                { Interval = TimeSpan.FromMilliseconds(125) };
            characterIconTimer.Tick += (_, _) => RefreshCharacterIcons();
            characterIconTimer.Start();
        }
        // Reordering overlays while the tray is tracking a click can close its menu.
        if (menu.Visible || characterIconRefreshPending) return;
        var session = AppInputSession.Current;
        var roster = session is { Ready: true } ? session.ShortcutClients : [];
        foreach (var (pid, icon) in characterIcons.ToArray())
        {
            if (session == iconSession && !icon.IsDisposed && roster.Any(c => Identity.SameCharacterSession(icon.Client, c))) continue;
            icon.Dispose();
            characterIcons.Remove(pid);
        }
        iconSession = session;
        if (session == null || roster.Length == 0) return;
        long now = Environment.TickCount64;
        bool enabled = keyboardShortcutsEnabled && keySharing.Enabled && keySharing.HasKeys &&
            GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection) && !EqUiInputPause.Active;
        var visible = new List<(PassThroughIcon Icon, nint Surface, GameFrame Frame, Rectangle Footprint)>();
        foreach (var client in roster)
        {
            if (!characterIcons.TryGetValue(client.ProcessId, out var icon))
            {
                icon = new(client, session.Profile + ".key-sharing", ToggleSharingMember, ReportKey, RefreshCharacterIcons);
                characterIcons.Add(client.ProcessId, icon);
            }
            try
            {
                var frame = AnchorPositions.ReadFrame(client, ActiveGameViewSession, out var surface, requireVisibleSlot: true);
                if (frame == null) { icon.Present(false, false); continue; }
                icon.UpdateState(keySharing.Includes(client.Character.Name),
                    enabled && !client.UserAssigned && client.ClientChannel == "Live", now);
                // Only the client area can host an icon. The full visible window,
                // including its title bar or preview margins, can cover another game.
                var footprint = GameViewPlacements.TryBounds(surface, out var outer)
                    ? GameViewPlacements.VisibleFrame(surface, outer) : frame.Area;
                visible.Add((icon, surface, frame, footprint));
            }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error)) { icon.Present(false, false); }
        }

        // An icon for a covered game must not intercept a click on the visible one.
        // Ordinary tiled layouts need no desktop enumeration.
        List<nint>? order = null;
        var pinned = ShouldPinOverlays();
        foreach (var (icon, surface, frame, _) in visible)
        {
            var covers = visible.Where(other => other.Surface != surface && frame.Area.IntersectsWith(other.Footprint) &&
                AboveIcon(order ??= GameViewStacking.WindowOrder(), other.Surface, surface))
                .Select(other => other.Footprint).ToArray();
            try { icon.Present(icon.Place(frame, surface, covers), pinned); }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
            {
                icon.Present(false, false);
                ReportKey(error.Message);
            }
        }
    }

    internal static bool AboveIcon(List<nint> order, nint other, nint owner)
    {
        int front = order.IndexOf(other), back = order.IndexOf(owner);
        return front >= 0 && back > front;
    }

    private void ToggleSharingMember(DetectedClient expected)
    {
        if (disposed || exiting || !keySharing.ShowCharacterIcons ||
            AppInputSession.Current is not { Ready: true } session || session != iconSession ||
            !session.ShortcutClients.Any(c => Identity.SameCharacterSession(expected, c))) return;
        try
        {
            string name = expected.Character.Name;
            var latest = preferences.Load().Sharing;
            var updated = latest.WithIncluded(name, !latest.Includes(name));
            preferences.SaveSharing(updated);
            // No listener changes are needed for a roster edit. Invalidate any in-flight
            // pass-through plan without interrupting unrelated Follow or Assist commands.
            shortcutListener?.ResetSharing();
            keySharing = updated;
            shortcutGeneration++;
            foreach (var window in setups.Values) window.SharingChanged(updated);
            RefreshCharacterIcons();
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error) || error is System.Text.Json.JsonException)
        { ReportKey("Could not save key pass-through · " + error.Message); }
    }

    private void FlashCharacterIcons(DetectedClient[] roster, nint sender, RoutedTap[] recipients)
    {
        if (!keySharing.ShowCharacterIcons) return;
        long now = Environment.TickCount64;
        foreach (var client in roster)
        {
            if (!characterIcons.TryGetValue(client.ProcessId, out var icon) || !Identity.SameCharacterSession(client, icon.Client)) continue;
            bool sending = client.Window == sender.ToInt64();
            if (sending || recipients.Any(t => t.ProcessId == client.ProcessId)) icon.Flash(sending, now);
        }
        RefreshCharacterIcons();
    }

    private void StopCharacterIcons()
    {
        characterIconTimer?.Stop();
        characterIconTimer = null;
        iconSession = null;
        foreach (var icon in characterIcons.Values) icon.Dispose();
        characterIcons.Clear();
    }
}
