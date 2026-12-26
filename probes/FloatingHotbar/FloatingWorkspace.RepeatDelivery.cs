using System.Text.Json;

internal sealed partial class FloatingWorkspace
{
    private void CheckUndeliveredReturn()
    {
        tapInFlight = false;
        nextSequenceCheck = 0;
        status = "Checking original hotbar page…";
        Write("hotbar_restore_delivery_unconfirmed", new { id = sequence });
    }

    private bool TryHandleUndelivered(JsonElement data)
    {
        if (cancelInFlight || userCancelledTap == sequence
            || !data.TryGetProperty("targets", out var targets) || targets.ValueKind != JsonValueKind.Array) return false;
        var results = new Dictionary<int, int>();
        foreach (var target in targets.EnumerateArray())
            if (target.ValueKind != JsonValueKind.Object
                || !target.TryGetProperty("pid", out var pid) || !pid.TryGetInt32(out int processId)
                || !target.TryGetProperty("result", out var result) || !result.TryGetInt32(out int code)
                || !results.TryAdd(processId, code)) return false;
        bool repeating = activeRun == repeatRun && repeatingActionKey != null;
        bool returning = remainingTaps.OnlyReturnsUndelivered(results);
        if (!remainingTaps.DeferUndelivered(TapClock(), results, finishManual: !repeating)) return false;
        if (returning)
        {
            CheckUndeliveredReturn();
            return true;
        }
        tapInFlight = false;
        if (!repeating)
        {
            // A late input conflict can expire after the native preflight.
            // Do not replay a manual key, discard a successful peer or close
            // the sender when every recipient returned a known result.
            activeRun.StepCompletion?.TrySetResult(false);
            sequenceRecipientsSkipped = true;
            lastSequenceStopStatus = "Input busy or timed out · click again when ready";
            Write("sequence_delivery_skipped", new { id = sequence, results });
            nextSequenceCheck = 0;
            return true;
        }
        if (++activeRun.DeliveryRetries >= 5)
        {
            StopRepeating(repeatingActionKey!, "delivery_unavailable");
            status = "Repeat stopped · game input remained unavailable; click again when ready";
            Write("repeat_delivery_stopped", new { id = sequence, reason = "Five consecutive undelivered attempts", results });
        }
        else
        {
            status = "Repeating · waiting for game input";
            Write("repeat_delivery_deferred", new { id = sequence, results, retryAfterMilliseconds = 1000 });
        }
        // CheckDelivery still checks identity, source settings and the original
        // target before any retry, including while waiting for the deadline.
        return true;
    }
}
