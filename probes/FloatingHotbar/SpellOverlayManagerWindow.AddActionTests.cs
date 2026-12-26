using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static void TestActionPicker(Action<bool,string> check, string output)
    {
        string path = output + ".reuse.json";
        var venom = new SpellWatch(140, "Venom", IconId:56, ClickKey:"Alt+2")
            { ActionId="venom", View=OverlayButtonView.Compact, ShowCompactName=false };
        var slow = new SpellWatch(141, "Slow", IconId:104, ClickKey:"Alt+1") { ActionId="slow" };
        var shield = new SpellWatch(142, "Harmshield", SpellTargetKind.Cooldown, IconId:46, ClickKey:"Alt+3") { ActionId="shield" };
        var first = new SpellOverlayDefinition("first", "Shaman", "Runa", [venom], PersonaClass:"Shaman");
        var second = new SpellOverlayDefinition("second", "Enchanter", "Alder", [slow], PersonaClass:"Enchanter") { ActionOrder=["a:slow"] };
        var third = new SpellOverlayDefinition("third", "Shadowknight", "Fellwort", [shield], PersonaClass:"Shadowknight");
        var lib = new SpellOverlayLibrary(3, [first,second,third]) { ActionButtons=[venom,slow,shield],
            Containers=[new("party","Party",["first","second","third"])] };
        var bytes = SpellOverlayStore.Save(path, lib, null);
        var m = ColumnTestManager(path);
        try
        {
            void Add() => Click("Add action for " + m.selected!.CharacterPersona, m.ActionRows);
            C.Button Find(string name, W.DependencyObject? host = null)
            {
                m.UpdateLayout();
                return OverlayTestControls(host ?? m.AddContent).OfType<C.Button>().Single(b => W.Automation.AutomationProperties.GetName(b) == name);
            }
            void Click(string name, W.DependencyObject? host = null)
            {
                var button = Find(name, host);
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));
                m.UpdateLayout();
            }
            void Capture(string name) => GroupEditorTests.Screenshot((W.FrameworkElement)m.Content, output + "." + name + ".png");
            void CheckSelectedAction(string name)
            {
                m.UpdateLayout();
                check(m.ConfigureTab.IsSelected && m.AbilityPanel.SelectedSpellName.Text == name && m.AbilityPanel.SelectedSpellSettings.IsVisible &&
                    !m.ConfigureTab.IsVisible && !m.AddTab.IsVisible && !m.DockTab.IsVisible &&
                    m.DockLink.ActionTarget?.Tag is DockAction { Ability: { } ability } && ability.Name == name &&
                    m.DockLink.ActionRoute.Length >= 2,
                    $"Adding {name} links its preview button directly to its settings without navigation tabs.");
            }
            m.savedDockButtons = SpellDockTests.Buttons();
            m.Width=1260; m.Height=810;
            m.Show();
            m.SelectPreviewColumn(second.Id, ColumnView.Actions);
            m.SetCatalog(new(new Dictionary<int,string> { [147]="Venom cloud" }, "test", null));
            m.UpdateLayout();
            check(!OverlayTestControls(m.PreviewHeader).OfType<C.Button>().Any() &&
                lib.Overlays.All(b => Find("Add action for " + b.CharacterPersona, m.ActionRows).IsVisible),
                "Each populated column has its own add action button and the preview header has none.");
            m.PreviewPlayer.IsChecked = true;
            Click("Add action for " + first.CharacterPersona, m.ActionRows);
            check(m.addColumnId == first.Id && m.selected?.Id == first.Id && m.previewTiles.Count == 0,
                "A filtered column can add actions to itself even when another column was selected.");
            Click("Cancel");
            m.PreviewNpc.IsChecked = true;
            m.SelectPreviewColumn(second.Id, ColumnView.Actions);
            Add();
            check(Find("Create new").IsVisible && Find("Use existing").IsVisible &&
                Find(GroupCommand.Follow.ButtonLabel).IsVisible && Find(GroupCommand.Assist.ButtonLabel).IsVisible &&
                !m.addPicker!.Search.IsVisible && !Find("Key sequence").IsVisible,
                "Adding starts with two choices and the two sender-based commands, without a preselected type.");
            Capture("add-action");
            var examples = OverlayTestControls(m.AddContent).OfType<C.Expander>().Single(x => x.Header as string == "How EQ hotkeys work");
            examples.IsExpanded = true;
            m.UpdateLayout();
            check(OverlayTestControls(examples).OfType<C.Image>().Count(x => x.Source != null) == 2,
                "The Follow and multi-line Assist example socials are available offline.");
            examples.IsExpanded = false;
            Click("Create new");
            check(Find("Key sequence").IsVisible && Find("Display-only tracking").IsVisible &&
                OverlayTestControls(m.AddContent).OfType<C.TextBlock>().Any(t => t.Text.Contains("manually")),
                "The offline picker keeps manual creation and explains unavailable live sources.");
            Capture("create-action");
            Click("Cancel");
            check(m.addPicker == null && m.Editor.IsEnabled && File.ReadAllBytes(path).SequenceEqual(bytes),
                "Canceling the picker leaves the library and its placement unchanged.");
            m.editorAbilities = new([new(486,"Venom strike",0,"Ctrl+A","Hotbar 2",60),
                new(234,"Frost cloud",1,"Alt+1","Gem 1",10)]);
            Add(); Click("Create new"); Click("Spell, AA or item");
            check(m.AddTab.IsSelected && m.AddTab.IsVisible && !m.ConfigureTab.IsVisible && !m.DockTab.IsVisible &&
                !m.AddAlternativeButton.IsVisible && !m.PreviewSelection.IsVisible && m.FindName("ReadTargetButton") == null &&
                m.SpellSourceChoice.Items.Cast<string>().SequenceEqual(new[] { "Memorized spells", "Alternate abilities", "Items" }) &&
                m.SpellSourceChoice.SelectedIndex == GemSource && m.SearchResults.SelectedItem is SpellSearchChoice { Id:234 } &&
                m.NewDisplayOnly.IsChecked == false && m.AddAbilityButton.IsEnabled,
                "New abilities show only the three live sources and start with the character's memorized spells.");
            Capture("create-ability");
            m.CancelAbility_Click(m, new());
            m.UpdateLayout();
            check(!m.AddTab.IsSelected && !m.DockTab.IsVisible && !m.AddTab.IsVisible &&
                File.ReadAllBytes(path).SequenceEqual(bytes), "Cancel exits creation without changing the prior action or placement.");
            Add();
            Click("Create new");
            m.addPicker!.Search.Text="Venom";
            check(Find("Venom strike").IsVisible && !OverlayTestControls(m.AddContent).OfType<C.Button>()
                .Any(b => b.Tag is ReusableAction || W.Automation.AutomationProperties.GetName(b) == "Venom cloud"),
                "Create searches live abilities without mixing in catalog-only spells or saved actions.");
            Click("Use existing");
            m.addPicker.Search.Text="Venom";
            Click("Venom");
            Capture("reuse");
            check(Find("Add linked action").IsEnabled && Find("Make independent copy").IsEnabled,
                "A compatible saved action offers both link and copy.");
            Click("Add linked action");
            var linked = m.selected!.Spells.Last();
            check(m.addPicker == null && linked.ActionId == "venom" && m.CurrentRuleIndex == 1 && Find("Make independent here",m.AbilityPanel.SpellUsage).IsVisible,
                "Linking selects the shared action and offers local separation.");
            Capture("linked");
            Click("Make independent here",m.AbilityPanel.SpellUsage);
            var local = m.selected.Spells.Last();
            check(local.ActionId != null && local with {ActionId="venom"} == linked && local.ActionId != "venom" &&
                m.selected.ActionOrder!.SequenceEqual(new[]{"a:slow","a:"+local.ActionId}) &&
                m.definitions.Single(b=>b.Id=="first").Spells.Single().ActionId=="venom",
                "Making a spell independent keeps its order and presentation, leaving its source intact.");
            m.SelectPreviewColumn(third.Id, ColumnView.Actions);
            Add(); Click("Use existing"); Click("Venom"); Click("Make independent copy");
            var copy = m.selected!.Spells.Last();
            check(copy.ActionId != null && copy.ActionId != "venom" && copy.ActionId != local.ActionId &&
                copy.ClickKey == venom.ClickKey && copy.SpellId == venom.SpellId,
                "An independent copy starts with the saved shortcut and a new identity.");
            Add(); Click("Use existing"); Click("Venom");
            check(!Find("Add linked action").IsEnabled && !Find("Make independent copy").IsEnabled,
                "A second placement of the same spell in the same section explains the conflict before saving.");
            Click("Create new");
            check(Find("Key sequence").IsVisible, "Create new returns to action types after searching.");
            Click("Use existing");
            m.addPicker!.Search.Text = "Quick";
            m.TestSavedButtonDialog(() => Click("Quick heal"), "Cancel", dialog =>
                GroupEditorTests.Screenshot(dialog.PanelRoot, output + ".configure-saved.png"));
            check(m.addPicker?.Search.Text == "Quick" && File.ReadAllBytes(path).SequenceEqual(bytes),
                "Cancel returns to the filtered list without placing the saved button.");
            m.TestSavedButtonDialog(() => Click("Quick heal"), expectFailure: true);
            check(m.addPicker != null &&
                m.selected.DockGroups is not { Length: > 0 } && File.ReadAllBytes(path).SequenceEqual(bytes),
                "A denied save keeps the error and picker visible without adding a phantom placement.");
            Click("Cancel");
            m.editorAbilities = new([new(486,"Venom strike",0,"Ctrl+A","Hotbar 2",60)]);
            Add(); Click("Create new"); Click("Display-only tracking");
            m.SpellSourceChoice.SelectedIndex = AaSource;
            m.AddSpell_Click(m, new());
            CheckSelectedAction("Venom strike");
            void PressMode(C.Primitives.ButtonBase control)
            {
                control.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, control));
                m.UpdateLayout();
            }
            check(m.AbilityPanel.NoSpellKey.IsChecked == true && !m.AbilityPanel.ShortcutSettings.IsVisible && !m.AbilityPanel.RuleEditor.IsVisible,
                "A display-only AA hides shortcuts, repeat and unsupported target choices.");
            PressMode(m.AbilityPanel.SendSpellKey);
            check(m.AbilityPanel.AutoSpellKey.IsChecked == true && m.AbilityPanel.AutomaticDetails.IsVisible && !m.AbilityPanel.ManualDetails.IsVisible &&
                m.AbilityPanel.DetectedKey.Text == "Ctrl + A" && m.AbilityPanel.AllowSpellRepeat.IsChecked == false && !m.AbilityPanel.SpellRepeatPanel.IsVisible,
                "Enabling input shows the detected hotkey and new actions start without repeat.");
            PressMode(m.AbilityPanel.ManualSpellKey);
            m.RefreshRules(m.CurrentRuleIndex);
            m.UpdateLayout();
            check(m.AbilityPanel.ManualDetails.IsVisible && !m.AbilityPanel.AutomaticDetails.IsVisible &&
                m.selectedRule!.Rule is { HasAction: false, ManualKeyPending: true },
                "Choosing manual suspends automatic input while a key is pending, even on refresh.");
            m.AbilityPanel.ChooseSpellKey.IsOpen = true;
            m.AbilityPanel.ChooseSpellKey.TestChoose("Home", shift: true);
            check(m.selectedRule!.Rule is { ClickKey: "Shift+Home", ManualKeyPending: false },
                "A chosen key completes the manual setup.");
            m.AbilityPanel.AllowSpellRepeat.IsChecked = true;
            PressMode(m.AbilityPanel.AllowSpellRepeat);
            check(m.AbilityPanel.SpellRepeatPanel.IsVisible, "Opting in reveals the repeat interval.");
            m.AbilityPanel.SpellRepeatMaximum.Text = "7";
            m.AbilityPanel.AllowSpellRepeat.IsChecked = false;
            PressMode(m.AbilityPanel.AllowSpellRepeat);
            check(!m.AbilityPanel.SpellRepeatPanel.IsVisible && m.selectedRule!.Rule is { AllowRepeat: false, RepeatInterval.MaximumMilliseconds: 7000 },
                "Opting out hides the range without discarding its saved value.");
            PressMode(m.AbilityPanel.NoSpellKey);
            check(m.selectedRule!.Rule is { HasAction: false, PausedManualKey: "Shift+Home" }, "Do nothing parks the shortcut without enabling it.");
            PressMode(m.AbilityPanel.SendSpellKey);
            check(m.AbilityPanel.ManualDetails.IsVisible && m.selectedRule!.Rule is { ClickKey: "Shift+Home", PausedManualKey: null },
                "Resuming a passive manual button restores the recorded key.");
            PressMode(m.AbilityPanel.NoSpellKey);
            check(m.ConfigureTab.IsSelected &&
                m.selected.Spells.Last() is {SpellId:486, Target:SpellTargetKind.AlternateAbility, HasAction:false},
                "Display-only tracking stays keyless even after choosing a live AA with a binding.");
            m.editorAbilities = new([
                new(486, "Venom strike", 0, "Ctrl+A", "Hotbar 2", 60),
                new(486, "Venom ring", -1, "Ctrl+R", "Hotbar 3", 20) { Icon = 500 },
                new(486, "Venom gem", 1, "Alt+1", "Gem 1", 10)]);
            Add();
            Click("Create new");
            m.addPicker!.Search.Text = "Venom";
            check(Find("Venom ring").IsVisible && m.FindAbilities(m.selected!, "Venom").Where(s => s.Id == 486)
                    .Select(s => s.Source).Order().SequenceEqual(new[] { GemSource, AaSource, ItemSource }),
                "A gem, an AA and an item sharing an ID can each be found by name.");
            Click("Venom ring");
            check(m.SpellSourceChoice.SelectedIndex == ItemSource && m.SearchResults.SelectedItem is SpellSearchChoice { Name: "Venom ring" },
                "Choosing an item from Add action opens the item source and selects the correct result.");
            m.NewDisplayOnly.IsChecked = true;
            m.AddSpell_Click(m, new());
            CheckSelectedAction("Venom ring");
            check(m.selected.Spells.Last() is { SpellId: 486, Target: SpellTargetKind.Item, HasAction: false, ShowCooldown: true },
                "An item can be tracked without a shortcut.");
            LocalSpellRecord[] records = [
                new(1588, "Turgur's Insects", 65, 5, 200, 1110138, 1, true, [new(2,11,85,0,102,25)]),
                new(13144, "Turgur's Swarm I", 0, 5, 200, 13144, 1, true, [new(1,470,100,1110138,100,1)]),
                new(16124, "Languid Bite Bleed I", 5, 5, 200, 30903, 1, true, []),
                new(70952, "Languid Bite Bleed XXVIII", 8, 5, 200, 30903, 28, true, [])];
            m.SelectPreviewColumn(first.Id, ColumnView.Actions);
            m.SetCatalog(new(records.ToDictionary(s => s.Id, s => s.Name), "slow-test", null, records.ToDictionary(s => s.Id)));
            m.editorAbilities = new([new(1588,"Turgur's Insects",1,"Alt+1","Gem 1",0),
                new(747,"Turgur's Swarm",0,"Alt+S","Hotbar 3",0)]);
            m.PreviewNpc.IsChecked = true;
            Add(); Click("Create new"); Click("Spell, AA or item");
            check(!m.NewSlowTimerPanel.IsVisible, "A direct slow has no extra duration choice without the passive AA.");
            m.editorAbilities = m.editorAbilities with { HasLanguidBite = true };
            m.RefreshSearchResults();
            m.UpdateLayout();
            check(m.NewSlowTimerPanel.IsVisible && m.NewSlowTimerChoice.Items.Count == 2 &&
                m.NewSlowTimerChoice.SelectedItem is TimerOption { Label: "Slow duration" },
                "An owned Languid Bite offers a direct slow or its triggered bleed on the NPC.");
            m.NewSlowTimerChoice.SelectedIndex = 1;
            m.RefreshSearchResults();
            m.AddSpell_Click(m, new());
            CheckSelectedAction("Turgur's Insects");
            Capture("action-settings");
            check(m.selected!.Spells.Last() is { SpellId: 1588, AutoKey: true, TrackSlow: SlowTracking.LanguidBite }
                && m.AbilityPanel.SlowTimerChoice.SelectedItem is TimerOption { Value: SlowTracking.LanguidBite },
                "The chosen bleed survives refreshing, adding and opening settings for the memorized slow.");
            m.AbilityPanel.SlowTimerChoice.SelectedIndex = 0;
            check(m.selected.Spells.Last() is { SpellId: 1588, AutoKey: true, TrackSlow: null },
                "Changing back to the normal spell timer preserves the cast.");
            Add(); Click("Create new"); Click("Spell, AA or item");
            m.SpellSourceChoice.SelectedIndex = AaSource;
            check(m.NewSlowTimerChoice.SelectedItem is TimerOption { Value: SlowTracking.Slow }, "New AA slows default to the slow duration.");
            m.NewSlowTimerChoice.SelectedIndex = 2;
            m.UpdateLayout();
            Capture("slow-timer");
            m.AddSpell_Click(m, new());
            CheckSelectedAction("Turgur's Swarm");
            check(m.selected.Spells.Last() is { SpellId: 747, Target: SpellTargetKind.AlternateAbility, AutoKey:true, TrackSlow: SlowTracking.LanguidBite }
                && m.AbilityPanel.SlowTimerChoice.SelectedItem is TimerOption { Value: SlowTracking.LanguidBite },
                "The AA stays the source of the shortcut while the target bleed supplies its duration.");
            m.AbilityPanel.SlowTimerChoice.SelectedIndex = 1;
            check(m.selected.Spells.Last() is { SpellId: 747, AutoKey: true, TrackSlow: SlowTracking.Slow },
                "An existing slow AA can switch timer without replacing its shortcut.");

            m.Width = 1480;
            m.Height = 1090;
            LocalSpellRecord[] venomFamily = [
                new(74407, "Chaotic Venom VI Rk. II", 0, 5, 42, 74407, 5, true, [new(1,470,100,72142,100,0), new(2,470,100,72149,100,0)]),
                new(72142, "Blood of Torrentclaw", 6, 5, 42, 72142, 1, true, []),
                new(72149, "Nectar of Pain XIII", 4, 5, 42, 72149, 1, true, [])];
            m.SetCatalog(new(venomFamily.ToDictionary(s => s.Id, s => s.Name), "venom-test", null, venomFamily.ToDictionary(s => s.Id)));
            var chaotic = new SpellWatch(74407, "Chaotic Venom VI Rk. II", IconId: 42, ExpandTriggered: false)
                { View = OverlayButtonView.Compact, Alias = "Venom", AutoKey = true };
            m.editorAbilities = new([new(chaotic.SpellId, chaotic.Name, 6, "Alt+6", "Gem 6", 0)]);
            m.Replace(m.selected! with { Spells = [chaotic], ActionOrder = null });
            m.RefreshRules(0);
            m.SelectRule(0);
            m.UpdateLayout();
            check(m.AbilityPanel.TrackedParts.Children.Count == 2 && m.AbilityPanel.DetectedKey.Text == "Alt + 6" && m.AbilityPanel.AllowSpellRepeat.IsChecked == true,
                "Legacy Chaotic Venom discovers both timers while keeping its original shortcut and repeat behavior.");
            Capture("spell-inspector");
            PressMode(m.AbilityPanel.NoSpellKey);
            check(m.AbilityPanel.ActiveOnly.IsVisible && !m.AbilityPanel.ShortcutSettings.IsVisible, "Only passive target effects offer active-only visibility.");
            m.AbilityPanel.ActiveOnly.IsChecked = true;
            m.UpdateLayout();
            Capture("passive-inspector");
            PressMode(m.AbilityPanel.SendSpellKey);
            check(!m.AbilityPanel.ActiveOnly.IsVisible && m.selectedRule!.Rule.ShowWhenMissing, "Mapped spells remain available to cast when absent.");
            // At narrow widths the three columns scale down enough to fit all 24
            // rows. Give this scroll test a short viewport on every display.
            m.Width = m.MinWidth;
            m.Height = m.MinHeight;
            m.ActionScroll.MaxHeight = 200;
            var tall = Enumerable.Range(1, 24).Select(i => new SpellWatch(9000 + i, $"Spell {i}")).ToArray();
            m.Replace(m.selected with { Spells = tall, ActionOrder = null });
            m.RefreshRules(0);
            m.UpdateLayout();
            m.ActionScroll.ScrollToTop();
            m.UpdateLayout();
            check(m.ActionScroll.VerticalOffset == 0 && m.ActionScroll.ScrollableHeight > 0 &&
                m.previewTiles[^1].TranslatePoint(new W.Point(), m.ActionScroll).Y >= m.ActionScroll.ViewportHeight,
                "The last spell starts below the visible part of the dock.");
            m.SelectRule(tall.Length - 1);
            m.Dispatcher.Invoke(W.Threading.DispatcherPriority.ContextIdle, new Action(() => { }));
            m.UpdateLayout();
            check(!m.ActualSize && m.ActionScroll.VerticalOffset > 0 && m.DockLink.ActionRoute.Length >= 2 &&
                m.DockLink.ActionTarget?.Tag is DockAction { Ability.SpellId: 9024 },
                "Fit to width scrolls down to reveal a selected action and its connector in a tall dock.");

            m.ActionScroll.ClearValue(W.FrameworkElement.MaxHeightProperty);
            m.ToggleZoom_Click(m.PreviewZoom, new());
            foreach (var theme in new[] { AppearanceTheme.Dark, AppearanceTheme.Light })
            {
                m.SetSettingsTheme(theme);
                m.Dispatcher.Invoke(W.Threading.DispatcherPriority.ContextIdle, new Action(() => { }));
                m.UpdateLayout();
                Capture("scrollbars-" + theme.ToString().ToLowerInvariant());
                foreach (var axis in new[] { C.Orientation.Vertical, C.Orientation.Horizontal })
                {
                    var scroll = m.ActionScroll;
                    var bar = (C.Primitives.ScrollBar)scroll.Template.FindName($"PART_{axis}ScrollBar", scroll);
                    var grip = bar.Track?.Thumb;
                    bool vertical = axis == C.Orientation.Vertical;
                    check(bar.IsVisible && grip is { IsVisible: true } &&
                        grip.Template.FindName("Fill", grip) is C.Border fill &&
                        fill.Background == m.FindResource(grip.IsMouseOver ? "ScrollbarHover" : "Scrollbar") &&
                        Math.Abs((vertical ? bar.ActualWidth : bar.ActualHeight) - 10) < 1 &&
                        (vertical ? bar.ActualHeight : bar.ActualWidth) > 100 &&
                        bar.Track!.IsDirectionReversed == vertical,
                        $"{theme} dock preview uses a themed, full-length {axis} scrollbar.");
                }
            }
        }
        finally { m.Close(); }

        // Exercise the normal file-backed path without loading the game-facing runtime.
        var disk = new SpellOverlayManagerWindow(path, userSettings:new MemoryUserSettingsStore())
            { overlaysHidden=true, ReadDockButtons=() => [] };
        try
        {
            disk.SelectPreviewColumn(second.Id, ColumnView.Actions);
            disk.LinkAbility(second.Id,venom);
            SpellOverlayLibrary Load() => SpellOverlayStore.Load(path).Library;
            var shared = Load();
            check(ActionReferences.Spell(shared,venom).Length == 2 && disk.CurrentRuleIndex == 1,
                "Linking persists both locations and selects the new placement after reconciliation.");
            disk.DetachAbility(second.Id,venom.ActionId!);
            var own = Load().Overlays.Single(b => b.Id == second.Id).Spells.Last();
            check(own.ActionId != venom.ActionId && own.ActionId != null &&
                ActionReferences.Spell(Load(),venom).Length == 1 && disk.selected!.Spells.Last().ActionId == own.ActionId,
                "The independent identity survives a library reload and stays selected.");
            disk.SelectPreviewColumn(third.Id, ColumnView.Actions);
            var external = SpellOverlayStore.Save(path, Load() with { Overlays=Load().Overlays.Select(b =>
                b.Id == first.Id ? b with { Name="Updated elsewhere" } : b).ToArray() }, File.ReadAllBytes(path));
            bool rejected = false;
            try { disk.LinkAbility(third.Id, venom, copy:true); }
            catch (IOException) { rejected = true; }
            check(rejected && disk.selected!.Spells.Length == 1 && disk.savedLibrary.ActionButtons!.Length == 4 &&
                File.ReadAllBytes(path).SequenceEqual(external),
                "A conflicting disk edit blocks a copy before it changes the registry or the selected column.");
        }
        finally { disk.exiting=true; disk.Close(); }
    }
}
