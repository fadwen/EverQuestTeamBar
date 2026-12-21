using System.Diagnostics;
using TeamBar;

internal static partial class AppInputSessionTests
{
    private static async Task ReturnRecoveryTests(string directory, LiveSetup live, SavedButton[] buttons, IUserSettingsStore preferences,
        Action<FloatingWorkspace> configure, Action<bool, string> check)
    {
        var primary = live.Identities!.Single();
        var missing = primary with { ProcessId = 987654, StartedUtcTicks = 123, Window = 123, Character = new("Returning", 5, 130) };
        var candidate = missing with { ProcessId = 456, StartedUtcTicks = 789, Window = 456, Character = new("Returning", 2, 130),
            BuildSha256 = new string('a', 64) };
        check(AppInputSession.ReturningClients([missing], [], [candidate], []).Length == 0,
            "One discovery observation cannot reconnect a new process.");
        check(AppInputSession.ReturningClients([missing], [], [candidate], [candidate]).Single() == candidate,
            "Two matching observations allow the selected character's new process, validated Live build, and changed persona.");
        check(AppInputSession.ReturningClients([missing], [], [candidate], [candidate with { BuildSha256 = missing.BuildSha256 }]).Length == 0,
            "A returning process must retain the same validated build across both discovery observations.");
        check(AppInputSession.ReturningClients([missing], [], [candidate, missing], [candidate]).Length == 0
            && AppInputSession.ReturningClients([missing], [], [candidate], [candidate, missing]).Length == 0,
            "Ambiguous names in either observation defer reconnection.");
        foreach (var wrong in new[] { candidate with { Character = new("Unselected", 2, 130) }, candidate with { UserAssigned = true },
            candidate with { ClientChannel = "Beta" }, candidate with { BuildSha256 = "different" }, candidate with { Character = new("Returning", 2, 0) } })
            check(AppInputSession.ReturningClients([missing], [], [wrong], [wrong]).Length == 0,
                "Reconnection excludes unselected names, manual identity substitutions, invalid build hashes, other channels, and incomplete identities.");
        check(AppInputSession.ReturningClients([missing with { UserAssigned = true }], [], [candidate], [candidate]).Length == 0,
            "A manually assigned character cannot silently become an automatically identified process.");
        check(AppInputSession.ReturningClients([missing], [candidate], [candidate], [candidate]).Length == 0,
            "A connected character is not added twice.");

        using var oldProcess = FixtureProcess(live.Controller);
        using var newProcess = FixtureProcess(live.Controller);
        oldProcess.Start(); newProcess.Start();
        try
        {
            var oldClient = missing with { ProcessId = oldProcess.Id, StartedUtcTicks = oldProcess.StartTime.ToUniversalTime().Ticks };
            var newClient = candidate with { ProcessId = newProcess.Id, StartedUtcTicks = newProcess.StartTime.ToUniversalTime().Ticks };
            var team = TeamEditing.MergeDetected(live.Team, [oldClient]);
            var both = live with { Team = team, Clients = TeamEditing.Bind(team, [primary, oldClient]), Identities = [primary, oldClient] };
            string path = Path.Combine(directory, "returning-team.json");
            TeamEditing.Save(path, team, []);
            FloatingWorkspace? active = null;
            int workspacesCreated = 0;
            void ConfigureReturn(FloatingWorkspace workspace) { configure(workspace); active = workspace; workspacesCreated++; }
            async Task Until(Func<bool> condition)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                while (!condition()) await Task.Delay(20, timeout.Token);
            }
            bool primaryAvailable = true;
            DetectedClient[] discovery = [];
            int scans = 0;
            void ConfigureSession(AppInputSession session)
            {
                session.VerifyRecoveryClient = c => c.ProcessId == primary.ProcessId && primaryAvailable
                    || discovery.Any(d => Identity.Same(d, c)) ? c : throw new IOException("Disconnected");
                session.DiscoverRecoveryClients = () => { Interlocked.Increment(ref scans); return new(discovery, []); };
                session.AcquireRecoveryTransition = () => new MemoryStream();
                session.RecoveryPollInterval = TimeSpan.FromMilliseconds(50);
            }
            var original = await AppInputSession.Start(both, buttons, path, Path.Combine(directory, "return-before.jsonl"), preferences, ConfigureReturn);
            ConfigureSession(original);
            active!.DisconnectRecoveryFixture();
            await Until(() => AppInputSession.Current is { Ready: true } && !AppInputSession.IsRecovering);
            var survivor = AppInputSession.Current!;
            check(AppInputSession.HasPendingReconnect && active!.RecoverySnapshot().Setup.Clients.Length == 1,
                "Healthy survivors remain connected while the app watches for missing selected characters.");
            var connections = ConnectionSnapshot.Capture([primary, newClient], []);
            check(connections.SendingCount == 1 && connections.Rows.Single(r => r.Name == "Returning").Sending.Retrying
                && !ConnectionSnapshot.Capture([primary with { StartedUtcTicks = primary.StartedUtcTicks + 1 }], []).Rows.Single().Sending.Ready,
                "A healthy sender reports only its bound survivor. A returning client waits for the real reconnect watch.");
            int beforeReturn = workspacesCreated;
            using (var action = active!.BeginRecoveryActionFixture())
            {
                await Until(() => action.AcceptedCount == 1);
                int previousScans = scans; discovery = [newClient];
                await Until(() => scans >= previousScans + 3);
                check(ReferenceEquals(AppInputSession.Current, survivor) && action.Pending && action.CompletedCount == 0
                    && workspacesCreated == beforeReturn, "A returning character cannot interrupt a scheduled action awaiting native release.");
                action.Release();
                await Until(() => !AppInputSession.HasPendingReconnect);
                check(action.AcceptedCount == 1 && action.CompletedCount == 1 && action.CompletedByScheduler
                    && workspacesCreated == beforeReturn + 1,
                    "Exactly one native completion permits exactly one automatic successor without replaying the held action.");
            }
            var returned = active.RecoverySnapshot();
            check(AppInputSession.Current is { Ready: true } && returned.Setup.Identities!.Any(c => Identity.Same(c, newClient))
                && returned.Setup.Clients.Length == 2 && returned.Buttons.Length == buttons.Length && active.RecoverySequenceCount == 0,
                "A restarted character on a newly validated Live build reconnects alongside its older-build peer with current persona, saved buttons, and no replayed keys.");
            check(returned.Setup.Identities!.Select(c => c.BuildSha256).Distinct().Count() == 2,
                "Mixed-build recovery preserves each client's independently verified image identity.");
            check(ConnectionSnapshot.Capture([primary, newClient], []).SendingCount == 2,
                "Both clients show connected when the replacement sender owns both identities.");
            original.CloseIfOwned(); survivor.CloseIfOwned();
            check(AppInputSession.Current is null && !AppInputSession.HasPendingReconnect,
                "The original manager owner closes its automatically reconnected runtime without leaving a watch.");
            AppInputSession.Stop();

            // Both clients can be lost, and then return separately while the same watch is active.
            discovery = []; primaryAvailable = false;
            var allGone = await AppInputSession.Start(both, buttons, path, Path.Combine(directory, "return-all-gone.jsonl"), preferences, ConfigureReturn);
            ConfigureSession(allGone); active!.DisconnectRecoveryFixture();
            await Until(() => AppInputSession.Current is null && AppInputSession.HasPendingReconnect && !AppInputSession.IsRecovering);
            check(AppInputSession.ActiveProfile == path, "Losing every client retains the applied profile and a cancellable reconnect watch.");
            primaryAvailable = true;
            await Until(() => AppInputSession.Current is { Ready: true } && !AppInputSession.IsRecovering);
            check(active!.RecoverySnapshot().Setup.Clients.Length == 1 && AppInputSession.HasPendingReconnect,
                "The first returning character restores controls while the rest are still absent.");
            primaryAvailable = false; active!.DisconnectRecoveryFixture();
            await Until(() => AppInputSession.Current is null && !AppInputSession.IsRecovering);
            primaryAvailable = true; discovery = [newClient];
            await Until(() => AppInputSession.Current is { Ready: true } && !AppInputSession.HasPendingReconnect);
            check(active!.RecoverySnapshot().Setup.Clients.Length == 2 && active.RecoverySequenceCount == 0,
                "A second disconnect during recovery preserves the original roster until all selected characters return.");
            AppInputSession.Stop();

            discovery = []; primaryAvailable = false;
            var hidden = await AppInputSession.Start(both, buttons, path, Path.Combine(directory, "return-clear.jsonl"), preferences, ConfigureReturn);
            ConfigureSession(hidden); active!.DisconnectRecoveryFixture();
            await Until(() => AppInputSession.Current is null && !AppInputSession.IsRecovering);
            check(await AppInputSession.Clear(path) && !AppInputSession.HasPendingReconnect,
                "Close floating buttons cancels reconnection even when no game clients are connected.");
            discovery = [newClient]; primaryAvailable = true;
            await Task.Delay(150);
            check(AppInputSession.Current is null, "Closed controls do not resurrect when characters return.");
        }
        finally
        {
            AppInputSession.Stop();
            foreach (var process in new[] { oldProcess, newProcess })
            { process.StandardInput.Close(); if (!process.WaitForExit(3000)) process.Kill(); }
        }
    }
    private static Process FixtureProcess(string executable) => new()
    {
        StartInfo = new(executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true }
    };
}

