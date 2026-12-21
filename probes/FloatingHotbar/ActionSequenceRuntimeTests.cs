using System.Text.Json;

internal static class ActionSequenceRuntimeTests
{
    internal static void Run(string output)
    {
        var checks = new List<string>();
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks.Add(message); }
        var first = new RoutedTap(1, "one", "One", "Alt+1", 2, 4) { PauseAfterMilliseconds = 5000 };
        var other = new RoutedTap(2, "two", "Two", "Alt+2", 3, 4) { PauseAfterMilliseconds = 4000 };
        var plan = new ScheduledTapSequence([first, first with { Key = "Alt+3" }, other, other with { Key = "Alt+4" }]);
        Check(plan.TakeReady(1000).Length == 2 && plan.InFlight, "Initial fan-out sends exactly one action per character.");
        bool refused = false; try { plan.TakeReady(2000); } catch (InvalidOperationException) { refused = true; }
        Check(refused, "An unacknowledged action cannot be followed by another action.");
        plan.Acknowledge(2000);
        Check(plan.TakeReady(5999).Length == 0 && plan.Count == 1, "Pauses start at release acknowledgement, not at send time.");
        Check(plan.TakeReady(6000).Single().ProcessId == 2, "A shorter recipient pause finishes independently.");
        plan.Acknowledge(6100);
        Check(plan.TakeReady(6999).Length == 0, "Another recipient cannot shorten a five-second pause.");
        Check(plan.TakeReady(7000).Single().ProcessId == 1, "Five-second pause releases only its configured next action.");
        plan.Acknowledge(7100);
        Check(plan.Count == 0 && !plan.InFlight && plan.TakeReady(999999).Length == 0, "Final pauses do not repeat actions or keep the sequence running.");
        plan = new([first, first, other, other]); plan.TakeReady(0); plan.Acknowledge(10); plan.Stop(1);
        Check(plan.TakeReady(5010).Single().ProcessId == 2, "Stopping one recipient preserves another recipient's sequence.");
        plan.Clear(); Check(plan.Count == 0 && plan.TakeReady(long.MaxValue).Length == 0, "Cancellation discards every future action permanently.");

