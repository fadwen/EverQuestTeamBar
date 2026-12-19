using System.Text.Json;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
namespace TeamBar;

public partial class ItemCollectorWindow : W.Window
{
    private readonly System.Windows.Threading.DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private InventoryCapture? baseline, current;
    private CollectionRow[] rows = [];
    private bool busy, closed, paused, initialized, loadingClients, review;
    private bool checkingWindows, preservingClient;
    private DetectedClient? preferredClient;
    private string? waitingForClient;
    private GameViewWindow[]? lastWindows;
    private long nextRosterRetry;
    private int generation;
    private string? currentFingerprint;
    private RecipeSnapshot? recipeSnapshot;
    private string? recipeFingerprint;
    internal ItemCollectorWindow(bool reviewOnly = false)
    {
        review = reviewOnly;
        InitializeComponent();
        Icon = AppBranding.WindowIcon;
        AppearanceTheme theme = AppearanceTheme.Light;
        if (!review)
            try { theme = new LocalUserSettingsStore(LocalUserSettingsStore.DefaultPath).Load().Theme; }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) { }
        ThemePalette.Apply(Resources, theme);
        initialized = true;
        timer.Tick += async (_, _) => { UpdateDepotExportAvailability(); UpdateBazaar(); await WatchWindows(); await ReadNow(); };
        targetTimer.Tick += async (_, _) => await ReadTargetNow();
        Loaded += async (_, _) => await InitializeRuntime();
        Closed += (_, _) => { closed = true; generation++; ResetCollections(); timer.Stop(); targetTimer.Stop(); CloseContributions(); };
        ShowContributionStatus();
    }
    private bool runtimeInitialized;
    private W.FrameworkElement? settingsContent;
    private SetupWindow? settingsOwner;
    internal W.Window DialogOwner => (W.Window?)settingsOwner ?? this;
    internal W.FrameworkElement TakeSettingsContent(SetupWindow owner)
    {
        settingsOwner = owner;
        if (settingsContent is null)
        {
            settingsContent = (W.FrameworkElement)Content; Content = null;
            settingsContent.Resources = Resources;
            C.TextBlock.SetFontSize(settingsContent, 13);
            settingsContent.SetResourceReference(C.TextBlock.ForegroundProperty, "Text");
        }
        _ = InitializeRuntime(); return settingsContent;
    }
    internal void SetSettingsTheme(AppearanceTheme theme) => ThemePalette.Apply(Resources, theme);
    private async Task InitializeRuntime()
    {
        if (review || closed || runtimeInitialized || !DataCollectionAccess.CanCollect) return;
        runtimeInitialized = true;
        _ = InitializeContributions(); await Discover();
        if (!closed && DataCollectionAccess.CanCollect) { timer.Start(); targetTimer.Start(); }
    }
    private void Status(string value, bool error = false)
    {
        StatusText.Text = value;
        StatusText.Visibility = value.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        StatusText.SetResourceReference(C.TextBlock.ForegroundProperty, error ? "Error" : "Muted");
    }
    private void ShowSavedFile(string message)
    {
        SaveHint.Text = message;
        SaveHint.Visibility = W.Visibility.Visible;
    }
    private async Task WatchWindows()
    {
        if (closed || paused || review || loadingClients || checkingWindows || ClientChoice.IsDropDownOpen || !DataCollectionAccess.CanCollect) return;
        checkingWindows = true;
        try
        {
            var windows = await Task.Run(() => ClientSessions.ListWindows().Select(GameViewWindow.From).OrderBy(w => w.ProcessId).ToArray());
            if (closed || paused || loadingClients || ClientChoice.IsDropDownOpen || !DataCollectionAccess.CanCollect) return;
            // A relog or persona change can keep the same process and window.
            // Revalidate identities periodically even when every window is already known.
            if (RosterRefreshDue(windows, Environment.TickCount64))
            {
                lastWindows = windows;
                nextRosterRetry = Environment.TickCount64 + 5000;
                await Discover(background: true);
            }
        }
        catch (Exception error) { if (!closed && DataCollectionAccess.CanCollect) ShowDiscoveryErrors([error.Message]); }
        finally { checkingWindows = false; }
    }
    private bool RosterRefreshDue(GameViewWindow[] windows, long now) =>
        lastWindows is null || !lastWindows.SequenceEqual(windows) || now >= nextRosterRetry;
    private Task<bool> Discover(bool background = false) =>
        Discover(() => Task.Run(() => DataCollectionAccess.Read(() => CollectorIdentity.Discover())), background);
    private async Task<bool> Discover(Func<Task<Discovery>> discover, bool background)
    {
        if (loadingClients || closed || !DataCollectionAccess.CanCollect) return false;
        int version = generation;
        loadingClients = true;
        if (!background) RefreshControl.IsEnabled = false;
        try
        {
            var scan = await discover();
            if (closed || version != generation || !DataCollectionAccess.CanCollect || ClientChoice.IsDropDownOpen || background && paused) return false;
            ApplyDiscovery(scan, ClientChoice.SelectedItem as DetectedClient);
        }
        catch (Exception error)
        {
            if (!closed && version == generation && DataCollectionAccess.CanCollect)
            { ShowDiscoveryErrors([error.Message]); Status(error.Message, true); }
            return false;
        }
        finally { loadingClients = false; if (!closed && !background) RefreshControl.IsEnabled = true; }
        if (!background) await Task.WhenAll(ReadNow(), ReadTargetNow());
        return true;
    }
    private void ApplyDiscovery(Discovery scan, DetectedClient? previous)
    {
        preferredClient ??= previous;
        var selected = ClientChoice.SelectedItem as DetectedClient;
        var next = scan.Clients.FirstOrDefault(c => selected is not null && Identity.Same(selected, c) && SameCollectorAffinity(selected, c));
        var matches = preferredClient is null ? [] : scan.Clients.Where(c => SameCollectorAffinity(preferredClient, c)).ToArray();
        next ??= preferredClient is null ? scan.Clients.FirstOrDefault() : matches.Length == 1 ? matches[0] : null;
        waitingForClient = next is not null || preferredClient is null ? null : matches.Length > 1
            ? $"Waiting for {preferredClient.Character.Name}: more than one matching client is available. Select the intended character."
            : $"Waiting for {preferredClient.Character.Name} to return. Data Collection will reconnect automatically.";
        if (ClientChoice.ItemsSource is not DetectedClient[] currentClients || !currentClients.SequenceEqual(scan.Clients)
            || !Equals(selected, next))
        {
            // Replacing the ComboBox source briefly clears its selection. A different game
            // opening or closing must not clear this character's accumulated observations.
            bool sameSession = selected is null && next is null || selected is not null && next is not null
                && Identity.Same(selected, next) && SameCollectorAffinity(selected, next);
            preservingClient = true;
            try { ClientChoice.ItemsSource = scan.Clients; ClientChoice.SelectedItem = next; }
            finally { preservingClient = false; }
            if (next is not null) preferredClient = next;
            if (!sameSession) ChangeSelectedClient();
        }
        // Keep a discovery error visible while other characters are being polled.
        ShowDiscoveryErrors(scan.Errors);
        if (waitingForClient is not null) Status(waitingForClient);
        else if (scan.Clients.Length == 0) Status(scan.Errors.FirstOrDefault() ?? "No supported clients found. Waiting for a character to enter the game.", scan.Errors.Length > 0);
    }
    private static bool SameCollectorAffinity(DetectedClient expected, DetectedClient actual) =>
        actual.ClientChannel == "Live" && !actual.UserAssigned && expected.ClientChannel == actual.ClientChannel
        && string.Equals(expected.Character.Name, actual.Character.Name, StringComparison.OrdinalIgnoreCase)
        && string.Equals(expected.ExecutablePath, actual.ExecutablePath, StringComparison.OrdinalIgnoreCase);
    private void ShowDiscoveryErrors(string[] errors)
    {
        DiscoveryWarningText.Text = string.Join(Environment.NewLine, errors);
        DiscoveryWarning.Visibility = errors.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
    }
    private async Task ReadNow()
    {
        if (busy || paused || closed || review || !DataCollectionAccess.CanCollect || ClientChoice.SelectedItem is not DetectedClient client) return;
        int version = generation; bool readBazaar = DataTabs.SelectedItem == BazaarTab; busy = true;
        try
        {
            var build = CollectorBuild.ForClient(client);
            var readings = await Task.Run(() =>
            {
                InventoryCapture? inventory = null; RecipeSnapshot? recipes = null;
                InspectionCapture? inspection = null; AdvancedLootCapture? loot = null;
                MerchantCapture? merchant = null; CollectionDepotCapture? depot = null; BazaarCapture? bazaar = null;
                string? itemError = null, recipeError = null, inspectionError = null, lootError = null, merchantError = null, depotError = null, bazaarError = null;
                try { inventory = ReadCollection(build, CollectorCapability.Inventory, () => InventoryDecoder.Capture(client.ProcessId, client.StartedUtcTicks, build)); } catch (Exception e) { itemError = e.Message; }
                try { recipes = ReadCollection(build, CollectorCapability.Recipes, () => RecipeDecoder.Capture(client.ProcessId, client.StartedUtcTicks, build)); } catch (Exception e) { recipeError = e.Message; }
                try { inspection = ReadCollection(build, CollectorCapability.Inspection, () => InspectionDecoder.Capture(client.ProcessId, client.StartedUtcTicks, build)); } catch (Exception e) { inspectionError = e.Message; }
                try { loot = ReadCollection(build, CollectorCapability.AdvancedLoot, () => AdvancedLootDecoder.Capture(client.ProcessId, client.StartedUtcTicks)); } catch (Exception e) { lootError = e.Message; }
                try { merchant = ReadCollection(build, CollectorCapability.Merchants, () => MerchantDecoder.Capture(client.ProcessId, client.StartedUtcTicks, build)); } catch (Exception e) { merchantError = e.Message; }
                try { depot = ReadCollection(build, CollectorCapability.CollectionDepot, () => CollectionDepotDecoder.Capture(client.ProcessId, client.StartedUtcTicks, build)); } catch (Exception e) { depotError = e.Message; }
                if (readBazaar)
                    try { bazaar = ReadCollection(build, CollectorCapability.Bazaar, () => BazaarDecoder.Capture(client.ProcessId, client.StartedUtcTicks, build)); } catch (Exception e) { bazaarError = e.Message; }
                return (inventory, recipes, inspection, loot, merchant, depot, bazaar, itemError, recipeError, inspectionError, lootError, merchantError, depotError, bazaarError);
            });
            if (closed || version != generation || !DataCollectionAccess.CanCollect) return;
            if (readings.inventory is { } sourceInventory) RequireCaptureSource(client, sourceInventory.ClientChannel, sourceInventory.BuildSha256);
            if (readings.recipes is { } sourceRecipes) RequireCaptureSource(client, sourceRecipes.ClientChannel, sourceRecipes.BuildSha256);
            if (readings.inspection is { } sourceInspection) RequireCaptureSource(client, sourceInspection.ClientChannel, sourceInspection.BuildSha256);
            if (readings.loot is { } sourceLoot) RequireCaptureSource(client, sourceLoot.ClientChannel, sourceLoot.BuildSha256);
            if (readings.merchant is { } sourceMerchant) RequireCaptureSource(client, sourceMerchant.ClientChannel, sourceMerchant.BuildSha256);
            if (readings.depot is { } sourceDepot) RequireCaptureSource(client, sourceDepot.ClientChannel, sourceDepot.BuildSha256);
            if (readings.bazaar is { } sourceBazaar) RequireCaptureSource(client, sourceBazaar.ClientChannel, sourceBazaar.BuildSha256);
            if (readings.inventory is { } capture && (capture.CharacterName != client.Character.Name || capture.CharacterClass != client.Character.Class)
                || readings.recipes is { } recipes && (recipes.CharacterName != client.Character.Name
                    || recipes.CharacterClass is { } recipeClass && recipeClass != client.Character.Class)
                || readings.inspection is { } inspection && (inspection.CharacterName != client.Character.Name || inspection.CharacterClass != client.Character.Class)
                || readings.loot is { } loot && loot.CharacterName != client.Character.Name
                || readings.merchant is { } merchant && (merchant.CharacterName != client.Character.Name || merchant.CharacterClass != client.Character.Class)
                || readings.depot is { } depot && (depot.CharacterName != client.Character.Name || depot.CharacterClass != client.Character.Class)
                || readings.bazaar is { } bazaar && (bazaar.CharacterName != client.Character.Name || bazaar.CharacterClass != client.Character.Class))
                throw new InvalidDataException("Character or persona changed. Refresh the character list before collecting again.");
            itemError = readings.itemError; recipeError = readings.recipeError;
            inspectionError = readings.inspectionError; lootError = readings.lootError;
            merchantError = readings.merchantError; depotError = readings.depotError;
            if (readBazaar) bazaarError = readings.bazaarError;
            if (readings.inventory is not null) Accept(readings.inventory);
            if (readings.recipes is not null) AcceptRecipes(readings.recipes);
            if (readings.inspection is not null) AcceptInspection(readings.inspection);
            if (readings.loot is not null) AcceptLoot(readings.loot);
            if (readings.merchant is not null) AcceptMerchant(readings.merchant);
            if (readings.depot is not null) AcceptDepot(readings.depot);
            if (readings.bazaar is not null && DataTabs.SelectedItem == BazaarTab) AcceptBazaar(readings.bazaar);
            UpdateSummary();
            await ContributeItems(readings.inventory, readings.inspection, version, readings.recipes, build.ExecutablePath);
            if (readings.loot is { } observedLoot)
                await ContributeSources(ContributionSources.Drops(history.Drops,
                    CaptureSource(observedLoot.ClientChannel, observedLoot.BuildSha256, observedLoot.Decoder)), version);
            await ReadGathering(client, version);
        }
        catch (Exception error)
        {
            if (!closed && version == generation)
            {
                itemError = recipeError = inspectionError = lootError = merchantError = depotError = bazaarError = error.Message;
                UpdateSummary();
            }
        }
        finally { busy = false; }
    }
    private void Accept(InventoryCapture capture)
    {
        if (baseline is not null) ItemCollection.EnsureComparable(baseline, capture);
        current = capture; baseline ??= capture;
        string fingerprint = CollectorFormat.Hash(capture.Items);
        if (fingerprint != currentFingerprint)
        {
            rows = ItemCollection.Compare(baseline, capture); currentFingerprint = fingerprint; Filter();
        }
    }
    private void Filter()
    {
        if (!initialized) return;
        int? selectedId = (ItemList.SelectedItem as CollectionRow)?.ItemId;
        string query = Search.Text.Trim();
        var shown = rows.Where(r => (!ChangesOnly.IsChecked.GetValueOrDefault() || r.IsChanged)
            && (!TradeskillOnly.IsChecked.GetValueOrDefault() || r.IsTradeskill)
            && (query.Length == 0 || r.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                || r.ItemId.ToString().Contains(query, StringComparison.Ordinal))).ToArray();
        ItemList.ItemsSource = shown;
        ItemList.SelectedItem = shown.FirstOrDefault(r => r.ItemId == selectedId) ?? shown.FirstOrDefault();
        if (shown.Length == 0) ShowItem(null);
    }
    private void ShowItem(CollectionRow? row)
    {
        ItemReviewHint.Visibility = row is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (row is null) { ItemTitle.Text = rows.Length == 0 ? "Waiting for items" : "No matching items"; ItemSubtitle.Text = ""; ItemLocations.Text = ""; Properties.ItemsSource = null; return; }
        ItemTitle.Text = row.Name; ItemSubtitle.Text = $"Item {row.ItemId} · {row.Change}";
        ItemLocations.Text = row.Slots.Length == 0 ? "No longer in this inventory." : string.Join("\n", row.Slots.Select(ItemCollection.Location));
        if (row.IsChanged && row.PreviousSlots.Length > 0) ItemLocations.Text += "\nPreviously: " + string.Join(", ", row.PreviousSlots.Select(ItemCollection.Location));
        Properties.ItemsSource = DescribeItems(row.Variants);
    }
    private static List<Detail> DescribeItems(ItemData[] variants)
    {
        var fields = new List<Detail>();
        void Add(string label, object value) => fields.Add(new(label, value.ToString() ?? ""));
        foreach (var variant in variants)
        {
            var d = variant.CandidateDetails;
            if (variants.Length > 1) Add("Definition variant", Array.IndexOf(variants, variant) + 1);
            Add("Lore name", d.LoreName); Add("Required / recommended", $"{d.RequiredLevel} / {d.RecommendedLevel}");
            Add("AC", d.ArmorClass); Add("Hit points", d.HitPoints); Add("Mana", d.Mana); Add("Endurance", d.Endurance);
            Add("Damage / delay", $"{d.Damage} / {d.Delay}"); Add("Tradeskill / quest", $"{d.Tradeskill} / {d.QuestItem}");
            Add("Droppable", d.Droppable); Add("Attuneable / heirloom", $"{d.Attuneable} / {d.Heirloom}");
            Add("Stack limit", d.StackSize); Add("Lore group", d.LoreGroup); Add("Icon ID", d.IconId);
            Add("Classes mask", $"0x{d.ClassesMask:X}"); Add("Races mask", $"0x{d.RacesMask:X}");
            Add("Equipment slots mask", $"0x{d.EquipSlotsMask:X}"); Add("Augmentation type", d.AugmentationType);
            if (d.AugmentationType != 0)
                Add("Fits augmentation slots", string.Join(", ", Enumerable.Range(1, 32)
                    .Where(type => (unchecked((uint)d.AugmentationType) & (1u << (type - 1))) != 0)));
            if (d.Extended is { } extra)
            {
                string[] sizes = ["Tiny", "Small", "Medium", "Large", "Giant", "Gigantic"];
                Add("Weight", (extra.WeightTenths / 10m).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                Add("Size", extra.Size >= 0 && extra.Size < sizes.Length ? sizes[extra.Size] : $"Code {extra.Size}");
                Add("Tribute", extra.Tribute);
                Add("Heroic strength", extra.HeroicStrength); Add("Heroic stamina", extra.HeroicStamina);
                Add("Heroic agility", extra.HeroicAgility); Add("Heroic dexterity", extra.HeroicDexterity);
                Add("Heroic intelligence", extra.HeroicIntelligence); Add("Heroic wisdom", extra.HeroicWisdom);
                Add("Heroic charisma", extra.HeroicCharisma); Add("Heal amount", extra.HealAmount);
                Add("Spell damage", extra.SpellDamage); Add("Clairvoyance", extra.Clairvoyance);
                Add("Lore equipped group", extra.LoreEquippedGroupName is { } group
                    ? $"{group} ({extra.LoreEquippedGroup})" : extra.LoreEquippedGroup);
            }
        }
        return fields;
    }
    private sealed record Detail(string Label, string Value);
    private void AcceptRecipes(RecipeSnapshot snapshot)
    {
        recipeSnapshot = snapshot;
        string fingerprint = CollectorFormat.Hash(snapshot with { ObservedAtUtc = default });
        if (fingerprint != recipeFingerprint) { recipeFingerprint = fingerprint; FilterRecipes(); }
    }
    private void FilterRecipes()
    {
        if (!initialized) return;
        int? previous = (RecipeList.SelectedItem as LoadedRecipe)?.RecipeId;
        string query = RecipeSearch.Text.Trim();
        var shown = (recipeSnapshot?.Recipes ?? []).Where(r => query.Length == 0 || r.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || r.RecipeId.ToString().Contains(query, StringComparison.Ordinal)).ToArray();
        RecipeList.ItemsSource = shown;
        RecipeList.SelectedItem = shown.FirstOrDefault(r => r.RecipeId == previous) ?? shown.FirstOrDefault(r => r.RecipeId == recipeSnapshot?.SelectedRecipeId) ?? shown.FirstOrDefault();
        ShowRecipe(RecipeList.SelectedItem as LoadedRecipe);
    }
    private void ShowRecipe(LoadedRecipe? recipe)
    {
        RecipeTitle.Text = recipe?.Name ?? "No loaded recipes match";
        RecipeMeta.Text = recipe is null ? "Search in EverQuest to request recipes." : $"Recipe {recipe.RecipeId} · Trivial {recipe.Trivial}\nContainer item {recipe.ContainerItemId} · Container type {recipe.ContainerType}\n" + (recipe.RecipeId == recipeSnapshot?.SelectedRecipeId ? "Selected in EverQuest" : "Not currently selected in EverQuest");
        IngredientState.Text = recipe?.DetailsLoaded == true ? "Ingredient data received by the client:" : "Summary only. Select this recipe in EverQuest to request its ingredients.";
        IngredientList.ItemsSource = recipe?.IngredientSlots.Where(i => i.ItemId > 0).ToArray();
    }
    private void Recipe_Changed(object sender, C.SelectionChangedEventArgs e) => ShowRecipe(RecipeList.SelectedItem as LoadedRecipe);
    private void RecipeFilter_Changed(object sender, W.RoutedEventArgs e) => FilterRecipes();
    private void Item_Changed(object sender, C.SelectionChangedEventArgs e) => ShowItem(ItemList.SelectedItem as CollectionRow);
    private void Filter_Changed(object sender, W.RoutedEventArgs e) => Filter();
    private void Client_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (!initialized || preservingClient) return;
        if (ClientChoice.SelectedItem is DetectedClient client) { preferredClient = client; waitingForClient = null; }
        ChangeSelectedClient();
    }
    private void ChangeSelectedClient()
    {
        SaveHint.Visibility = W.Visibility.Collapsed;
        generation++; baseline = current = null; currentFingerprint = null; rows = []; Filter();
        recipeSnapshot = null; recipeFingerprint = null; FilterRecipes();
        history = new(); inspectionCapture = null; lootCapture = null;
        merchantCapture = null; merchantRowsFingerprint = null;
        ResetDepot();
        ResetCollections(); ResetBazaar();
        ResetTarget();
        ResetGathering();
        itemError = recipeError = inspectionError = lootError = merchantError = null;
        ApplyCollectorCapabilities(ClientChoice.SelectedItem as DetectedClient);
        FilterInspections(); FilterDrops(); FilterMerchants(); UpdateSummary();
        _ = Task.WhenAll(ReadNow(), ReadTargetNow());
    }
    private async void Refresh_Click(object sender, W.RoutedEventArgs e) => await Discover();
    private async void Pause_Click(object sender, W.RoutedEventArgs e)
    {
        paused = !paused; generation++; PauseControl.Content = paused ? "Resume reading" : "Pause reading";
        gatheringReader = new();
        ShowTarget();
        UpdateSummary(); if (!paused) await Task.WhenAll(ReadNow(), ReadTargetNow());
    }
    private void Baseline_Click(object sender, W.RoutedEventArgs e)
    { if (current is not null) { baseline = current; currentFingerprint = null; Accept(current); UpdateSummary(); } }
    private void Export_Click(object sender, W.RoutedEventArgs e)
    {
        if (DataTabs.SelectedItem == CollectionDepotTab) { ExportDepot(); return; }
        object? snapshot = SelectedSnapshot();
        if (snapshot is null) return;
        string prefix = DataTabs.SelectedItem == MerchantsTab ? "merchants" : DataTabs.SelectedItem == GatheringTab ? "gathering" : DataTabs.SelectedItem == TargetTab ? "target" : DataTabs.SelectedItem == RecipesTab ? "recipes" : DataTabs.SelectedItem == InspectedTab ? "inspected-items" : DataTabs.SelectedItem == DropsTab ? "npc-drops" : "inventory";
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "JSON snapshot (*.json)|*.json", FileName = $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss}.json", OverwritePrompt = true };
        if (dialog.ShowDialog(DialogOwner) != true) return;
        try { CollectorFormat.WriteNew(dialog.FileName, snapshot); ShowSavedFile("Saved locally: " + dialog.FileName); }
        catch (Exception error) { Status("Snapshot was not saved: " + error.Message, true); }
    }
    internal static void Review(string capturePath, string imagePath, AppearanceTheme theme = AppearanceTheme.Light)
    {
        string json = File.ReadAllText(capturePath);
        using var document = JsonDocument.Parse(json);
        string? source = document.RootElement.TryGetProperty("sourceKind", out var kind) ? kind.GetString() : null;
        bool isRecipe = document.RootElement.TryGetProperty("scope", out _);
        var app = new W.Application(); var window = new ItemCollectorWindow(true); Exception? failed = null;
        ThemePalette.Apply(window.Resources, theme);
        window.ContentRendered += async (_, _) =>
        {
            try
            {
                window.ClientChoice.DisplayMemberPath = "";
                window.ClientChoice.ItemsSource = new[] { document.RootElement.TryGetProperty("characterName", out var characterName) ? characterName.GetString() : "Saved sources" }; window.ClientChoice.SelectedIndex = 0;
                if (source == "collection-depot" || document.RootElement.TryGetProperty("reportedItemCount", out _) && document.RootElement.TryGetProperty("complete", out _))
                { window.AcceptDepot(JsonSerializer.Deserialize<CollectionDepotCapture>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.CollectionDepotTab; }
                else if (source == "item-display") { window.AcceptInspection(JsonSerializer.Deserialize<InspectionCapture>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.InspectedTab; }
                else if (source == "advanced-loot") { window.AcceptLoot(JsonSerializer.Deserialize<AdvancedLootCapture>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.DropsTab; }
                else if (source == "merchant-unlimited") { window.AcceptMerchant(JsonSerializer.Deserialize<MerchantCapture>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.MerchantsTab; }
                else if (source == "selected-target") { window.AcceptTarget(JsonSerializer.Deserialize<TargetCapture>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.TargetTab; }
                else if (source == "gathering-session") { window.AcceptGatheringSnapshot(JsonSerializer.Deserialize<GatheringHistorySnapshot>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.GatheringTab; }
                else if (isRecipe) { window.AcceptRecipes(JsonSerializer.Deserialize<RecipeSnapshot>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.RecipesTab; }
                else { window.Accept(JsonSerializer.Deserialize<InventoryCapture>(json, CollectorFormat.Json)!); window.DataTabs.SelectedItem = window.InventoryTab; }
                window.UpdateSummary();
                window.PauseControl.IsEnabled = window.RefreshControl.IsEnabled = window.ClientChoice.IsEnabled = false;
                // Let the selected tab create and bind its virtualized rows before rendering the review image.
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
                window.UpdateLayout();
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.CollectorRoot.ActualWidth,
                    (int)window.CollectorRoot.ActualHeight, 96, 96, M.PixelFormats.Pbgra32);
                bitmap.Render(window.CollectorRoot); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var output = new FileStream(imagePath, FileMode.CreateNew); encoder.Save(output);
            }
            catch (Exception error) { failed = error; }
            finally { window.Close(); }
        };
        app.Run(window); if (failed is not null) throw failed;
    }
}
