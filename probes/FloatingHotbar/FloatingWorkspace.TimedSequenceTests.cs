internal sealed partial class FloatingWorkspace
{
    internal void MemberSequenceTest(string scenario)
    {
        using var permissions = TeamBar.GameDataAccess.FixtureScope(true);
        Start(); EditionWait(() => Ready);
        long now = 20000; TapClock = () => now;
        var key = surfaces[0].Taps[0][0];
        var select = key with { TargetMember = "Oak", Key = "Target Oak", Scan = 0, PauseAfterMilliseconds = 500 };
        var target = new ObservedTarget(2, "Oak", 130, 0, "Player");
        TeamBar.GroupSnapshot group = new(new(5,"forest","Forest"),new("Runa",1),[new("Other",3),new("Oak",2)],null);
        if (scenario == "missing") group = group with { Members = [] };
        if (scenario == "targeted") group = group with { Target = target };
        ReadActionGroup = _ => group;
        ReadPartyKey = (_,slot) => slot == 2 ? "F3" : throw new InvalidDataException("Wrong slot");
        busy = true;
        BeginTapSequence([select, key]);
        void Wait() => EditionWait(() => !sequenceReadPending && !tapInFlight);
        Wait();
        int initial = scenario is "targeted" or "missing" ? 0 : 1;
        StandaloneTests.Check(sequence == initial && !Failed, "Only one selection key may be sent.");
        if (scenario != "timeout") group = group with { Target = target };
        now += 100; CheckDelivery(); Wait();
        now += 490; CheckDelivery(); Wait();
        if (scenario == "changed") group = group with { Target = null };
        if (scenario == "select") StandaloneTests.Check(sequence == 1, "Named target pause starts on confirmation.");
        now += 1000; CheckDelivery(); Wait();
        now += 250; CheckDelivery(); EditionWait(() => !busy);
        int expected = initial + (scenario is "select" or "targeted" ? 1 : 0);
        StandaloneTests.Check(!Failed && sequence == expected, "Unexpected follow-up after member targeting: " + scenario);
        Write("member_step_test_pass", new { scenario, gameInput = false });
        Close();
    }

    internal void TimedSequenceSelfTest(string scenario)
    {
        static void Check(bool ok, string message) => StandaloneTests.Check(ok, message);
        using var permissions = TeamBar.GameDataAccess.FixtureScope(true);
        Start(); EditionWait(() => Ready);
        long now = 10000; TapClock = () => now;
        var first = surfaces[0].Taps[0][0] with { PauseAfterMilliseconds = 5000 };
        RoutedTap[] taps = [first, first with { Key = "Alt+2", Scan = 3, Modifiers = 4, PauseAfterMilliseconds = 4000 }, first];
        if (scenario == "timing")
        {
            busy = true; BeginTapSequence(taps); EditionWait(() => !tapInFlight);
            Check(busy && sequence == 1, "The first release must enter the configured pause.");
            now += 4999; CheckDelivery();
            Check(!Failed && busy && sequence == 1, "A five-second pause must neither timeout nor send early.");
            now++; CheckDelivery(); EditionWait(() => !tapInFlight);
            Check(sequence == 2 && busy, "The second action must send exactly once after five seconds.");
            now += 3999; CheckDelivery(); Check(sequence == 2, "The second pause must last four seconds.");
            now++; CheckDelivery(); EditionWait(() => !busy);
            Check(sequence == 3 && !Failed, "The finite sequence must finish after its third release.");
            now += 100000; CheckDelivery(); Check(sequence == 3, "Finished sequences must never repeat.");
        }
        else if (scenario == "pause-cancel")
        {
            busy = true; BeginTapSequence(taps); EditionWait(() => !tapInFlight);
            CancelPendingInput("Pause cancellation fixture"); EditionWait(() => !cancelInFlight && !busy);
            now += 100000; CheckDelivery(); Check(sequence == 1 && !Failed, "Cancellation during a pause must discard all later actions.");
        }
        else
        {
            var client = current[0];
            var target = new ObservedTarget(12, "Fixture target", 130, 1, "NPC") { IsPlayerPet = false };
            var capture = new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow, client.ClientChannel, client.BuildSha256,
                "fixture", "selected-target", client.ProcessId, client.StartedUtcTicks, client.Character.Name, client.Character.Class,
                new(1, "fixture", "Fixture"), target, "fixture");
            ReadActionTarget = (_, _) => capture with { ObservedAtUtc = DateTimeOffset.UtcNow };
            taps = taps.Select(t => t with { TargetRequirement = TargetRequirement.Detrimental, StopOnTargetChange = true }).ToArray();
            if (scenario == "wrong-target") capture = capture with { Target = target with { RawType = 0, Type = "Player" } };
            busy = true; BeginTapSequence(taps);
            if (scenario == "wrong-target")
            {
                EditionWait(() => !busy);
                Check(sequence == 0 && !Failed, "An NPC-only button targeting a player must send no keys.");
                capture = capture with { Target = target }; now += 1000; CheckDelivery();
                Check(sequence == 0, "Changing to an eligible target must not replay a rejected click.");
                busy = true; BeginTapSequence(taps); EditionWait(() => sequence == 1 && !tapInFlight);
                Check(busy, "A new explicit click on an eligible target may begin a sequence.");
            }
            else
            {
                EditionWait(() => sequence == 1 && !tapInFlight);
                capture = capture with { Target = scenario == "target-death" ? target with { RawType = 2, Type = "Corpse" }
                    : target with { SpawnId = 13 } };
                now += 100; CheckDelivery(); EditionWait(() => !busy);
                capture = capture with { Target = target }; now += 10000; CheckDelivery();
                Check(sequence == 1 && !Failed, "A target change or death during a pause must permanently cancel later actions.");
            }
        }
        Write("timed_sequence_test_pass", new { scenario, gameInput = false }); Close();
    }
}
