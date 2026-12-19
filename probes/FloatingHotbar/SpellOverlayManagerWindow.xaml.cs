using System.Collections.ObjectModel;
using W = System.Windows;
using C = System.Windows.Controls;
using System.Windows.Media.Imaging;
namespace TeamBar;

internal sealed record SpellSearchChoice(int Id, string Name, int? Icon = null, BitmapSource? Image = null) {
    public string? SourceInfo { get; init; }
    public string Subtitle => SourceInfo ?? Id.ToString();
    public string Label => $"{Name}  ·  {Subtitle}";
}
internal sealed record SpellWatchChoice(int Priority, SpellWatch Rule, BitmapSource? Image = null, int Index = 0, string Section = "NPC")
{
    public string Name => Rule.DisplayName;
    public string Summary => Rule.TimerOnly ? $"{Priority}. {Rule.KeyLabel} · {(Rule.Target == SpellTargetKind.AlternateAbility ? "AA" : "Gem")}"
        : $"{Priority}. {Rule.KeyLabel} · {(Rule.Caster == SpellCasterKind.Mine ? "My casts" : "Any caster")}" + (Rule.Target == SpellTargetKind.Either ? " · Shared NPC + Player" : "");
    public string Detail => Rule.TimerOnly ? $"{Rule.Name} · {Rule.KeyLabel} · Always visible"
        : $"{Rule.SpellId} · {(Rule.Target == SpellTargetKind.Npc ? "NPC target" : Rule.Target == SpellTargetKind.Player ? "Player target" : "NPC or player")} · {(Rule.Caster == SpellCasterKind.Mine ? "My casts" : "Anyone’s casts")} · {(Rule.ShowMissing ? "Show if missing" : "Only while present")} · {Rule.KeyLabel}"
        + (Rule.Alternatives is { Length: > 0 } alternatives ? $" · {alternatives.Length} alternative{(alternatives.Length == 1 ? "" : "s")}" : "");
}
public partial class SpellOverlayManagerWindow : W.Window
{
    private const string AlwaysVisibleSection = "Always visible";
    private static SpellOverlayManagerWindow? current;
    internal static SpellOverlayManagerWindow? CurrentManager => current;
    private readonly string path;
    private readonly bool review;
    private readonly IUserSettingsStore preferences;
    private readonly ObservableCollection<SpellOverlayDefinition> definitions = [];
    private byte[]? savedBytes;
    private SpellOverlayLibrary savedLibrary = new(1, []);
    private FileStream? runtimeLock;
    private SpellOverlayDefinition? selected;
    private bool loading, initialized, dirty, closed, runtimeInitialized;
    private DetectedClient[] detected = [];
    private IReadOnlyDictionary<int, string> spellNames = new Dictionary<int, string>();
    private SpellNames? spellSource;
    private SpellOverlayCatalog? spellCatalog;
    private readonly SpellIcons spellIcons = new();
    private bool resultsFromTarget;
    private readonly System.Windows.Threading.DispatcherTimer pollTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Dictionary<string, SpellOverlayWindow> floating = [];
    private SpellOverlayDefinition[] applied = [];
    private bool polling;
    private int generation;
    private DateTime nextDiscovery;
    private int lookupGeneration;
    internal Func<Discovery> DiscoverCharacters = () => Identity.Discover(feature: MemoryFeature.SpellBarData);
    internal Func<int, long?, TargetCapture> CaptureTarget = (pid, started) => TargetBuffDecoder.CaptureTarget(pid, started, MemoryFeature.SpellBarData);
    internal Func<DetectedClient, GameFrame?> ReadClientFrame = AnchorPositions.ReadFrame;

