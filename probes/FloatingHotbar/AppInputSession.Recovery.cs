using System.Text.Json;
using TeamBar;

internal sealed partial class AppInputSession
{
    private static RecoveryWatch? recovery;
    internal static bool IsRecovering => recovery?.Rebuilding == true;
    internal static bool HasPendingReconnect => recovery?.PendingReconnect == true;
    internal static string? ActiveProfile => Current?.Profile ?? recovery?.Profile;
    private static (DetectedClient[] Clients, InputConnectionProblem Problem, string Technical)? senderFailure;
    internal static ConnectionState? SendingStatus(DetectedClient client)
    {
        if (Current is { IsClosed: false } session && session.workspace.SendingStatus(client) is { } state) return state;
        if (recovery is not { } watch || !watch.WaitingFor(client.Character.Name)) return null;
        return FailedSendingStatus(client, retry: true) ??
            ConnectionState.Send(ActionSender.Waiting, "Retrying", "Finish loading this character to reconnect.", true);
    }
    internal static ConnectionState? FailedSendingStatus(DetectedClient client, bool retry = false) =>
        senderFailure is { } failure && failure.Clients.Any(c => ConnectionSnapshot.MatchesSender(c, client))
            ? ConnectionState.Failure(failure.Problem, retry, failure.Technical) : null;
    internal DetectedClient[] ConnectedIdentities => IsClosed ? [] : workspace.ShortcutClients.ToArray();
    // This lookup is for local pass-through switches only. A loading character
    // remains enrolled even when omitted from the current input routing roster.
    internal static DetectedClient? LoadingToggleWindow(nint window, uint pid)
    {
        if (window == 0 || pid == 0 || !GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection)) return null;
        bool Matches(DetectedClient client) => !client.UserAssigned && client.ClientChannel == "Live"
            && client.ProcessId == pid && client.Window == window.ToInt64() && client.StartedUtcTicks > 0;
        if (Current is { IsClosed: false, reportedReady: true } session && session.workspace.LoadingWindows.FirstOrDefault(Matches) is { } loading)
            return loading;
        return recovery?.WaitingWindow(Matches);
    }

    internal Func<DetectedClient, DetectedClient> VerifyRecoveryClient;
    internal Func<Discovery> DiscoverRecoveryClients;
    internal Func<IDisposable?> AcquireRecoveryTransition = () => SpellOverlayInputHost.TryBeginTransition();
    internal TimeSpan RecoveryPollInterval = TimeSpan.FromSeconds(2);

    internal void RequestRosterRefresh()
    {
        if (ReferenceEquals(Current, this) && recovery is { } watch && ReferenceEquals(watch.Owner, this)) watch.RequestPoll();
    }
    // A shortcut can arrive between losing the old sender and verifying the
    // replacement. Wake only the existing watch. Never start a stopped profile.
    internal static void RequestShortcutRefresh()
    {
        if (recovery is { } watch && ReferenceEquals(watch.Owner, Current)) watch.RequestPoll();
    }
    private void WatchKnownCharacters(LiveSetup initial, SavedButton[] saved, IUserSettingsStore? preferences, Action<FloatingWorkspace>? configure)
    {
        if (!GameDataAccess.IsEnabled(identityFeature) || initial.Identities?.Any(c => !c.UserAssigned) != true) return;
        var watch = new RecoveryWatch(this, initial, saved, preferences, configure) { Owner = this, Rebuilding = false };
        recovery = watch;
        _ = watch.Run(initialDelay: true);
    }

    private static void CancelRecovery(AppInputSession? owner = null)
    {
        if (recovery is not { } watch || owner is not null && !ReferenceEquals(watch.Owner, owner)) return;
        recovery = null; watch.Stop.Cancel();
        TeamBarApplication.Current?.CheckIdle();
    }
    private bool TryRecoverDisconnectedClients(IUserSettingsStore? preferences, Action<FloatingWorkspace>? configure)
    {
        if (disposed || !GameDataAccess.IsEnabled(identityFeature)) return false;
        if (recovery is { } ongoing)
        {
            if (!ReferenceEquals(ongoing.Owner, this)) return false;
            ongoing.Capture(this);
            ongoing.Owner = null; ongoing.Rebuilding = true;
            Dispose(preserveRecovery: true);
            ongoing.ReportReconnect();
            ongoing.RequestPoll();
            return true;
        }
        var snapshot = workspace.RecoverySnapshot();
        // Spell-only hosts retain their existing overlay-manager lifecycle.
        if (snapshot.Setup.Team.Buttons.Length == 0 && (snapshot.Setup.Team.Groups?.Length ?? 0) == 0 && snapshot.Buttons.Length == 0) return false;
        var watch = new RecoveryWatch(this, snapshot.Setup, snapshot.Buttons, preferences, configure);
        recovery = watch;
        Dispose(preserveRecovery: true); // Drops every interrupted gesture and sequence.
        _ = watch.Run();
        return true;
    }

    private static DetectedClient[] VerifiedSurvivors(LiveSetup previous, Func<DetectedClient, DetectedClient> verify)
    {
        var verified = new List<DetectedClient>();
        foreach (var expected in previous.Identities ?? [])
        {
            try
            {
                var actual = verify(expected);
                if (Identity.SameCharacterSession(expected, actual)) verified.Add(actual);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException or ArgumentException
                or System.ComponentModel.Win32Exception or UnauthorizedAccessException) { }
        }
        return verified.ToArray();
    }
    internal static LiveSetup RecoverySetup(LiveSetup previous, Func<DetectedClient, DetectedClient> verify)
    {
        var identities = VerifiedSurvivors(previous, verify);
        if (identities.Length == 0) throw new IOException("Waiting for your selected characters to return.");
        return BindRecovery(previous, identities);
    }
    private static LiveSetup BindRecovery(LiveSetup previous, DetectedClient[] identities)
    {
        ClientSessions.ValidateAssignments(identities);
        var team = TeamEditing.MergeDetected(previous.Team, identities);
        var bindings = TeamEditing.Bind(team, identities); Routing.Validate(team, bindings);
        return previous with { Team = team, Clients = bindings, Identities = identities };
    }

    // A new process needs two consecutive unambiguous, fully loaded observations,
    // followed by verification immediately before connection.
    internal static DetectedClient[] ReturningClients(DetectedClient[] wanted, DetectedClient[] connected,
        DetectedClient[] scan, DetectedClient[] previousScan)
    {
        var added = new List<DetectedClient>();
        foreach (var expected in wanted)
        {
            if (connected.Any(c => c.Character.Name.Equals(expected.Character.Name, StringComparison.OrdinalIgnoreCase))) continue;
            var matches = scan.Where(c => c.Character.Name.Equals(expected.Character.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1) continue;
            var candidate = matches[0];
            if (expected.UserAssigned || candidate.UserAssigned || candidate.ClientChannel != "Live"
                || !ValidRecoveryBuild(candidate.BuildSha256) || candidate.Character.ClassId is < 1 or > 16
                || candidate.Character.Level is < 1 or > 255 || candidate.ProcessId <= 0 || candidate.StartedUtcTicks <= 0 || candidate.Window == 0
                || connected.Any(c => c.ProcessId == candidate.ProcessId)) continue;
            var prior = previousScan.Where(c => c.Character.Name.Equals(expected.Character.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (prior.Length == 1 && !prior[0].UserAssigned && Identity.Same(prior[0], candidate)) added.Add(candidate);
        }
        return added.ToArray();
    }

    private static bool ValidRecoveryBuild(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);

    internal static DetectedClient[] KnownRosterCandidates(LiveSetup setup, SavedButton[] buttons, DetectedClient[] wanted,
        DetectedClient[] connected, DetectedClient[] scan, DetectedClient[] previousScan)
    {
        var excluded = setup.ExcludedCharacterNames.Concat(wanted.Where(c => c.UserAssigned).Select(c => c.Character.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var known = setup.Team.Characters.Select(c => c.Name).Concat(buttons.SelectMany(b => b.Value.Characters).Select(c => c.Name))
            .Concat(setup.AutoConnectCharacterNames).Concat(wanted.Select(c => c.Character.Name)).Where(name => !excluded.Contains(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Discovery already validates each running Live image independently. A
        // relog can update one client while its peers keep the previous image;
        // their historical hashes must not become an allowlist for new sessions.
        // A manual-only roster still cannot grant automatic discovery trust.
        if (!wanted.Any(c => !c.UserAssigned && c.ClientChannel == "Live" && ValidRecoveryBuild(c.BuildSha256))) return [];
        var eligible = scan.Where(c => known.Contains(c.Character.Name) && !c.UserAssigned && c.ClientChannel == "Live"
            && ValidRecoveryBuild(c.BuildSha256)).ToArray();
        // ReturningClients requires unique, complete observations in both scans,
        // and never adopts a process already enrolled for another character.
        return ReturningClients(eligible, connected, scan, previousScan);
    }

    private sealed class RecoveryWatch
    {
        internal readonly string Profile;
        internal readonly Guid Ownership;
        internal MemoryFeature IdentityFeature => setup.IdentityFeature;
        internal readonly CancellationTokenSource Stop = new();
        internal AppInputSession? Owner;
        internal bool Rebuilding = true;
        internal bool RequireSpellRegistrations;
        private LiveSetup setup;
        private SavedButton[] buttons;
        private DetectedClient[] wanted;
        private readonly IUserSettingsStore? preferences;
        private readonly Action<FloatingWorkspace>? configure;
        private Func<DetectedClient, DetectedClient> verify;
        private Func<Discovery> discover;
        private Func<IDisposable?> transition;
        private TimeSpan interval;
        private readonly SemaphoreSlim pollRequested = new(0, 1);
        private DetectedClient[] previousScan = [];
        private string? lastMessage;
        private int failures;
        private int rapidDisconnects;
        private long lastDisconnect, reconnectAfter;
        internal bool PendingReconnect => Owner is null || wanted.Any(w => !setup.Identities!.Any(c =>
            c.Character.Name.Equals(w.Character.Name, StringComparison.OrdinalIgnoreCase)));

        internal DetectedClient? WaitingWindow(Func<DetectedClient, bool> matches)
        {
            if (Owner is null && CurrentOwner && !Stop.IsCancellationRequested &&
                setup.Identities?.FirstOrDefault(matches) is { } client) return client;
            return wanted.FirstOrDefault(c => matches(c) && WaitingFor(c.Character.Name));
        }
        internal bool WaitingFor(string name) => !Stop.IsCancellationRequested && CurrentOwner
            && (!RequireSpellRegistrations || Owner is null || Owner.workspace.HasSpellRegistrations)
            && wanted.Any(w => w.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            && (Owner is null || !setup.Identities!.Any(c => c.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));

        internal RecoveryWatch(AppInputSession source, LiveSetup initial, SavedButton[] saved,
            IUserSettingsStore? settings, Action<FloatingWorkspace>? configureWorkspace)
        {
            Profile = source.Profile; Ownership = source.ownership; setup = initial; buttons = saved; wanted = initial.Identities!;
            preferences = settings; configure = configureWorkspace; verify = source.VerifyRecoveryClient;
            discover = source.DiscoverRecoveryClients; transition = source.AcquireRecoveryTransition;
            interval = source.RecoveryPollInterval;
        }
        internal void Capture(AppInputSession source)
        {
            (setup, buttons) = source.workspace.RecoverySnapshot();
            verify = source.VerifyRecoveryClient; discover = source.DiscoverRecoveryClients;
            transition = source.AcquireRecoveryTransition; interval = source.RecoveryPollInterval;
        }
        internal void RequestPoll()
        {
            try { if (pollRequested.CurrentCount == 0) pollRequested.Release(); }
            catch (Exception error) when (error is ObjectDisposedException or SemaphoreFullException) { }
        }
        internal void UpdateConfiguration(TeamDefinition team, SavedButton[] savedButtons, bool preserveClearedHotkeys)
        {
            if (preserveClearedHotkeys && setup.FloatingHotkeysCleared)
            {
                setup = setup.RememberOverlayRecipients(savedButtons);
                return;
            }
            RequireSpellRegistrations = false;
            setup = setup with { Team = team, FloatingHotkeysCleared = false };
            buttons = savedButtons;
        }
        private void Report(string message, bool showNotification = false)
        {
            if (lastMessage == message) return;
            lastMessage = message;
            TeamBarApplication.Current?.UpdateInputStatus(message, Profile, Owner?.workspace.RecoverySnapshot().Setup.Identities, showNotification);
        }
        internal void ReportReconnect()
        {
            // A sender that repeatedly starts and immediately stops must not
            // cycle at the discovery rate. The first disconnect retries promptly.
            long now = Environment.TickCount64;
            rapidDisconnects = lastDisconnect != 0 && now - lastDisconnect < 60000
                ? Math.Min(rapidDisconnects + 1, 5) : 0;
            lastDisconnect = now;
            reconnectAfter = now + (rapidDisconnects == 0 ? 0 : Math.Min(30000, 1000 << rapidDisconnects));
            Report("Reconnecting the sender. Interrupted actions were cancelled. Wait for the connection before trying again.");
        }
        private bool CurrentOwner => ReferenceEquals(Current, Owner);
        internal async Task Run(bool initialDelay = false)
        {
            try
            {
                bool delay = initialDelay;
                long notBefore = 0;
                while (!Stop.IsCancellationRequested && ReferenceEquals(recovery, this))
                {
                    if (delay)
                        await pollRequested.WaitAsync(failures == 0 ? interval : TimeSpan.FromSeconds(Math.Min(30, 2 << failures)), Stop.Token);
                    delay = true;
                    long remaining = Math.Max(notBefore, reconnectAfter) - Environment.TickCount64;
                    if (remaining > 0) await Task.Delay(TimeSpan.FromMilliseconds(remaining), Stop.Token);
                    if (!GameDataAccess.IsEnabled(IdentityFeature)) break;
                    try { await Poll(); failures = 0; }
                    catch (OperationCanceledException) when (Stop.IsCancellationRequested) { break; }
                    catch (Exception error)
                    {
                        failures = Math.Min(failures + 1, 4);
                        previousScan = [];
                        var problem = InputConnectionProblems.Describe(error);
                        senderFailure ??= (setup.Identities ?? [], problem, error.ToString());
                        bool blocked = error is InputConnectionException && !problem.RetryAutomatically
                            || problem.Code is "access_denied" or "bridge_mismatch" or "input_conflict"
                            or "bridge_load_timeout" or "component_unavailable" or "process_unavailable";
                        Report(blocked || problem.RetryAutomatically ? problem.Display(!blocked)
                            : "Sender waiting to reconnect: " + error.Message + " Retrying automatically.");
                        // Do not repeatedly attach to a client with an incompatible
                        // component or a loader thread whose completion is unknown.
                        if (blocked) break;
                    }
                    finally
                    {
                        Rebuilding = false;
                        // Repeated stale-status nudges cannot defeat startup-error backoff.
                        notBefore = Environment.TickCount64 + (failures == 0 ? 500 : Math.Min(30000, 2000 << failures));
                    }
                    if (!CurrentOwner) break;
                }
            }
            catch (OperationCanceledException) when (Stop.IsCancellationRequested) { }
            finally
            {
                if (ReferenceEquals(recovery, this)) recovery = null;
                Stop.Dispose(); pollRequested.Dispose(); TeamBarApplication.Current?.CheckIdle();
            }
        }
        private async Task Poll()
        {
            if (!CurrentOwner) return;
            if (RequireSpellRegistrations && Owner is not null && !Owner.workspace.HasSpellRegistrations) return;
            if (Owner is { } owner) Capture(owner);
            var before = Owner;
            var capturedSetup = setup;
            // Discovery runs off the UI thread at a bounded cadence. A newly loaded
            // known recipient must not require a manual Settings refresh.
            var observed = await Task.Run(() =>
            {
                var survivors = VerifiedSurvivors(capturedSetup, verify);
                return (Survivors: survivors, Scan: discover().Clients);
            }, Stop.Token);
            Stop.Token.ThrowIfCancellationRequested();
            if (!CurrentOwner || !ReferenceEquals(Owner, before) || !GameDataAccess.IsEnabled(IdentityFeature)) return;
            var additions = KnownRosterCandidates(capturedSetup, buttons, wanted, observed.Survivors, observed.Scan, previousScan);
            previousScan = observed.Scan;
            var nextClients = observed.Survivors.Concat(additions).ToArray();
            // Verification can miss a zoning client that discovery reads a moment
            // later. The same enrollment recovers in place, without interrupting
            // repeats. A replacement or a new teammate still needs a new host.
            if (Owner is not null)
            {
                var enrolled = capturedSetup.Identities!;
                var newSessions = additions.Where(candidate => !enrolled.Any(old =>
                    Identity.SameCharacterSession(old, candidate))).ToArray();
                if (newSessions.Length == 0) return;
                // A verified replacement for an enrolled character must not
                // wait for a different client to finish zoning. The absent
                // characters stay in wanted and rejoin after verification.
                // A new teammate alone never displaces a loading enrollment,
                // and a manual assignment cannot be rediscovered automatically.
                var unavailable = enrolled.Where(old => !nextClients.Any(n =>
                    n.Character.Name.Equals(old.Character.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
                if (unavailable.Length != 0 && (unavailable.Any(c => c.UserAssigned) ||
                    !newSessions.Any(n => enrolled.Any(old =>
                        old.Character.Name.Equals(n.Character.Name, StringComparison.OrdinalIgnoreCase))))) return;
            }
            if (nextClients.Length > 6)
            { Report("More than six known characters are available. Choose the characters to connect in Settings.", showNotification: true); return; }
            if (nextClients.Length == 0)
            {
                Report("Waiting for your selected characters to return. Buttons will reconnect automatically.");
                return;
            }
            if (Owner is not null && !Owner.workspace.CanReconnect)
            { Owner.workspace.StopRepeatForReconfiguration(); return; }
            using var acquired = transition();
            if (acquired is null) return;
            Rebuilding = true;
            var confirmed = await Task.Run(() => nextClients.Select(c =>
            {
                var actual = verify(c);
                if (!Identity.SameCharacterSession(c, actual)) throw new IOException("A returning character is still changing.");
                return actual;
            }).ToArray(), Stop.Token);
            Stop.Token.ThrowIfCancellationRequested();
            if (!CurrentOwner || !ReferenceEquals(Owner, before) || !GameDataAccess.IsEnabled(IdentityFeature)
                || Owner is not null && !Owner.workspace.CanReconnect) return;
            if (Owner is { } active) Capture(active);
            var next = BindRecovery(setup, confirmed);
            var old = Owner; Owner = null;
            old?.Dispose(preserveRecovery: true);
            await Backend.WaitForNativeShutdown();
            Stop.Token.ThrowIfCancellationRequested();
            string log = Path.Combine(Path.GetDirectoryName(Profile)!, "sessions", "recovery-" + Guid.NewGuid().ToString("N") + ".jsonl");
            AppInputSession restored;
            try
            {
                restored = await Start(next, buttons, Profile, log, preferences, configure, continuingRecovery: true, continuingOwnership: Ownership);
            }
            catch (Exception error) when (error is not OperationCanceledException and not InputConnectionException)
            {
                // Discovery can be transiently incomplete. Once sender startup
                // begins, only classified temporary connection errors may retry.
                throw new InputConnectionException(InputConnectionProblems.Describe(error), error);
            }
            if (Stop.IsCancellationRequested) { restored.CloseIfOwned(); return; }
            Owner = restored; setup = next;
            TeamBarApplication.Current?.RefreshKeyboardListener();
            // A relog replaces the enrolled process. Keep the last verified window
            // for each name if it zones again before the next recovery.
            wanted = confirmed.Concat(wanted).DistinctBy(c => c.Character.Name, StringComparer.OrdinalIgnoreCase).ToArray();
            restored.VerifyRecoveryClient = verify; restored.DiscoverRecoveryClients = discover;
            restored.AcquireRecoveryTransition = transition; restored.RecoveryPollInterval = interval;
            var missing = wanted.Where(w => !confirmed.Any(c => c.Character.Name.Equals(w.Character.Name, StringComparison.OrdinalIgnoreCase)))
                .Select(c => c.Character.Name).ToArray();
            restored.journal.WriteLine(JsonSerializer.Serialize(new { kind = "clients_recovered", connected = confirmed.Select(c => c.ProcessId),
                returned = additions.Select(c => c.Character.Name), waiting = missing, inputReplayed = false }));
            Report("Buttons connected for " + string.Join(", ", confirmed.Select(c => c.Character.Name)) + "."
                + (missing.Length == 0 ? "" : " Waiting to reconnect: " + string.Join(", ", missing) + ".")
                + " Interrupted clicks were cancelled.");
        }
    }
}

internal sealed partial class FloatingWorkspace
{
    internal DetectedClient[] LoadingWindows =>
        identityUnavailable && !identityBlocked ? live.Identities!.Where(c => !IsAvailable(c.ProcessId)).ToArray() : [];

    internal ConnectionState? SendingStatus(DetectedClient client)
    {
        if (live.Identities?.Any(active => ConnectionSnapshot.MatchesSender(active, client)) != true) return null;
        if (!Ready) return ConnectionState.Send(ActionSender.Waiting, "Connecting", "Wait for the input session to start.");
        if (EqUiInputPause.Active) return ConnectionState.Send(ActionSender.Paused, "Paused", "Wait for the UI layout change to finish.");
        if (!identityBlocked && !IsAvailable(client.ProcessId))
            return ConnectionState.Send(ActionSender.Waiting, "Waiting", IdentityWaitingMessage, true);
        var state = SpellStatus();
        return !state.Ok || state.Paused
            ? ConnectionState.Send(ActionSender.Paused, "Paused", state.Message)
            : ConnectionState.Send(ActionSender.Connected, "Connected", "The input session includes this character.");
    }

    internal bool HasSpellRegistrations => spellWindows.Count > 0;
    internal bool CanReconnect => !TeamBar.EqUiInputPause.Active && Ready && !busy && !cancelInFlight && pressed is null && dragged is null && !Capture;
    internal Action? HotkeysClearing;
    internal (LiveSetup Setup, SavedButton[] Buttons) RecoverySnapshot()
    {
        if (pendingConfiguration is { } pending) return (live with { Team = pending.Team }, pending.Buttons);
        var team = live.Team with { Buttons = surfaces.Any(s => s.Condition is null && s.Group is null) ? live.Team.Buttons : [],
            Groups = surfaces.Where(s => s.Group is not null).Select(s => s.Group!).ToArray() };
        // Floating=false definitions still identify configured dock recipients.
        // ClearHotkeys explicitly empties appliedButtons before a roster-only rebuild.
        return (live with { Team = team }, appliedButtons);
    }
}
