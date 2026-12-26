using System.Diagnostics;
using System.Text.Json;

internal static class DirectInputTests
{
    private sealed class FixtureJournal(string path) : StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write))
    {
        private readonly int ownerThread = Environment.CurrentManagedThreadId;
        public override void WriteLine(string? value)
        {
            if (Environment.CurrentManagedThreadId != ownerThread)
                throw new InvalidOperationException("Input fixture state/log callbacks must resume on its UI dispatcher.");
            base.WriteLine(value);
        }
    }
    internal static void Run(string output, bool sequencesOnly = false, bool repeatsOnly = false)
    {
        // One dispatcher spans every fixture window, just like the production
        // application. WinForms contexts share a thread marshaling control;
        // disposing one per scenario would invalidate later async callbacks.
        var previous = SynchronizationContext.Current;
        bool autoInstall = WindowsFormsSynchronizationContext.AutoInstall;
        WindowsFormsSynchronizationContext.AutoInstall = false;
        using var dispatcher = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(dispatcher);
        try { RunCore(output, sequencesOnly, repeatsOnly); }
        finally
        {
            Application.DoEvents();
            SynchronizationContext.SetSynchronizationContext(previous);
            WindowsFormsSynchronizationContext.AutoInstall = autoInstall;
        }
    }
    private static void RunCore(string output, bool sequencesOnly, bool repeatsOnly)
    {
        string directory = Path.GetFullPath(output) + ".fixtures";
        if (File.Exists(output) || Directory.Exists(directory)) throw new IOException("Direct-input test output must be new.");
        Directory.CreateDirectory(directory);
        string transitionFolder = Path.Combine(directory, "input-transition");
        using (var first = TeamBar.SpellOverlayInputHost.TryBeginTransition(transitionFolder))
        {
            StandaloneTests.Check(first is not null, "The first input-host transition did not acquire its lock.");
            using var duplicate = TeamBar.SpellOverlayInputHost.TryBeginTransition(transitionFolder);
            StandaloneTests.Check(duplicate is null, "Concurrent setup and spell-manager transitions could both start an input host.");
        }
        using (var next = TeamBar.SpellOverlayInputHost.TryBeginTransition(transitionFolder))
            StandaloneTests.Check(next is not null, "A completed input-host transition did not release its lock.");
        string gameDirectory = Directory.CreateDirectory(Path.Combine(directory, "Alternate Live \u6e38\u620f")).FullName;
        File.WriteAllBytes(Path.Combine(gameDirectory, "eqgame.exe"), []);
        File.WriteAllText(Path.Combine(gameDirectory, "LaunchPad.ini"), "[Settings]\nid=eq\nappName=EverQuest\n");
        var installation = TeamBar.EqInstallationDiscovery.FromLiveDirectory(gameDirectory);
        using var process = Process.GetCurrentProcess();
        using var otherProcess = repeatsOnly ? Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "BarUiTestController.exe"))
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true }) : null;
        using var otherInput = otherProcess?.StandardInput;
        var client = new DetectedClient(Environment.ProcessId, process.StartTime.ToUniversalTime().Ticks, 1, 0, new("Runa", 5, 130))
            { ExecutablePath = installation.Executable };
        var recipients = new Discovery([client, client with { ClientChannel = "Beta" }], []).ForNativeInput().Clients;
        StandaloneTests.Check(recipients.Length == 1 && recipients[0] == client,
            "Custom-folder Live discovery must reach the sender while Beta stays excluded, even at the same executable path.");
        var team = new TeamDefinition(1, [new("runa", "Runa")], [new("runa-sk", "runa", "Shadowknight")],
            [new("tap", "Direct tap", [new(new(CharacterId: "runa"), "1")])]);
        if (repeatsOnly)
        {
            recipients = [client, client with { ProcessId = otherProcess!.Id, Window = 2,
                StartedUtcTicks = otherProcess.StartTime.ToUniversalTime().Ticks, Character = new("Other", 10, 130) }];
            team = team with { Characters = [.. team.Characters, new("other", "Other")],
                Personas = [.. team.Personas, new("other-shm", "other", "Shaman")],
                Buttons = [.. team.Buttons, new("manual", "Manual other character", [new(new(CharacterId: "other"), "2")])] };
        }
        string profile = Path.Combine(directory, "team.json"); TeamEditing.Save(profile, team, []);
        var solo = new StandaloneButton(1, "solo", "Standalone direct tap", team.Characters, team.Personas, team.Buttons[0].Rules, []);
        StandaloneButtons.Save(StandaloneButtons.PathFor(profile, solo.Id), solo, null);
        var live = new LiveSetup(Path.Combine(AppContext.BaseDirectory, "BarUiTestController.exe"), team, TeamEditing.Bind(team, recipients), recipients);
        using var journal = new FixtureJournal(output + ".runtime.jsonl") { AutoFlush = true };
        void RunCase(string name, Action<FloatingWorkspace> test, bool standalone = false)
        {
            using var workspace = new FloatingWorkspace(live, standalone ? StandaloneButtons.Load(profile) : [], profile + "." + name, journal);
            try
            {
                workspace.ReadIdentity = expected => expected; test(workspace);
            }
            finally
            {
                workspace.Dispose();
                workspace.DrainInputFixture();
            }
        }
        if (repeatsOnly)
        {
            foreach (string scenario in new[] { "group-priority", "assist-independent", "assist-focus", "gesture", "held-cancel", "stop-in-flight", "configuration", "target-change", "target-unavailable", "target-wait", "source-change",
                "manual-pause", "manual-in-flight", "manual-stop", "manual-target-change", "manual-cancel", "source-pending", "source-read-error",
                "delivery-partial", "delivery-modifier", "delivery-stop", "delivery-exhausted", "delivery-target", "delivery-manual", "target-read-count" })
                RunCase("repeat-" + scenario, workspace => workspace.RepeatSelfTest(scenario));
            RunCase("repeat-assist-handoff", workspace => workspace.AssistHandoffTest());
            RunCase("modifier-routing", workspace => workspace.ModifierRoutingTest());
            journal.Dispose();
            var fixtureTiming = VerifyRepeatDiagnostics(output + ".runtime.jsonl");
            CollectorFormat.WriteNew(output, new { passed = true, gameplayInput = false, scenarios = 27,
                tests = "reserved group targeting, shortcut priority, independent Assist cycles, confirmed Assist target changes during repeats, retained leader during EQ switches, hold activation before release, no release replay, fresh intervals, manual other-character input during repeats, serialized releases, independent target guards, bounded stop reasons, stop and cancellation cleanup", fixtureTiming });
            return;
        }
        if (!sequencesOnly)
        {
            RunCase("bar", workspace => workspace.EditionOneTapSelfTest());
            RunCase("standalone", workspace => workspace.StandaloneDirectInputSelfTest(), true);
            RunCase("cancel-race", workspace => workspace.ControlRaceSelfTest());
            RunCase("control-timeout", workspace => workspace.ControlTimeoutSelfTest());
            RunCase("tap-timeout", workspace => workspace.TapTimeoutSelfTest());
        }
        foreach (string scenario in new[] { "bar", "dock", "cancel", "persona", "failure", "timeout", "reject-key", "reject-modifiers", "reject-loading" })
            RunCase("sequence-" + scenario, workspace => workspace.SequenceSelfTest(scenario));
        foreach (string scenario in new[] { "select", "targeted", "timeout", "changed", "missing", "preempted" })
            RunCase("member-" + scenario, workspace => workspace.MemberSequenceTest(scenario));
        foreach (string scenario in new[] { "first", "later" })
            RunCase("member-repeat-" + scenario, workspace => workspace.MemberRepeatTest(scenario));
        foreach (string scenario in new[] { "timing", "pause-cancel", "wrong-target", "target-change", "target-death" })
            RunCase("timed-sequence-" + scenario, workspace => workspace.TimedSequenceSelfTest(scenario));
        foreach (string scenario in new[] { "ack-before-release", "release-before-ack", "missing-release", "duplicate-release-in-pause", "read-before-release" })
            RunCase("timed-cancellation-" + scenario, workspace => workspace.TimedCancellationSelfTest(scenario));
        RunCase("hotbar", workspace => workspace.HotbarSequenceSelfTest());
        RunCase("type-text", workspace => workspace.TypeTextSelfTest());
        if (sequencesOnly)
        {
            CollectorFormat.WriteNew(output, new { passed = true, gameplayInput = false, scenarios = 29,
                tests = "verified hotbar pages, numbered buttons, typed text, optional Enter and recorded keys, ordered delivery, pause deadlines, independent target gating, target change/death, cancellation reply ordering, missing releases, stale target reads and no automatic replay" });
            return;
        }
        var emptyTeam = team with { Buttons = [] };
        var hiddenLive = live with { Team = emptyTeam, Clients = TeamEditing.Bind(emptyTeam, [client]) };
        using (var workspace = new FloatingWorkspace(hiddenLive, [], profile + ".hidden-host", journal))
        {
            try
            {
                workspace.ReadIdentity = expected => expected;
                workspace.SpellPipeName = "TeamBar-HiddenHostTest-" + Guid.NewGuid().ToString("N");
                workspace.HiddenHostSelfTest();
            }
            finally { workspace.Dispose(); workspace.DrainInputFixture(); }
        }
        File.WriteAllText(output, JsonSerializer.Serialize(new { passed = true, gameplayInput = false,
            tests = "custom-folder Live discovery reaches a ready sender and acknowledged bar/standalone clicks while Beta stays excluded; ready immediately with no control strip; one tap per short bar and standalone click; no input before release or the long-click threshold, or from elapsed time, background refresh or release without press; busy clicks not queued; cancellation races and captured-release safety; persona invalidation; control and tap acknowledgement deadlines; healthy hotkey clearing retains private spell input and tray exit; stale empty host closes after acknowledgment; ready zero-surface host and close handshake; serialized input-host transitions" }));
    }

    private static JsonElement[] VerifyRepeatDiagnostics(string path)
    {
        var events = File.ReadLines(path).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        var stopped = events.Where(e => e.GetProperty("kind").GetString() == "sequence_recipient_stopped")
            .Select(e => e.GetProperty("data")).ToArray();
        var reasons = stopped.Select(e => e.GetProperty("reasonCode").GetString()).ToHashSet();
        StandaloneTests.Check(reasons.Contains("TargetChanged") && reasons.Contains("ReadFailed"),
            "Target changes and reader failures must produce distinct bounded diagnostics.");
        StandaloneTests.Check(stopped.All(e => e.GetProperty("ReadMilliseconds").GetDouble() is >= 0 and <= 60000
            && !e.GetRawText().Contains("Fixture unavailable", StringComparison.Ordinal)),
            "Stop diagnostics record bounded read timing without raw reader exception text.");
        var cancelled = events.Where(e => e.GetProperty("kind").GetString() == "repeat_stopped")
            .Select(e => e.GetProperty("data").GetProperty("reasonCode").GetString()).ToHashSet();
        StandaloneTests.Check(new[] { "user_stop", "configuration_changed", "settings_changed", "settings_unavailable", "delivery_unavailable" }.All(cancelled.Contains),
            "Repeat cancellation distinguishes user clicks, changed settings, unreadable settings and exhausted delivery retries.");
        int sinceLastScenario = 0, waits = 0;
        List<int[]> sent = [];
        foreach (var entry in events)
        {
            if (entry.GetProperty("kind").GetString() == "sequence_recipient_stopped") sinceLastScenario++;
            if (entry.GetProperty("kind").GetString() == "sequence_recipient_waiting") waits++;
            if (entry.GetProperty("kind").GetString() == "sequence_step")
                sent.Add(entry.GetProperty("data").GetProperty("targets").EnumerateArray().Select(t => t.GetProperty("ProcessId").GetInt32()).ToArray());
            if (entry.GetProperty("kind").GetString() != "repeat_test_pass") continue;
            if (entry.GetProperty("data").GetProperty("scenario").GetString() is "target-change" or "target-unavailable")
                StandaloneTests.Check(sinceLastScenario == 1, "A stopped recipient must log its target rejection once, not once per poll.");
            if (entry.GetProperty("data").GetProperty("scenario").GetString() == "target-wait")
            {
                StandaloneTests.Check(sent.Select(s => s.Length).SequenceEqual([2, 1, 2, 2, 2]) && sent[1][0] != Environment.ProcessId,
                    "Keys must never reach the recipient whose target died, and must reach both once their targets return.");
                StandaloneTests.Check(waits == 8, "A waiting recipient must log each wait once, not once per poll.");
            }
            if (entry.GetProperty("data").GetProperty("scenario").GetString() == "assist-handoff")
            {
                int leader = Environment.ProcessId;
                StandaloneTests.Check(sent.Take(5).Select(s => s.Length).SequenceEqual([2, 1, 1, 2, 1]) &&
                    sent[1][0] != leader && sent[2][0] == leader && sent[4][0] == leader &&
                    sent[0].Order().SequenceEqual(sent[3].Order()),
                    "Only the peer sends while the sender waits. Both resume after Assist until the peer changes targets manually.");
            }
            if (entry.GetProperty("data").GetProperty("scenario").GetString() == "modifier-routing")
            {
                int local = Environment.ProcessId;
                StandaloneTests.Check(sent.Select(s => s.Length).SequenceEqual([1,1,1,1,1,1,2]) &&
                    sent.Take(6).Select(s => s[0] == local).SequenceEqual([false,false,true,false,false,false]) &&
                    sent[6].Contains(local), "Only the background recipient acts until the physical modifier releases.");
            }
            sinceLastScenario = waits = 0; sent.Clear();
        }
        return events.Where(e => e.GetProperty("kind").GetString() is "input_fixture_timing" or "input_fixture_read_count")
            .Select(e => e.GetProperty("data")).ToArray();
    }
}
