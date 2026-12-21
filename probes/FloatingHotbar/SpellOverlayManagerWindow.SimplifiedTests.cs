using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private async Task TestSimplifiedEditor(Action<bool, string> check)
    {
        var original = selected!; bool originalDirty = dirty;
        var oldCapture = CaptureTarget; var oldDetected = detected;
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
            check(RecordSpellKey.Content as string == "Alt+6" && ClearSpellKey.IsEnabled,
                "The spell editor displays the existing shortcut beside Clear.");
            check(watchChoices.Select(c => (c.Section, c.Rule.SpellId)).SequenceEqual(
                new[] { ("NPC", 100), ("NPC", 300), ("Player", 200), ("Player", 400) }), "watch list groups interleaved saved rules into NPC and Player sections");
            SpellTabs.SelectedItem = AddTab; SelectChoice(Choice(200, "Player"));
            check(SpellTabs.SelectedItem == ConfigureTab && SelectedSpellName.Text == player.Name && CurrentRuleIndex == 1,
                "selecting a grouped player rule immediately shows its settings using the saved rule index");
            TestRecordSpellKey("8", System.Windows.Input.ModifierKeys.Alt);
            check(selected!.Spells[1].ClickKey == "Alt+8" && selected.Spells[2] == npc2, "editing a sorted row cannot change its neighbor's key");
            ChooseSpellKey.IsOpen = true;
            check(ChooseSpellKey.IsEnabled && ChooseSpellKey.Selection == "Alt+8", "Choose a key starts from the spell's recorded shortcut.");
            ChooseSpellKey.TestChoose("Home", shift: true);
            check(selected!.Spells[1].ClickKey == "Shift+Home" && RecordSpellKey.Content as string == "Shift+Home" && !ChooseSpellKey.IsOpen
                && selected.Spells[2] == npc2, "Choosing a key by name sets the spell's shortcut without pressing it.");
            ChooseSpellKey.IsOpen = true; ChooseSpellKey.Key.SelectedItem = "End";
            SpellAlias.Text = "Alias"; SpellAlias.Text = "";
            check(ChooseSpellKey.IsOpen && ChooseSpellKey.Selection == "Shift+End", "Editing the same spell keeps a choice in progress.");
            ChooseSpellKey.IsOpen = false; ChooseSpellKey.IsOpen = true;
            check(ChooseSpellKey.Selection == "Shift+Home", "Reopening shows the saved shortcut, not an abandoned choice.");
            SelectChoice(Choice(100));
            check(!ChooseSpellKey.IsOpen, "Selecting another spell closes Choose a key.");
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
            void Abandon() { ChooseSpellKey.IsOpen = true; ChooseSpellKey.Key.SelectedItem = "End"; }
            Abandon(); var keys = selected.Spells.Where(s => s.SpellId != 300).Select(s => s.ClickKey).ToArray();
            RemoveSpell_Click(new C.Button { Tag = Choice(300) }, new(C.Button.ClickEvent));
            check(!ChooseSpellKey.IsOpen && selected.Spells.Select(s => s.ClickKey).SequenceEqual(keys), "Removing the selected spell closes Choose a key.");
            Replace(fixture); LoadEditor();
            SelectChoice(Choice(100)); Abandon();
            PreviewPlayer.IsChecked = true;
            check(!ChooseSpellKey.IsOpen && selectedRule?.Section == "Player", "Switching the preview to Player closes Choose a key.");
            PreviewNpc.IsChecked = true; SelectChoice(Choice(100));
            var column = selected; var other = fixture with { Id = fixture.Id + "-other", Spells = [new SpellWatch(500, "Other column", ClickKey: "Alt+1")] };
            definitions.Add(other); Abandon(); OverlayList.SelectedItem = other;
            check(!ChooseSpellKey.IsOpen && selected?.Spells[0].ClickKey == "Alt+1", "Switching columns closes Choose a key.");
            OverlayList.SelectedItem = column; definitions.Remove(other);
            Replace(fixture); LoadEditor();
            var always = npc1 with { Target = SpellTargetKind.Cooldown, ShowCooldown = false };
            var ability = npc2 with { Target = SpellTargetKind.AlternateAbility };
            Replace(fixture with { Spells = [always, player, ability], ActionOrder = ["a:0", "a:1", "a:2"] }); LoadEditor(); SelectRule(0);
            check(TargetChoice.SelectedItem as string == "Always visible" && AddTargetChoice.Items[2] as string == "Always visible"
                && ShowActionCooldown.IsChecked == false, "Both section selectors use Always visible independently of cooldown display.");
            PreviewAlways.IsChecked = true;
            MovePreviewAction(ActionDocks.Items(selected!).Single(a => a.Ability == ability).Key, 0);
            check(ActionDocks.Items(selected!).Select(a => a.Ability).SequenceEqual(new[] { ability, player, always }),
                "Reordering Always visible entries preserves the player section, ability types and cooldown preferences.");
            PreviewNpc.IsChecked = true;
            Replace(fixture); LoadEditor();
            var shared = npc1 with { Target = SpellTargetKind.Either };
            Replace(selected! with { Spells = [shared, player] }); LoadEditor();
            check(watchChoices.Count(c => c.Rule == shared) == 2, "legacy NPC-or-player rules appear in both sections without duplicated storage");
            SelectChoice(Choice(100, "Player")); CasterChoice.SelectedIndex = 1;
            check(selected!.Spells[0].Caster == SpellCasterKind.Anyone && selected.Spells[1] == player,
                "editing either view of a shared rule preserves its single saved configuration");
            Replace(fixture); LoadEditor();
            SearchResults.ItemsSource = new[] { SearchChoice(100, "NPC first", 56) }; SearchResults.SelectedIndex = 0;
            AddTargetChoice.SelectedIndex = 1; AddSpell_Click(this, new());
            check(selected!.Spells.Count(s => s.SpellId == 100) == 2 && selected.Spells.Last().Target == SpellTargetKind.Player,
                "the same spell can be independently configured in both target sections");

            var (_, capture) = SpellOverlayTests.Fixture();
            capture = capture with { CharacterName = selected.Character, Buffs = capture.Buffs! with { CharacterName = selected.Character, Effects = [
                new(0, 100, "Shared slow", "Someoneelse", 50000, 56), new(1, 100, "Shared slow", selected.Character, 40000, 56),
                new(2, 101, "Other spell", "Someoneelse", 30000, 56), new(3, 102, "Unknown spell", null, 30000, 56),
                new(4, 103, "Unnamed caster", " ", 30000, 56), new(5, 104, "My spell", selected.Character.ToUpperInvariant(), 20000, 56)] } };
            SpellSearch.Text = ""; FilterMine.IsChecked = true; AcceptPickerCapture(capture);
            check(Results().SequenceEqual(new[] { 100, 104 }), "Mine includes only this character and filters before spell deduplication");
            FilterOthers.IsChecked = true;
            check(Results().SequenceEqual(new[] { 100, 101 }), "Others excludes my casts and unidentified casters");
            FilterAll.IsChecked = true;
            check(Results().SequenceEqual(new[] { 100, 101, 102, 103, 104 }), "All includes unknown casters without duplicate spell IDs");
            SpellSearch.Text = "slow"; check(Results().SequenceEqual(new[] { 100 }) && resultsFromTarget, "typing filters the captured target list without changing source");
            SpellSearch.Text = "102"; check(Results().SequenceEqual(new[] { 102 }), "target results also filter by exact spell ID");
            SpellSearch.Text = ""; FilterMine.IsChecked = true;
            var ownerBefore = selected;
            CharacterChoice.ItemsSource = new[] { selected.Character, "Different" }; CharacterChoice.SelectedItem = "Different";
            check(pickerCapture is null && Results().Length == 0, "changing the configured character clears another character's target results");
            Replace(ownerBefore); LoadEditor();
            detected = [new(123, 1, 1, 0, new(selected!.Character, 10, 130))];
            var release = new TaskCompletionSource<TargetCapture>(TaskCreationOptions.RunContinuationsAsynchronously);
            CaptureTarget = (_, _) => release.Task.GetAwaiter().GetResult();
            var pending = ReadTargetForPicker();
            SpellSourceChoice.SelectedIndex = 0;
            release.SetResult(capture); await pending;
            check(!resultsFromTarget && pickerCapture is null, "late target reads cannot replace catalog results after changing source");
            resultsFromTarget = true; CaptureTarget = (_, _) => throw new IOException("Fixture read failure");
            await ReadTargetForPicker();
            check(pickerCapture is null && Results().Length == 0 && SearchHint.Text.Contains("Fixture read failure"),
                "failed target reads clear stale choices and show the failure");
            var playerTarget = capture.Target! with { RawType = 0, Type = "Player" };
            var playerCapture = capture with { Target = playerTarget, Buffs = capture.Buffs! with { Target = playerTarget } };
            AcceptPickerCapture(playerCapture);
            check(AddTargetChoice.SelectedIndex == 1, "reading a player target defaults new additions to the Player section");
            var state = SpellOverlayRules.Evaluate(fixture, playerCapture);
            check(state.Rows.Select(r => r.DisplayPriority).SequenceEqual(new int?[] {1, 2})
                && state.Rows.Select(r => r.Priority).SequenceEqual(new[] {2, 4}), "overlay display numbers are section-specific while click lookup retains saved indices");
            ShowAdd_Click(this, new()); double oldHeight = Height, oldWidth = Width;
            Height = MinHeight; Width = MinWidth;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); UpdateLayout();
            check(SearchResults.IsVisible && SearchResults.ActualHeight >= 100 && (AddScroll.ScrollableHeight > 0
                || SpellPicker.ActualHeight <= AddScroll.ViewportHeight + 1), "The small-window picker fits or scrolls and retains a usable results list.");
            SelectRule(1, "Player"); ShowConfigure();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle); UpdateLayout();
            check(RecordSpellKey.IsVisible && ClearSpellKey.IsVisible && SelectedSpellName.IsVisible && ConfigureScroll.VerticalOffset == 0,
                "selected spell name and key settings stay immediately visible at minimum window size");
            Height = oldHeight; Width = oldWidth;
            editorAbilities = new([new(486, "Sample AA", 0, "Ctrl+A", "Hotbar 2", 60)]);
            SpellSearch.Text = "";
            SpellSourceChoice.SelectedIndex = 3;
            AddSpell_Click(this, new());
            check(selected!.Spells.Last() is { Target: SpellTargetKind.AlternateAbility, AutoKey: true, ClickKey: null }
                && AutoSpellKey.IsChecked == true && !TargetChoice.IsEnabled && AbilityHint.Text.Contains("Ctrl + A")
                && ShowMissing.Visibility == W.Visibility.Collapsed && !AddAlternativeButton.IsEnabled,
                "Live AA picker creates an always-visible cooldown with a detected shortcut and no target settings.");
            SetSpellKey(selectedRule!, "Alt+6");
            check(selected.Spells.Last() is { AutoKey: false, ClickKey: "Alt+6" }, "A manual recording overrides automatic detection.");
            AutoSpellKey.IsChecked = true; AutoSpellKey_Click(this, new());
            check(selected.Spells.Last() is { AutoKey: true, ClickKey: null }, "Automatic detection clears the manual override.");
            ClearSpellKey_Click(this, new());
            check(!selected.Spells.Last().HasAction, "Clear leaves a display-only AA timer.");
            editorAbilities = new([]);
        }
        finally
        {
            CaptureTarget = oldCapture; detected = oldDetected; resultsFromTarget = false; pickerCapture = null;
            changingSource = true; SpellSourceChoice.SelectedIndex = 0; changingSource = false;
            FilterMine.IsChecked = true; AddTargetChoice.SelectedIndex = 0;
            Replace(original); LoadEditor(); dirty = originalDirty;
        }
    }
}
