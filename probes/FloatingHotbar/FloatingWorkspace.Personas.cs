using TeamBar;

internal sealed partial class FloatingWorkspace
{
    private ClientBinding[] AvailableBindings(LiveSetup setup) => identityUnavailable
        ? setup.Clients.Where(c => IsAvailable(c.ProcessId)).ToArray() : setup.Clients;

    private void RebindPersonas(DetectedClient[] identities, bool personaChanged = true)
    {
        var next = live;
        if (personaChanged)
        {
            var enrolled = live.Identities!.Select(expected =>
                identities.FirstOrDefault(c => c.ProcessId == expected.ProcessId) ?? expected).ToArray();
            var updated = TeamEditing.MergeDetected(live.Team, enrolled);
            var all = TeamEditing.Bind(updated, enrolled);
            Routing.Validate(updated, all);
            next = live with { Team = updated, Clients = all, Identities = enrolled };
        }
        var team = next.Team;
        var bindings = AvailableBindings(next);
        // Resolve the entire library before replacing anything. Conflicted
        // buttons become inactive together with the matching persona update.
        var updates = surfaces.Select(surface =>
        {
            if (surface.Group is not null) return (Surface: surface, Actions: surface.Actions, Taps: surface.Taps);
            if (surface.Condition is not { } standalone)
                return (Surface: surface, Actions: Routing.Display(next with { Clients = bindings }).Buttons,
                    Taps: team.Buttons.Select(b => Routing.Resolve(team, b.Id, bindings)).ToArray());
            var taps = StandaloneButtons.Resolve(standalone, identities);
            return (Surface: surface,
                Actions: new[] { StandaloneButtons.Display(standalone, identities) },
                Taps: new[] { taps });
        }).ToArray();
        live = next;
        foreach (var update in updates) { update.Surface.Actions = update.Actions; update.Surface.Taps = update.Taps; }
        bool resized = false;
        foreach (var surface in surfaces.Where(s => s.Group is not null))
            if (RefreshGroup(surface, identities)) { surface.Bounds = new(surface.Bounds.Location, SurfaceSize(surface)); resized = true; }
        if (resized) RebuildRegion();
        hovered = null; hoveredAction = -1;
        if (personaChanged && live.IdentityFeature == MemoryFeature.ScreenDetection) TeamBarApplication.Current?.ObservePersonas(identities);
    }
}
