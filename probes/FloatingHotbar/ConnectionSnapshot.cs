namespace TeamBar;

internal enum ConnectionTarget { Unknown, None, Npc, Player }

internal sealed record ConnectionState(bool Ready, string Label, string Detail, bool Retrying = false, string? Technical = null)
{
    internal ActionReading ReadStatus { get; init; } = Ready ? ActionReading.Live : ActionReading.Waiting;
    internal ActionSender SendStatus { get; init; } = Ready ? ActionSender.Connected : ActionSender.Disconnected;

    internal static ConnectionState Read(ActionReading status, string label, string detail, string? technical = null) =>
        new(status == ActionReading.Live, label, detail, Technical: technical) { ReadStatus = status };
    internal static ConnectionState Send(ActionSender status, string label, string detail, bool retry = false, string? technical = null) =>
        new(status == ActionSender.Connected, label, detail, retry, technical) { SendStatus = status };
    internal static ConnectionState Failure(InputConnectionProblem problem, bool retryScheduled, string? technical)
    {
        bool retry = problem.RetryAutomatically && retryScheduled;
        return Send(retry ? ActionSender.Waiting : ActionSender.Failed, retry ? "Retrying" : "Failed",
            problem.Code == "startup_failed" ? "Refresh characters to try connecting again." : problem.Message,
            retry, technical ?? problem.Message);
    }
}

internal sealed record CharacterConnection(string Name, string Persona, ConnectionState Reading, ConnectionState Sending,
    ConnectionTarget Target = ConnectionTarget.Unknown, AbilitySnapshot? Abilities = null, bool? IsPlayerPet = null)
{
    internal ActionReading ActionReading => Reading.ReadStatus;
    internal ActionSender ActionSender => Sending.SendStatus;
}

// A display-only view of the latest real observations. Opening diagnostics never
// starts discovery, reads a process, checks a pipe or changes the active session.
internal sealed record ConnectionSnapshot(CharacterConnection[] Rows)
{
    internal int ReadingCount => Rows.Count(r => r.Reading.Ready);
    internal int SendingCount => Rows.Count(r => r.Sending.Ready);

    internal static bool IsStale(DateTimeOffset observed, DateTime utcNow)
    {
        var age = utcNow - observed.UtcDateTime;
        return age < TimeSpan.Zero || age >= TimeSpan.FromSeconds(2);
    }

    internal static bool MatchesSender(DetectedClient active, DetectedClient client) => active.UserAssigned
        ? active.ProcessId == client.ProcessId && active.StartedUtcTicks == client.StartedUtcTicks && active.Window == client.Window
            && active.ClientChannel == client.ClientChannel && active.Character.ClassId == client.Character.ClassId
            && active.Character.Name.Equals(client.Character.Name, StringComparison.OrdinalIgnoreCase)
        : !client.UserAssigned && Identity.Same(active, client);

    internal static ConnectionSnapshot Capture(IEnumerable<DetectedClient> clients, IEnumerable<string> knownNames,
        SpellOverlayManagerWindow? manager = null, InputConnectionProblem? startupProblem = null,
        bool retryScheduled = false, string? startupTechnical = null, DetectedClient[]? startupClients = null)
    {
        var roster = clients.ToArray();
        if (manager is not null) roster = manager.RefreshConnectionRoster(roster);
        var names = roster.Select(c => c.Character.Name).Concat(knownNames).Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        var startup = startupProblem is null ? null : ConnectionState.Failure(startupProblem, retryScheduled, startupTechnical);
        return new(names.Select(name => For(name, roster, manager, startup, startupClients)).ToArray());
    }

    internal static CharacterConnection For(string name, DetectedClient[] roster, SpellOverlayManagerWindow? manager,
        ConnectionState? startup = null, DetectedClient[]? startupClients = null)
    {
        var matches = roster.Where(c => c.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
        {
            var state = matches.Length == 0
                ? ConnectionState.Read(ActionReading.Offline, "Offline", "Log in and finish loading this character.")
                : ConnectionState.Read(ActionReading.Offline, "Multiple matches", "Keep one matching character logged in.");
            return new(name, "", state, state);
        }

        var client = matches[0];
        if (startupClients is not null && !startupClients.Any(c => MatchesSender(c, client))) startup = null;
        var read = !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)
            ? ConnectionState.Read(ActionReading.Disabled, "Off", GameDataAccess.DisabledReason(MemoryFeature.SpellBarData))
            : ConnectionState.Read(ActionReading.Waiting, "Idle", "Show a dock with a column for this character to read target data.");
        var row = new CharacterConnection(name, client.Character.Class, read,
            ConnectionState.Send(ActionSender.Disconnected, "Disconnected", "Show a dock with a shortcut or enable a floating button."));
        if (manager is not null && read.ReadStatus != ActionReading.Disabled)
            row = manager.WithLiveReading(row, client);
        var sending = !client.SupportsNativeInput
            ? ConnectionState.Send(ActionSender.Disconnected, "Unsupported", "Sending requires an EverQuest Live client.")
            : AppInputSession.SendingStatus(client) ?? manager?.HostStartupStatus(client) ?? startup
                ?? AppInputSession.FailedSendingStatus(client) ?? row.Sending;
        return row with { Sending = sending };
    }
}

public partial class SpellOverlayManagerWindow
{
    // Keep only the fields needed by diagnostics. In particular, don't retain
    // captures with target names, effect lists, or a second spell catalog.
    private sealed record ConnectionReading(DetectedClient Client, DateTimeOffset Observed, ConnectionTarget Target,
        bool? IsPlayerPet, AbilitySnapshot? Abilities, string? Error);
    private readonly Dictionary<string, ConnectionReading> connectionReadings = new(StringComparer.OrdinalIgnoreCase);
    private string? pollFailure;
    private bool LiveDiagnostics => !review && !closed && !exiting && GameDataAccess.IsEnabled(MemoryFeature.SpellBarData);

