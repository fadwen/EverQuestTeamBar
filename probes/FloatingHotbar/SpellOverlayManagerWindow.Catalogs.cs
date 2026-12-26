namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<DetectedClient?, SpellNames> ReadSpellNames = SpellNameCatalog.ReadForClient;
    private readonly Dictionary<SpellNames, SpellOverlayCatalog> installationCatalogs = new(ReferenceEqualityComparer.Instance);
    private int catalogRequest;
    private AbilitySnapshot editorAbilities = new([]);
    private void ShowAbilityHint() => AbilityPanel.ShowAbilityHint(editorAbilities);
    private (int ProcessId, long Start, string? Character, int ClassId)? editorAbilityOwner;
    private string? editorCatalogSource;

    private DetectedClient? SelectedCatalogClient()
    {
        var matches = detected.Where(client => client.Character.Name.Equals(selected?.Character, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private SpellOverlayCatalog CatalogFor(SpellNames names)
    {
        if (installationCatalogs.TryGetValue(names, out var catalog)) return catalog;
        if (installationCatalogs.Count >= 8) installationCatalogs.Clear();
        return installationCatalogs[names] = new(names);
    }

    private SpellOverlayState EvaluateReading(SpellOverlayDefinition definition, TargetCapture? capture, string? error, SpellNames? names)
    {
        var catalog=names is null ? null : CatalogFor(names);
        var state=SpellOverlayRules.Evaluate(definition,capture,error,catalog);
        if(capture?.Target is null || error is not null) return state;
        var ids=(definition.DockGroups??[]).Where(g=>g.Side==SpellDockSide.Inline).SelectMany(g=>g.ButtonIds).ToHashSet();
        if(ids.Count==0) return state;
        var watches=savedDockButtons.Where(b=>ids.Contains(b.Value.Id)).Select(b=>b.Value.TrackedEffect)
            .OfType<SpellAlternative>().DistinctBy(s=>s.SpellId)
            .Select(s=>new SpellWatch(s.SpellId,s.Name,SpellTargetKind.Either)).ToArray();
        if(watches.Length==0) return state;
        return state with { Tracked = SpellOverlayRules.EvaluateTrackedEffects(definition with { Spells = watches }, capture, catalog) };
    }

    private Task RefreshEditorCatalog()
    {
        if (selected is null || review || closed || !runtimeInitialized || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return Task.CompletedTask;
        return LoadEditorCatalog(SelectedCatalogClient(), selected?.Character);
    }

    private async Task LoadEditorCatalog(DetectedClient? client, string? character)
    {
        int request = ++catalogRequest;
        string source = client?.ExecutablePath ?? "offline:" + character;
        bool changedSource = !string.Equals(source, editorCatalogSource, StringComparison.OrdinalIgnoreCase);
        editorCatalogSource = source;
        // Characters using the same EQ installation share spell definitions, but never their items or AAs.
        var owner = (client?.ProcessId ?? 0, client?.StartedUtcTicks ?? 0, character, client?.Character.ClassId ?? 0);
        if (changedSource || editorAbilityOwner != owner)
        {
            editorAbilityOwner = owner;
            editorAbilities = new([], "Checking this character’s abilities");
            if (changedSource) SetCatalog(new(new Dictionary<int, string>(), null, "Loading this character's spell definitions…"));
            else RefreshSearchResults();
            ShowAbilityHint();
            RefreshAddSources();
        }
        try
        {
            string? unavailable = client is null
                ? detected.Any(c => c.Character.Name.Equals(character, StringComparison.OrdinalIgnoreCase))
                    ? "Multiple EQ windows match this character."
                    : "Load this character in EQ, then refresh."
                : selected?.MatchesPersona(client.Character.Class) == true ? null
                    : "Switch to a persona shown by this column, then refresh.";
            var (names, snapshot) = await Task.Run(() =>
            {
                var installed = ReadSpellNames(client);
                return (installed, unavailable is null ? AbilityReader.Capture(client!, installed, includeAAs: true, includeItems: true)
                    : new AbilitySnapshot([], unavailable));
            });
            if (closed || request != catalogRequest || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
            bool changed = editorAbilities.Problem != snapshot.Problem || editorAbilities.HasLanguidBite != snapshot.HasLanguidBite
                || !editorAbilities.Sources.SequenceEqual(snapshot.Sources);
            editorAbilities = snapshot;
            var previous = spellSource;
            SetCatalog(names);
            // The installed definitions may be cached even when the live gems or gear changed.
            if (changed && ReferenceEquals(previous, spellSource)) RefreshSearchResults();
            ShowAbilityHint();
            RefreshAddSources();
        }
        catch (Exception error)
        {
            if (!closed && request == catalogRequest)
            {
                editorAbilities = new([], "Abilities unavailable.");
                SetCatalog(new(new Dictionary<int, string>(), null, error.Message));
                RefreshSearchResults();
                ShowAbilityHint();
                RefreshAddSources();
            }
        }
    }
}
