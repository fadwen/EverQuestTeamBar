using TeamBar;

internal sealed partial class FloatingWorkspace
{
    internal void DrainInputFixture() => EditionWait(() => !sequenceReadPending);

    internal void RepeatSelfTest(string scenario)
    {
        static void Check(bool ok, string message) => StandaloneTests.Check(ok, message);
        using var permissions = GameDataAccess.FixtureScope(true);
        Start(); EditionWait(() => Ready);
        timer.Stop(); placementTimer.Stop(); deliveryTimer.Stop();
        long now = 10000; TapClock = ControlClock = () => now;
        int choices = 0; ChooseRepeatDelay = range => ++choices % 2 == 1 ? range.MinimumMilliseconds : range.MaximumMilliseconds;
        var surface = surfaces[0];
        var first = surface.Taps[0][0];
        surface.Taps[0] = [first with { RepeatInterval = new(1000, 2000) }];
        void Down(int index = 0)
        {
            var bounds = FloatingPainter.ActionBounds(index, MovementHandle(surface));
            var point = PointToClient(new(surface.Bounds.Left + (int)((bounds.Left + bounds.Width / 2) * scale),
                surface.Bounds.Top + (int)((bounds.Top + bounds.Height / 2) * scale)));
            OnMouseDown(new(MouseButtons.Left, 1, point.X, point.Y, 0));
        }
        void Up(int index = 0)
        {
            var bounds = FloatingPainter.ActionBounds(index, MovementHandle(surface));
            var point = PointToClient(new(surface.Bounds.Left + (int)((bounds.Left + bounds.Width / 2) * scale),
                surface.Bounds.Top + (int)((bounds.Top + bounds.Height / 2) * scale)));
            OnMouseUp(new(MouseButtons.Left, 1, point.X, point.Y, 0));
        }
        void Click(int duration) { Down(); now += duration; Up(); }
        string key = ActionKey(surface, 0);
        if (scenario == "gesture")
        {
            var measured = System.Diagnostics.Stopwatch.StartNew();
            Click(599); EditionWait(() => !busy);
            double shortClickCompletionMilliseconds = measured.Elapsed.TotalMilliseconds;
            Check(sequence == 1 && choices == 0 && repeatingActionKey is null,
                "A short click remains one-shot even with a saved repeat interval.");
            Down(); now += 600; CheckDelivery();
            EditionWait(() => !tapInFlight);
            Check(sequence == 2 && busy && repeatingActionKey == key && heldRepeatStarted,
                "Holding starts repeat and its visible indicator before mouse release.");
            Up(); EditionWait(() => !tapInFlight);
            Check(sequence == 2 && busy && repeatingActionKey == key && choices == 1,
                "Releasing a hold that already started does not stop or duplicate its cycle.");
            now += 999; CheckDelivery(); Check(sequence == 2, "The fastest repeat cannot fire in less than one second.");
            now++; CheckDelivery(); EditionWait(() => !tapInFlight);
            Check(sequence == 3 && choices == 2, "A repeat runs after its first interval and chooses a fresh next delay.");
            now += 1999; CheckDelivery(); Check(sequence == 3, "The independently sampled second delay must be respected.");
            now++; CheckDelivery(); EditionWait(() => !tapInFlight);
            Check(sequence == 4 && choices == 3, "The complete button runs on each subsequent repeat.");
            measured.Restart(); Click(0); EditionWait(() => !cancelInFlight && !busy);
            double stopCompletionMilliseconds = measured.Elapsed.TotalMilliseconds;
            now += 60000; CheckDelivery();
            Check(sequence == 4 && repeatingActionKey is null && !Failed, "A second click stops repeat without sending another action or replaying it.");
            Write("input_fixture_timing", new { scenario, shortClickCompletionMilliseconds, stopCompletionMilliseconds,
                simulatedGestureClock = true, nativeController = "input-free", gameInput = false });
        }
        else if (scenario == "held-cancel")
        {
            Down(); now += 1000; ClearCapturedClick(); Up(); CheckDelivery();
            Check(sequence == 0 && repeatingActionKey is null, "A cancelled captured long click cannot start a repeat.");
        }
        else if (scenario == "stop-in-flight")
        {
            Click(600);
            Check(tapInFlight && busy, "The first native tap is pending before the stop gesture.");
            Click(0); Check(repeatingActionKey is null && remainingTaps.Count == 0, "Stop clears future repeat cycles immediately.");
            EditionWait(() => !busy && !cancelInFlight);
            now += 10000; CheckDelivery(); Check(sequence == 1 && !Failed, "An in-flight stop drains release acknowledgements without another cycle.");
        }
        else if (scenario == "configuration")
        {
            Click(600); EditionWait(() => !tapInFlight);
            QueueConfiguration(surface.Path + ".repeat", live.Team, appliedButtons);
            Check(repeatingActionKey is null && remainingTaps.Count == 0, "Editing configuration cancels a repeat instead of waiting forever to apply.");
            EditionWait(() => !cancelInFlight && !busy);
            now += 10000; CheckDelivery(); Check(sequence == 1, "Applying configuration never restarts repetition.");
        }
        else if (scenario == "target-change" || scenario == "target-unavailable")
        {
            var client = current[0];
            var capture = new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow, client.ClientChannel, client.BuildSha256,
                "fixture", "selected-target", client.ProcessId, client.StartedUtcTicks, client.Character.Name, client.Character.Class,
                new(1, "fixture", "Fixture"), new(12, "Target", 130, 1, "NPC"), "fixture");
            bool unavailable = false;
            ReadActionTarget = (_, _) => unavailable ? throw new IOException("Fixture unavailable") : capture with { ObservedAtUtc = DateTimeOffset.UtcNow };
            surface.Taps[0] = [surface.Taps[0][0] with { StopOnTargetChange = true }];
            Click(600); EditionWait(() => sequence == 1 && !tapInFlight);
            now += 1000; CheckDelivery(); EditionWait(() => sequence == 2 && !tapInFlight);
            if (scenario == "target-change") capture = capture with { Target = capture.Target! with { SpawnId = 13 } };
            else unavailable = true;
            now += 100; CheckDelivery(); EditionWait(() => !busy);
            Check(sequence == 2 && repeatingActionKey is null, "Target invalidation stops repeat between cycles using the original target baseline.");
            Check(status == "Repeat stopped · " + (scenario == "target-change" ? "target or zone changed" : "target reading failed"),
                "The final repeat status retains the specific target-change or reader-failure explanation.");
            unavailable = false; now += 10000; CheckDelivery(); Check(sequence == 2, "Recovered target data does not restart a stopped repeat.");
        }
        else if (scenario == "target-wait")
        {
            var npc = new ObservedTarget(12, "Target", 130, 1, "NPC") { IsPlayerPet = false };
            var corpse = npc with { RawType = 2, Type = "Corpse" };
            var targets = current.ToDictionary(c => c.ProcessId, _ => (ObservedTarget?)npc);
            bool unavailable = false; var age = TimeSpan.Zero;
            ReadActionTarget = (client, _) => unavailable ? throw new InvalidDataException("Fixture unavailable")
                : new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow - age, client.ClientChannel, client.BuildSha256,
                    "fixture", "selected-target", client.ProcessId, client.StartedUtcTicks, client.Character.Name, client.Character.Class,
                    new(1, "fixture", "Fixture"), targets[client.ProcessId], "fixture");
            var peer = surface.Taps[1][0];
            surface.Taps[0] = new[] { first, peer }.Select(t => t with { RepeatInterval = new(1000, 1000), TargetRequirement = TargetRequirement.Detrimental }).ToArray();
            void Cycle() { now += 1000; CheckDelivery(); EditionWait(() => !tapInFlight && !sequenceReadPending); }
            Click(600); EditionWait(() => sequence == 1 && !tapInFlight && !sequenceReadPending);
            targets[first.ProcessId] = corpse; Cycle();
            Check(sequence == 2 && repeatingActionKey == key && status != "Repeating · waiting for a matching target",
                "A kill cannot stop the recipient's peer.");
            targets[peer.ProcessId] = null; Cycle(); Cycle();
            Check(sequence == 2 && busy && repeatingActionKey == key && status == "Repeating · waiting for a matching target",
                "A repeat without any matching target sends nothing and stays on.");
            targets[first.ProcessId] = targets[peer.ProcessId] = npc with { SpawnId = 13 }; Cycle();
            Check(sequence == 3 && repeatingActionKey == key, "The next living NPC resumes the repeat.");
            unavailable = true; Cycle(); unavailable = false; Cycle();
            Check(sequence == 4 && repeatingActionKey == key, "One failed reading skips a cycle without ending the repeat.");
            age = TimeSpan.FromSeconds(2); Cycle(); age = TimeSpan.Zero; Cycle();
            Check(sequence == 5 && repeatingActionKey == key, "One stale reading skips a cycle without ending the repeat.");
            unavailable = true;
            for (int i = 0; i < 10; i++) { now += 100; CheckDelivery(); EditionWait(() => !sequenceReadPending); }
            Check(sequence == 5 && repeatingActionKey == key, "Brief reader trouble cannot end the repeat.");
            now += 100; CheckDelivery(); EditionWait(() => !busy);
            Check(sequence == 5 && status == "Repeat stopped · target reading failed", "A reader that stays broken ends the repeat with its reason.");
        }
        else if (scenario.StartsWith("manual-", StringComparison.Ordinal))
        {
            var client = current[0];
            var capture = new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow, client.ClientChannel, client.BuildSha256,
                "fixture", "selected-target", client.ProcessId, client.StartedUtcTicks, client.Character.Name, client.Character.Class,
                new(1, "fixture", "Fixture"), new(12, "Target", 130, 1, "NPC"), "fixture");
            if (scenario == "manual-target-change") surface.Taps[0] = [first with { StopOnTargetChange = true }];
            ReadActionTarget = (_, _) => capture with { ObservedAtUtc = DateTimeOffset.UtcNow };
            var manual = surface.Taps[1][0] with { PauseAfterMilliseconds = 5000 };
            surface.Taps[1] = [manual, manual with { Key = "3", Scan = InputKeys.Scan("3"), PauseAfterMilliseconds = 0 }];
            Check(manual.ProcessId != first.ProcessId, "Manual fixture addresses a different character.");
            Click(600);
            if (scenario != "manual-in-flight") EditionWait(() => sequence == 1 && !tapInFlight);
            else Check(tapInFlight, "The repeat key is still awaiting its release acknowledgement.");
            Down(1); Up(1);
            EditionWait(() => sequence == 2 && !tapInFlight && !sequenceReadPending);
            Check(repeatingActionKey == key && sequenceRuns.Count == 2 && activeRun.Plan.ActiveRecipients.Single().ProcessId == manual.ProcessId,
                "A normal other-character click runs during repeat without losing either sequence.");
            if (scenario == "manual-stop")
            {
                Click(0);
                Check(repeatingActionKey is null && busy && !cancelInFlight && sequenceRuns.Count == 1,
                    "Stopping repeat leaves the manually requested sequence running.");
            }
            else if (scenario == "manual-target-change")
            {
                capture = capture with { Target = capture.Target! with { SpawnId = 13 } };
                now += 100; CheckDelivery(); EditionWait(() => !sequenceReadPending);
                Check(repeatingActionKey is null && busy && sequenceRuns.Count == 1,
                    "Repeat target changes are monitored while another character's manual sequence is paused.");
                capture = capture with { Target = capture.Target! with { SpawnId = 12 } };
            }
            else if (scenario == "manual-cancel")
            {
                CancelPendingInput("Interleaved cancellation fixture"); EditionWait(() => !cancelInFlight && !busy);
                now += 10000; CheckDelivery();
                Check(sequence == 2 && sequenceRuns.Count == 0 && repeatingActionKey is null,
                    "Cancellation drops all queued and repeating work without automatic replay.");
                Close(); return;
            }
            else
            {
                now += 1000; CheckDelivery(); EditionWait(() => sequence == 3 && !tapInFlight);
                Check(repeatingActionKey == key, "Repeat continues while another character's sequence is paused.");
            }
            long before = sequence;
            now += 5000; CheckDelivery(); EditionWait(() => sequence >= before + 1 && !tapInFlight && !sequenceReadPending);
            Check(sequenceRuns.All(r => r == repeatRun), "The manual sequence completes in order without becoming a repeat.");
            if (repeatingActionKey is not null) { Click(0); EditionWait(() => !busy && !cancelInFlight); }
            long stopped = sequence;
            now += 10000; CheckDelivery(); Check(sequence == stopped && !busy && !Failed,
                "Stopped repeat and finished manual actions cannot restart.");
        }
        else if (scenario is "source-pending" or "source-read-error")
        {
            bool unavailable = false;
            bool SourceValid()
            {
                if (!unavailable) return true;
                if (scenario == "source-pending") throw new InputSettingsPendingException();
                throw new InputSettingsReadException(new InvalidDataException("Fixture invalid saved settings"));
            }
            busy = true; BeginTapSequence(surface.Taps[0], actionKey: key, repeat: true, sourceValid: SourceValid);
            EditionWait(() => !tapInFlight); unavailable = true;
            now += 1000; CheckDelivery();
            Check(sequence == 1 && !Failed && connected, "Settings refresh problems cannot fail the native sender.");
            if (scenario == "source-pending")
            {
                Check(busy && repeatingActionKey == key, "A pending save keeps repeat enabled without sending from a stale snapshot.");
                unavailable = false; now += 100; CheckDelivery(); EditionWait(() => sequence == 2 && !tapInFlight);
                Check(repeatingActionKey == key, "The same repeat continues when an unchanged settings snapshot is ready.");
                StopRepeating(key); EditionWait(() => !busy);
            }
            else
            {
                EditionWait(() => !busy && !cancelInFlight);
                unavailable = false; now += 10000; CheckDelivery();
                Check(sequence == 1 && repeatingActionKey is null && !Failed,
                    "Invalid saved mappings stop the old repeat without disconnecting or replaying input.");
                Check(status.Contains("Saved input settings are unavailable", StringComparison.Ordinal),
                    "The settings failure explanation survives native cancellation acknowledgement.");
            }
        }
        else if (scenario.StartsWith("delivery-", StringComparison.Ordinal))
        {
            // Simulate the native outcome before publishing any fixture command.
            // This reproduces partial fan-out without racing a successful reply.
            var peer = surface.Taps[1][0] with { RepeatInterval = new(1000, 2000) };
            var repeating = surface.Taps[0][0];
            if (scenario == "delivery-target")
            {
                repeating = repeating with { StopOnTargetChange = true };
                peer = peer with { StopOnTargetChange = true };
            }
            remainingTaps = new([repeating, peer], _ => 1000);
            repeatRun = activeRun; repeatingActionKey = key;
            if (scenario == "delivery-target")
            {
                foreach (var client in current)
                    activeRun.Targets[client.ProcessId] = new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow,
                        client.ClientChannel, client.BuildSha256, "fixture", "selected-target", client.ProcessId,
                        client.StartedUtcTicks, client.Character.Name, client.Character.Class, new(1, "fixture", "Fixture"),
                        new(12, "Original target", 130, 1, "NPC"), "fixture");
                ReadActionTarget = (client, _) => activeRun.Targets[client.ProcessId] with
                    { ObservedAtUtc = DateTimeOffset.UtcNow, Target = new(13, "Changed target", 130, 1, "NPC") };
            }
            busy = tapInFlight = true; sequence = 100; pendingSince = now;
            remainingTaps.TakeReady(now);
            void Result(int code) => Receive(System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                type = "complete", id = sequence, ok = false,
                targets = new[] { new { pid = repeating.ProcessId, result = 1 }, new { pid = peer.ProcessId, result = code } }
            }));
            if (scenario == "delivery-modifier")
                Receive(System.Text.Json.JsonSerializer.SerializeToElement(new { type = "rejected", id = sequence, reason = "Release modifier keys first" }));
            else Result(2);
            Check(busy && !tapInFlight && connected && !Failed && repeatingActionKey == key,
                "An undelivered repeat or modifier preflight rejection retains the active repeat and sender.");
            Check(remainingTaps.NextReadyAt == now + 1000, "A transient delivery problem waits a second before retrying.");
            if (scenario == "delivery-target")
            {
                now += 100; CheckDelivery(); EditionWait(() => !busy);
                Check(sequence == 100 && repeatingActionKey is null && !Failed,
                    "A target change during retry backoff stops the repeat before another send.");
            }
            else if (scenario == "delivery-stop")
            {
                StopRepeating(key); now += 10000; CheckDelivery();
                Check(!busy && repeatingActionKey is null && sequence == 100, "A click during delivery backoff permanently stops the repeat.");
            }
            else if (scenario == "delivery-exhausted")
            {
                for (int attempt = 2; attempt <= 5; attempt++)
                {
                    now += 1000; var retry = remainingTaps.TakeReady(now);
                    Check(retry.Length == 1 && retry[0].ProcessId == peer.ProcessId, "Repeated expiration never replays the successful peer.");
                    tapInFlight = true; sequence++;
                    Receive(System.Text.Json.JsonSerializer.SerializeToElement(new { type = "complete", id = sequence, ok = false,
                        targets = new[] { new { pid = peer.ProcessId, result = 2 } } }));
                }
                Check(!busy && !Failed && connected && repeatingActionKey is null && status.Contains("unavailable"),
                    "Persistent undelivered input stops with an explanation while leaving the sender connected.");
            }
            else if (scenario == "delivery-manual")
            {
                Down(1); Up(1); EditionWait(() => sequence == 101 && !tapInFlight);
                Check(repeatingActionKey == key && repeatRun!.DeliveryRetries == 1,
                    "A manual button runs during retry backoff without cancelling repeat or resetting its retry limit.");
                now += 1000; CheckDelivery(); EditionWait(() => sequence == 102 && !tapInFlight);
                Check(repeatingActionKey == key && repeatRun!.DeliveryRetries == 0,
                    "The deferred repeat resumes after the manual action finishes.");
                StopRepeating(key); EditionWait(() => !busy);
            }
            else
            {
                now += 999; CheckDelivery(); Check(sequence == 100, "The retry cannot run before its backoff expires.");
                now++; CheckDelivery(); EditionWait(() => sequence == 101 && !tapInFlight);
                Check(!Failed && repeatingActionKey == key && activeRun.DeliveryRetries == 0,
                    "A successful retried action continues the same repeat and clears the failure streak.");
                StopRepeating(key); EditionWait(() => !busy);
            }
        }
        else if (scenario == "source-change")
        {
            bool valid = true;
            busy = true; BeginTapSequence(surface.Taps[0], actionKey: key, repeat: true, sourceValid: () => valid);
            EditionWait(() => !tapInFlight); valid = false;
            now += 1000; CheckDelivery(); EditionWait(() => !busy && !cancelInFlight);
            Check(sequence == 1 && repeatingActionKey is null, "A changed source definition cannot continue a repeated action.");
        }
        else if (scenario == "target-read-count")
        {
            var client = current[0]; int captures = 0;
            var capture = new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow, client.ClientChannel, client.BuildSha256,
                "fixture", "selected-target", client.ProcessId, client.StartedUtcTicks, client.Character.Name, client.Character.Class,
                new(1, "fixture", "Fixture"), new(12, "Target", 130, 1, "NPC"), "fixture");
            ReadActionTarget = (_, _) => { Interlocked.Increment(ref captures); return capture with { ObservedAtUtc = DateTimeOffset.UtcNow }; };
            var guarded = first with { StopOnTargetChange = true };
            busy = true; BeginTapSequence([guarded], actionKey: key, repeat: true);
            EditionWait(() => sequence == 1 && !tapInFlight && !sequenceReadPending);
            BeginTapSequence([guarded with { PauseAfterMilliseconds = 5000 }, guarded]);
            EditionWait(() => sequence == 2 && !tapInFlight && !sequenceReadPending);
            Check(sequenceRuns.Count == 2, "Read-count fixture retains a manual sequence and repeat for the same recipient.");
            captures = 0; now += 100;
            var measured = System.Diagnostics.Stopwatch.StartNew();
            CheckDelivery(); EditionWait(() => !sequenceReadPending);
            Check(captures is >= 1 and <= 2 && sequence == 2,
                "An idle guarded check captures fresh target evidence without dispatching a paused action.");
            Write("input_fixture_read_count", new { guardedRuns = 2, uniqueRecipients = 1, captures,
                elapsedMilliseconds = measured.Elapsed.TotalMilliseconds, source = "synthetic capture delegate", gameInput = false });
            CancelPendingInput("Read-count fixture complete"); EditionWait(() => !busy && !cancelInFlight);
        }
        else throw new InvalidOperationException("Unknown repeat fixture.");
        Write("repeat_test_pass", new { scenario, gameInput = false }); Close();
    }
}