    internal CharacterConnection ConnectionFor(string name) => ConnectionSnapshot.For(name, detected, this);

    internal CharacterConnection ConnectionForColumn(SpellOverlayDefinition bar)
    {
        var row = ConnectionFor(bar.Character);
        return row.Sending.Ready ? WithRegistration(row, bar) : row;
    }

    private CharacterConnection WithRegistration(CharacterConnection row, SpellOverlayDefinition bar)
    {
        if (!LiveDiagnostics || !applied.Any(d => d.Id == bar.Id && d.Character == bar.Character && d.HasClickMappings)
            || !floating.TryGetValue(bar.Id, out var window) || !window.IsVisible)
            return row;
        var registration = window.ClickRegistrationStatus;
        if (registration.Sender == ActionSender.Connected)
        {
            if (clickSession is not null && clickRegistrations.TryGetValue(bar.Id, out long handle)
                && handle == new System.Windows.Interop.WindowInteropHelper(window).Handle.ToInt64()) return row;
            registration = new(Sender: ActionSender.Waiting);
        }
        string label = registration.Sender switch
        {
            ActionSender.Disconnected => "Disconnected", ActionSender.Paused => "Paused",
            ActionSender.Failed => "Failed", _ => "Connecting"
        };
        return row with { Sending = ConnectionState.Send(registration.Sender, label,
            registration.Detail ?? registration.NextStep, technical: registration.Detail) };
    }

    internal DetectedClient[] RefreshConnectionRoster(DetectedClient[] clients)
    {
        if (!LiveDiagnostics || DateTime.UtcNow >= nextDiscovery) return clients;
        // A relog or persona change may reuse the same EQ window. A manual
        // assignment always belongs to the user, even if discovery disagrees.
        var matched = clients.Select(client => !client.UserAssigned && detected.FirstOrDefault(c =>
            c.ProcessId == client.ProcessId && c.StartedUtcTicks == client.StartedUtcTicks && c.Window == client.Window) is { } fresh
            ? fresh : client);
        // Screen Detection and Spell Bar Data can be enabled independently.
        return matched.Concat(detected.Where(c => clients.All(client => client.ProcessId != c.ProcessId))).ToArray();
    }

    private void RecordConnections(IReadOnlyDictionary<string,
        (DetectedClient? Client, TargetCapture? Capture, SpellNames? Names, string? Error)> readings,
        IReadOnlyDictionary<string, AbilitySnapshot> abilities)
    {
        connectionReadings.Clear();
        pollFailure = null;
        foreach (var (name, (client, capture, _, error)) in readings)
        {
            if (client is null) continue;
            if (capture is null || capture.ProcessId != client.ProcessId || capture.ProcessStartedUtcTicks != client.StartedUtcTicks
                || capture.ClientChannel != client.ClientChannel || capture.BuildSha256 != client.BuildSha256
                || !capture.CharacterName.Equals(name, StringComparison.OrdinalIgnoreCase) || capture.CharacterClass != client.Character.Class)
            {
                connectionReadings[name] = new(client, default, ConnectionTarget.Unknown, null, null,
                    error ?? "The active character or persona changed during the reading.");
                continue;
            }
            var target = capture.Target switch
            {
                null => ConnectionTarget.None, { RawType: 0 } => ConnectionTarget.Player,
                { RawType: 1 } => ConnectionTarget.Npc, _ => ConnectionTarget.Unknown
            };
            connectionReadings[name] = new(client, capture.ObservedAtUtc, target, capture.Target?.IsPlayerPet,
                abilities.GetValueOrDefault(name), error);
        }
    }

    internal CharacterConnection WithLiveReading(CharacterConnection row, DetectedClient client)
    {
        if (!LiveDiagnostics || !applied.Any(d => d.Character.Equals(row.Name, StringComparison.OrdinalIgnoreCase))) return row;
        var data = connectionReadings.GetValueOrDefault(row.Name);
        if (pollFailure is not null || data is null || !Identity.Same(client, data.Client) || data.Error is not null)
            return row with { Reading = ConnectionState.Read(ActionReading.Waiting, "Waiting",
                "Finish loading or refresh characters.", pollFailure ?? data?.Error) };
        if (ConnectionSnapshot.IsStale(data.Observed, ClickClock()))
            return row with { Reading = ConnectionState.Read(ActionReading.Stale, "Stale", "Wait for fresh data or refresh characters.") };
        return row with { Reading = ConnectionState.Read(ActionReading.Live, "Live", "Character and target data are current."),
            Target = data.Target, IsPlayerPet = data.IsPlayerPet, Abilities = data.Abilities };
    }

    internal ConnectionState? HostStartupStatus(DetectedClient client)
    {
        // Never resolve saved actions again to render the panel. Attribute a
        // failed start only to the exact recipients of the attempted session.
        if (!LiveDiagnostics || lastHostAttempt is null || !applied.Any(d => d.HasClickMappings)
            || !hostAttemptClients.Any(c => Identity.Same(c, client))) return null;
        if (connectingClicks) return ConnectionState.Send(ActionSender.Waiting, "Connecting", "Wait for the input session to start.");
        if (hostFailure is not { } failure) return null;
        return ConnectionState.Failure(failure.Problem, HostRetryScheduled, failure.Technical);
    }
}
