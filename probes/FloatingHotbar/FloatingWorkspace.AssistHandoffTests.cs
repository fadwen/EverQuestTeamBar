using TeamBar;

internal sealed partial class FloatingWorkspace
{
    internal void AssistHandoffTest()
    {
        using var permissions = GameDataAccess.FixtureScope(true);
        Start(); EditionWait(() => Ready);
        timer.Stop(); placementTimer.Stop(); deliveryTimer.Stop();
        long now = 10000;
        TapClock = ControlClock = () => now;
        var first = surfaces[0].Taps[0][0] with
            { StopOnTargetChange = true, TargetRequirement = TargetRequirement.Detrimental, RepeatInterval = new(1000, 1000) };
        var other = surfaces[0].Taps[1][0] with
            { StopOnTargetChange = true, TargetRequirement = first.TargetRequirement, RepeatInterval = first.RepeatInterval };
        var leader = current.Single(c => c.ProcessId == first.ProcessId);
        var member = current.Single(c => c.ProcessId == other.ProcessId);
        var zone = new ObservedZone(1, "fixture", "Fixture");
        var old = new ObservedTarget(12, "Wolf", 130, 1, "NPC") { IsPlayerPet = false };
        var next = old with { SpawnId = 13 };
        var leaderTarget = old;
        var memberTarget = old;
        long focused = leader.Window;
        ReadInputForeground = () => focused;
        var button = new StandaloneButton(1, "assist", "Assist me", [], [], [], [])
            { GroupAction = GroupCommand.Assist.Trigger, RepeatAssistLeader = leader.Character.Name };
        var automatic = button with { RepeatAssistLeader = null };
        // The leader fixture uses Team Bar’s own process. Validate foreground
        // gestures against the separate receiver process.
        var focus = new SenderWindow(member.Window, member.Window, (uint)member.ProcessId, true);
        DetectedClient? Pick() => ResolveButtonLeader(focus, focused, automatic, true).Leader;
        var chosen = focus.ResolveGroup(current, member.Window, button, true);
        StandaloneTests.Check(chosen.Leader == leader && focus.ResolveGroup(current, member.Window, button, false).Leader == member,
            "The fixed repeat follows the selected leader while manual Assist uses the focused receiver.");
        ReadActionTarget = (client, _) => new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow,
            client.ClientChannel, client.BuildSha256, "fixture", "selected-target", client.ProcessId,
            client.StartedUtcTicks, client.Character.Name, client.Character.Class, zone,
            client.ProcessId == leader.ProcessId ? leaderTarget : memberTarget, "fixture");
        void Drain() => EditionWait(() => !sequenceReadPending && !tapInFlight);
        void Tick() { now += 1000; CheckDelivery(); Drain(); }
        StandaloneTests.Check(AssistSelection(member) == member, "Before any direct selection, Assist uses the active character.");
        NoteCharacterSelection((nint)leader.Window, leader.ProcessId);
        // The receiver takes foreground before Spam starts, without a player
        // interaction. The first manual Assist must still find the leader.
        focused = member.Window;
        busy = true;
        BeginTapSequence([first, other], actionKey: "both", repeat: true);
        Drain();
        var manual = ResolveButtonLeader(focus, focused, automatic, false);
        using (var hold = ReserveGroupInput())
        {
            StandaloneTests.Check(assistRepeat == null && hold.Valid && !hold.Draining && hold.RepeatsFor(member.ProcessId) &&
                manual.Leader == member && AssistSelection(manual.Leader!) == leader,
                "Manual Assist verifies the initiating receiver but assists the last played character while Spam runs.");
        }

        // Releasing the manual reservation starts a fresh target read. Let
        // it finish before advancing the fixture clock or changing targets.
        Drain();

        // Drive the same reservation and confirmation path as a real Assist
        // cycle without depending on an EQ window or a wall-clock interval.
        AssistRepeat StartAssist()
        {
            var selected = Pick();
            StandaloneTests.Check(selected == leader && repeatRun != null && assistRepeat == null,
                "Starting Assist alongside Spam uses the last played character on every toggle.");
            return assistRepeat = new AssistRepeat("assist", new(1000, 2000), 0, false, selected!, () => true,
                (_, _) => throw new InvalidOperationException("The fixture controls Assist timing.")) { Due = long.MaxValue };
        }
        StartAssist();
        StopRepeating("assist");
        var assist = StartAssist();
        void Confirm(DetectedClient[] recipients)
        {
            using var hold = ReserveGroupInput();
            var accept = hold.ObserveAssist(leader);
            StandaloneTests.Check(accept != null && !hold.Draining, "The running repeat can observe the active Assist.");
            assist.CyclesStarted++;
            accept!(new(zone, new(leader.Character.Name, 1), [new(member.Character.Name, 2)], leaderTarget), recipients);
        }

