namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<DetectedClient?, SpellNames> ReadSpellNames = SpellNameCatalog.ReadForClient;
    private readonly Dictionary<SpellNames, SpellOverlayCatalog> installationCatalogs = new(ReferenceEqualityComparer.Instance);
    private int catalogRequest;
    private AbilitySnapshot editorAbilities = new([]);
    private void ShowAbilityHint()
    {
        var rule = selectedRule?.Rule;
        AbilityHint.Text = rule is null ? "" : editorAbilities.EditorHint(rule, spellCatalog);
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
        if (selected is null || review || closed || !runtimeInitialized || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return Task.CompletedTask;
        return LoadEditorCatalog(SelectedCatalogClient(), selected?.Character);
    }

    private async Task LoadEditorCatalog(DetectedClient? client, string? character)
    {
        int request = ++catalogRequest;
        string source = client?.ExecutablePath ?? "offline:" + character;
        bool changedSource = !string.Equals(source, editorCatalogSource, StringComparison.OrdinalIgnoreCase);
        editorCatalogSource = source;
        if (changedSource)
        {
            editorAbilities = new([], "Checking this character’s abilities");
            SetCatalog(new(new Dictionary<int, string>(), null, "Loading this character's spell definitions…"));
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
                return (installed, unavailable is null ? AbilityReader.Capture(client!, installed, true)
                    : new AbilitySnapshot([], unavailable));
            });
            if (closed || request != catalogRequest || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
            editorAbilities = snapshot;
            SetCatalog(names);
            ShowAbilityHint();
            RefreshAddSources();
            if (SpellSourceChoice.SelectedIndex >= 2) RefreshSearchResults();
        }
        catch (Exception error)
        {
            if (!closed && request == catalogRequest)
            {
                editorAbilities = new([], "Abilities unavailable.");
                SetCatalog(new(new Dictionary<int, string>(), null, error.Message));
                ShowAbilityHint();
                RefreshAddSources();
            }
        }
    }
}
