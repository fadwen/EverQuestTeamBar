namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestConnectionSnapshots(DetectedClient owner, DateTime now, Action<bool, string> check)
    {
        var original = connectionReadings.ToArray();
        var discovery = nextDiscovery;
        var error = pollFailure;
        var name = owner.Character.Name;
        var capture = SpellOverlayTests.Fixture().Capture with { CharacterName = name, CharacterClass = owner.Character.Class,
            ProcessId = owner.ProcessId, ProcessStartedUtcTicks = owner.StartedUtcTicks, ObservedAtUtc = now,
            ClientChannel = owner.ClientChannel, BuildSha256 = owner.BuildSha256 };
        var abilities = new AbilitySnapshot([new(111, "Observation", 2, "Alt+2", "Gem 2", 38)]);
        CharacterConnection Observe(TargetCapture? value, string? failure = null)
        {
            RecordConnections(new Dictionary<string, (DetectedClient?, TargetCapture?, SpellNames?, string?)>
                { [name] = (owner, value, null, failure) }, new Dictionary<string, AbilitySnapshot> { [name] = abilities });
            return ConnectionFor(name);
        }
        try
        {
            nextDiscovery = DateTime.UtcNow.AddSeconds(5);
            check(Observe(capture) is { ActionReading: ActionReading.Live, Target: ConnectionTarget.Npc } live
                && live.Abilities == abilities, "Live diagnostics use the owner's existing ability and target observations.");
            var summary = ConnectionSnapshot.Capture([], [name.ToUpperInvariant(), "Offline"], this);
            check(summary.ReadingCount == 1 && summary.Rows.Count(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) == 1
                && summary.Rows.Single(c => c.Name == "Offline").ActionReading == ActionReading.Offline,
                "A live dock remains visible to diagnostics with screen detection off. Known names are deduplicated.");
            var manual = owner with { UserAssigned = true, Character = owner.Character with { Name = "Manual" } };
            check(RefreshConnectionRoster([manual]).Contains(manual), "Diagnostics never overwrite manually assigned identities.");
            check(Observe(capture with { Target = null }) is { Reading.Ready: true, Target: ConnectionTarget.None }
                && Observe(capture with { Target = capture.Target! with { RawType = 0 } }).Target == ConnectionTarget.Player
                && Observe(capture with { Target = capture.Target! with { IsPlayerPet = true } }) is { Target: ConnectionTarget.Npc, IsPlayerPet: true },
                "No target, a player, and the separate ownership evidence of an NPC-type player pet stay distinct.");
            foreach (var time in new[] { now.AddSeconds(-2), now.AddMilliseconds(1) })
                check(Observe(capture with { ObservedAtUtc = time }) is
                    { ActionReading: ActionReading.Stale, Target: ConnectionTarget.Unknown, Abilities: null },
                    "Expired and future observations cannot make a spell look live.");
            check(!Observe(capture with { ProcessStartedUtcTicks = owner.StartedUtcTicks + 1 }).Reading.Ready
                && !Observe(capture with { CharacterName = "Different" }).Reading.Ready
                && !Observe(capture with { CharacterClass = "Unknown" }).Reading.Ready,
                "An old process, a different character, or a changed persona cannot supply live action data.");
            check(Observe(null, "fixture read error") is { Reading: { Ready: false, Technical: "fixture read error" }, Abilities: null },
                "Failed reads clear successful observations and keep the raw error separate.");
            var temporary = InputConnectionProblems.Describe(new TimeoutException("Timeout fixture"));
            var permanent = InputConnectionProblems.Describe(new UnauthorizedAccessException());
            ConnectionState Startup(InputConnectionProblem problem, bool retry, DetectedClient recipient) =>
                ConnectionSnapshot.Capture([owner], [], null, problem, retry, "diagnostic", [recipient]).Rows.Single().Sending;
            check(Startup(temporary, true, owner) is { Retrying: true, Technical: "diagnostic" }
                && !Startup(temporary, false, owner).Retrying && !Startup(permanent, true, owner).Retrying
                && !Startup(temporary, true, owner with { StartedUtcTicks = owner.StartedUtcTicks + 1 }).Retrying,
                "Only a scheduled, temporary failure on the actual attempted client can claim an automatic retry.");
        }
        finally
        {
            nextDiscovery = discovery;
            pollFailure = error;
            connectionReadings.Clear();
            foreach (var (key, value) in original) connectionReadings.Add(key, value);
        }
    }
}
