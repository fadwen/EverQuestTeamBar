using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private async Task TestSimplifiedEditor(Action<bool, string> check)
    {
        var original = selected!; bool originalDirty = dirty;
        var oldAbilities = editorAbilities;
        var npc1 = new SpellWatch(100, "NPC first", ClickKey: "Alt+6", Alternatives: [new(900, "Alternative")]);
        var player = new SpellWatch(200, "Player first", SpellTargetKind.Player, ClickKey: "Alt+7");
        var npc2 = new SpellWatch(300, "NPC second", ClickKey: "Ctrl+H");
        var player2 = new SpellWatch(400, "Player second", SpellTargetKind.Player);
        var fixture = original with { Spells = [npc1, player, npc2, player2] };
        SpellWatchChoice Choice(int id, string section = "NPC") => watchChoices.Single(c => c.Rule.SpellId == id && c.Section == section);
        int[] Results() => SearchResults.Items.OfType<SpellSearchChoice>().Select(c => c.Id).Order().ToArray();
        try
        {
            Replace(fixture); LoadEditor();
            SelectRule(0); UpdateLayout();
            check(AbilityPanel.RecordSpellKey.Content as string == "Alt+6" && AbilityPanel.ManualSpellKey.IsChecked == true,
                "The spell editor displays the existing manual shortcut.");
            check(watchChoices.Select(c => (c.Section, c.Rule.SpellId)).SequenceEqual(
                new[] { ("NPC", 100), ("NPC", 300), ("Player", 200), ("Player", 400) }), "watch list groups interleaved saved rules into NPC and Player sections");
            ShowAbilityPicker(); SelectChoice(Choice(200, "Player"));
            check(SpellTabs.SelectedItem == ConfigureTab && AbilityPanel.SelectedSpellName.Text == player.Name && CurrentRuleIndex == 1,
                "selecting a grouped player rule immediately shows its settings using the saved rule index");
            TestRecordSpellKey("8", System.Windows.Input.ModifierKeys.Alt);
            check(selected!.Spells[1].ClickKey == "Alt+8" && selected.Spells[2] == npc2, "editing a sorted row cannot change its neighbor's key");
            AbilityPanel.ChooseSpellKey.IsOpen = true;
            check(AbilityPanel.ChooseSpellKey.IsEnabled && AbilityPanel.ChooseSpellKey.Selection == "Alt+8", "Choose a key starts from the spell's recorded shortcut.");
            AbilityPanel.ChooseSpellKey.TestChoose("Home", shift: true);
            check(selected!.Spells[1].ClickKey == "Shift+Home" && AbilityPanel.RecordSpellKey.Content as string == "Shift+Home" && !AbilityPanel.ChooseSpellKey.IsOpen
                && selected.Spells[2] == npc2, "Choosing a key by name sets the spell's shortcut without pressing it.");
            AbilityPanel.ChooseSpellKey.IsOpen = true; AbilityPanel.ChooseSpellKey.Key.SelectedItem = "End";
            AbilityPanel.SpellAlias.Text = "Alias"; AbilityPanel.SpellAlias.Text = "";
            check(AbilityPanel.ChooseSpellKey.IsOpen && AbilityPanel.ChooseSpellKey.Selection == "Shift+End", "Editing the same spell keeps a choice in progress.");
            AbilityPanel.ChooseSpellKey.IsOpen = false; AbilityPanel.ChooseSpellKey.IsOpen = true;
            check(AbilityPanel.ChooseSpellKey.Selection == "Shift+Home", "Reopening shows the saved shortcut, not an abandoned choice.");
            SelectChoice(Choice(100));
            check(!AbilityPanel.ChooseSpellKey.IsOpen, "Selecting another spell closes Choose a key.");
            SelectChoice(Choice(200, "Player"));
            var before = selected.Spells.ToArray();
            PreviewNpc.IsChecked = true;
            MovePreviewAction(ActionDocks.Items(selected).Single(a => a.Ability == npc2).Key, 0);
            check(ActionDocks.Items(selected).Select(a => a.Ability!.SpellId).SequenceEqual(new[] { 300, 200, 100, 400 })
                && selected.Spells.SequenceEqual(before), "section reorder preserves player positions, keys and alternatives");
            var ordered = selected;
            MovePreviewAction(ActionDocks.Items(selected).Single(a => a.Ability!.SpellId == 200).Key, 0);
            check(ReferenceEquals(ordered, selected), "cross-section drops cannot silently change target type");
            var stale = Choice(100); Replace(selected with { Spells = selected.Spells.Select(s => s.SpellId == 100 ? s with { ClickKey = "9" } : s).ToArray() }); RefreshRules();
            check(!CurrentChoice(stale), "a stale selection cannot edit a rule after it changed");
            SelectRule(2);
            RemoveSpell_Click(new C.Button { Tag = Choice(200, "Player") }, new(C.Button.ClickEvent));
            check(selected.Spells.Select(s => s.SpellId).SequenceEqual(new[] { 100, 300, 400 }) && CurrentRuleIndex == 1,
                "removing an unselected action keeps the selected rule");
            void Abandon() { AbilityPanel.ChooseSpellKey.IsOpen = true; AbilityPanel.ChooseSpellKey.Key.SelectedItem = "End"; }
            Abandon(); var keys = selected.Spells.Where(s => s.SpellId != 300).Select(s => s.ClickKey).ToArray();
            RemoveSpell_Click(new C.Button { Tag = Choice(300) }, new(C.Button.ClickEvent));
            check(!AbilityPanel.ChooseSpellKey.IsOpen && selected.Spells.Select(s => s.ClickKey).SequenceEqual(keys), "Removing the selected spell closes Choose a key.");
            Replace(fixture); LoadEditor();
            SelectChoice(Choice(100)); Abandon();
            PreviewPlayer.IsChecked = true;
            check(!AbilityPanel.ChooseSpellKey.IsOpen && selectedRule?.Section == "Player", "Switching the preview to Player closes Choose a key.");
            PreviewNpc.IsChecked = true; SelectChoice(Choice(100));
            var column = selected; var other = fixture with { Id = fixture.Id + "-other", Spells = [new SpellWatch(500, "Other column", ClickKey: "Alt+1")] };
            definitions.Add(other); Abandon(); OverlayList.SelectedItem = other;
            check(!AbilityPanel.ChooseSpellKey.IsOpen && selected?.Spells[0].ClickKey == "Alt+1", "Switching columns closes Choose a key.");
            OverlayList.SelectedItem = column; definitions.Remove(other);
            Replace(fixture); LoadEditor();
            var always = npc1 with { Target = SpellTargetKind.Cooldown, ShowCooldown = false };
            var ability = npc2 with { Target = SpellTargetKind.AlternateAbility };
            Replace(fixture with { Spells = [always, player, ability], ActionOrder = ["a:0", "a:1", "a:2"] }); LoadEditor(); SelectRule(0);
            check(AbilityPanel.TargetChoice.SelectedItem as string == "Always visible" && AddTargetChoice.Items[2] as string == "Always visible"
                && AbilityPanel.ShowActionCooldown.IsChecked == false, "Both section selectors use Always visible independently of cooldown display.");
            PreviewAlways.IsChecked = true;
            MovePreviewAction(ActionDocks.Items(selected!).Single(a => a.Ability == ability).Key, 0);
            check(ActionDocks.Items(selected!).Select(a => a.Ability).SequenceEqual(new[] { ability, player, always }),
                "Reordering Always visible entries preserves the player section, ability types and cooldown preferences.");
            PreviewNpc.IsChecked = true;
            Replace(fixture); LoadEditor();
            var shared = npc1 with { Target = SpellTargetKind.Either };
            Replace(selected! with { Spells = [shared, player] }); LoadEditor();
            check(watchChoices.Count(c => c.Rule == shared) == 2, "legacy NPC-or-player rules appear in both sections without duplicated storage");
            SelectChoice(Choice(100, "Player")); AbilityPanel.CasterChoice.SelectedIndex = 1;
            check(selected!.Spells[0].Caster == SpellCasterKind.Anyone && selected.Spells[1] == player,
                "editing either view of a shared rule preserves its single saved configuration");
            Replace(fixture); LoadEditor();
            SearchResults.ItemsSource = new[] { SearchChoice(100, "NPC first", 56) }; SearchResults.SelectedIndex = 0;
            AddTargetChoice.SelectedIndex = 1; AddSpell_Click(this, new());
            check(selected!.Spells.Count(s => s.SpellId == 100) == 2 && selected.Spells.Last().Target == SpellTargetKind.Player,
                "the same spell can be independently configured in both target sections");

            editorAbilities = new([new(100, "Shared slow", 1, "Alt+1", "Gem 1", 10),
                new(101, "Another spell", 2, "Alt+2", "Gem 2", 20)]);
            ShowAbilityPicker();
            SpellSearch.Text = "slow";
            check(Results().SequenceEqual(new[] { 100 }), "Name search filters memorized spells.");
            SpellSearch.Text = "101";
            check(Results().SequenceEqual(new[] { 101 }), "ID search filters memorized spells.");
            SpellSearch.Clear();
            check(Results().Length == 2, "Clearing search shows all memorized spells.");
            var ownerBefore = selected;
            CharacterChoice.ItemsSource = new[] { selected.Character, "Different" }; CharacterChoice.SelectedItem = "Different";
            check(Results().Length == 0 && !AddAbilityButton.IsEnabled, "Changing the character clears the previous character's live choices.");
            Replace(ownerBefore); LoadEditor();
            var (_, capture) = SpellOverlayTests.Fixture();
            var playerTarget = capture.Target! with { RawType = 0, Type = "Player" };
            var playerCapture = capture with { CharacterName = fixture.Character, Target = playerTarget,
                Buffs = capture.Buffs! with { CharacterName = fixture.Character, Target = playerTarget, Effects = [] } };
            var state = SpellOverlayRules.Evaluate(fixture, playerCapture);
            check(state.Rows.Select(r => r.DisplayPriority).SequenceEqual(new int?[] {1, 2})
                && state.Rows.Select(r => r.Priority).SequenceEqual(new[] {2, 4}), "overlay display numbers are section-specific while click lookup retains saved indices");
            ShowAbilityPicker(); double oldHeight = Height, oldWidth = Width;
            Height = MinHeight; Width = MinWidth;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); UpdateLayout();
            check(SearchResults.IsVisible && SearchResults.ActualHeight >= 100 && (AddScroll.ScrollableHeight > 0
                || SpellPicker.ActualHeight <= AddScroll.ViewportHeight + 1), "The small-window picker fits or scrolls and retains a usable results list.");
            SelectRule(1, "Player"); ShowConfigure();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); UpdateLayout();
            check(AbilityPanel.RecordSpellKey.IsVisible && AbilityPanel.NoSpellKey.IsVisible && AbilityPanel.SelectedSpellName.IsVisible && AbilityPanel.ConfigureScroll.VerticalOffset == 0,
                "selected spell name and key settings stay immediately visible at minimum window size");
            Height = oldHeight; Width = oldWidth;
            editorAbilities = new([new(486, "Sample AA", 0, "Ctrl+A", "Hotbar 2", 60)]);
            SpellSearch.Text = "";
            SpellSourceChoice.SelectedIndex = AaSource;
            AddSpell_Click(this, new());
            check(selected!.Spells.Last() is { Target: SpellTargetKind.AlternateAbility, AutoKey: true, ClickKey: null }
                && AbilityPanel.AutoSpellKey.IsChecked == true && !AbilityPanel.TargetChoice.IsEnabled && AbilityPanel.DetectedKey.Text == "Ctrl + A"
                && AbilityPanel.ActiveOnly.Visibility == W.Visibility.Collapsed && !AddAlternativeButton.IsEnabled,
                "Live AA picker creates an always-visible cooldown with a detected shortcut and no target settings.");
            AbilityPanel.SetSpellKey("Alt+6");
            check(selected.Spells.Last() is { AutoKey: false, ClickKey: "Alt+6" }, "A manual recording overrides automatic detection.");
            AbilityPanel.AutoSpellKey.IsChecked = true;
            AbilityPanel.AutoSpellKey.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            check(selected.Spells.Last() is { AutoKey: true, ClickKey: null }, "Automatic detection clears the manual override.");
            AbilityPanel.NoSpellKey_Click(this, new());
            check(!selected.Spells.Last().HasAction, "Do nothing leaves a display-only AA timer.");
            editorAbilities = new([
                new(486, "Sample AA", 0, "Ctrl+A", "Hotbar 2", 60),
                new(486, "Sample item", -1, "Ctrl+I", "Hotbar 3", 25) { Icon = 500 },
                new(486, "Sample gem", 1, "Alt+1", "Gem 1", 0)]);
            SelectRule(0);
            SpellSourceChoice.SelectedIndex = ItemSource;
            check(SearchResults.Items.Count == 1 && SearchResults.SelectedItem is SpellSearchChoice { Name: "Sample item", Icon: 500 }
                && !AddTargetChoice.IsEnabled && !AddAlternativeButton.IsEnabled && AddTargetChoice.SelectedIndex == 2,
                "Items can only be added as always-visible actions, never as alternative target spells.");
            AddSpell_Click(this, new());
            check(selected.Spells.Last() is { Target: SpellTargetKind.Item, AutoKey: true, ShowCooldown: true, ExpandTriggered: false }
                && selected.Spells.Count(s => s.SpellId == 486) == 2 && !AbilityPanel.TargetChoice.IsEnabled
                && AbilityPanel.SelectedSpellHint.Text.StartsWith("Item · ") && AbilityPanel.DetectedKey.Text == "Ctrl + I"
                && AbilityPanel.ActiveOnly.Visibility == W.Visibility.Collapsed && AbilityPanel.ShowActionCooldown.IsChecked == true,
                "An item and AA with the same ID retain their own icon, shortcut and cooldown settings.");
            var unbound = editorAbilities.Sources.Single(a => a.IsItem) with { Key = null, Binding = "No item shortcut", CanUseCommand = true };
            editorAbilities = new(editorAbilities.Sources.Select(a => a.IsItem ? unbound : a).ToArray());
            RefreshSearchResults();
            ShowAbilityHint();
            check(SearchResults.SelectedItem is SpellSearchChoice { SourceInfo: { } info } && info.Contains("/useitem") && info.Contains("Enter")
                && AbilityPanel.AbilityHint.Text.Contains("/useitem") && FindAbilities(selected, "Sample item").Single(s => s.Source == ItemSource).Detail.Contains("/useitem"),
                "The item list, quick search and automatic action settings identify the EQ command used without a binding.");
            NewDisplayOnly.IsChecked = true;
            DisplayOnly_Click(this, new());
            check(SearchResults.SelectedItem is SpellSearchChoice { SourceInfo: { } only } && !only.Contains("/useitem"),
                "Choosing display only immediately removes the command from the new action.");
            ResetTrackingChoice();
            AbilityPanel.SetSpellKey("Alt+5");
            AbilityPanel.ShowActionCooldown.IsChecked = false;
            AbilityPanel.ShowActionCooldown_Click(this, new());
            check(!AbilityPanel.AbilityHint.Text.Contains("/useitem") && selected.Spells.Last() is { Target: SpellTargetKind.Item, AutoKey: false, ClickKey: "Alt+5", ShowCooldown: false }
                && selected.Spells[^2] is { Target: SpellTargetKind.AlternateAbility, HasAction: false, ShowCooldown: true },
                "Recording an item shortcut and hiding its timer preserve the AA and item identities.");
            AbilityPanel.NoSpellKey_Click(this, new());
            AddSpell_Click(this, new());
            check(selected.Spells.Count(s => s.SpellId == 486) == 2 && selectedRule?.Rule is { Target: SpellTargetKind.Item, HasAction: false },
                "Adding the same item selects its existing display-only placement.");
            SpellSourceChoice.SelectedIndex = GemSource;
            check(SearchResults.Items.Count == 1 && SearchResults.SelectedItem is SpellSearchChoice { Name: "Sample gem" },
                "Items and AAs never appear as memorized spells.");
            editorAbilities = new([]);
        }
        finally
        {
            ShowConfigure();
            editorAbilities = oldAbilities;
            SpellSourceChoice.SelectedIndex = GemSource;
            AddTargetChoice.SelectedIndex = 0;
            Replace(original); LoadEditor(); dirty = originalDirty;
        }
    }
}
