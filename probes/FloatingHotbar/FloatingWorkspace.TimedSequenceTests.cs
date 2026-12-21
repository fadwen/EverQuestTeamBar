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
        ReadPartyKey = (_,slot) => slot == 2 ? "F3" : throw new InvalidDataException("Wrong slot");
        busy = true;
        using var reading = new ManualResetEventSlim(scenario != "preempted");
        ReadActionGroup = _ =>
        {
            if (!reading.Wait(TimeSpan.FromSeconds(3))) throw new InvalidDataException("Member read stalled.");
            return group;
        };
        BeginTapSequence([select, key]);
        if (scenario == "preempted")
        {
            using var hold = ReserveGroupInput();
            reading.Set();
            EditionWait(() => !hold.Draining);
            StandaloneTests.Check(sequence == 0 && activeRun.Selecting.Count == 0,
                "A shortcut during member lookup cannot mark an unsent selection as pending.");
        }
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
        int expected = initial + (scenario is "select" or "targeted" or "preempted" ? 1 : 0);
        StandaloneTests.Check(!Failed && sequence == expected, "Unexpected follow-up after member targeting: " + scenario);
        Write("member_step_test_pass", new { scenario, gameInput = false });
        Close();
    }

    internal void MemberRepeatTest(string scenario)
    {
        static void Check(bool ok, string message) => StandaloneTests.Check(ok, message);
        using var permissions = TeamBar.GameDataAccess.FixtureScope(true);
        Start(); EditionWait(() => Ready);
        timer.Stop(); placementTimer.Stop(); deliveryTimer.Stop();
        long now = 20000; TapClock = () => now; ChooseRepeatDelay = _ => 1000;
        var key = surfaces[0].Taps[0][0] with { TargetRequirement = TargetRequirement.Beneficial };
        var select = key with { TargetMember = "Oak", Key = "Target Oak", Scan = 0, PauseAfterMilliseconds = 500 };
        ObservedTarget? oak = new(2, "Oak", 130, 0, "Player"), target = scenario == "first" ? null : oak;
        TeamBar.GroupSnapshot group = new(new(5,"forest","Forest"),new("Runa",1),[new("Other",3),new("Oak",2)],null);
        ReadActionGroup = _ => group with { Target = target };
        ReadPartyKey = (_,slot) => slot == 2 ? "F3" : throw new InvalidDataException("Wrong slot");
        ReadActionTarget = (client, _) => new(1, Guid.NewGuid(), DateTimeOffset.UtcNow, client.ClientChannel, client.BuildSha256,
            "fixture", "selected-target", client.ProcessId, client.StartedUtcTicks, client.Character.Name, client.Character.Class,
            new(5, "forest", "Forest"), target, "fixture");
        const string repeating = "Repeating · click the button to stop", waiting = "Repeating · waiting for a matching target";
        void Step(int elapsed) { now += elapsed; CheckDelivery(); EditionWait(() => !sequenceReadPending && !tapInFlight); }
        busy = true; BeginTapSequence(scenario == "first" ? [select, key] : [key, select, key], actionKey: "member", repeat: true);
        Step(0);
        if (scenario == "first")
        {
            Check(sequence == 1, "The repeat starts by selecting the named member.");
            target = oak; Step(100); Step(500);
            Check(sequence == 2, "The key follows the confirmed member.");
            target = null; Step(100);
            Check(sequence == 2 && status == repeating, "A repeat that starts by selecting a member never waits for a target.");
            Step(900);
            Check(sequence == 3 && repeatingActionKey == "member", "The next cycle selects the member again after its target is lost.");
            target = oak; Step(100);
            Check(sequence == 3 && status == repeating, "Confirming the member ends the wait before the next key is due.");
            Step(500);
            Check(sequence == 4 && repeatingActionKey == "member", "The key is sent again after the member is confirmed.");
        }
        else
        {
            Step(100); Step(500);
            Check(sequence == 2, "A member that is already targeted needs no selection key.");
            target = null; for (int i = 0; i < 3; i++) Step(1000);
            Check(sequence == 2 && repeatingActionKey == "member" && status == waiting,
                "A later member selection is skipped with its cycle, and the repeat stays on.");
            target = oak; Step(1000); Step(100); Step(500);
            Check(sequence == 4 && repeatingActionKey == "member", "The whole sequence resumes once a target matches.");
        }
        Check(!Failed, "Member repeats cannot fail the sender.");
        StopRepeating("member"); EditionWait(() => !busy && !cancelInFlight);
        Write("member_repeat_test_pass", new { scenario, gameInput = false }); Close();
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
