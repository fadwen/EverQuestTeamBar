using System.Diagnostics;
using System.Text.Json;
using TeamBar;

internal static partial class AppInputSessionTests
{
    private static async Task RecoveryTests(string directory, LiveSetup live, SavedButton[] buttons, IUserSettingsStore preferences,
        Action<FloatingWorkspace> configure, Action<bool, string> check)
    {
        var primary = live.Identities!.Single();
        var absent = primary with { ProcessId = 987654, StartedUtcTicks = 123, Window = 123, Character = new("Gone", 5, 130) };
        var team = TeamEditing.MergeDetected(live.Team, [absent]);
        var previous = live with { Team = team, Clients = TeamEditing.Bind(team, [primary, absent]), Identities = [primary, absent] };
        var surviving = AppInputSession.RecoverySetup(previous, c => c.ProcessId == primary.ProcessId ? c : throw new ArgumentException("Exited"));
        check(surviving.Clients.Length == 1 && surviving.Clients[0].ProcessId == primary.ProcessId
            && surviving.Team.Characters.Length == previous.Team.Characters.Length,
            "Disconnect recovery excludes exited clients without deleting saved character definitions.");
        foreach (var changed in new[] { absent with { StartedUtcTicks = 456 }, absent with { Window = 456 },
            absent with { Character = new("Different", 5, 130) }, absent with { UserAssigned = true } })
        {
            var safe = AppInputSession.RecoverySetup(previous, c => c.ProcessId == primary.ProcessId ? c : changed);
            check(safe.Clients.Length == 1, "Recovery refuses reused PIDs, different windows/characters, and changed identity sources.");
        }
        bool allLost = false;
        try { AppInputSession.RecoverySetup(previous, _ => throw new InvalidDataException("Unavailable")); }
        catch (IOException) { allLost = true; }
        check(allLost, "No verified survivors stops recovery without inventing a binding.");

        using var dummy = new Process { StartInfo = new(live.Controller) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true } };
        dummy.Start();
        try
        {
            var second = absent with { ProcessId = dummy.Id, StartedUtcTicks = dummy.StartTime.ToUniversalTime().Ticks };
            var both = previous with { Clients = TeamEditing.Bind(team, [primary, second]), Identities = [primary, second] };
            string path = Path.Combine(directory, "recovery-team.json");
            TeamEditing.Save(path, team, []);
            FloatingWorkspace? active = null;
            void ConfigureRecovery(FloatingWorkspace workspace) { configure(workspace); active = workspace; }
            async Task Until(Func<bool> condition)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                while (!condition()) await Task.Delay(20, timeout.Token);
            }
            var original = await AppInputSession.Start(both, buttons, path, Path.Combine(directory, "before-recovery.jsonl"), preferences, ConfigureRecovery);
            original.VerifyRecoveryClient = c => c.ProcessId == primary.ProcessId ? c : throw new ArgumentException("Disconnected");
            original.DiscoverRecoveryClients = () => new([], []);
            original.AcquireRecoveryTransition = () => new MemoryStream();
            var oldWindow = active!;
            oldWindow.DisconnectRecoveryFixture();
            await Until(() => !AppInputSession.IsRecovering);
            var restored = AppInputSession.Current;
            check(restored is { Ready: true } && !ReferenceEquals(original, restored) && oldWindow.IsDisposed
                && active is { Visible: true } && active.RecoverySnapshot().Setup.Clients.Single().ProcessId == primary.ProcessId,
                "A client disconnect automatically restores the shared runtime and floating controls for the verified survivor.");
            check(active!.RecoverySnapshot().Buttons.Length == buttons.Length && active.RecoverySequenceCount == 0,
                "Recovery retains standalone buttons and does not replay the interrupted sequence.");
            check(AppInputSession.LoadingToggleWindow((nint)second.Window, (uint)second.ProcessId) == second
                && restored!.ShortcutClients.All(c => c.ProcessId != second.ProcessId)
                && AppInputSession.LoadingToggleWindow((nint)second.Window, (uint)primary.ProcessId) == null,
                "A reconnecting EQ window is retained only for local toggles, never for forwarding.");
            original.CloseIfOwned();
            check(AppInputSession.LoadingToggleWindow((nint)second.Window, (uint)second.ProcessId) == null,
                "Closing the recovered session forgets waiting windows.");
            check(AppInputSession.Current is null && restored!.IsClosed && !AppInputSession.HasPendingReconnect,
                "The logical input owner can close its automatic recovery successor and cancel monitoring.");
            AppInputSession.Stop();

