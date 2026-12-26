using TeamBar;

internal sealed partial class FloatingWorkspace
{
    private static void PersonaRoutingSelfTest(Action<bool, string> check, LiveSetup original, string output)
    {
        var initial = original.Identities!.Single();
        var character = original.Team.Characters.Single();
        var team = original.Team with { Buttons = [new("persona", "Persona test",
            [new(new(CharacterId: character.Id), "1"), new(new(CharacterId: character.Id, Class: "Cleric"), "2"),
             new(new(PersonaId: original.Clients.Single().PersonaId), "5")])] };
        var button = new StandaloneButton(1, "standalone", "Class test", team.Characters, team.Personas,
            [new(new(CharacterId: character.Id), "3"), new(new(CharacterId: character.Id, Class: "Cleric"), "4")], [new(Class: "Cleric")]);
        using var buffer = new MemoryStream(); using var log = new StreamWriter(buffer);
        using var workspace = new FloatingWorkspace(original with { Team = team }, [new(output + ".persona-button", button, [])],
            output + ".persona-profile", log, new MemoryUserSettingsStore());
        var actual = initial;
        workspace.ReadIdentity = _ => actual;
        check(workspace.CheckIdentities() && workspace.surfaces[0].Taps[0].Single().Key == "5",
            "original persona-specific rule takes priority");
        foreach (var (classId, barKey, standaloneKey) in new[] { (2, "2", "4"), (12, "1", "3"), (10, "5", "3") })
        {
            actual = initial with { Character = initial.Character with { ClassId = classId } };
            check(!workspace.CheckIdentities() && !workspace.identityBlocked && workspace.CheckIdentities(),
                "verified class transition cancels its old gesture then becomes ready automatically: " + classId);
            check(workspace.surfaces[0].Taps[0].Single().Key == barKey && workspace.surfaces[1].Taps[0].Single().Key == standaloneKey,
                "team and standalone mappings use the detected persona including a previously unknown class: " + classId);
            check(workspace.surfaces[1].Visible == (classId == 2) && workspace.sequence == 0,
                "class-specific visibility follows persona changes without emitting input: " + classId);
        }
        // Give the second fixture a real process lifetime for the sender's
        // start-time check. Closing its input stream ends the stand-in.
        using var dummy = new System.Diagnostics.Process { StartInfo = new(original.Controller)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true } };
        dummy.Start();
        using var dummyInput = dummy.StandardInput;
        var other = initial with { ProcessId = dummy.Id, StartedUtcTicks = dummy.StartTime.ToUniversalTime().Ticks,
            Window = initial.Window + 10, Character = new("Other", 2, 130) };
        var mixedTeam = TeamEditing.MergeDetected(team, [other]);
        var otherId = mixedTeam.Characters.Single(c => c.Name == other.Character.Name).Id;
        var shared = team.Buttons.Single();
        mixedTeam = mixedTeam with { Buttons = [shared with { Rules = [.. shared.Rules, new(new(CharacterId: otherId), "6")] }] };
        var floating = button with { Characters = mixedTeam.Characters, Personas = mixedTeam.Personas, ShowFor = [],
            Rules = [.. button.Rules, new(new(CharacterId: otherId), "7")] };
        using var mixed = new FloatingWorkspace(original with { Team = mixedTeam, Identities = [initial, other],
            Clients = TeamEditing.Bind(mixedTeam, [initial, other]) }, [new(output + ".mixed-button", floating, [])],
            output + ".mixed-personas", log, new MemoryUserSettingsStore());
        bool Routes(params (int Pid, string TeamKey, string FloatingKey)[] expected)
        {
            var teamTaps = mixed.surfaces[0].Taps[0];
            var floatingTaps = mixed.surfaces[1].Taps[0];
            return teamTaps.Length == expected.Length && floatingTaps.Length == expected.Length &&
                expected.All(e => teamTaps.Any(t => t.ProcessId == e.Pid && t.Key == e.TeamKey) &&
                    floatingTaps.Any(t => t.ProcessId == e.Pid && t.Key == e.FloatingKey));
        }
        bool loading = false;
        actual = initial;
        mixed.ReadIdentity = expected => expected.ProcessId == other.ProcessId
            ? loading ? throw new InvalidDataException("Fixture loading") : other
            : actual;
        check(mixed.CheckIdentities() && Routes((initial.ProcessId, "5", "3"), (other.ProcessId, "6", "7")),
            "team and standalone buttons initially reach both verified recipients");
        loading = true;
        check(mixed.CheckIdentities() && mixed.identityUnavailable && !mixed.identityBlocked && mixed.SpellStatus().Ok &&
            mixed.ShortcutClients.SequenceEqual([initial]) && mixed.LoadingWindows.SequenceEqual([other]) &&
            mixed.RecoverySnapshot().Setup.Identities!.SequenceEqual([initial, other]) && Routes((initial.ProcessId, "5", "3")),
            "a loading client stays enrolled while the verified client keeps its spell, shortcut and button routes");
        // Exercise the status getters without starting a controller or dispatching input.
        mixed.connected = mixed.shown = true;
        try
        {
            check(mixed.SharingReady && mixed.SendingStatus(initial) is { Ready: true } && mixed.SendingStatus(other) is { Ready: false },
                "sharing and sender status remain available for the verified client only");
        }
        finally { mixed.connected = mixed.shown = false; }
        actual = initial with { Character = initial.Character with { ClassId = 2 } };
        check(!mixed.CheckIdentities() && mixed.identityUnavailable && !mixed.identityBlocked,
            "a survivor's persona change discards its stale gesture even with another client loading");
        check(mixed.CheckIdentities() && Routes((initial.ProcessId, "2", "4")) &&
            mixed.LoadingWindows.SequenceEqual([other]) && mixed.RecoverySnapshot().Setup.Identities!.Contains(other),
            "the survivor can use new persona mappings before the other client finishes loading");
        loading = false;
        check(mixed.CheckIdentities() && !mixed.identityUnavailable && mixed.LoadingWindows.Length == 0 &&
            Routes((initial.ProcessId, "2", "4"), (other.ProcessId, "6", "7")) && mixed.sequence == 0,
            "recovery restores both recipients with the new persona mappings and never replays input");