        NoteCharacterSelection((nint)member.Window, leader.ProcessId);
        StandaloneTests.Check(Pick() == leader && ResolveButtonLeader(focus, leader.Window, automatic, true).Leader == null,
            "An unrelated click or changed foreground cannot bypass the initiating window checks.");
        NoteCharacterSelection((nint)member.Window, member.ProcessId);
        StandaloneTests.Check(Pick() == member && AssistSelection(leader) == member &&
            ResolveButtonLeader(focus, focus.Active, button, true).Leader == leader && assistRepeat?.Leader == leader,
            "An explicit switch applies to the next Assist only. Running and fixed leaders stay pinned.");
        var roster = current;
        current = [leader, member with { StartedUtcTicks = member.StartedUtcTicks + 1 }];
        StandaloneTests.Check(Pick() == null && AssistSelection(leader) == null,
            "A restarted process cannot take over the selected player's session.");
        current = roster;
        NoteCharacterSelection((nint)leader.Window, leader.ProcessId);
        var reply = SpellStatus();
        StandaloneTests.Check(reply.RepeatingAssistLeader == leader.Character.Name && reply.RepeatingAssistKey == assist.Key &&
            reply.RepeatingActionKey == "both" && reply.Message.Contains(leader.Character.Name),
            "Dock status retains the pinned Assist leader while a separate repeat runs.");
        leaderTarget = next;
        Tick();
        StandaloneTests.Check(sequence == 2 && repeatRun?.Plan.ActiveRecipients.Count() == 2 &&
            repeatRun.Targets[first.ProcessId].Target == old, "The sender waits without losing the repeat or accepting a target early.");
        memberTarget = next;
        now += 100;
        Confirm([member]); Drain();
        StandaloneTests.Check(sequence == 3 && repeatRun?.Targets.Count == 2 && repeatRun.Targets.Values.All(t => t.Target == next),
            "Both verified recipients adopt the new target. Only the overdue key is sent.");
        Tick();
        memberTarget = old;
        Tick();
        StandaloneTests.Check(sequence == 5 && repeatRun?.Plan.ActiveRecipients.Single().ProcessId == leader.ProcessId,
            "A later unrelated receiver target change still stops that receiver.");
        leaderTarget = next with { RawType = 2, Type = "Corpse" };
        Tick();
        StandaloneTests.Check(sequence == 5 && !busy && repeatRun == null && assistRepeat == assist,
            "A dead target stops the remaining guarded action without stopping Assist.");

        StandaloneTests.Check(Pick() == leader && AssistSelection(member) == leader,
            "Stopping the ordinary repeat preserves the last direct selection.");
        foreach (string scenario in new[] { "excluded", "mismatched", "spell-type" })
        {
            long before = sequence;
            bool spell = scenario == "spell-type";
            leaderTarget = memberTarget = old;
            busy = true;
            BeginTapSequence([spell ? other with { TargetRequirement = TargetRequirement.Any } : other],
                actionKey: scenario, repeat: true, spellTarget: spell ? SpellTargetKind.Npc : null);
            Drain();
            StandaloneTests.Check(Pick() == leader, "Restarting Spam cannot replace the selected leader with a receiver.");
            leaderTarget = spell ? new(14, "Player", 130, 0, "Player") : next;
            memberTarget = scenario == "mismatched" ? next with { SpawnId = 15 } : leaderTarget;
            Confirm(scenario == "excluded" ? [] : [member]); Drain();
            Tick();
            StandaloneTests.Check(sequence == before + 1 && !busy && repeatRun == null && assistRepeat == assist && !Failed,
                "No repeat key after an ineligible Assist handoff: " + scenario);
        }
        StopAssistRepeat("user_stop");
        StandaloneTests.Check(SpellStatus().RepeatingAssistLeader == null, "Stopping Assist clears the displayed leader.");
        Write("repeat_test_pass", new { scenario = "assist-handoff", gameInput = false });
        Close();
    }
}
