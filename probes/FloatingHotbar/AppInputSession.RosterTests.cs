using TeamBar;

internal static partial class AppInputSessionTests
{
    private static async Task KnownRosterTests(string directory, LiveSetup live, SavedButton[] buttons, IUserSettingsStore preferences,
        Action<FloatingWorkspace> configure, Action<bool, string> check)
    {
        var primary = live.Identities!.Single();
        var candidate = primary with { ProcessId = 456, StartedUtcTicks = 789, Window = 456, Character = new("Known", 10, 130) };
        var knownTeam = TeamEditing.MergeDetected(live.Team, [candidate]);
        var known = live with { Team = knownTeam };
        DetectedClient[] Eligible(LiveSetup setup, DetectedClient[] scan, DetectedClient[] previous, SavedButton[]? saved = null)
            => AppInputSession.KnownRosterCandidates(setup, saved ?? [], [primary], [primary], scan, previous);
        check(Eligible(known, [candidate], []).Length == 0 && Eligible(known, [candidate], [candidate]).Single() == candidate,
            "Cold-start discovery requires two stable observations before enrolling an already known character.");
        var patchedClient = candidate with { BuildSha256 = new string('a', 64) };
        check(Eligible(known, [primary, patchedClient], [primary, patchedClient]).SingleOrDefault() == patchedClient,
            "A known character on a newly validated Live build can join clients still running the earlier build.");
        check(Eligible(known, [patchedClient], [candidate]).Length == 0
            && Eligible(known, [candidate], [patchedClient]).Length == 0,
            "A build change between discovery observations restarts the stability requirement.");
        check(!Identity.SameCharacterSession(candidate, patchedClient),
            "Allowing a new validated build does not weaken verification of an already bound game session.");
        var unsupported = Identity.DiscoverInput([candidate.ProcessId], _ => throw new InvalidDataException("Unsupported code layout"));
        check(unsupported.Clients.Length == 0 && unsupported.Errors.Length == 1
            && Eligible(known, unsupported.Clients, [patchedClient]).Length == 0,
            "A build rejected by production discovery never becomes a reconnect candidate.");
        check(Eligible(live, [candidate], [candidate]).Length == 0,
            "An unrelated newly discovered character is never added to the input roster.");
        check(Eligible(live with { AutoConnectCharacterNames = ["Known"] }, [candidate], [candidate]).Length == 1,
            "Configured spell/dock character names can identify an eligible known recipient.");
        check(Eligible(known with { ExcludedCharacterNames = ["kNoWn"] }, [candidate], [candidate]).Length == 0
            && Eligible(known with { ExcludedCharacterNames = ["Known"] }, [candidate with { ProcessId = 457 }], [candidate with { ProcessId = 457 }]).Length == 0,
            "Explicit character exclusions remain effective across process restarts and casing differences.");
        foreach (var invalid in new[] { candidate with { UserAssigned = true }, candidate with { BuildSha256 = "other" },
            candidate with { BuildSha256 = "" }, candidate with { BuildSha256 = new string('a', 63) },
            candidate with { BuildSha256 = new string('g', 64) },
            candidate with { ClientChannel = "Beta" }, candidate with { Character = new("Known", 0, 130) },
            candidate with { Character = new("Known", 10, 0) }, candidate with { Window = 0 } })
            check(Eligible(known, [invalid], [invalid]).Length == 0,
                "Automatic roster policy rejects manual identities, invalid build hashes, other channels, and incomplete identities.");
        check(Eligible(known, [candidate, candidate with { ProcessId = 457 }], [candidate]).Length == 0
            && Eligible(known, [candidate], [candidate, candidate with { ProcessId = 457 }]).Length == 0,
            "Duplicate character names in either observation defer automatic enrollment.");
        check(AppInputSession.KnownRosterCandidates(known, [], [primary with { UserAssigned = true }], [], [candidate], [candidate]).Length == 0,
            "A manually assigned roster cannot grant automatic identity discovery trust.");

        using var child = FixtureProcess(live.Controller); child.Start();
        try
        {
            candidate = candidate with { ProcessId = child.Id, StartedUtcTicks = child.StartTime.ToUniversalTime().Ticks };
            knownTeam = TeamEditing.MergeDetected(live.Team, [candidate]);
            var hidden = buttons[0].Value with { Id = "known-dock", Floating = false, Characters = knownTeam.Characters,
                Personas = knownTeam.Personas, Rules = [new(new(CharacterId: "known"), "Ctrl+Shift+Alt+Y")] };
            SavedButton[] hiddenButtons = [new(Path.Combine(directory, "known-dock.json"), hidden, [])];
            check(Eligible(live, [candidate], [candidate], hiddenButtons).Length == 1,
                "A saved dock-only button supplies its known recipient without requiring a floating surface.");
            var cold = live with { Team = live.Team with { Buttons = [] } };
            string path = Path.Combine(directory, "known-roster-team.json");
            TeamEditing.Save(path, cold.Team, []);
            FloatingWorkspace? active = null;
            int workspacesCreated = 0;
            void Configure(FloatingWorkspace workspace) { configure(workspace); active = workspace; workspacesCreated++; }
            async Task Until(Func<bool> condition)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                while (!condition()) await Task.Delay(20, timeout.Token);
            }
            int scans = 0;
            DetectedClient[] discovered = [candidate];
            void Inject(AppInputSession session)
            {
                session.VerifyRecoveryClient = c => c;
                session.DiscoverRecoveryClients = () => { Interlocked.Increment(ref scans); return new(discovered, []); };
                session.AcquireRecoveryTransition = () => new MemoryStream();
                session.RecoveryPollInterval = TimeSpan.FromMilliseconds(50);
            }
            var original = await AppInputSession.Start(cold, hiddenButtons, path, Path.Combine(directory, "known-before.jsonl"), preferences, Configure);
            Inject(original);
            int beforeEnrollment = workspacesCreated;
            using (var action = active!.BeginRecoveryActionFixture())
            {
                await Until(() => action.AcceptedCount == 1);
                original.RequestRosterRefresh();
                await Until(() => scans >= 2);
                check(ReferenceEquals(AppInputSession.Current, original) && original.ConnectedIdentities.Length == 1
                    && !AppInputSession.HasPendingReconnect && !AppInputSession.IsRecovering && action.Pending
                    && action.CompletedCount == 0 && workspacesCreated == beforeEnrollment,
                    "Healthy roster monitoring waits for the scheduled native release without replacing the busy host.");
                action.Release(); original.RequestRosterRefresh();
                await Until(() => AppInputSession.Current is { Ready: true } current && current != original
                    && current.ConnectedIdentities.Length == 2 && !AppInputSession.IsRecovering);
                check(action.AcceptedCount == 1 && action.CompletedCount == 1 && action.CompletedByScheduler
                    && workspacesCreated == beforeEnrollment + 1,
                    "One release creates exactly one roster successor without replaying its completed action.");
            }
            var successor = AppInputSession.Current!;
            check(successor.Ready && active!.RecoverySnapshot().Buttons.Length == 1 && active.RecoverySequenceCount == 0
                && !AppInputSession.HasPendingReconnect,
                "A dock-only host automatically enrolls its newly loaded known recipient without replaying a key.");
            // Recovery's verification and discovery run at different points in
            // time. A transient miss must not look like a new native enrollment.
            string repeat = "repeat:" + RepeatActionKeys.Saved(hidden.Id);
            check(active!.RunButtonShortcut(repeat).StartsWith("Repeating"),
                "The newly enrolled recipient can start a repeat.");
            int missed = 0;
            discovered = [primary, candidate];
            successor.VerifyRecoveryClient = c =>
            {
                if (c.ProcessId != primary.ProcessId) return c;
                Interlocked.Increment(ref missed);
                throw new IOException("Fixture zoning");
            };
            successor.RequestRosterRefresh();
            await Until(() => Volatile.Read(ref missed) >= 3);
            check(ReferenceEquals(AppInputSession.Current, successor) && active!.RunButtonShortcut(repeat) == "Repeat stopped.",
                "Rediscovering an enrolled session after a temporary verification miss preserves the running repeat.");
            original.CloseIfOwned();
            check(successor.IsClosed && AppInputSession.Current is null && !AppInputSession.HasPendingReconnect,
                "An overlay manager's original owner closes its automatic roster successor.");

            using (var third = FixtureProcess(live.Controller))
            {
                third.Start();
                try
                {
                    var zoning = primary with { ProcessId = third.Id, StartedUtcTicks = third.StartTime.ToUniversalTime().Ticks,
                        Window = 678, Character = new("Loading", 3, 130) };
                    DetectedClient[] initial = [primary, candidate, zoning];
                    var three = TeamEditing.MergeDetected(cold.Team, initial);
                    var first = await AppInputSession.Start(cold with { Team = three, Identities = initial,
                        Clients = TeamEditing.Bind(three, initial) }, hiddenButtons, path,
                        Path.Combine(directory, "known-independent.jsonl"), preferences, Configure);
                    var returned = candidate with { Window = 987 };
                    discovered = [primary, returned];
                    Inject(first);
                    first.VerifyRecoveryClient = expected => discovered.FirstOrDefault(c => Identity.Same(expected, c))
                        ?? throw new IOException("Fixture window unavailable");
                    int started = workspacesCreated;
                    AppInputSession.RequestShortcutRefresh();
                    await Until(() => AppInputSession.Current is { Ready: true } partial && partial != first
                        && !AppInputSession.IsRecovering && partial.ShortcutClients.Contains(returned));
                    var partialSession = AppInputSession.Current!;
                    check(partialSession.ShortcutClients.SequenceEqual([primary, returned]) && AppInputSession.HasPendingReconnect
                        && active!.RecoverySequenceCount == 0 && workspacesCreated == started + 1,
                        "A stable replacement window rejoins while a different client is zoning. No shortcut is replayed.");
                    discovered = [primary, returned, zoning];
                    AppInputSession.RequestShortcutRefresh();
                    await Until(() => AppInputSession.Current is { Ready: true } full && full != partialSession
                        && !AppInputSession.IsRecovering && full.ShortcutClients.Contains(zoning));
                    check(AppInputSession.Current!.ShortcutClients.Length == 3 && !AppInputSession.HasPendingReconnect &&
                        active!.RecoverySequenceCount == 0 && workspacesCreated == started + 2,
                        "The previously loading character rejoins independently after verification.");
                }
                finally
                {
                    AppInputSession.Stop();
                    third.StandardInput.Close(); if (!third.WaitForExit(3000)) third.Kill();
                }
            }
            discovered = [primary, candidate];
            var replacement = await AppInputSession.Start(cold, hiddenButtons, path, Path.Combine(directory, "known-manual-replacement.jsonl"), preferences, Configure);
            Inject(replacement); original.CloseIfOwned();
            check(ReferenceEquals(AppInputSession.Current, replacement) && replacement.Ready,
                "An old automatic owner cannot close a separately applied replacement session.");
            await AppInputSession.Clear(path); int afterClear = scans;
            replacement.RequestRosterRefresh(); await Task.Delay(650);
            check(ReferenceEquals(AppInputSession.Current, replacement) && scans == afterClear && !AppInputSession.HasPendingReconnect,
                "Deliberately clearing controls cancels roster monitoring and cannot reopen hidden hotkeys.");
            AppInputSession.Stop();

            discovered = [];
            var shared = await AppInputSession.Start(cold, hiddenButtons, path,
                Path.Combine(directory, "known-shared-clear.jsonl"), preferences, Configure);
            Inject(shared); active!.SetRosterSpellRegistration(true);
            await AppInputSession.Clear(path);
            // The reloaded saved library also contains normal floating controls.
            // A dock edit on a cleared host should update only its known recipients.
            var updatedLibrary = hiddenButtons.Concat(buttons).ToArray();
            AppInputSession.UpdateSavedConfiguration(path, live.Team, updatedLibrary, preserveClearedHotkeys: true);
            check(!active.Visible && active.RecoverySnapshot().Setup.FloatingHotkeysCleared && active.RecoverySnapshot().Buttons.Length == 0,
                "Editing a dock after Close floating buttons leaves the shared spell host's floating buttons closed.");
            discovered = [candidate]; shared.RequestRosterRefresh();
            await Until(() => AppInputSession.Current is { Ready: true } current && current != shared
                && current.ConnectedIdentities.Length == 2 && !AppInputSession.IsRecovering);
            check(active!.RecoverySnapshot().Buttons.Length == 0 && active.RecoverySnapshot().Setup.Team.Buttons.Length == 0
                && (active.RecoverySnapshot().Setup.Team.Groups?.Length ?? 0) == 0 && !active.Visible && active.RecoverySequenceCount == 0,
                "Clearing hotkeys retains shared spell roster refresh without resurrecting floating controls or replaying input.");
            AppInputSession.UpdateSavedConfiguration(path, live.Team, updatedLibrary, preserveClearedHotkeys: true);
            check(!active.Visible && active.RecoverySnapshot().Setup.FloatingHotkeysCleared && active.RecoverySnapshot().Buttons.Length == 0,
                "A dock edit on a reconnected shared host retains the earlier close decision.");
            var previousHost = AppInputSession.Current!;
            using (var resume = new ManualResetEventSlim())
            {
                active.SetRosterSpellRegistration(true);
                previousHost.VerifyRecoveryClient = c => { resume.Wait(TimeSpan.FromSeconds(5)); return c; };
                active.DisconnectRecoveryFixture();
                await Until(() => AppInputSession.Current is null && AppInputSession.HasPendingReconnect);
                AppInputSession.UpdateSavedConfiguration(path, live.Team, updatedLibrary, preserveClearedHotkeys: true);
                resume.Set();
                await Until(() => AppInputSession.Current is { Ready: true } current && current != previousHost
                    && !AppInputSession.IsRecovering);
                check(active.RecoverySnapshot().Buttons.Length == 0 && !active.Visible && active.RecoverySnapshot().Setup.FloatingHotkeysCleared,
                    "An overlay edit during a disconnected spell host's pending recovery cannot repopulate cleared buttons.");
                AppInputSession.Current!.VerifyRecoveryClient = c => c;
            }
            shared.CloseIfOwned();

            using var discoveryGate = new ManualResetEventSlim();
            bool entered = false;
            var stopped = await AppInputSession.Start(cold, hiddenButtons, path, Path.Combine(directory, "known-stop-pending.jsonl"), preferences, Configure);
            Inject(stopped);
            stopped.DiscoverRecoveryClients = () => { entered = true; discoveryGate.Wait(TimeSpan.FromSeconds(3)); return new([candidate], []); };
            stopped.RequestRosterRefresh(); await Until(() => entered);
            AppInputSession.Stop(); discoveryGate.Set(); await Task.Delay(650);
            check(AppInputSession.Current is null && !AppInputSession.HasPendingReconnect,
                "A discovery finishing after Stop cannot resurrect the input host.");

            var revoked = await AppInputSession.Start(cold, hiddenButtons, path, Path.Combine(directory, "known-memory-revoked.jsonl"), preferences, Configure);
            Inject(revoked); GameDataAccess.SetEnabled(MemoryFeature.ScreenDetection, false); AppInputSession.RevokeGameData(MemoryFeature.ScreenDetection);
            revoked.RequestRosterRefresh(); await Task.Delay(650);
            check(AppInputSession.Current is null && !AppInputSession.HasPendingReconnect,
                "Memory revocation cancels ongoing roster reconciliation.");
            var manualClient = primary with { UserAssigned = true };
            var manual = await AppInputSession.Start(cold with { Identities = [manualClient] }, hiddenButtons, path,
                Path.Combine(directory, "known-manual.jsonl"), preferences, Configure);
            Inject(manual); int beforeManual = scans; manual.RequestRosterRefresh(); await Task.Delay(650);
            check(manual.Ready && scans == beforeManual && manual.ConnectedIdentities.Length == 1,
                "Memory-off manual sessions never auto-discover or enroll other characters.");
            AppInputSession.Stop(); GameDataAccess.SetEnabled(MemoryFeature.ScreenDetection, true);
        }
        finally
        {
            AppInputSession.Stop(); GameDataAccess.SetEnabled(MemoryFeature.ScreenDetection, true);
            child.StandardInput.Close(); if (!child.WaitForExit(3000)) child.Kill();
        }
    }
}

internal sealed partial class FloatingWorkspace
{
    internal void SetRosterSpellRegistration(bool registered)
    {
        if (registered) spellWindows[Handle.ToInt64()] = (Environment.ProcessId, "roster-fixture");
        else spellWindows.Clear();
    }
}
