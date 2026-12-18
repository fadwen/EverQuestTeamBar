namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<DetectedClient?, SpellNames> ReadSpellNames = SpellNameCatalog.ReadForClient;
    private readonly Dictionary<SpellNames, SpellOverlayCatalog> installationCatalogs = new(ReferenceEqualityComparer.Instance);
    private int catalogRequest;
    private AbilitySnapshot editorAbilities = new([]);
    private void ShowAbilityHint()
    {
        var rule = (WatchList.SelectedItem as SpellWatchChoice)?.Rule;
        var action = rule is null ? null : editorAbilities.Find(rule, spellCatalog);
        AbilityHint.Text = action?.Description ?? (rule?.AutoKey == true || rule?.TimerOnly == true
            ? editorAbilities.Problem ?? "No unique ability for this persona. Refresh or record a shortcut." : "");
        AbilityHint.Visibility = AbilityHint.Text.Length == 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }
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
            .Select(s=>new SpellWatch(s.SpellId,s.Name,SpellTargetKind.Either,ExpandTriggered:false)).ToArray();
        if(watches.Length==0) return state;
        var effects=SpellOverlayRules.Evaluate(definition with { Spells=watches },capture,null,catalog);
        return state with { Tracked=effects.Rows.ToDictionary(r=>r.Rule.SpellId) };
    }

    private Task RefreshEditorCatalog()
    {
        if (review || closed || !runtimeInitialized || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return Task.CompletedTask;
        return LoadEditorCatalog(SelectedCatalogClient(), selected?.Character);
    }

    private async Task LoadEditorCatalog(DetectedClient? client, string? character)
    {
        int request = ++catalogRequest;
        string source = client?.ExecutablePath ?? "offline:" + character;
        bool changedSource = !string.Equals(source, editorCatalogSource, StringComparison.OrdinalIgnoreCase);
        editorCatalogSource = source;
        if (changedSource) SetCatalog(new(new Dictionary<int, string>(), null, "Loading this character's spell definitions…"));
        try
        {
            bool matches = client is not null && selected?.MatchesPersona(client.Character.Class) == true;
            var (names, snapshot) = await Task.Run(() =>
            {
                var installed = ReadSpellNames(client);
                return (installed, matches ? AbilityReader.Capture(client!, installed, true)
                    : new AbilitySnapshot([], "Load this character and persona in EQ, then refresh."));
            });
            if (closed || request != catalogRequest || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
            editorAbilities = snapshot;
            SetCatalog(names);
            ShowAbilityHint();
            if (SpellSourceChoice.SelectedIndex >= 2) RefreshSearchResults();
        }
        catch (Exception error)
        {
            if (!closed && request == catalogRequest)
            {
                editorAbilities = new([], "Abilities unavailable.");
                SetCatalog(new(new Dictionary<int, string>(), null, error.Message));
            }
        }
    }
}
