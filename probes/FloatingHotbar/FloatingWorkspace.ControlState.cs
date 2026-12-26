internal sealed partial class FloatingWorkspace
{
    private bool cancelInFlight;
    private long controlPendingSince;
    internal Func<long> ControlClock = () => Environment.TickCount64;

    // Cancellation invalidates only the current gesture/request, never future clicks.
    private void ClearCapturedClick()
    {
        pressed = dragged = null; pressedAction = -1; Capture = false;
    }
    private void CancelPendingInput(string source, string? reasonCode = null)
    {
        inputRevision++;
        StopAssistRepeat(reasonCode ?? "cancelled");
        if (repeatingActionKey is not null)
        {
            lastRepeatCancellationStatus = "Repeat stopped · " + source;
            Write("repeat_stopped", new { id = sequence, actionKey = repeatingActionKey, reasonCode = reasonCode ?? "cancelled",
                source, pendingNativeRelease = tapInFlight });
        }
        repeatingActionKey = null;
        repeatSourceWindow = 0; repeatSourceValid = null;
        bool awaitingTap = tapInFlight;
        ClearSequences();
        ClearCapturedClick();
        if (busy) userCancelledTap = sequence;
        // A pause has no native completion left to wait for.
        if (!awaitingTap) busy = pendingSpellTap = false;
        if (!connected || cancelInFlight) return;
        controlPendingSince = ControlClock(); cancelInFlight = true;
        try { backend!.Send("cancel"); }
        catch (InvalidOperationException error) { FailSession("Controller unavailable · " + error.Message); }
        Write("input_cancelled", new { source, reasonCode }); Invalidate();
    }
    private void ReceiveCancelled()
    {
        inputRevision++;
        StopAssistRepeat("cancelled");
        repeatingActionKey = null;
        repeatSourceWindow = 0; repeatSourceValid = null;
        ClearSequences();
        cancelInFlight = false;
        if (busy) userCancelledTap = sequence;
        if (!tapInFlight) busy = pendingSpellTap = false;
        ClearCapturedClick(); status = lastRepeatCancellationStatus ?? BuildEdition.ReadyHint;
    }
    private bool CheckControlTimeout()
    {
        if (!cancelInFlight || ControlClock() - controlPendingSince < 3000) return false;
        FailSession("The controller did not acknowledge cancellation. Reconnect input controls.", SenderFailure.CancellationTimeout);
        return true;
    }
}