            // The fixture controller holds the real scheduler's completion. A
            // missing reply leaves delivery unknown, so only a new press can act.
            foreach (var kind in new[] { FloatingWorkspace.SenderFailure.TapTimeout,
                FloatingWorkspace.SenderFailure.TapIncomplete, FloatingWorkspace.SenderFailure.CancellationTimeout,
                FloatingWorkspace.SenderFailure.ControllerStopped, FloatingWorkspace.SenderFailure.DeviceChanged })
            {
                var interrupted = await AppInputSession.Start(live, buttons, path, Path.Combine(directory, kind + ".jsonl"),
                    preferences, ConfigureRecovery);
                int verified = 0;
                interrupted.VerifyRecoveryClient = c => { Interlocked.Increment(ref verified); return c; };
                interrupted.AcquireRecoveryTransition = () => new MemoryStream();
                var failed = active!;
                using (var held = failed.BeginRecoveryActionFixture())
                {
                    await Until(() => held.AcceptedCount == 1);
                    failed.InterruptRecoveryFixture(kind);
                    check(interrupted.IsClosed && failed.FailureKind == kind && held.AcceptedCount == 1,
                        $"{kind} closes the old sender without resending the pending key.");
                }
                await Until(() => AppInputSession.Current is { Ready: true } && !AppInputSession.IsRecovering);
                check(verified >= 2 && active != failed && active!.RecoverySequenceCount == 0 &&
                    AppInputSession.Current!.ShortcutClients.Single().ProcessId == primary.ProcessId,
                    $"{kind} re-verifies the selected client and restores shortcuts with no replay.");
                using (var fresh = active!.BeginRecoveryActionFixture())
                {
                    await Until(() => fresh.AcceptedCount == 1);
                    fresh.Release();
                    await Until(() => fresh.CompletedByScheduler);
                    check(active!.RecoverySequenceCount == 1 && fresh.CompletedCount == 1,
                        $"The next explicit action completes once after {kind}.");
                }
                interrupted.CloseIfOwned();
            }

            foreach (string error in new[] { "A different TeamBridge build is loaded; restart this client",
                "Input API already redirected by another component", "Unexpected controller error" })
            {
                var blocked = await AppInputSession.Start(live, buttons, path,
                    Path.Combine(directory, "blocked-" + Guid.NewGuid().ToString("N") + ".jsonl"), preferences, ConfigureRecovery);
                active!.DisconnectRecoveryFixture(error);
                check(blocked.IsClosed && AppInputSession.ActiveProfile == null && !AppInputSession.IsRecovering,
                    $"A permanent or unknown sender failure does not trigger another connection attempt. {error}");
            }

            // Closing all controls before a later failure must not revive them.
            var cleared = await AppInputSession.Start(live, buttons, path, Path.Combine(directory, "cleared-recovery.jsonl"), preferences, ConfigureRecovery);
            cleared.VerifyRecoveryClient = c => c;
            cleared.DiscoverRecoveryClients = () => new([], []);
            cleared.AcquireRecoveryTransition = () => new MemoryStream();
            await AppInputSession.Clear(path);
            check(active!.RecoverySnapshot().Buttons.Length == 0 && active.RecoverySnapshot().Setup.Team.Buttons.Length == 0,
                "Recovery snapshots omit deliberately cleared hotkeys.");
            AppInputSession.Stop();

            using var gate = new ManualResetEventSlim();
            var cancellable = await AppInputSession.Start(live, buttons, path, Path.Combine(directory, "cancel-recovery.jsonl"), preferences, ConfigureRecovery);
            cancellable.VerifyRecoveryClient = c => { gate.Wait(TimeSpan.FromSeconds(3)); return c; };
            cancellable.DiscoverRecoveryClients = () => new([], []);
            cancellable.AcquireRecoveryTransition = () => new MemoryStream();
            active!.DisconnectRecoveryFixture();
            check(AppInputSession.IsRecovering, "Recovery holds application lifetime while rebuilding input.");
            check(AppInputSession.LoadingToggleWindow((nint)primary.Window, (uint)primary.ProcessId) == primary,
                "A local pass-through toggle can find the enrolled window while its sender is being rebuilt.");
            AppInputSession.Stop(); gate.Set();
            check(AppInputSession.LoadingToggleWindow((nint)primary.Window, (uint)primary.ProcessId) == null,
                "Stopping recovery also stops accepting toggles from that window.");
            await Until(() => !AppInputSession.IsRecovering);
            check(AppInputSession.Current is null, "An explicit stop during recovery prevents controls from reopening.");
        }
        finally
        {
            AppInputSession.Stop(); dummy.StandardInput.Close();
            if (!dummy.WaitForExit(3000)) dummy.Kill();
        }
    }
}

internal sealed partial class FloatingWorkspace
{
    internal long RecoverySequenceCount => sequence;
    internal void InterruptRecoveryFixture(SenderFailure kind)
    {
        if (!tapInFlight || Path.GetFileName(live.Controller) != "BarUiTestController.exe")
            throw new InvalidOperationException("Expected a held fixture action.");
        switch (kind)
        {
            case SenderFailure.TapTimeout:
                TapClock = () => pendingSince + 3000;
                CheckDelivery();
                break;
            case SenderFailure.TapIncomplete:
                Receive(JsonSerializer.SerializeToElement(new { type = "complete", id = sequence, ok = false,
                    targets = new[] { new { pid = current[0].ProcessId, result = 4 } } }));
                break;
            case SenderFailure.CancellationTimeout:
                CancelPendingInput("Fixture cancellation");
                ControlClock = () => controlPendingSince + 3000;
                CheckDelivery();
                break;
            case SenderFailure.ControllerStopped:
            case SenderFailure.DeviceChanged:
                string message = kind == SenderFailure.ControllerStopped
                    ? "The native input controller stopped unexpectedly" : "Input device was replaced; reconnect the controls";
                Receive(JsonSerializer.SerializeToElement(new { type = "error", message }));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }
    internal void DisconnectRecoveryFixture(string message = "A client disconnected; reconnect input from Setup")
    {
        busy = true; sequence = 20;
        remainingTaps = new([new(Environment.ProcessId, "fixture", "Fixture", "1", 2),
            new(Environment.ProcessId, "fixture", "Fixture", "2", 3)]);
        Receive(JsonSerializer.SerializeToElement(new { type = "error", message }));
    }
}