        // Acknowledge the first key after the loss. The test controller never
        // opens another process or generates game input.
        long clock = 10000;
        mixed.TapClock = () => clock;
        mixed.SpellPipeName = "TeamBar-PartialRoster-" + Guid.NewGuid().ToString("N");
        mixed.Start(); EditionWait(() => mixed.Ready);
        mixed.backend!.Send("hold-completions");
        string repeat = "repeat:" + RepeatActionKeys.Team(shared.Id);
        check(mixed.RunButtonShortcut(repeat).StartsWith("Repeating") && mixed.tapInFlight &&
            mixed.repeatRun!.Plan.ActiveRecipients.Count() == 2, "a shared repeat starts with both characters");
        loading = true;
        check(mixed.CheckIdentities() && mixed.tapInFlight && !mixed.cancelInFlight &&
            mixed.repeatRun!.Plan.ActiveRecipients.Single().ProcessId == initial.ProcessId,
            "a death while a key is down leaves the acknowledgement and surviving repeat intact");
        mixed.backend.Send("release-completions");
        EditionWait(() => !mixed.tapInFlight);
        check(mixed.RunButtonShortcut("run:" + RepeatActionKeys.Saved(floating.Id)).StartsWith("Requested") &&
            mixed.activeRun.Plan.ActiveRecipients.Single().ProcessId == initial.ProcessId,
            "a manual shortcut still reaches just the verified peer while another character is unavailable");
        EditionWait(() => !mixed.tapInFlight);
        loading = false;
        check(mixed.CheckIdentities() && mixed.sequence == 2 && mixed.repeatRun!.Plan.ActiveRecipients.Single().ProcessId == initial.ProcessId,
            "verification during the delay does not send a catch-up key");
        clock = mixed.repeatRun!.Plan.NextReadyAt - 1;
        mixed.CheckDelivery();
        check(mixed.sequence == 2 && mixed.repeatRun.Plan.HasSuspendedRecipients,
            "a verified return waits through the entire shared delay");
        clock++;
        mixed.CheckDelivery(); EditionWait(() => !mixed.tapInFlight);
        check(mixed.sequence == 3, "the repeat fires on its own deadline after a manual shortcut");
        check(mixed.repeatRun.Plan.ActiveRecipients.Select(t => t.ProcessId).ToHashSet()
            .SetEquals([initial.ProcessId, other.ProcessId]), "the next cycle automatically includes both original characters");
        check(mixed.RunButtonShortcut(repeat) == "Repeat stopped.", "the rejoined repeat stops normally");
        check(mixed.RunButtonShortcut("run:" + RepeatActionKeys.Team(shared.Id)).StartsWith("Requested") &&
            mixed.activeRun.Plan.ActiveRecipients.Count() == 2, "a fresh click also includes the returning character");
        EditionWait(() => !mixed.busy);
        check(mixed.Ready && mixed.sequence == 4 && !mixed.Failed, "all four deliveries used the same healthy sender");
        // The sole recipient of a button may be temporarily unavailable while
        // the other character keeps this input session alive.
        var target = new ObservedTarget(12, "Target", 130, 1, "NPC") { IsPlayerPet = false };
        mixed.ReadActionTarget = (client, _) => new TargetCapture(1, Guid.NewGuid(), DateTimeOffset.UtcNow,
            client.ClientChannel, client.BuildSha256, "fixture", "selected-target", client.ProcessId,
            client.StartedUtcTicks, client.Character.Name, client.Character.Class, new(1, "fixture", "Fixture"), target, "fixture");
        var guarded = mixed.surfaces[0].Taps[0].Single(t => t.ProcessId == other.ProcessId) with
            { StopOnTargetChange = true, TargetRequirement = TargetRequirement.Detrimental, RepeatInterval = new(1000, 1000) };
        mixed.busy = true;
        mixed.BeginTapSequence([guarded], actionKey: "guarded", repeat: true);
        EditionWait(() => !mixed.sequenceReadPending && !mixed.tapInFlight);
        check(mixed.sequence == 5 && mixed.repeatRun != null, "the original target authorizes the first cycle");
        loading = true;
        clock += 1000; mixed.CheckDelivery();
        check(mixed.sequence == 5 && mixed.repeatRun?.Plan.NextReadyAt == clock + 1000 &&
            mixed.RepeatStatus.Contains("reconnect"), "a repeat with no available recipients skips a full cycle without sending");
        loading = false;
        clock += 1000; mixed.CheckDelivery();
        EditionWait(() => !mixed.sequenceReadPending && !mixed.tapInFlight);
        check(mixed.sequence == 6 && mixed.repeatRun != null, "a sole returning recipient rejoins on the same verified target");
        loading = true;
        mixed.CheckIdentities();
        target = target with { Name = "Different" };
        loading = false;
        clock += 1000; mixed.CheckDelivery();
        EditionWait(() => !mixed.sequenceReadPending && !mixed.tapInFlight);
        check(mixed.sequence == 6 && mixed.repeatRun == null && !mixed.busy,
            "a target change during an absence permanently stops that recipient before another key is sent");
        mixed.Close();
        dummyInput.Close();
        check(dummy.WaitForExit(3000), "the isolated second client shut down");
    }

    private void PersonaSpellSelfTest(Action<bool, string> check, SpellClickRequest request, int requester,
        SpellOverlayDefinition definition, TargetCapture capture)
    {
        T Complete<T>(Task<T> task) { EditionWait(() => task.IsCompleted); return task.GetAwaiter().GetResult(); }
        var oldReader = ReadIdentity; var oldLibrary = ReadSpellLibrary; var oldTarget = ReadSpellTarget;
        var initial = live.Identities!.Single(); long before = sequence;
        string? session = Complete(SpellOverlayInputPipe.RequestNamed(new("status"), SpellPipeName))?.Session;
        var actual = initial with { Character = initial.Character with { ClassId = 2 } };
        ReadIdentity = _ => actual;
        ReadSpellTarget = (_, _) => capture with { CharacterClass = actual.Character.Class };
        ReadSpellLibrary = () => new(1, [definition with { Spells = [definition.Spells[0] with { PersonaClasses = ["Shaman"] }] }]);
        try
        {
            check(!CheckIdentities() && cancelInFlight && !identityBlocked && sequence == before,
                "switching personas cancels old input without discarding the existing host");
            EditionWait(() => !cancelInFlight && !busy);
            check(CheckIdentities() && sequence == before && spellWindows.ContainsKey(request.Window),
                "persona switch retains spell-window registration and sends no automatic tap");
            SpellClickRequest Click(string cls) => request with { Class = cls, Foreground = ReadInputForeground() };
            check(Complete(SpellOverlayInputPipe.RequestNamed(Click("Shaman"), SpellPipeName)) is { Ok: false } && sequence == before,
                "a spell click captured before the persona switch cannot use the new class");
            check(Complete(SpellOverlayInputPipe.RequestNamed(Click("Cleric"), SpellPipeName)) is { Ok: false } && sequence == before,
                "a spell limited to the previous persona cannot cast on the new persona");
            ReadSpellLibrary = () => new(1, [definition with { Spells = [definition.Spells[0] with { PersonaClasses = ["Cleric"] }] }]);
            check(Complete(HandleSpellRequest(Click("Cleric"), requester)).Ok && sequence == before + 1,
                "a fresh explicit spell click works on the new persona without refreshing or reapplying");
            EditionWait(() => !busy);
            actual = initial; CheckIdentities(); EditionWait(() => !cancelInFlight);
            var status = Complete(SpellOverlayInputPipe.RequestNamed(new("status"), SpellPipeName));
            check(status is { Ok: true } && status.Session == session && sequence == before + 1,
                "switching back keeps the original spell session and never replays the previous tap");
        }
        finally { ReadIdentity = oldReader; ReadSpellLibrary = oldLibrary; ReadSpellTarget = oldTarget; }
    }
}