    internal static void Open(bool restore = false)
    {
        if (!GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) { if (!restore) TeamBarApplication.Current?.ShowSpells(); return; }
        if (!restore && TeamBarApplication.Current is { } app) { app.ShowSpells(); return; }
        if (current is not null) { if (!restore) current.ReopenSettings(); else _ = current.InitializeRuntime(); return; }
        if (!restore && TryActivateExisting()) return;
        var manager = new SpellOverlayManagerWindow();
        if (restore) _ = manager.InitializeRuntime();
        else manager.Show();
    }
    internal SpellOverlayManagerWindow(string? storePath = null, bool reviewOnly = false, IUserSettingsStore? userSettings = null)
    {
        path = storePath ?? SpellOverlayStore.DefaultPath; review = reviewOnly;
        preferences = userSettings ?? (review ? new MemoryUserSettingsStore() : new LocalUserSettingsStore(LocalUserSettingsStore.DefaultPath));
        var saved = SpellOverlayStore.Load(path); savedBytes = saved.Bytes; savedLibrary = saved.Library;
        foreach (var definition in saved.Library.Overlays) definitions.Add(definition);
        if (!review)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            try { runtimeLock = new(path + ".runtime.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { throw new IOException("Action docks are already open in another Team Bar window. Use that window or close it first."); }
        }
        try { InitializeComponent(); Icon = AppBranding.WindowIcon; } catch { runtimeLock?.Dispose(); throw; }
        AppearanceTheme theme = AppearanceTheme.Light;
        try { theme = preferences.Load().Theme; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
        SetSettingsTheme(theme);
        PreviewView.ItemsSource = new[] { "Compact", "List", "Icon" };
        ChooseSpellKey.Chosen += ChooseSpellKey_Chosen;
        ChooseSpellKey.Current = () => CurrentRuleIndex >= 0 ? selected?.Spells[CurrentRuleIndex].ClickKey : null;
        TargetChoice.ItemsSource = new[] { "NPC target", "Player target", "NPC or player", AlwaysVisibleSection };
        CasterChoice.ItemsSource = new[] { "My casts", "Anyone’s casts" };
        ClassChoice.ItemsSource = Identity.Classes;
        PlacementChoice.ItemsSource = new[] { "Follow character’s game window", "Free placement · stay where I put it" };
        InitializeColumnSettings();
        InitializeContainers();
        SpellSourceChoice.ItemsSource = new[] { "Spell catalog", "Current target", "Memorized spells", "Alternate abilities" }; SpellSourceChoice.SelectedIndex = 0;
        AddTargetChoice.ItemsSource = new[] { "NPC", "Player", AlwaysVisibleSection }; AddTargetChoice.SelectedIndex = 0;
        OverlayList.ItemsSource = definitions; initialized = true;
        if (definitions.Count > 0) OverlayList.SelectedIndex = 0; else LoadEditor();
        InitializeAutoSave();
        pollTimer.Tick += async (_, _) => await Poll();
        Loaded += async (_, _) => await InitializeRuntime();
        if (!review) InitializeLifetime();
        Closing += (_, e) => HandleSettingsClosing(e, !review || activateSettings is not null, ConfirmDiscardChanges);
        Closed += (_, _) =>
        {
            closed = true; autoSaveTimer.Stop(); pollTimer.Stop(); StopOverlays(); ReleaseLifetime(); runtimeLock?.Dispose();
            if (ReferenceEquals(current, this)) current = null;
            TeamBarApplication.Current?.CheckIdle();
        };
    }
    private bool upgradeBlocked;
    private void PrepareActionLibrary()
    {
        if (savedLibrary.Version == 1)
        {
            var upgraded = SpellOverlayMigration.Upgrade(savedLibrary);
            if (savedBytes is not null) savedBytes = SpellOverlayMigration.Save(path, upgraded, savedBytes);
            savedLibrary = upgraded;
        }
        if (savedLibrary.Containers is null || savedLibrary.ActionButtons is null)
        {
            upgradeBlocked=true;
            (savedLibrary,savedBytes) = ActionDocks.Migrate(path,savedLibrary,savedBytes);
            upgradeBlocked=false;
            SaveButton.IsEnabled=true;
            RestoreSavedDraft();
        }
    }
    private async Task InitializeRuntime()
    {
            if (review || runtimeInitialized || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
            runtimeInitialized = true;
            try
            {
                PrepareActionLibrary();
                var source = W.PresentationSource.FromVisual(settingsContent ?? (System.Windows.Media.Visual)this);
                double scale = source?.CompositionTarget.TransformToDevice.M22 ?? 1;
                var area = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
                MinHeight = Math.Min(MinHeight, area.Height / scale - 20); MinWidth = Math.Min(MinWidth, area.Width / scale - 20);
                Height = Math.Min(Height, area.Height / scale - 20); Width = Math.Min(Width, area.Width / scale - 20);
                await RefreshCharacters();
                await RefreshEditorCatalog();
                if (closed || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
                if (definitions.Count == 0) AddOverlay(); else ApplySaved();
            }
            catch (Exception error)
            {
                if (savedLibrary.ActionButtons is null)
                {
                    runtimeInitialized=false;
                    Editor.IsEnabled=false;
                    SaveButton.IsEnabled=false;
                }
                if (!closed) Status("Could not open action docks: " + error.Message, true);
            }
            finally { if (runtimeInitialized && !closed && GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) pollTimer.Start(); }
    }
    private void Status(string message, bool error = false)
    {
        StatusLabel.Text = message;
        StatusLabel.Visibility = string.IsNullOrEmpty(message) ? W.Visibility.Collapsed : W.Visibility.Visible;
        StatusLabel.SetResourceReference(C.TextBlock.ForegroundProperty, error ? "Error" : "Accent");
    }
    private void Act(Action action) { try { action(); } catch (Exception e) { Status(e.Message, true); } }
    private void Dirty() { dirty = true; Status(""); ScheduleAutoSave(); }
    private void Replace(SpellOverlayDefinition value)
    {
        if (selected is null) return;
        int index = definitions.IndexOf(selected);
        bool sharedPlacementChanged = selected.ColumnGroup is not null && SpellColumnLayout.Key(selected) == SpellColumnLayout.Key(value)
            && (selected.FollowCharacterWindow != value.FollowCharacterWindow || selected.FreePosition != value.FreePosition);
        if (savedLibrary.ActionButtons is not null && value.Spells.Any(w=>w.ActionId is null))
            value=value with { Spells=value.Spells.Select(ActionDocks.Identify).ToArray() };
        selected = value;
        loading = true; definitions[index] = value;
        if (savedLibrary.ActionButtons is not null)
            for(int i=0;i<definitions.Count;i++) if(i!=index)
            {
                var synced=ActionDocks.Sync(definitions[i],value);
                if(!ReferenceEquals(synced,definitions[i])) definitions[i]=synced;
            }
        if (sharedPlacementChanged)
            for (int i = 0; i < definitions.Count; i++)
                if (SpellColumnLayout.Key(definitions[i]) == SpellColumnLayout.Key(value)) definitions[i] = ShareColumnPlacement(definitions[i], value);
        OverlayList.SelectedItem = value; loading = false; ApplyBarSettingsExpansion(); Dirty();
    }
    private void Overlay_Changed(object sender, C.SelectionChangedEventArgs e)
    { if (!initialized || loading) return; ShowBarEditor(); selected = OverlayList.SelectedItem as SpellOverlayDefinition; LoadEditor(); }
    private void LoadEditor()
    {
        ResetPickerForBar();
        loading = true; Editor.IsEnabled = selected is not null;
        OverlayName.Text = selected?.Name ?? ""; UpdateCharacterChoices();
        ClassChoice.SelectedItem = selected?.PersonaClass;
        OverlayEnabled.IsChecked = selected?.Enabled ?? true;
        PlacementChoice.SelectedIndex = selected?.FollowCharacterWindow == false ? 1 : 0;
        UpdatePlacementHint(); ApplyBarSettingsExpansion();
        LoadColumnSettings();
        loading = false; RefreshRules(); LoadDockEditor();
        _ = RefreshEditorCatalog();
    }
    private void UpdateCharacterChoices()
    {
        CharacterChoice.ItemsSource = detected.Select(c => c.Character.Name).Concat(selected is null ? [] : new[] { selected.Character })
            .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
        CharacterChoice.SelectedItem = selected?.Character;
    }
    private void Fields_Changed(object sender, W.RoutedEventArgs e)
    {
        if (!initialized || loading || selected is null) return;
        string previousCharacter = selected.Character;
        string? persona = ClassChoice.SelectedItem as string;
        string name = string.IsNullOrWhiteSpace(OverlayName.Text) ? "" : OverlayName.Text;
        if (ReferenceEquals(sender, ClassChoice) && name == selected.PersonaClass + " Bar" && persona is not null)
        { name = persona + " Bar"; loading = true; OverlayName.Text = name; loading = false; }
        Replace(selected with { Name = name, Character = CharacterChoice.SelectedItem as string ?? selected.Character,
            PersonaClass = persona, Enabled = OverlayEnabled.IsChecked == true });
        ResetPickerForBar();
        RefreshActionRows();
        if (ReferenceEquals(sender, ClassChoice) || !string.Equals(previousCharacter, selected!.Character, StringComparison.OrdinalIgnoreCase)) _ = RefreshEditorCatalog();
    }
    private void RefreshRules(int index = 0, bool preserveRepeatInput = false)
    {
        string section = (WatchList.SelectedItem as SpellWatchChoice)?.Section ?? "NPC";
        refreshingRules = true;
        var choices = new List<SpellWatchChoice>();
        foreach (var kind in new[] { SpellTargetKind.Npc, SpellTargetKind.Player, SpellTargetKind.Cooldown })
        {
            int priority = 0;
            foreach (var entry in (selected?.Spells ?? []).Select((rule, i) => (rule, i)).Where(e => InSection(e.rule, kind)))
                choices.Add(new(++priority, entry.rule, spellIcons.Get(entry.rule.IconId ?? (entry.rule.Target == SpellTargetKind.AlternateAbility ? null : spellSource?.Records?.GetValueOrDefault(entry.rule.SpellId)?.Icon)),
                    entry.i, kind == SpellTargetKind.Cooldown ? AlwaysVisibleSection : kind == SpellTargetKind.Npc ? "NPC" : "Player"));
        }
        var view = new System.Windows.Data.ListCollectionView(choices);
        var groups = new System.Windows.Data.PropertyGroupDescription(nameof(SpellWatchChoice.Section));
        groups.GroupNames.Add("NPC"); groups.GroupNames.Add("Player"); view.GroupDescriptions.Add(groups);
        WatchList.ItemsSource = view;
        previewInlineKey = null;
        SelectRule(selected?.Spells.Length > 0 ? Math.Clamp(index, 0, selected.Spells.Length - 1) : -1, section);
        refreshingRules = false;
        FollowPreviewSelection();
        RefreshActionRows();
        LoadRule(preserveRepeatInput);
    }
    private void Watch_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (!initialized || refreshingRules) return;
        LoadRule();
        if (!loading && CurrentRuleIndex >= 0)
        {
            previewInlineKey = null;
            FollowPreviewSelection();
            RefreshActionRows();
            ShowConfigure();
        }
    }
    private (string?, int, SpellTargetKind)? keyChoiceRule;
    private void LoadRule(bool preserveRepeatInput = false)
    {
        bool previous = loading; loading = true;
        var rule = (WatchList.SelectedItem as SpellWatchChoice)?.Rule;
        // Never carry an unused choice to another spell, even when the editor moves itself.
        (string?, int, SpellTargetKind)? keyRule = rule is null ? null : (selected?.Id, rule.SpellId, rule.Target);
        if (keyRule != keyChoiceRule) { ChooseSpellKey.IsOpen = false; keyChoiceRule = keyRule; }
        SelectedSpellName.Text = rule?.Name ?? "Select a spell";
        SelectedSpellHint.Text = rule is null ? "Choose a spell or AA, or click a sequence to open its editor."
            : $"{selected?.CharacterPersona} · {((WatchList.SelectedItem as SpellWatchChoice)?.Section)} section"
                + (rule.Target == SpellTargetKind.Either ? " · Settings shared with both sections" : "");
        SelectedSpellSettings.Visibility = rule is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        RuleEditor.IsEnabled = rule is not null;
        TargetChoice.SelectedIndex = rule?.TimerOnly == true ? 3 : (int)(rule?.Target ?? SpellTargetKind.Npc);
        TargetChoice.IsEnabled = rule?.Target != SpellTargetKind.AlternateAbility;
        var visible = rule?.TimerOnly == true ? W.Visibility.Collapsed : W.Visibility.Visible;
        CasterSettings.Visibility = ShowMissing.Visibility = ExpandTriggered.Visibility = TriggeredHint.Visibility = AlternativeEditor.Visibility = visible;
        CasterChoice.SelectedIndex = (int)(rule?.Caster ?? SpellCasterKind.Mine);
        ShowMissing.IsChecked = rule?.ShowMissing ?? true;
        LoadActionTracking(rule);
        if(rule?.ActionId is {} actionId)
        {
            int copies=definitions.Count(b=>b.Spells.Any(w=>w.ActionId==actionId));
            if(copies>1) SelectedSpellHint.Text+=$" · Shared by {copies} columns. View and compact label visibility apply to this column.";
        }
        ExpandTriggered.IsChecked = rule?.ExpandTriggered ?? true;
        SpellAlias.Text = rule?.Alias ?? "";
        ExpandTriggered.IsEnabled = rule is not null;
        CancelSpellRecording();
        var clickKey = rule?.ClickKey;
        RecordSpellKey.IsEnabled = rule is not null;
        RecordSpellKey.Content = clickKey ?? "Record";
        ChooseSpellKey.IsEnabled = rule is not null;
        AutoSpellKey.IsChecked = rule?.AutoKey == true;
        AutoSpellKey.IsEnabled = rule is not null;
        ClearSpellKey.IsEnabled = rule?.HasAction == true;
        SpellRepeatPanel.Visibility = rule?.HasAction != true ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (!preserveRepeatInput)
        {
            var interval = rule?.RepeatInterval ?? ActionSequenceSettings.DefaultRepeatInterval;
            SpellRepeatMinimum.Text = ActionSequenceSettings.FormatPauseSeconds(interval.MinimumMilliseconds);
            SpellRepeatMaximum.Text = ActionSequenceSettings.FormatPauseSeconds(interval.MaximumMilliseconds);
            SpellRepeatError.Visibility = W.Visibility.Collapsed;
        }
        ClickKeyHint.Text = rule?.AutoKey == true ? "Uses this character’s current gem or a direct AA button. Record or choose a key to override. Hold to repeat." : clickKey is null
            ? "Display only. Click Record, then press the shortcut assigned to this spell in EQ. Without that key on your keyboard, use Choose a key."
            : $"Click the shortcut above to change it. On the overlay, click the spell to send it to {selected?.Character ?? "this character"}. Hold to repeat and click again to stop.";
        var plan = rule is { ExpandTriggered: true } ? spellCatalog?.Resolve(rule.SpellId) : null;
        TriggeredHint.Text = rule?.Alternatives is { Length: > 0 } ? rule.ExpandTriggered
            ? "For cast-together spells, all required effects must be present for that option to count."
            : "Any one listed spell counts as present. All ranks count automatically."
            : plan?.Error is { } problem ? problem + ". Automatic missing alerts are suspended for this spell."
            : plan?.Children.Length > 0 ? "Tracks separately: " + string.Join(" · ", plan.Children.Select(c => c.Name))
                + ". Any rank counts; each effect uses the caster setting above. Chance-based bonuses are excluded."
            : "Any rank counts automatically. Supported cast-together spells show their effects underneath.";
        LoadAlternatives(rule);
        ShowAbilityHint();
        loading = previous;
    }
    private void SetCatalog(SpellNames names)
    {
        if (ReferenceEquals(spellSource, names)) return;
        spellSource = names; spellNames = names.Names; spellCatalog = CatalogFor(names);
        RefreshRules(CurrentRuleIndex);
        int? selectedId = (SearchResults.SelectedItem as SpellSearchChoice)?.Id;
        RefreshSearchResults();
        if (selectedId is not null)
            SearchResults.SelectedItem = SearchResults.Items.OfType<SpellSearchChoice>().FirstOrDefault(choice => choice.Id == selectedId);
    }
    private SpellSearchChoice SearchChoice(int id, string name, int? icon)
    {
        int? resolvedIcon = icon ?? spellSource?.Records?.GetValueOrDefault(id)?.Icon;
        return new(id, name, resolvedIcon, spellIcons.Get(resolvedIcon));
    }
    private void Rule_Changed(object sender, W.RoutedEventArgs e)
    {
        if (!initialized || loading || selected is null || CurrentRuleIndex < 0 || TargetChoice.SelectedIndex < 0 || CasterChoice.SelectedIndex < 0) return;
        int index = CurrentRuleIndex; var rules = selected.Spells.ToArray();
        var targetKind = rules[index].Target == SpellTargetKind.AlternateAbility ? SpellTargetKind.AlternateAbility : (SpellTargetKind)TargetChoice.SelectedIndex;
        if (targetKind == SpellTargetKind.Cooldown && rules[index].Alternatives is { Length: > 0 })
        { LoadRule(); Status($"Remove alternative spells before switching to {AlwaysVisibleSection}."); return; }
        rules[index] = rules[index] with { Target = targetKind, Caster = (SpellCasterKind)CasterChoice.SelectedIndex,
            ShowMissing = ShowMissing.IsChecked == true, ExpandTriggered = ExpandTriggered.IsChecked == true };
        Replace(selected with { Spells = rules }); RefreshRules(index);
    }
    private void AddOverlay()
    {
        if (definitions.Count >= SpellOverlayStore.MaxOverlays) throw new InvalidOperationException($"Use up to {SpellOverlayStore.MaxOverlays} columns.");
        var client = detected.FirstOrDefault(c => c.Character.Name == selected?.Character) ?? detected.FirstOrDefault();
        string? persona = client?.Character.Class ?? selected?.PersonaClass;
        var definition = new SpellOverlayDefinition(Guid.NewGuid().ToString("N"), persona is null ? "Target spells" : persona + " Bar",
            client?.Character.Name ?? selected?.Character ?? "", [], PersonaClass: persona);
        expandedBarSettings.Add(definition.Id);
        definitions.Add(definition); OverlayList.SelectedItem = definition; Dirty();
    }
    private void SpellRepeat_Changed(object sender, C.TextChangedEventArgs e)
    {
        if (!initialized || loading || selected is null || CurrentRuleIndex < 0) return;
        int index = CurrentRuleIndex;
        var rule = selected.Spells[index];
        if (!rule.HasAction) return;
        RepeatInterval interval;
        try { interval = ActionSequenceSettings.ParseRepeatInterval(SpellRepeatMinimum.Text, SpellRepeatMaximum.Text); }
        catch (InvalidDataException error)
        {
            SpellRepeatError.Text = "Range not saved. " + error.Message;
            SpellRepeatError.Visibility = W.Visibility.Visible;
            return;
        }
        SpellRepeatError.Visibility = W.Visibility.Collapsed;
        if (interval == (rule.RepeatInterval ?? ActionSequenceSettings.DefaultRepeatInterval)) return;
        var rules = selected.Spells.ToArray();
        rules[index] = rule with { RepeatInterval = interval == ActionSequenceSettings.DefaultRepeatInterval ? null : interval };
        Replace(selected with { Spells = rules });
        // Update both section choices without reformatting a decimal while it is being typed.
        RefreshRules(index, preserveRepeatInput: true);
    }
    private void New_Click(object sender, W.RoutedEventArgs e) => Act(AddOverlay);
    internal Func<W.Window, DeleteRequest, bool> ConfirmOverlayDeletion = DeleteConfirmation.Ask;
    private void Delete_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        e.Handled = true;
        if ((sender as W.FrameworkElement)?.DataContext is not SpellOverlayDefinition clicked) return;
        var owner = W.Window.GetWindow((W.DependencyObject)sender) ?? this;
        if (!ConfirmOverlayDeletion(owner, new("Delete character column?", clicked.EditorName,
            "This removes the character column and its docked groups. Saved buttons remain in your library."))) return;
        var current = definitions.FirstOrDefault(d => d.Id == clicked.Id);
        if (current is null) return;
        int index = definitions.IndexOf(current); bool selectedRemoved = selected?.Id == current.Id;
        definitions.Remove(current); expandedBarSettings.Remove(current.Id);
        RemoveBarReferences(current.Id);
        if (selectedRemoved) OverlayList.SelectedIndex = Math.Min(index, definitions.Count - 1);
        selected = OverlayList.SelectedItem as SpellOverlayDefinition;
        LoadEditor(); Dirty();
    });
    private void AddSpell_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (selected is null || SearchResults.SelectedItem is not SpellSearchChoice choice) return;
        var targetKind = SpellSourceChoice.SelectedIndex == 3 ? SpellTargetKind.AlternateAbility
            : AddTargetChoice.SelectedIndex == 2 ? SpellTargetKind.Cooldown
            : AddTargetChoice.SelectedIndex == 1 ? SpellTargetKind.Player : SpellTargetKind.Npc;
        int existing = Array.FindIndex(selected.Spells, spell => (targetKind == SpellTargetKind.Cooldown ? spell.Target == targetKind : InSection(spell, targetKind)) && (spell.SpellId == choice.Id
            || targetKind != SpellTargetKind.AlternateAbility && spellCatalog?.SameRankFamily(spell.SpellId, choice.Id) == true));
        if (existing >= 0)
        {
            SelectRule(existing, targetKind == SpellTargetKind.Npc ? "NPC" : "Player"); ShowConfigure();
            Status("That spell or another rank is already listed in this section.");
            return;
        }
        if (selected.Spells.Length >= 24) throw new InvalidOperationException("Use up to 24 spells per overlay.");
        Replace(selected with { Spells = [.. selected.Spells, new(choice.Id, choice.Name, targetKind, IconId: choice.Icon)
            { AutoKey = SpellSourceChoice.SelectedIndex is 2 or 3, ExpandTriggered = targetKind != SpellTargetKind.AlternateAbility }] });
        RefreshRules(selected!.Spells.Length - 1);
        if(savedLibrary.ActionButtons is not null) ShowConfigure();
    });
    private void Move(int offset)
    {
        if (selected is null || WatchList.SelectedItem is not SpellWatchChoice source) return;
        var section = WatchList.Items.OfType<SpellWatchChoice>().Where(c => c.Section == source.Section).ToArray();
        int position = Array.IndexOf(section, source), next = position + offset;
        if (next >= 0 && next < section.Length) MoveRule(source, section[next], offset > 0);
    }
    private void RemoveSpell_Click(object sender, W.RoutedEventArgs e)
    {
        if (e.RoutedEvent is not null) e.Handled = true;
        var choice = (sender as W.FrameworkElement)?.Tag as SpellWatchChoice ?? WatchList.SelectedItem as SpellWatchChoice;
        if (!CurrentChoice(choice)) return;
        int currentIndex = CurrentRuleIndex, removed = choice!.Index;
        Replace(selected! with { Spells = selected.Spells.Where((_, i) => i != removed).ToArray() });
        RefreshRules(currentIndex > removed ? currentIndex - 1 : currentIndex == removed ? removed : currentIndex);
    }
    private async Task RefreshCharacters()
    {
        if (review || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
        try
        {
            var found = await Task.Run(DiscoverCharacters); if (closed || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
            bool changedRoster = !SameDiscoveredRoster(detected, found.Clients);
            detected = found.Clients; nextDiscovery = DateTime.UtcNow.AddSeconds(5);
            await RefreshDockLibrary();
            if (changedRoster) RequestInputRosterRefresh();
            loading = true; UpdateCharacterChoices(); loading = false;
            await RefreshEditorCatalog();
            if (detected.Length == 0) Status("Waiting for a character to finish loading in EverQuest.");
        }
        catch (Exception error) { if (!closed) Status(error.Message, true); }
    }
    private async void Refresh_Click(object sender, W.RoutedEventArgs e) => await RefreshCharacters();
    private void Save_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (review) { Status("Preview only · no settings saved"); return; }
        if(upgradeBlocked) throw new IOException("Reopen Action Docks to complete migration.");
        int version = savedLibrary.Version >= 3 || definitions.Any(d => d.DockGroups?.Length > 0 || d.Spells.Any(s => s.Alias is not null)) ? 3 : 2;
        var library = DraftLibrary() with { Version = version };
        savedBytes = SpellOverlayStore.Save(path, library, savedBytes); savedLibrary = library; dirty = false;
        ApplySaved(); Status("");
    });
    private void StopOverlays()
    { generation++; applied = []; CloseContainerSlots(); clickRegistrations.Clear(); clickSession = null; nextClickCheck = DateTime.MinValue; foreach(var window in floating.Values) window.ReleaseContainerOwner(); foreach (var window in floating.Values) window.Close(); floating.Clear(); UpdateOverlayControls(); }
    private void UpdateOverlayControls()
    {
        bool loaded = applied.Length > 0;
        if (!loaded) ClickSessionStatus.Visibility = W.Visibility.Collapsed;
        HideOverlaysControl.Visibility = loaded ? W.Visibility.Visible : W.Visibility.Collapsed;
        SaveButton.Visibility = loaded ? W.Visibility.Collapsed : W.Visibility.Visible;
    }
    private void ApplySaved()
    {
        if (review || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData)) return;
        overlaysHidden = false;
        var appearance = FloatingThemes.ForApplication(preferences.Load());
        StopOverlays();
        ResetHostRetry(); hostConnectionMessage = null;
        ownedHostNeedsRestart = ownedClickHost is not null;
        applied = ActiveBars();
        UpdateOverlayControls();
        foreach (var definition in applied) floating.Add(definition.Id, CreateFloatingOverlay(appearance.Selected));
        RememberLoaded(applied.Length > 0);
        _ = RefreshClickSession();
        _ = Poll();
    }
    private SpellOverlayDefinition SaveFloatingLayout(SpellOverlayDefinition original, SpellOverlayLayoutChange change)
    {
        if(savedLibrary.Containers?.Any(c=>c.BarIds.Contains(original.Id))==true && (change.GroupId is not null || change.ButtonMove is not null))
            return SaveSharedDockLayout(original,change);
        if (original.ColumnGroup is not null && (change.Scale is not null || change.Position is not null || change.FreePosition is not null || change.Locked is not null))
            return SaveColumnLayout(original, change);
        try
        {
            var baseline = savedLibrary.Overlays.SingleOrDefault(d => d.Id == original.Id);
            if (baseline is null || baseline.Character != original.Character) throw new InvalidDataException("This overlay changed. Show overlays to reopen it.");
            var effective = savedLibrary.Containers is null ? baseline : ActiveBars().FirstOrDefault(b=>b.Id==baseline.Id) ?? baseline;
            if (effective.FollowCharacterWindow != original.FollowCharacterWindow) throw new InvalidDataException("The placement mode changed. Try moving the overlay again.");
            if (effective.Locked && (change.Scale is not null || change.Position is not null || change.GroupScale is not null || change.FreePosition is not null))
                throw new InvalidDataException("Unlock the overlay before moving or resizing it.");
            var updated = change.Apply(baseline);
            if (change.ButtonMove is not null && ReferenceEquals(updated, baseline)) return baseline;
            int index = definitions.ToList().FindIndex(d => d.Id == updated.Id);
            if (index < 0 && (change.GroupName is not null || change.ButtonMove is not null))
                throw new InvalidDataException("This overlay was removed in Settings.");
            // Check the draft before writing so a pending edit cannot be overwritten.
            var draft = index < 0 ? null : change.Apply(definitions[index], validate: false);
            var library = savedLibrary with { Version = change.ButtonMove is null ? savedLibrary.Version : 3,
                Overlays = savedLibrary.Overlays.Select(d => d.Id == updated.Id ? updated : d).ToArray() };
            savedBytes = SpellOverlayStore.Save(path, library, savedBytes); savedLibrary = library;
            generation++; // Discard a reading that captured the previous placement before the gesture completed.
            applied = savedLibrary.Containers is null ? applied.Select(d => d.Id == updated.Id ? updated : d).ToArray() : ActiveBars();
            if (draft is not null)
            {
                loading = true; definitions[index] = draft;
                if (selected?.Id == draft.Id) { selected = draft; OverlayList.SelectedItem = draft; }
                loading = false;
                if (selected?.Id == draft.Id && (change.GroupName is not null || change.ButtonMove is not null))
                {
                    RefreshDockChoices(change.GroupId);
                    if (change.ButtonMove is { } move && (dockSelection == move.SourceGroup.Id || dockSelection == move.TargetGroup.Id))
                        FillDockOrder();
                }
            }
            string saved = change.ButtonMove is not null ? "Button moved" :
                change.GroupName is not null ? "Button group renamed" : "Layout saved · position, size and lock are remembered";
            Status(dirty ? "Layout saved · other editor changes are still unsaved" : saved);
            return savedLibrary.Containers is null ? updated : applied.FirstOrDefault(b=>b.Id==updated.Id) ?? updated;
        }
        catch (Exception error) { Status("Layout not saved: " + error.Message, true); throw; }
    }
    private void RememberLoaded(bool loaded)
    {
        if (preferences.Load().SpellOverlaysLoaded != loaded) preferences.SaveSpellOverlaysLoaded(loaded);
    }
    private void Hide_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        FlushAutoSave(); overlaysHidden = true; RememberLoaded(false); StopOverlays(); Status("");
    });
    internal void ToggleFromKeyboard()
    {
        if (applied.Length > 0) Hide_Click(this, new());
        else Act(() => { if (FlushAutoSave()) ApplySaved(); });
    }
    internal void SetOverlayTopmost(bool pinned)
    {
        foreach (var window in floating.Values) window.SetOverlayTopmost(pinned);
        foreach (var slot in containerSlots.Values) GameViewStacking.SetOverlayBand(slot, pinned);
    }

    private async Task Poll()
    {
        if (polling || closed || review || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) || applied.Length == 0) return;
        polling = true; int version = generation;
        try
        {
            if (DateTime.UtcNow >= nextDiscovery) await RefreshCharacters();
            var editorClient = SelectedCatalogClient();
            int editorRequest = catalogRequest;
            var names = await Task.Run(() => ReadSpellNames(editorClient));
            if (closed || version != generation) return;
            if (editorRequest == catalogRequest && ReferenceEquals(editorClient, SelectedCatalogClient())) SetCatalog(names);
            var clients = detected; var definitionsToRead = applied;
            var abilities = new Dictionary<string,AbilitySnapshot>(StringComparer.OrdinalIgnoreCase);
            var readings = await Task.Run(() => definitionsToRead.Select(d => d.Character).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(name => name, name =>
            {
                var matches = clients.Where(c => c.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length != 1) return (Client: (DetectedClient?)null, Capture: (TargetCapture?)null, Names: (SpellNames?)null, Error: matches.Length == 0 ? "Character not loaded" : "More than one matching character");
                try
                {
                    var client = matches[0];
                    var capture = CaptureTarget(client.ProcessId, client.StartedUtcTicks);
                    var installed = ReadSpellNames(client);
                    var watches = definitionsToRead.Where(d => d.Character.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                        d.MatchesPersona(client.Character.Class)).SelectMany(d => d.Spells).ToArray();
                    if (watches.Length != 0 && capture.CharacterClass == client.Character.Class && capture.CharacterName == client.Character.Name)
                        abilities[name] = AbilityReader.Capture(client, installed, watches.Any(s => s.Target == SpellTargetKind.AlternateAbility));
                    return (Client: (DetectedClient?)client, Capture: (TargetCapture?)capture, Names: (SpellNames?)installed, Error: (string?)null);
                }
                catch (Exception e) { return (Client: (DetectedClient?)matches[0], Capture: (TargetCapture?)null, Names: (SpellNames?)null, Error: (string?)e.Message); }
            }, StringComparer.OrdinalIgnoreCase));
            if (closed || version != generation) return;
            var overlayTheme = FloatingThemes.ForApplication(preferences.Load()).Selected;
            var columnFrames = new Dictionary<string, GameFrame?>();
            foreach (var definition in definitionsToRead)
            {
                var reading = readings[definition.Character]; var window = floating[definition.Id];
                var dockClients = detected.Select(c => reading.Capture is { } current && c.ProcessId == current.ProcessId
                    ? c with { Character = c.Character with { ClassId = Array.FindIndex(Identity.Classes, name => name == current.CharacterClass) + 1 } } : c).ToArray();
                window.SetDockButtons(savedDockButtons, DockInputClients(dockClients), dockLibraryError);
                var state = EvaluateReading(definition, reading.Capture, reading.Error, reading.Names);
                if (abilities.TryGetValue(definition.Character, out var snapshot) && reading.Names is not null)
                {
                    var catalog = CatalogFor(reading.Names);
                    state = state with { Rows = state.Rows.Select(r => r with { Action = snapshot.Find(r.Rule, catalog) }).ToArray() };
                }
                window.SetClickContext(reading.Error is null ? reading.Capture : null);
                window.SetCharacterFocusClient(reading.Error is null ? reading.Client : null, reading.Error is null ? reading.Capture : null);
                window.SetTheme(overlayTheme);
                window.Render(definition, state);
                // Never follow a different character if this process changed characters between discovery and reading.
                bool sameCharacter = reading.Capture is null || reading.Capture.CharacterName.Equals(definition.Character, StringComparison.OrdinalIgnoreCase);
                bool samePersona = definition.MatchesPersona(reading.Capture?.CharacterClass ?? reading.Client?.Character.Class);
                columnFrames[definition.Id] = sameCharacter && samePersona && reading.Client is not null ? ReadClientFrame(reading.Client) : null;
            }
            PlaceCharacterColumns(definitionsToRead, columnFrames);
            // Input startup can wait for a game to resume polling. Target and
            // timer updates must continue during that wait.
            _ = RefreshClickSession();
        }
        catch (Exception error)
        {
            if (!closed && version == generation)
            { CloseContainerSlots(); foreach (var window in floating.Values) window.Hide(); Status("Overlay reading unavailable: " + error.Message, true); }
        }
        finally { polling = false; }
    }
}
