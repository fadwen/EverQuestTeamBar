using TeamBar;

internal sealed partial class FloatingWorkspace
{
    internal void HotbarSequenceSelfTest()
    {
        using var permissions = GameDataAccess.FixtureScope(true);
        Start(); EditionWait(() => Ready);
        long now = 10000;
        TapClock = () => now;
        byte page = 0;
        bool haveReturn = true;
        ReadHotbarBindings = _ =>
        {
            byte[] sample = new byte[11];
            sample[0] = sample[1] = page;
            return new GroupHotbutton.SavedBindings([], ["[KeyMaps]", "KEYMAPPING_HOTPAGE1_3_1=1073741828",
                "KEYMAPPING_HOTPAGE2_3_1=1073741828", "KEYMAPPING_HOTPAGE2_1_1=1073741826", "KEYMAPPING_HOTPAGE1_2_1=1073741827",
                "KEYMAPPING_HOTPAGE1_1_1=" + (haveReturn ? 1073741826 : 0), "KEYMAPPING_HOT1_5_1=268435491"])
                { Pages = HotbarPages.FromReadings(sample, sample) };
        };
        var button = live.Team.Buttons[0];
        var rules = new[] { new HotbarPageStep(1, 3).Key, new HotbarButtonStep(1, 5).Key,
            "Ctrl+G", new HotbarPageStep(1, 1).Key }.Select(key => button.Rules[0] with { Key = key }).ToArray();
        var team = live.Team with { Buttons = [button with { Rules = rules }] };
        Routing.Validate(team, live.Clients);
        var taps = Routing.Resolve(team, button.Id, live.Clients);
        void Wait() => EditionWait(() => !sequenceReadPending && !tapInFlight);
        void Tick() { now += 110; CheckDelivery(); Wait(); }

        busy = true; BeginTapSequence(taps); Wait();
        page = 2;
        Tick(); Tick();
        StandaloneTests.Check(sequence == 4 && busy && !Failed, "The return key was sent after the two actions.");
        now += 1100; Tick();
        StandaloneTests.Check(sequence == 5 && busy && !Failed, "A missed return key is tried once on the same page.");
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(sequence == 5 && !busy && !Failed, "The confirmed retry finishes without replaying earlier actions.");

        busy = true; BeginTapSequence(taps); Wait();
        Tick();
        StandaloneTests.Check(sequence == 6 && busy && !Failed, "Wait for page 3 without resending the key.");
        page = 2;
        Tick(); Tick();
        StandaloneTests.Check(sequence == 9 && busy && !Failed, "Press both actions and wait for the return page.");
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(sequence == 9 && !busy && !Failed, "Verify the return page to finish.");
        haveReturn = false;
        busy = true; BeginTapSequence(taps); Wait(); Tick();
        StandaloneTests.Check(sequence == 9 && !busy && !Failed, "A missing return shortcut must prevent the initial page change.");
        var automatic = Routing.Resolve(team with { Buttons = [button with { Rules = rules[..3], RestoreHotbarPages = true }] },
            button.Id, live.Clients);
        RestoreInputReady = _ => true;
        ReadInputForeground = () => current[0].Window;
        busy = true; BeginTapSequence(automatic); Wait(); Tick();
        StandaloneTests.Check(sequence == 9 && !busy && !Failed, "Missing automatic return key blocks the first page change.");
        haveReturn = true;
        bool typing = true;
        RestoreInputReady = _ => !typing;
        var returns = new List<string>();
        CheckButtonInput = (_, tap) =>
        {
            if (tap.ReturnPageKey != null) returns.Add(tap.Key);
            return null;
        };
        busy = true; BeginTapSequence(automatic); Wait();
        page = 2;
        Tick(); Tick(); Tick();
        StandaloneTests.Check(sequence == 12 && busy && returns.Count == 0, "Finish both actions, then wait for the receiving player to finish typing.");
        typing = false;
        Tick();
        StandaloneTests.Check(sequence == 13 && returns.SequenceEqual(["Shift+1"]), "The automatic return uses the original page key.");
        now += 1100; Tick();
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(sequence == 14 && !busy && !Failed && returns.SequenceEqual(["Shift+1", "Shift+1"]),
            "A missed automatic return retries once and never replays a numbered button or recorded key.");

        ChooseRepeatDelay = _ => 1000;
        busy = true; BeginTapSequence(automatic, actionKey: "return-fixture", repeat: true); Wait();
        page = 2;
        Tick(); Tick(); Tick();
        page = 0;
        Tick();
        StandaloneTests.Check(sequence == 18 && busy && returns[^1] == "Shift+1", "A repeat restores before its next cycle.");
        page = 1;
        now += 1100; Tick();
        page = 2;
        Tick(); Tick(); Tick();
        StandaloneTests.Check(sequence == 22 && returns[^1] == "Shift+2", "The next cycle takes a fresh snapshot of the original page.");
        page = 1;
        Tick();
        StopRepeating("return-fixture");
        StandaloneTests.Check(!busy && !Failed, "Stopping after confirmation sends no extra key.");

        busy = true; BeginTapSequence(automatic); Wait();
        page = 2;
        Tick(); Tick();
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(sequence == 25 && !busy && !Failed, "Manual movement to an unrelated page prevents the automatic return.");

        // Follow holds the sender across several group steps. Two rapid clicks
        // during that hold must remain ordered even between page acknowledgements.
        var selo = automatic[..2];
        var invis = automatic[2] with { RestoreHotbarPages = false };
        var keys = new List<string>();
        CheckButtonInput = (_, tap) => { keys.Add(tap.Key); return null; };
        long start = sequence;
        using (var follow = ReserveGroupInput())
        {
            busy = true;
            BeginTapSequence(selo);
            StandaloneTests.Check(CanStartSequence(false), "Accept Invis while Follow holds the queued Selo button.");
            BeginTapSequence([invis]);
            Tick();
            StandaloneTests.Check(sequence == start && keys.Count == 0, "Neither button interrupts Follow.");
        }
        Wait();
        StandaloneTests.Check(CanStartSequence(false) && sequence == start + 1 && keys.SequenceEqual(["Shift+3"]),
            "After Follow releases, Selo starts alone and another click can still join the queue.");
        Tick();
        StandaloneTests.Check(sequence == start + 1, "Invis waits while Selo's page switch is unconfirmed.");
        page = 2;
        Tick(); Tick(); Tick();
        StandaloneTests.Check(keys.SequenceEqual(["Shift+3", "Alt+H", "Shift+1"]),
            "Selo runs on page 3 and requests the original page before Invis.");
        now += 1100; Tick();
        StandaloneTests.Check(sequence == start + 4 && keys[^1] == "Shift+1",
            "A missed return retries only the page key while Invis stays queued.");
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(sequence == start + 5 && !busy && !Failed &&
            keys.SequenceEqual(["Shift+3", "Alt+H", "Shift+1", "Shift+1", "Ctrl+G"]),
            "After a confirmed return Invis runs once on the original page.");

        // The opposite ordering must also drain the entire page transaction,
        // even when there is no native key currently in flight.
        keys.Clear();
        start = sequence;
        busy = true; BeginTapSequence(selo); Wait();
        using (var follow = ReserveGroupInput())
        {
            StandaloneTests.Check(follow.Draining, "Follow waits for the already-started Selo page switch.");
            page = 2;
            Tick(); Tick(); Tick();
            StandaloneTests.Check(follow.Draining && sequence == start + 3 &&
                keys.SequenceEqual(["Shift+3", "Alt+H", "Shift+1"]),
                "Follow still waits for live confirmation after the return key releases.");
            page = 0;
            Tick(); Tick();
            StandaloneTests.Check(!follow.Draining && follow.Valid, "The confirmed return releases Follow.");
            var step = SendGroupStep(GroupCommand.Follow, [invis], () => follow.Valid);
            EditionWait(() => step.IsCompleted);
            StandaloneTests.Check(step.Result && sequence == start + 4 && !Failed, "Follow can now send its first step.");
        }
        keys.Clear();
        busy = true; BeginTapSequence(selo); Wait();
        BeginTapSequence([invis], keyboardShortcut: true); Wait();
        StandaloneTests.Check(keys.SequenceEqual(["Shift+3"]), "The later shortcut cannot interrupt the active page change.");
        page = 2;
        Tick(); Tick(); Tick();
        page = 1;
        Tick(); Tick();
        StandaloneTests.Check(!busy && keys.SequenceEqual(["Shift+3", "Alt+H", "Shift+1"]),
            "After a manual page change a queued key cannot fire on the unexpected page.");
        page = 0;
        busy = true; BeginTapSequence(selo); Wait();
        page = 2;
        Tick(); Tick(); Tick();
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(!busy && !Failed && keys.TakeLast(3).SequenceEqual(["Shift+3", "Alt+H", "Shift+1"]),
            "After a failed return the next click can start a fresh page transaction with unchanged bindings.");
        keys.Clear();
        CheckButtonInput = (_, tap) =>
        {
            if (tap.Key == "Alt+H") return "mapped key held";
            keys.Add(tap.Key);
            return null;
        };
        busy = true; BeginTapSequence(selo); Wait();
        page = 2;
        Tick(); Tick();
        now += 1050; Tick(); Tick();
        page = 0;
        Tick(); Tick();
        StandaloneTests.Check(!busy && !Failed && keys.SequenceEqual(["Shift+3", "Shift+1"]),
            "The action times out when its key stays held, but the verified automatic return still runs.");
        using (ReserveGroupInput())
        {
            busy = true;
            BeginTapSequence([invis]);
            now += 10001;
        }
        Tick();
        StandaloneTests.Check(!busy && keys[^1] == "Shift+1", "An old queued click expires rather than firing much later.");
        using (var follow = ReserveGroupInput())
        {
            var step = SendGroupStep(GroupCommand.Follow, [invis], () => follow.Valid);
            start = sequence;
            Receive(System.Text.Json.JsonSerializer.SerializeToElement(new { type = "rejected", id = sequence,
                reason = "Release modifier keys first" }));
            StandaloneTests.Check(!step.IsCompleted && !tapInFlight, "A proven pre-key rejection leaves the group step pending.");
            Tick();
            StandaloneTests.Check(step.IsCompletedSuccessfully && step.Result && sequence == start + 1,
                "After the physical modifier clears only the unsent group step is tried again.");
        }
        Write("hotbar_sequence_test_pass", new { gameInput = false });
        Close();
    }
}
