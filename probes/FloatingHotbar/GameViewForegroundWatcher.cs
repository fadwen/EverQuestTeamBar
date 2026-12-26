using System.Windows.Threading;

namespace TeamBar;

internal sealed partial class GameViewSession
{
    private const uint ForegroundEvent = 3; // EVENT_SYSTEM_FOREGROUND
    private readonly Dispatcher foregroundDispatcher = Dispatcher.CurrentDispatcher;
    private readonly Native.WinEventProc foregroundCallback;
    private readonly nint foregroundHook;
    private DispatcherOperation? foregroundCheck;

    private bool IsPreviewSource(nint window)
    {
        if (window == 0 || ended || updating || plan is not { } current ||
            !(current.MasterOccupied || current.FixedMatching)) return false;
        for (int i = 0; i < previews.Length; i++)
            if (previews[i]?.Source == window && current.At(i) is { } client && client.Handle == window)
                return GameViewWindows.Available(window, client.Pid);
        return false;
    }

    private bool NeedsForegroundCheck(nint window)
    {
        if (window == 0 || ended || updating || fixedClick is not null || plan is not { } current) return false;
        if (IsPreviewSource(window)) return true;
        // Focusing the native reference in front of an overlapping preview
        // should take effect immediately, including across topmost bands.
        if (!current.Layout.ScreenPlans.Any(screen => screen.Kind == GameViewKind.Custom)) return false;
        for (int i = 0; i < current.Slots.Length; i++)
        {
            if (current.At(i)?.Handle != window) continue;
            for (int j = 0; j < current.Slots.Length; j++)
                if (j != i && current.At(j) is not null && current.Slots[i].IntersectsWith(current.Slots[j])) return true;
            break;
        }
        return false;
    }

    private void OnForegroundChanged(nint hook, uint eventType, nint window, int objectId, int childId, uint thread, uint time)
    {
        // Out-of-context events arrive on the registering UI thread. Run the
        // restacking or swap after the callback returns, coalescing rapid focus changes.
        if (AutomaticPromotionSuspended || hook != foregroundHook || objectId != 0 || childId != 0 || foregroundCheck is not null ||
            !NeedsForegroundCheck(window)) return;
        foregroundCheck = foregroundDispatcher.InvokeAsync(() =>
        {
            try
            {
                // A newer focus change, assignment, or preview click can have
                // superseded the notification before the UI thread gets here.
                using var scope = trace?.Enter("foreground activation");
                if (!AutomaticPromotionSuspended && NeedsForegroundCheck(Native.GetForegroundWindow())) CheckWindows();
            }
            finally { foregroundCheck = null; }
        });
    }

    private void StopWatchingForeground()
    {
        if (foregroundHook != 0) Native.UnhookWinEvent(foregroundHook);
        foregroundCheck?.Abort();
    }

#if !TEAMBAR_PUBLIC_RELEASE
    internal void PauseLayoutMonitorForTest() => monitor.Stop();
#endif
}