        TeamBar.InputConnectionProblemsTests.Run(Check);
        var now = DateTimeOffset.UtcNow;
        var client = new DetectedClient(1, 100, 1, 0, new("Fixture", 10, 130));
        var npc = new ObservedTarget(25, "Target", 130, 1, "NPC") { IsPlayerPet = false };
        var capture = new TargetCapture(1, Guid.NewGuid(), now, client.ClientChannel, client.BuildSha256,
            "fixture", "selected-target", 1, 100, "Fixture", "Shaman", new(1, "fixture", "Fixture"), npc, "fixture");
        var harmful = first with { TargetRequirement = TargetRequirement.Detrimental, StopOnTargetChange = true };
        bool Matches(TargetCapture value, RoutedTap? action = null, TargetCapture? original = null) =>
            ActionSequenceTargetGuard.Matches(client, action ?? harmful, value, original, now);
        Check(Matches(capture), "An ordinary NPC permits an NPC-only sequence.");
        var player = capture with { Target = npc with { RawType = 0, Type = "Player", IsPlayerPet = null } };
        Check(!Matches(player), "A player target rejects the NPC-only button before dispatch.");
        var friendly = harmful with { TargetRequirement = TargetRequirement.Beneficial };
        Check(Matches(player, friendly), "Players are accepted by the friendly target choice.");
        var pet = capture with { Target = npc with { IsPlayerPet = true } };
        Check(Matches(pet, friendly) && !Matches(pet), "Player pets are friendly and excluded from NPC-only actions.");
        var unknownPet = capture with { Target = npc with { IsPlayerPet = null } };
        Check(!Matches(unknownPet) && !Matches(unknownPet, friendly), "Unverified pet ownership cannot authorize either filtered action.");
        Check(!Matches(capture with { Target = null }, original: capture), "Losing the target stops the sequence.");
        Check(!Matches(capture with { Target = npc with { RawType = 2, Type = "Corpse" } }, original: capture), "A corpse stops the sequence even when its spawn ID remains unchanged.");
        Check(!Matches(capture with { Target = npc with { SpawnId = 26 } }, original: capture), "A new spawn stops the sequence.");
        Check(!Matches(capture with { Target = npc with { Name = "Different" } }, original: capture), "A reused spawn ID with another name cannot continue the sequence.");
        Check(!Matches(capture with { Zone = new(2, "other", "Other") }, original: capture), "Zoning stops the original sequence.");
        Check(!Matches(capture with { ProcessStartedUtcTicks = 101 }), "A recycled process cannot authorize an action.");
        Check(!Matches(capture with { CharacterClass = "Cleric" }), "A different persona cannot authorize the shaman sequence.");
        Check(!Matches(capture with { BuildSha256 = new('a', 64) }), "A mismatched game build reading cannot authorize input.");
        Check(!Matches(capture with { ObservedAtUtc = now.AddSeconds(-2) }), "Stale target snapshots are refused.");
        Check(Matches(capture with { Target = npc with { SpawnId = 26 } }, harmful with { StopOnTargetChange = false }, capture),
            "Turning off stop-on-change permits another target of the allowed type.");
        Check(!ActionSequenceTargetGuard.Required(first), "Legacy unfiltered buttons need no target reading.");
        ActionTargetFailure Failure(TargetCapture value, RoutedTap? action = null, TargetCapture? original = null) =>
            ActionSequenceTargetGuard.Failure(client, action ?? harmful, value, original, now);
        foreach (var (value, expected) in new[]
        {
            (capture with { ObservedAtUtc = now.AddSeconds(1) }, ActionTargetFailure.SnapshotFuture),
            (capture with { ObservedAtUtc = now.AddSeconds(-2) }, ActionTargetFailure.SnapshotStale),
            (capture with { ProcessStartedUtcTicks = 101 }, ActionTargetFailure.ProcessChanged),
            (capture with { CharacterClass = "Cleric" }, ActionTargetFailure.CharacterChanged),
            (capture with { BuildSha256 = new('a', 64) }, ActionTargetFailure.BuildChanged),
            (capture with { Target = null }, ActionTargetFailure.NoTarget),
            (capture with { Target = npc with { RawType = 2 } }, ActionTargetFailure.TargetNotLiving),
            (capture with { Target = npc with { SpawnId = 0 } }, ActionTargetFailure.InvalidTarget),
            (unknownPet, ActionTargetFailure.PetOwnershipUnknown),
            (player, ActionTargetFailure.TargetTypeMismatch)
        }) Check(Failure(value) == expected && !Matches(value), "Target rejection has a specific diagnostic without authorizing input: " + expected);
        Check(Failure(capture with { Target = npc with { SpawnId = 26 } }, original: capture) == ActionTargetFailure.TargetChanged,
            "Target-change diagnostics remain distinct from unavailable or mismatched target types.");
        Check(Failure(capture) == ActionTargetFailure.None && Failure(player, friendly) == ActionTargetFailure.None,
            "Successful target checks produce no stop reason.");
        var waiting = harmful with { StopOnTargetChange = false };
        ActionTargetFailure[] waits = [ActionTargetFailure.NoTarget, ActionTargetFailure.TargetNotLiving, ActionTargetFailure.InvalidTarget,
            ActionTargetFailure.PetOwnershipUnknown, ActionTargetFailure.TargetTypeMismatch, ActionTargetFailure.ReadFailed, ActionTargetFailure.SnapshotFuture, ActionTargetFailure.SnapshotStale];
        Check(Enum.GetValues<ActionTargetFailure>().All(f => ActionSequenceTargetGuard.CanWait(waiting, f, 1) == waits.Contains(f)
            && !ActionSequenceTargetGuard.CanWait(harmful, f, 1)), "Only a missing or unsuitable target or an unusable reading can be waited out, and never with stop-on-change.");
        Check(waits.All(f => ActionSequenceTargetGuard.CanWait(waiting, f, 10) && ActionSequenceTargetGuard.CanWait(waiting, f, 11) != ActionSequenceTargetGuard.Unreadable(f)),
            "A reader that stays broken still stops the repeat, but a missing target never does.");
        TeamBar.KeySharingTests.Run(Check);
        TeamBar.PassThroughSettingsTests.Run(Check);
        ActionTargetReaderTests.Run(Check);
        Task.Run(() => GroupCommandTests.Run(Check)).GetAwaiter().GetResult();
        CollectorFormat.WriteNew(output, new { passed = true, checks, gameInput = false, processMemoryRead = false });
    }
}
