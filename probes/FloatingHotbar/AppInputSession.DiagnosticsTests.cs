using System.Text.Json;
using TeamBar;

internal sealed partial class FloatingWorkspace
{
    internal async Task InventoryDiagnosticSelfTest(AppInputSession session, DetectedClient client, Action<bool, string> check)
    {
        if (backend == null || Path.GetFileName(live.Controller) != "BarUiTestController.exe" || !session.UsesWorkspace(this))
            throw new InvalidOperationException("Inventory tests require the input-free test controller.");
        var original = readInventoryTest;
        var originalWindow = inventoryWindowAvailable;
        var expected = new InventoryKey("Ctrl+I", "Fixture Inventory binding");
        long first = sequence;
        Task<(bool Ok, string Message)> Test() => session.TestInventoryAsync(client, expected, () => true);
        try
        {
            readInventoryTest = _ => (ShortcutFocus.Game, expected);
            inventoryWindowAvailable = (_, _) => false;
            check(!(await Test()).Ok, "The diagnostic rejects minimized or unavailable game windows.");
            inventoryWindowAvailable = (_, _) => true;
            foreach (var old in new[] { client with { Window = 45 }, client with { StartedUtcTicks = 123 },
                client with { ProcessId = 0 }, client with { UserAssigned = true }, client with { Character = new("Changed", 2, 130) },
                client with { Character = client.Character with { ClassId = 3 } } })
                check(!(await session.TestInventoryAsync(old, expected, () => true)).Ok,
                    "Inventory rejects stale and manually assigned clients before reading their settings.");
            using (GameDataAccess.FixtureScope(false))
                check((await Test()).Message.Contains("Screen Detection is off"), "The diagnostic explains how to enable detection.");
            using (EqUiInputPause.Enter())
                check(!(await Test()).Ok, "The diagnostic respects the UI command pause.");
            using (ReserveGroupInput())
                check(!(await Test()).Ok, "The diagnostic never interrupts a group command.");
            assistRepeat = new("assist-test", ActionSequenceSettings.DefaultRepeatInterval, 0, false, client, () => true, (_, _) => null);
            try { check(!(await Test()).Ok, "Even a sleeping Assist repeat prevents an Inventory test."); }
            finally { assistRepeat = null; }
            foreach (var focus in new[] { ShortcutFocus.Blocked, ShortcutFocus.Chat, ShortcutFocus.Loading })
            {
                readInventoryTest = _ => (focus, expected);
                check(!(await Test()).Ok, "The diagnostic never types Inventory in chat or with unknown focus.");
            }
            foreach (var changed in new[] { expected with { Key = null }, expected with { Key = "I" }, expected with { IsDefault = true } })
            {
                readInventoryTest = _ => (ShortcutFocus.Game, changed);
                check(!(await Test()).Ok, "An unavailable, changed or newly inferred Inventory key requires a fresh test.");
            }
            readInventoryTest = _ => (ShortcutFocus.Game, expected);
            int checks = 0;
            check(!(await session.TestInventoryAsync(client, expected, () => ++checks == 1)).Ok && checks > 1 && sequence == first,
                "Losing the selection during preflight cancels the diagnostic. No denied check sent any tap.");

            var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Observe(JsonElement message)
            {
                if (message.GetProperty("type").GetString() == "accepted") accepted.TrySetResult();
            }
            backend.Message += Observe;
            backend.Send("hold-completions");
            var attempt = Test();
            try
            {
                await accepted.Task.WaitAsync(TimeSpan.FromSeconds(3));
                check(tapInFlight && !attempt.IsCompleted && !(await Test()).Ok,
                    "Acceptance alone cannot complete the diagnostic or allow a duplicate test.");
            }
            finally
            {
                backend.Message -= Observe;
                backend.Send("release-completions");
            }
            check((await attempt.WaitAsync(TimeSpan.FromSeconds(4))).Ok && !busy && !tapInFlight && sequence == first + 1,
                "One Inventory chord finishes only after the isolated sender acknowledges its release.");
        }
        finally { readInventoryTest = original; inventoryWindowAvailable = originalWindow; }
    }

    internal static void CheckInventoryDiagnosticLog(JsonElement[] entries, DetectedClient client, Action<bool, string> check)
    {
        JsonElement[] Data(string kind) => entries.Where(e => e.GetProperty("kind").GetString() == kind)
            .Select(e => e.GetProperty("data")).ToArray();
        long id = Data("inventory_test_requested").Single().GetProperty("id").GetInt64();
        var target = Data("sequence_step").Single(step => step.GetProperty("id").GetInt64() == id)
            .GetProperty("targets").EnumerateArray().Single();
        check(target.GetProperty("ProcessId").GetInt32() == client.ProcessId && target.GetProperty("Scan").GetInt32() == InputKeys.Scan("I")
            && target.GetProperty("Modifiers").GetInt32() == 2 && Data("inventory_test_result").Single(result =>
                result.GetProperty("ok").GetBoolean()).GetProperty("id").GetInt64() == id,
            "The diagnostic log identifies a single Ctrl+I recipient and correlates its delivery by tap ID.");
    }
}