internal sealed partial class FloatingWorkspace
{
    // These commands exist only in BarUiTestController. The real scheduler,
    // pending native batch and production completion handler remain in use.
    internal RecoveryActionFixture BeginRecoveryActionFixture() => new(this);
    internal sealed class RecoveryActionFixture : IDisposable
    {
        private readonly FloatingWorkspace workspace;
        private readonly Backend controller;
        private readonly long id;
        private int accepted, completed;
        private bool released;
        internal int AcceptedCount => Volatile.Read(ref accepted);
        internal int CompletedCount => Volatile.Read(ref completed);
        internal bool Pending => workspace.busy && workspace.tapInFlight && workspace.remainingTaps.InFlight
            && workspace.sequence == id && !workspace.CanReconnect;
        internal bool CompletedByScheduler => !workspace.Failed && !workspace.busy && !workspace.tapInFlight
            && workspace.sequence == id;
        internal RecoveryActionFixture(FloatingWorkspace workspace)
        {
            if (!workspace.CanReconnect || workspace.backend is null
                || Path.GetFileName(workspace.live.Controller) != "BarUiTestController.exe")
                throw new InvalidOperationException("The held-action fixture requires an idle input-free test controller.");
            this.workspace = workspace; controller = workspace.backend; id = workspace.sequence + 1;
            controller.Message += Observe;
            try
            {
                controller.Send("hold-completions");
                var client = workspace.current[0];
                workspace.busy = true;
                workspace.BeginTapSequence([new(client.ProcessId, "recovery-fixture", "Fixture action", "1", InputKeys.Scan("1"))]);
                if (!Pending) throw new InvalidOperationException("The fixture action did not enter the scheduler's pending native state.");
            }
            catch { Dispose(); throw; }
        }
        private void Observe(System.Text.Json.JsonElement data)
        {
            // Count every tap reply during the hold, including an unexpected
            // second ID, so a duplicate or replay cannot hide behind filtering.
            if (!data.TryGetProperty("id", out _)) return;
            if (data.GetProperty("type").GetString() == "accepted") Interlocked.Increment(ref accepted);
            if (data.GetProperty("type").GetString() == "complete") Interlocked.Increment(ref completed);
        }
        internal void Release()
        {
            if (released) return;
            released = true;
            if (!workspace.IsDisposed && !workspace.Disposing) controller.Send("release-completions");
        }
        public void Dispose() { try { Release(); } finally { controller.Message -= Observe; } }
    }
}
