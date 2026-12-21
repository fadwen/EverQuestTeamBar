using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private DispatcherTimer? overlayForegroundTimer;
    private bool unpinOverlaysWhenInactive, overlaysTopmost = true;
    private Func<nint> overlayForegroundWindow = Native.GetForegroundWindow;

    internal static bool OverlayTopmost => Current?.ShouldPinOverlays() ?? true;

    internal void SetOverlayFocusPinning(bool enabled)
    {
        if (unpinOverlaysWhenInactive == enabled) return;
        unpinOverlaysWhenInactive = enabled;
        if (enabled)
        {
            if (overlayForegroundTimer is null)
            {
                overlayForegroundTimer = new(DispatcherPriority.Input, application.Dispatcher)
                    { Interval = TimeSpan.FromMilliseconds(125) };
                overlayForegroundTimer.Tick += (_, _) => RefreshOverlayTopmost();
            }
            overlayForegroundTimer.Start();
        }
        else overlayForegroundTimer?.Stop();
        RefreshOverlayTopmost();
    }

    private bool ShouldPinOverlays()
    {
        if (!unpinOverlaysWhenInactive) return true;
        // The shell and the tray icon can trade foreground ownership while a
        // popup is tracking input. Reordering windows then can dismiss the menu.
        // Use the last applied state for both the timer and layout callers until
        // the root menu closes, including while its submenus have focus.
        return menu.Visible ? overlaysTopmost : IsOverlayForeground(overlayForegroundWindow());
    }

    private static bool IsOverlayForeground(nint window)
    {
        if (window == 0 || GetWindowThreadProcessId(window, out uint owner) == 0) return false;
        if (owner == Environment.ProcessId || ClientSessions.IsEverQuestWindow(window)) return true;
        nint rootOwner = GetAncestor(window, 3); // GA_ROOTOWNER includes dialogs owned by EQ.
        return rootOwner != 0 && rootOwner != window && ClientSessions.IsEverQuestWindow(rootOwner);
    }

    private void RefreshOverlayTopmost()
    {
        bool pinned = ShouldPinOverlays();
        if (pinned == overlaysTopmost) return;
        overlaysTopmost = pinned;
        if (sharingIndicator != null) sharingIndicator.Topmost = pinned;
        AppInputSession.Current?.SetOverlayTopmost(pinned);
        SpellOverlayManagerWindow.CurrentManager?.SetOverlayTopmost(pinned);
        if (!pinned) ActiveGameViewSession?.UnpinSwapButtons();
    }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint owner);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
}
