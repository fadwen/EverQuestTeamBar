using TeamBar;

internal sealed partial class FloatingWorkspace
{
    private (string Profile, TeamDefinition Team, SavedButton[] Buttons)? pendingConfiguration;
    private long nextConfigurationAttempt;
    private int configurationRetryMilliseconds = 500, configurationRevision;
    private bool applyingConfiguration, configurationPositionsSaved;
    private string? configurationRefreshError;
    internal Func<long> ConfigurationClock = () => Environment.TickCount64;
    internal void QueueConfiguration(string profile, TeamDefinition team, SavedButton[] buttons, bool preserveClearedHotkeys = false)
    {
        if (preserveClearedHotkeys && live.FloatingHotkeysCleared)
        {
            live = live.RememberOverlayRecipients(buttons);
            return;
        }
        live = live with { FloatingHotkeysCleared = false };
        pendingConfiguration = (profile, team, buttons);
        configurationRevision++; nextConfigurationAttempt = 0; configurationRetryMilliseconds = 500;
        configurationPositionsSaved = false;
        StopRepeatForReconfiguration();
        ApplyPendingConfiguration();
    }
    private void ApplyPendingConfiguration()
    {
        // A partial observation must never replace the original identity roster.
        if (pendingConfiguration is not { } update || applyingConfiguration || IsDisposed || Disposing
            || !CanReconnect || identityBlocked || AllClientsLoading || ConfigurationClock() < nextConfigurationAttempt) return;
        applyingConfiguration = true;
        int revision = configurationRevision;
        var previousSurfaces = surfaces.ToArray(); var previousSetup = live; var previousButtons = appliedButtons;
        var previousBounds = Bounds; float previousScale = scale; double previousOpacity = Opacity; bool previousReady = surfacesReady;
        Region? previousRegion = null;
        bool replaced = false;
        try
        {
            var team = TeamEditing.MergeDetected(update.Team, live.Identities!);
            var bindings = TeamEditing.Bind(team, live.Identities!);
            Routing.Validate(team, bindings);
            foreach (var button in update.Buttons) StandaloneButtons.Validate(button.Value);
            var setup = live with { Team = team, Clients = bindings };
            var next = BuildSurfaces(setup, update.Buttons, update.Profile, current);
            // Preserve explicit positions before rebuilding visible geometry. The
            // same mouse-guard HWND and native session stay in place throughout.
            if (!configurationPositionsSaved)
            {
                foreach (var surface in surfaces) SavePosition(surface);
                configurationPositionsSaved = true;
            }
            previousRegion = Region?.Clone();
            replaced = true;
            surfaces.Clear(); surfaces.AddRange(next); live = setup; appliedButtons = update.Buttons;
            hovered = null; hoveredAction = -1;
            PrepareSurfaces();
            surfacesReady = true;
            UpdateSurfaceVisibility();
        }
        catch (Exception error) when (ConfigurationRefreshFailure(error))
        {
            string? rollbackProblem = null;
            if (replaced)
            {
                // Preparation can fail after the new surfaces were selected.
                // Restore routes and the old hit region together, so a stale
                // rectangle can never trigger a different saved action.
                surfaces.Clear(); surfaces.AddRange(previousSurfaces); live = previousSetup; appliedButtons = previousButtons;
                hovered = null; hoveredAction = -1; scale = previousScale;
                try
                {
                    Opacity = previousOpacity;
                    if (Bounds != previousBounds) Bounds = previousBounds;
                    var failedRegion = Region; Region = previousRegion; previousRegion = null; failedRegion?.Dispose();
                    surfacesReady = previousReady;
                    UpdateSurfaceVisibility();
                }
                catch (Exception rollbackError) when (ConfigurationRefreshFailure(rollbackError))
                {
                    // If Windows cannot restore even the previous region, hide
                    // the surfaces until the saved configuration can be retried.
                    surfacesReady = false;
                    Hide();
                    rollbackProblem = rollbackError.Message;
                }
            }
            if (configurationRevision == revision)
            {
                int delay = configurationRetryMilliseconds;
                nextConfigurationAttempt = ConfigurationClock() + delay;
                configurationRetryMilliseconds = Math.Min(5000, delay * 2);
                string message = "Changes saved. Live update pending; retrying: " + error.Message
                    + (rollbackProblem is null ? "" : " Floating buttons are hidden because their previous display could not be restored.");
                if (configurationRefreshError != message)
                {
                    Write("configuration_update_failed", new { error.Message, rollbackProblem, retryAfterMilliseconds = delay, inputReplayed = false });
                    TeamBarApplication.Current?.UpdateInputStatus(message, showNotification: true);
                }
                configurationRefreshError = status = message;
                Invalidate();
            }
            return;
        }
        finally { previousRegion?.Dispose(); applyingConfiguration = false; }
        if (configurationRevision == revision)
        {
            pendingConfiguration = null; nextConfigurationAttempt = 0; configurationRetryMilliseconds = 500;
            if (configurationRefreshError is not null)
            {
                configurationRefreshError = null; status = BuildEdition.ReadyHint;
                TeamBarApplication.Current?.UpdateInputStatus("Saved changes are now shown.");
            }
        }
        Write("configuration_updated", new { buttons = appliedButtons.Length, groups = live.Team.Groups?.Length ?? 0, inputSent = false });
    }
    private static bool ConfigurationRefreshFailure(Exception error) => error is IOException or UnauthorizedAccessException
        or System.Text.Json.JsonException or InvalidDataException or InvalidOperationException or ArgumentException
        or System.ComponentModel.Win32Exception;
}

internal sealed partial class AppInputSession
{
    internal static void UpdateSavedConfiguration(string profile, TeamDefinition team, SavedButton[] buttons, bool preserveClearedHotkeys = false)
    {
        string full = Path.GetFullPath(profile);
        if (recovery is { } watch && string.Equals(watch.Profile, full, StringComparison.OrdinalIgnoreCase))
            watch.UpdateConfiguration(team, buttons, preserveClearedHotkeys);
        if (Current is { IsClosed: false } active && string.Equals(active.Profile, full, StringComparison.OrdinalIgnoreCase))
            active.workspace.QueueConfiguration(full, team, buttons, preserveClearedHotkeys);
    }
}
