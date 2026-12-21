using TeamBar;

internal sealed partial class AppInputSession
{
    internal Task<(bool Ok, string Message)> TestInventoryAsync(DetectedClient client, InventoryKey expected, Func<bool> valid) =>
        workspace.TestInventoryAsync(client, expected, () => ReferenceEquals(Current, this) && Ready && valid());
}

internal sealed partial class FloatingWorkspace
{
    private bool inventoryTestPending;
    private Func<nint, int, bool> inventoryWindowAvailable = GameViewWindows.Available;
    private Func<DetectedClient, (ShortcutFocus Focus, InventoryKey Binding)> readInventoryTest = static client =>
    {
        var binding = InventoryKey.Read(client);
        return (EqUiChatReader.ReadShortcutFocus(client), binding);
    };

    // This diagnostic never starts or changes a sender. It requires the same
    // enrolled persona and an idle scheduler both before and after the read.
    private string? InventoryTestBlock(DetectedClient client, Func<bool> valid)
    {
        if (!GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection))
            return GameDataAccess.DisabledReason(MemoryFeature.ScreenDetection);
        if (IsDisposed || Disposing || !Ready || backend == null || AppInputSession.Current?.UsesWorkspace(this) != true)
            return "The sender disconnected. Reconnect the character before testing.";
        if (!valid()) return "Selection or focus changed. Select the character and test again.";
        if (client.UserAssigned || client.ClientChannel != "Live" || client.ProcessId <= 0 || client.Window == 0 ||
            client.StartedUtcTicks <= 0 || identityBlocked || identityUnavailable ||
            !current.Any(c => !c.UserAssigned && Identity.Same(client, c)) ||
            !live.Clients.Any(c => c.ProcessId == client.ProcessId && c.StartedUtcTicks == client.StartedUtcTicks))
            return "Wait for the selected character and persona to be detected and connected.";
        if (!inventoryWindowAvailable((nint)client.Window, client.ProcessId))
            return "Restore the selected EQ window and close any dialogs before testing.";
        if (repeatRun != null || repeatingActionKey != null || assistRepeat != null)
            return "Stop repeating actions, including Assist, before testing.";
        if (EqUiInputPause.Active || !QuietForUiLayout || groupReservations != 0 || sequenceRuns.Count != 0 ||
            TeamBarApplication.Current?.HasHeldSharedKeys == true)
            return "The sender is busy. Release held keys and wait for the current action to finish.";
        return null;
    }

    internal async Task<(bool Ok, string Message)> TestInventoryAsync(DetectedClient client, InventoryKey expected, Func<bool> valid)
    {
        long? id = null;
        (bool Ok, string Message) Result(bool ok, string message)
        {
            if (!IsDisposed && !Disposing)
                Write("inventory_test_result", new { client.ProcessId, id, ok, message });
            return (ok, message);
        }

        if (inventoryTestPending) return Result(false, "An Inventory test is already in progress.");
        inventoryTestPending = true;
        try
        {
            if (InventoryTestBlock(client, valid) is { } blocked) return Result(false, blocked);
            if (expected.Key == null) return Result(false, expected.Detail);
            var original = (sequence, inputRevision, priorityRevision);
            var enrolled = current.Single(c => c.ProcessId == client.ProcessId);
            // Only the registered client supplies a settings path. A key from the
            // UI alone can never authorize a tap, even when it was the default.
            var (focus, binding) = await Task.Run(() => readInventoryTest(enrolled)).WaitAsync(TimeSpan.FromSeconds(3));
            if (focus != ShortcutFocus.Game)
                return Result(false, "Close chat or other text entry on the selected EQ character before testing.");
            if (binding.Key == null) return Result(false, binding.Detail);
            if (binding != expected) return Result(false, "The Inventory shortcut changed. Check the new key and test again.");
            var chord = SpellOverlayKey.Parse(binding.Key);
            if (InventoryTestBlock(client, valid) is { } changed) return Result(false, changed);
            if (original != (sequence, inputRevision, priorityRevision) || !CheckIdentities())
                return Result(false, "The sender or character changed during the check. Wait for it to settle and test again.");
            if (InventoryTestBlock(client, valid) is { } stale) return Result(false, stale);

            // Exactly one finite tap, with no group command, retry or replay.
            var recipient = live.Clients.Single(c => c.ProcessId == client.ProcessId);
            var tap = new RoutedTap(client.ProcessId, recipient.PersonaId, "Inventory test", binding.Key, chord.Scan, chord.Modifiers);
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            id = sequence + 1;
            Write("inventory_test_requested", new { client.ProcessId, id, binding.Key, binding.IsDefault });
            busy = true;
            BeginTapSequence([tap], sourceValid: valid, stepCompletion: completion);
            var run = activeRun;
            if (await completion.Task)
                return Result(true, $"The sender confirmed {binding.Key} for {client.Character.Name}. Check whether Inventory opened or closed.");
            if (run.Rejection is { } reason) return Result(false, $"Inventory test rejected. {reason}.");
            return Result(false, LastError ?? "Inventory delivery was not confirmed. Check the sender connection and session log.");
        }
        catch (TimeoutException) { return Result(false, "The Inventory check timed out. No key was sent."); }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
        {
            return Result(false, "Inventory test unavailable. " + error.Message);
        }
        finally { inventoryTestPending = false; }
    }
}
