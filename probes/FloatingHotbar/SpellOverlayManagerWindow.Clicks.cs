using System.Diagnostics;
using System.Windows.Interop;
using W = System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private string? clickSession, lastHostAttempt, ownedHostCharacters, hostConnectionMessage;
    private DetectedClient[] hostAttemptClients = [];
    private (InputConnectionProblem Problem, string Technical)? hostFailure;
    private readonly Dictionary<string, long> clickRegistrations = [];
    private DateTime nextClickCheck;
    private DateTime nextHostRetry = DateTime.MaxValue;
    private bool HostRetryScheduled => LiveDiagnostics && pollTimer.IsEnabled && nextHostRetry != DateTime.MaxValue
        && nextHostRetry > ClickClock();
    // Cache only the underlying failure. The polling timer may stop or start
    // during backoff, so the text must reflect the current scheduler.
    private string? CurrentHostMessage => hostFailure?.Problem.Display(HostRetryScheduled) ?? hostConnectionMessage;
    private int hostRetryFailures;
    private bool connectingClicks, checkingClicks, ownedHostNeedsRestart;
    private AppInputSession? ownedClickHost;
    internal Func<SpellClickRequest, Task<SpellClickReply?>> RequestSpellInput = SpellOverlayInputPipe.Request;
    internal Func<Task<AppInputSession>> StartSpellInputHost = SpellOverlayInputHost.Start;
    internal Func<IDisposable?> AcquireClickTransition = () => SpellOverlayInputHost.TryBeginTransition();
    internal Func<DateTime> ClickClock = () => DateTime.UtcNow;

    private DetectedClient[] ConfiguredInputClients(SpellOverlayDefinition[] configured) => detected
        .Where(c => configured.Any(d => d.Character.Equals(c.Character.Name, StringComparison.OrdinalIgnoreCase)))
        .Concat(SpellDockRules.RecipientsFor(configured, savedDockButtons, detected)).DistinctBy(c => c.ProcessId).ToArray();
    // Keep the configured roster stable while known characters are offline.
    // AppInputSession recovery enrolls returning clients once input is idle.
    private string ConfiguredCharacters(SpellOverlayDefinition[] configured) => string.Join("|",
        SpellOverlayInputHost.KnownCharacters(configured, savedDockButtons).Select(name => name.ToUpperInvariant()).Order());
    private string HostAttemptKey(SpellOverlayDefinition[] configured, DetectedClient[]? participants = null) =>
        ConfiguredCharacters(configured) + ":" + string.Join("|", (participants ?? ConfiguredInputClients(configured))
            .OrderBy(c => c.ProcessId).Select(c => $"{c.ProcessId}:{c.StartedUtcTicks}:{c.Character.Class}"));
    private async Task RefreshClickSession()
    {
        var configured = applied.Where(d => d.HasClickMappings).ToArray();
        if (configured.Length == 0) ClickSessionStatus.Visibility = W.Visibility.Collapsed;
        if (review || closed || exiting || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) || checkingClicks || AppInputSession.IsRecovering
            || AppInputSession.HasPendingReconnect && AppInputSession.Current is null || configured.Length == 0 || ClickClock() < nextClickCheck) return;
        checkingClicks = true; nextClickCheck = ClickClock().AddSeconds(1);
        int epoch = generation;
        try
        {
            if (ownedClickHost is not null && (ownedHostNeedsRestart || ownedHostCharacters != ConfiguredCharacters(configured)))
            {
                using var transition = AcquireClickTransition();
                if (transition is null) return;
                await CloseOwnedClickHost();
            }
            var reply = await RequestSpellInput(new("status"));
            if (closed || exiting || epoch != generation) return;
            if (reply is null) reply = await ConnectSavedClicks(configured, epoch);
            if (closed || exiting || epoch != generation) return;
            if (reply?.RefreshCharactersRequired == true) RefreshChangedCharacters();
            // A successful connection ends the failed-start attempt. In particular,
            // a shared bar can replace our host and later close; permit reconnection.
            if (reply?.Ok == true) { ResetHostRetry(); hostConnectionMessage = reply.Message; }
            if (reply?.Session != clickSession) { clickRegistrations.Clear(); clickSession = reply?.Session; }
            string message = reply?.Message ?? CurrentHostMessage ?? "Waiting for a spell input connection";
            string? issue = reply is { Ok: true, Paused: false } ? null : message;
            // Inactive persona bars must not consume the native controller's
            // eight simultaneous overlay slots. Release them before registering replacements.
            foreach (var definition in configured.Where(d => !floating[d.Id].IsVisible))
            {
                var window = floating[definition.Id];
                window.SetClickConnection(false, true, "Waiting for this bar's character and class", SendSpellClick);
                if (!clickRegistrations.TryGetValue(definition.Id, out long registeredWindow)) continue;
                var removed = await RequestSpellInput(new("unregister", registeredWindow, definition.Id));
                if (closed || exiting || epoch != generation) return;
                if (removed?.Ok == true) clickRegistrations.Remove(definition.Id);
            }
            foreach (var definition in configured)
            {
                var window = floating[definition.Id];
                if (!window.IsVisible) continue;
                var response = reply;
                long handle = new WindowInteropHelper(window).EnsureHandle().ToInt64();
                if (response?.Ok == true)
                {
                    // A healthy host does not prove this exact window is still registered.
                    // Validate the binding even when the local cache says it is connected.
                    bool known = clickRegistrations.TryGetValue(definition.Id, out long registeredWindow) && registeredWindow == handle;
                    if (known)
                    {
                        response = await RequestSpellInput(new("status", handle, definition.Id));
                        if (closed || exiting || epoch != generation) return;
                        if (response?.Session != clickSession) { InvalidateClickSession(); return; }
                    }
                    if (!known || response?.ReconnectRequired == true)
                    {
                        clickRegistrations.Remove(definition.Id);
                        window.SetClickConnection(false, true, "Connecting spell buttons…", SendSpellClick);
                        response = await RequestSpellInput(new("register", handle, definition.Id));
                    }
                    if (closed || exiting || epoch != generation) return;
                    if (response?.Session != clickSession) { InvalidateClickSession(); return; }
                    if (response?.Ok == true) clickRegistrations[definition.Id] = handle;
                    else clickRegistrations.Remove(definition.Id);
                }
                message = response?.Message ?? message;
                if (response is not { Ok: true, Paused: false }) issue ??= message;
                if (response?.RefreshCharactersRequired == true) RefreshChangedCharacters();
                // A stale/incompatible host that still reports Paused fails closed.
                // Current input hosts are ready immediately and require no Resume.
                window.SetClickConnection(response?.Ok == true, response?.Paused ?? true, message, SendSpellClick,
                    response?.RepeatingActionKey, response?.RepeatingAssistKey, response?.RepeatingAssistLeader);
            }
            ClickSessionStatus.Text = issue ?? "";
            ClickSessionStatus.Visibility = issue is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        }
        catch (Exception error)
        {
            if (closed || exiting || epoch != generation) return;
            clickSession = null; clickRegistrations.Clear();
            hostConnectionMessage = InputConnectionProblems.Describe(error).Display(false);
            ClickSessionStatus.Text = hostConnectionMessage;
            ClickSessionStatus.Visibility = W.Visibility.Visible;
            foreach (var window in floating.Values) window.SetClickConnection(false, true, hostConnectionMessage, SendSpellClick);
        }
        finally { checkingClicks = false; }
    }
    private void InvalidateClickSession()
    {
        clickSession = null; clickRegistrations.Clear(); nextClickCheck = DateTime.MinValue;
        foreach (var window in floating.Values)
            window.SetClickConnection(false, true, "Reconnecting spell buttons · click again when ready", SendSpellClick);
    }
    private async Task<SpellClickReply?> SendSpellClick(SpellClickRequest request)
    {
        int epoch = generation; string? session = clickSession;
        SpellClickReply? reply;
        try { reply = await RequestSpellInput(request); }
        catch { if (!closed && !exiting && epoch == generation && clickSession == session) InvalidateClickSession(); throw; }
        if (closed || exiting || epoch != generation || clickSession != session) return reply;
        if (reply is null || reply.Session != session) InvalidateClickSession();
        else if (reply.RefreshCharactersRequired || reply.ReconnectRequired)
        {
            // An outdated recipient list invalidates this gesture, not the other
            // registered windows on the same healthy input connection.
            if (reply.RefreshCharactersRequired) RefreshChangedCharacters();
            if (request.OverlayId is { } id && clickRegistrations.TryGetValue(id, out long handle) && handle == request.Window)
                clickRegistrations.Remove(id);
            nextClickCheck = DateTime.MinValue;
        }
        // Never retry a tap. The next poll repairs the registration; only a new
        // deliberate gesture can request another keypress.
        return reply;
    }
    private async Task<SpellClickReply?> ConnectSavedClicks(SpellOverlayDefinition[] configured, int epoch)
    {
        if (connectingClicks) return null;
        try { SpellOverlayInputHost.LoadedOwners(configured, detected); }
        catch (InvalidOperationException error) { return new(false, error.Message); }
        var participants = ConfiguredInputClients(configured);
        string attempt = HostAttemptKey(configured, participants);
        if (lastHostAttempt == attempt && ClickClock() < nextHostRetry)
            return new(false, CurrentHostMessage ?? "Spell input could not connect · Show overlays to retry");
        using var transition = AcquireClickTransition();
        if (transition is null) return new(false, "Updating the Team Bar input session…");
        foreach (var process in Process.GetProcessesByName("TeamController"))
            using (process) return new(false, "Waiting for the current Team Bar input session");
        if (lastHostAttempt != attempt) hostRetryFailures = 0;
        connectingClicks = true; lastHostAttempt = attempt; nextHostRetry = DateTime.MaxValue;
        hostAttemptClients = participants; hostFailure = null;
        try
        {
            if (ownedClickHost is not null) await CloseOwnedClickHost();
            if (closed || exiting || epoch != generation) return null;
            hostConnectionMessage = "Connecting spell buttons…";
            var launched = await StartSpellInputHost();
            if (closed || exiting || epoch != generation) { launched.CloseIfOwned(); ResetHostRetry(); return null; }
            ownedClickHost = launched; ownedHostCharacters = ConfiguredCharacters(configured); ownedHostNeedsRestart = false;
            var reply = await RequestSpellInput(new("status"));
            if (reply is null) throw new IOException("The input session has not finished connecting.");
            hostConnectionMessage = reply?.Message ?? "Spell input has not connected · Show overlays to retry";
            return reply;
        }
        catch (Exception error)
        {
            var problem = InputConnectionProblems.Describe(error);
            hostFailure = (problem, error.ToString());
            // Reconnect the session, never replay a tap. Loading or minimized
            // clients can become ready without their PID or persona changing.
            if (problem.RetryAutomatically)
            {
                hostRetryFailures = Math.Min(hostRetryFailures + 1, 4);
                int delay = Math.Min(30, 5 << (hostRetryFailures - 1));
                nextHostRetry = ClickClock().AddSeconds(delay);
            }
            hostConnectionMessage = problem.Message;
            return new(false, problem.Display(HostRetryScheduled));
        }
        finally { connectingClicks = false; }
    }
    private void ResetHostRetry()
    {
        lastHostAttempt = null; hostRetryFailures = 0; nextHostRetry = DateTime.MaxValue;
        hostAttemptClients = []; hostFailure = null;
    }
    private Task CloseOwnedClickHost()
    {
        var session = ownedClickHost;
        ownedClickHost = null; ownedHostCharacters = null; ownedHostNeedsRestart = false;
        // A replacement bar may already own input; closing this manager must
        // only stop the spell-only runtime it originally created.
        session?.CloseIfOwned();
        return Task.CompletedTask;
    }
}
