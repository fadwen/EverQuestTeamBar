using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
namespace TeamBar;

internal static class SettingsTests
{
    internal static void Run(string output)
    {
        using var access = GameDataAccess.FixtureScope(true);
        string directory = Path.GetFullPath(output) + ".fixtures";
        if (Directory.Exists(directory) || File.Exists(output)) throw new IOException("Use a new settings-test report.");
        Directory.CreateDirectory(directory);
        var checks = new List<string>();
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); checks.Add(message); }
        var app = new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
        TeamBarApplication.TestLinkedMouseStop(Check);
        InventoryKeyTests.Run(Check);
        ClientPerformanceTests.Run(Check);
        SynchronizationContext.SetSynchronizationContext(new W.Threading.DispatcherSynchronizationContext(app.Dispatcher));
        var team = new TeamDefinition(1, [new("fellwort", "Fellwort")], [new("shaman", "fellwort", "Shaman")], []);
        string profile = Path.Combine(directory, "team.json"); TeamEditing.Save(profile, team, []);
        foreach (var (id, key) in new[] { ("assist", "E"), ("alternate", "Alt+E") })
        {
            var button = new StandaloneButton(1, id, id == "assist" ? "Assist" : "", team.Characters, team.Personas,
                [new(new(CharacterId: "fellwort"), key)], []) { Icon = id == "alternate" ? "eq:spell:18" : null };
            StandaloneButtons.Save(StandaloneButtons.PathFor(profile, id), button, null);
        }
        var store = new MemoryUserSettingsStore(new() { Theme = AppearanceTheme.Dark, EnableScreenDetection = true, EnableSpellBarData = true });
        var client = new DetectedClient(123, 456, 789, 0, new("Fellwort", 10, 130));
        var setup = new SetupWindow(profile, "input-free-test", () => new([client], []), userSettings: store, windowProvider: () => []);
        var spells = SpellOverlayManagerWindow.CreateSettingsFixture(directory, store);
        try { setup.TestUnifiedSettings(spells, directory, Check); }
        finally { setup.CloseForExit(); spells.CloseSettingsFixture(); }
        CollectorFormat.WriteNew(output, new { passed = true, tests = checks, gameInputSent = false, processMemoryRead = false });
    }
}

public partial class SetupWindow
{
    private static IEnumerable<W.DependencyObject> SettingsDescendants(W.DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < M.VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in SettingsDescendants(M.VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    internal void TestUnifiedSettings(SpellOverlayManagerWindow spells, string directory, Action<bool, string> check)
    {
        Show();
        void Wait(Func<bool> done)
        {
            long until = Environment.TickCount64 + 5000;
            while (!done() && Environment.TickCount64 < until) { Settle(); Thread.Sleep(10); }
            check(done(), "Debounced save/discovery completed without an input host.");
        }
        Wait(() => !refreshing && clients.Count == 1);
        ButtonList.SelectedItem = standaloneDrafts.Single(d => d.Id == "assist");
        NameField.Text = "Assist target";
        Wait(() => !selected!.Dirty);
        check(StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == "assist").Value.Label == "Assist target", "A text edit saves after the debounce without clicking Save.");
        PersonaKeyAccordion Character() => Sequences.CharacterKeyRows.Children.OfType<PersonaKeyAccordion>().Single();
        void Click(C.Primitives.ButtonBase button)
        {
            button.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, button));
            Settle();
        }
        void ToggleKey(string label)
        {
            var box = SettingsDescendants(Character()).OfType<C.CheckBox>().Single(c => c.Content as string == label);
            box.IsChecked = !box.IsChecked;
            Click(box);
        }
        Settle();
        check(ReferenceEquals(FloatButton.Template, StopSequenceOnTargetChange.Template) &&
            ReferenceEquals(FloatButton.Template, ((W.Style)FindResource("FloatingToggle")).Setters.OfType<W.Setter>()
                .Single(s=>s.Property==C.Control.TemplateProperty).Value),
            "Floating and target checks share the standard action button template.");
        check(Character().Character == "Fellwort" && Character().IsVisible && !Character().IsExpanded, "Simple buttons open by character.");
        Character().IsExpanded = true; Settle();
        InlineSequenceRow Shaman() => SettingsDescendants(Character()).OfType<InlineSequenceRow>()
            .Single(v => v.Recipient.Target.PersonaId == "shaman");
        ToggleKey("Shaman");
        check(!IsRecordingKeyboardShortcut && Shaman().Add.IsVisible && Sequences.rows.Count == 1 && !selected!.Dirty,
            "Checking a persona only reveals + and does not save a placeholder or intercept keys.");
        Click(Shaman().Add); Click(Shaman().NewKey);
        check(IsRecordingKeyboardShortcut && Sequences.rows.Count == 1, "Record key starts capturing the first shortcut.");
        Character().IsExpanded = false; Settle();
        check(!IsRecordingKeyboardShortcut && Sequences.rows.Count == 1, "Collapsing the character cancels pending recording.");
        Character().IsExpanded = true; Settle();
        check(Shaman().Add.IsVisible && Shaman().EnabledKey.IsChecked == true, "Cancelling leaves + ready for another attempt.");
        ToggleKey("Shaman");
        check(!Shaman().Add.IsVisible && !selected!.Dirty, "Unchecking an empty row discards only the pending selection.");
        ToggleKey("Shaman"); Click(Shaman().Add); Click(Shaman().NewKey); KeyRecorder.Complete("Shift+F"); Settle();
        check(Character().IsExpanded && selected!.Rules[1] == new ButtonRule(new(PersonaId: "shaman"), "Shift+F")
            && selected.Rules[0].Key == "E", "Persona keys preserve the default and expanded state.");
        RenderSettings(Path.Combine(directory, "button-persona-keys.png"));
        ToggleKey("Shaman");
        check(Sequences.rows.Count == 1 && Sequences.rows[0].Chord == "E", "Clearing a persona restores the default.");
        InlineSequenceRow DefaultRow() => (InlineSequenceRow)Character().DefaultEditor.Content;
        DefaultRow().Edit(Sequences.rows[0]); Settle();
        Click(DefaultRow().Record);
        KeyRecorder.Complete("Alt+E"); Settle();
        Click(DefaultRow().Add); Click(DefaultRow().NewKey);
        check(IsRecordingKeyboardShortcut && Sequences.rows.Count == 1, "Add keypress waits for a key.");
        KeyRecorder.Complete("E"); Settle();
        check(FlushAutoSave(), "A button can reuse a key with different modifiers.");
        var doc = StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == "assist").Value;
        check(doc.Rules.Select(r => r.Key).SequenceEqual(["Alt+E", "E"]), "E and Alt+E save as distinct ordered chords for the same character.");
        check(StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == "alternate").Value.Rules.Single().Key == "Alt+E", "A key already used by another button remains available.");
        Settle();
        check(DefaultRow().Actions.Length == 2 && Character().IsVisible, "Ordered mappings stay in the character row.");
        DefaultRow().Edit(Sequences.rows[0]); Settle();
        Click(DefaultRow().Record); KeyRecorder.Complete("Ctrl+Shift+H"); Settle(); FlushAutoSave();
        check(selected!.Rules[0].Key == "Ctrl+Shift+H" && Sequences.rows[1].Chord == "E", "Recording edits only the selected step.");
        byte[] good = File.ReadAllBytes(StandaloneButtons.PathFor(profilePath, selected.Id));
        NameField.Text = "  ";
        check(FlushAutoSave() && StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == selected.Id).Value.Label == ""
            && selected.ManagementName == "Ctrl+Shift+H",
            "Clearing a button name autosaves an empty label while its shortcut still identifies the action in Settings.");
        TestSettingsButtonIcons(directory, check);
        TestSavedInputRefresh(check);
        NameField.Text = "Assist target"; FlushAutoSave();
        File.AppendAllText(StandaloneButtons.PathFor(profilePath, selected.Id), " ");
        NameField.Text = "Conflicting edit";
        check(!FlushAutoSave() && StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == selected.Id).Value.Label == "Assist target", "Autosave refuses to overwrite a concurrent button edit.");
        File.WriteAllBytes(StandaloneButtons.PathFor(profilePath, selected.Id), good); NameField.Text = "Assist target"; FlushAutoSave();
        BarLibraryMode.IsChecked = true; AddGroup(); groupName!.Text = "Utilities";
        check(FlushAutoSave() && TeamEditing.Load(profilePath).Groups!.Single().Name == "Utilities", "Group edits also save automatically.");
        StandaloneLibraryMode.IsChecked = true;
        ShowSpellSettings(spells); Settle();
        check(SpellOverlaysTab.IsChecked == true && SpellSettingsHost.Content is not null && !spells.IsVisible && W.Window.GetWindow((W.DependencyObject)SpellSettingsHost.Content) == this,
            "Spell settings are hosted inside the same top-level window.");
        spells.TestSettingsAutoSave(this, check);
        ShowHotKeys(); Settle();
        check(ReviewRoot.IsVisible && !SpellSettingsHost.IsVisible && selected is not null, "Switching back to Hot Keys preserves the current editor.");
        ShowGeneralSettings(true); ShortcutPreferences_Click(this, new());
        var switchKey = new ShortcutChoice(KeyboardShortcuts.SwitchTo("Fellwort"), "Switch to Fellwort");
        var trigger = KeyboardShortcuts.ButtonChoices(KeyboardShortcuts.ProfilePrefix(profilePath), selected!.Id, "Assist target");
        check(ShortcutPreferencePanel.IsVisible && SwitchRows.Children.Count > 0 && ButtonShortcutRows.Children.Count == 2 &&
            !KeySharingView.IsVisible && !ShareKeys.IsVisible && !SharingToggleRow.IsVisible,
            "Keyboard Shortcuts keeps character switches and button triggers without the pass-through controls.");
        SaveKeyboardShortcut(switchKey, "Shift+Alt+1");
        SaveKeyboardShortcut(trigger[0], "Shift+Alt+1");
        check(ButtonShortcutFeedback.Text.Contains("Fellwort") && settingsStore.Load().KeyboardBindings.Length == 1,
            "A character switch cannot be silently replaced by a button trigger.");
        SaveKeyboardShortcut(trigger[0], "1");
        SaveKeyboardShortcut(trigger[1], "Ctrl+Shift+Alt+1");
        check(settingsStore.Load().KeyboardBindings.Length == 3 && ShortcutOverlap(settings.KeyboardBindings).Contains("priority"),
            "A button can run or repeat with exact modifiers and warns of a shared key.");
        KeySharingTab.IsChecked = true; Settle();
        check(KeySharingView.IsVisible && !GeneralSettingsView.IsVisible && !ReviewRoot.IsVisible && !SpellSettingsHost.IsVisible &&
            SharingKeys.Children.Count == 12 && ShareKeys.IsChecked == false && SharingToggleRow.Children.Count == 1 &&
            !SwitchRows.IsVisible, "Key Pass-through opens directly from Settings with its own toggle and default number row.");
        var toggleChoice = KeyboardShortcuts.PageChoices.Single(c => c.Id == KeyboardShortcuts.Sharing);
        SaveKeyboardShortcut(toggleChoice, "Shift+Alt+1");
        check(SharingShortcutFeedback.IsVisible && SharingShortcutFeedback.Text.Contains("Fellwort"),
            "Conflicts with character switches are shown on Key Pass-through.");
        var recordToggle = SettingsDescendants(SharingToggleRow).OfType<C.Button>().Single(b => b.Content as string == "Record");
        Click(recordToggle); KeyRecorder.Complete("Ctrl+F8"); Settle();
        check(SharingShortcutFeedback.Text == "" && settingsStore.Load().KeyboardBindings.Any(b => b.Action == toggleChoice.Id && b.Chord == "Ctrl+F8"),
            "The tab records and saves its pass-through shortcut independently.");
        check(AllowToggleInChat.IsChecked == false && FindName("ShareInChat") == null, "Only the toggle has a chat setting, off by default.");
        AllowToggleInChat.IsChecked = true;
        Click(AllowToggleInChat);
        check(settingsStore.Load().Sharing is { AllowToggleInChat: true, Enabled: false },
            "Allowing the toggle does not enable sharing.");
        ShowGeneralSettings(true); ShortcutPreferences_Click(this, new()); Settle();
        check(!KeySharingView.IsVisible && KeySharingTab.IsChecked == false && ShortcutPreferencePanel.IsVisible,
            "Opening Settings hides the active Key Pass-through tab.");
        KeySharingTab.IsChecked = true; Settle();
        check(SettingsDescendants(SharingToggleRow).OfType<C.Button>().Any(b => b.Content as string == "Ctrl+F8"),
            "The recorded toggle survives leaving the tab and coming back.");
        SaveKeyboardShortcut(toggleChoice, "");
        check(settingsStore.Load().Sharing is { AllowToggleInChat: true } &&
            AllowToggleInChat.IsChecked == true, "The chat toggle choice survives rebuilding the shortcut rows.");
        check(ShowCharacterKeyIcons.IsChecked == false, "Character keyboard icons are opt-in.");
        ShowCharacterKeyIcons.IsChecked = true;
        Click(ShowCharacterKeyIcons);
        check(settingsStore.Load().Sharing is { ShowCharacterIcons: true, Enabled: false },
            "Character icons save independently of the global switch.");
        SharingChanged(settings.Sharing.WithIncluded("Fellwort", false));
        check(SharingCharacters.Children.OfType<C.CheckBox>().Single().IsChecked == false,
            "Changing character membership from an icon updates the open settings.");
        var include = SharingCharacters.Children.OfType<C.CheckBox>().Single();
        include.IsChecked = true;
        Click(include);
        check(settingsStore.Load().Sharing.Includes("Fellwort"), "The character checkbox uses the same membership.");
        PassThroughIconTests.Run(directory, check);
        SaveSharing(settings.Sharing with { Keys = ["1", "Alt+2"], Excluded = ["Fellwort"] });
        check(SharingKeys.Children.Count == 2 && !settingsStore.Load().Sharing.Includes("fellwort"), "Pass-through keys and opt-outs save separately.");
        check(ShareWhiteList.IsChecked == true, "Previously configured keys open in White List Only.");
        Click(ShareAll);
        check(settingsStore.Load().Sharing is { Mode: KeySharingMode.All, Keys: ["1", "Alt+2"] } &&
            !SharingKeyEditor.IsVisible && SharingWarning.Text.Split(" · ")[0].Split(", ").Contains("Shift+Alt+1"), "All hides the lists and checks every assigned shortcut.");
        RenderSettings(Path.Combine(directory, "key-mode-all.png"));
        Click(ShareExceptBlacklist);
        Click(AddSharedKey); KeyRecorder.Complete("Shift+Alt+1"); Settle();
        check(settingsStore.Load().Sharing is { Mode: KeySharingMode.AllExceptBlacklist, Blacklist: ["Shift+Alt+1"] } &&
            !SharingWarning.Text.Split(" · ")[0].Split(", ").Contains("Shift+Alt+1") && SharingKeys.Children.Count == 1,
            "The blacklist recorder excludes an exact combination and removes its overlap warning.");
        RenderSettings(Path.Combine(directory, "key-mode-blacklist.png"));
        MouseSharingTab.IsChecked=true;Settle();
        check(MouseSharingView.IsVisible && !KeySharingView.IsVisible && !GeneralSettingsView.IsVisible && !ReviewRoot.IsVisible,
            "Mouse Sharing has its own tab without other editor content.");
        check(ShareMouse.IsChecked==false && ShowMouseCursors.IsChecked==true && MouseSharingCharacters.Children.Count>0,
            "Mouse sharing defaults off with receiving cursors and detected characters available.");
        var mouseMember=MouseSharingCharacters.Children.OfType<C.CheckBox>().Single();mouseMember.IsChecked=false;Click(mouseMember);
        check(!settingsStore.Load().MouseSharing.Includes("fellwort") && !settingsStore.Load().Sharing.Includes("Fellwort"),
            "Mouse membership saves independently of the existing key pass-through membership.");
        ShowMouseCursors.IsChecked=false;Click(ShowMouseCursors);
        check(settingsStore.Load().MouseSharing is {Enabled:false,ShowCursors:false},"Hiding receiving cursors does not enable mouse input.");
        RenderSettings(Path.Combine(directory,"mouse-sharing.png"));
        ShowGeneralSettings(true);Settle();
        check(!MouseSharingView.IsVisible && KeySharingTab.IsChecked==false,"Settings hides and deselects Pass-throughs.");
        KeySharingTab.IsChecked=true;Settle();
        check(ShowMouseCursors.IsChecked==false && MouseSharingCharacters.Children.OfType<C.CheckBox>().Single().IsChecked==false,
            "Mouse options persist after switching tabs.");

        var mouseToggle=KeyboardShortcuts.PageChoices.Single(c=>c.Id==KeyboardShortcuts.MouseSharing);
        SaveKeyboardShortcut(toggleChoice,"Ctrl+F8");
        SaveKeyboardShortcut(mouseToggle,"Ctrl+F8");Settle();
        check(PassThroughView.IsVisible && MouseSharingView.IsVisible && LinkPassThroughs.IsChecked==true &&
            !LinkPassThroughs.IsEnabled && settingsStore.Load().LinkPassThroughs && MouseToggleRow.Children.Count==1,
            "Matching mouse and key shortcuts visibly link the switches inside Pass-throughs.");
        SaveKeyboardShortcut(mouseToggle,"Ctrl+F9");
        LinkPassThroughs.IsChecked=false;Click(LinkPassThroughs);
        check(LinkPassThroughs.IsEnabled && !settingsStore.Load().LinkPassThroughs,"Changing a shared shortcut permits unlinking.");
        SaveKeyboardShortcut(mouseToggle,"");SaveKeyboardShortcut(toggleChoice,"");
        SharingKeysTab.IsChecked=true;Settle();
        check(KeySharingView.IsVisible && !MouseSharingView.IsVisible && KeySharingTab.Content as string=="Pass-throughs",
            "Keys and Mouse Sharing are mutually exclusive subtabs of Pass-throughs.");
        Click(AddSharedKey); KeyRecorder.Complete("Alt+Shift+1");
        check(SharingKeys.Children.Count == 1 && SharingWarning.Text.Contains("already"), "Duplicate exclusions are rejected.");
        Click(ShareWhiteList);
        Click(AddSharedKey); KeyRecorder.Complete("Ctrl+G");
        Click(ShareExceptBlacklist);
        check(SharingKeys.Children.Count == 1 && settings.Sharing.Keys is ["1", "Alt+2", "Ctrl+G"],
            "Switching modes preserves the separate lists.");
        Click((C.Button)SharingKeys.Children[0]);
        check(settings.Sharing.Blacklist.Length == 0 && settings.Sharing.Keys.Length == 3, "Removing a blocked key changes only the blacklist.");
        Click(AddSharedKey); KeyRecorder.Complete("E");
        Click(ResetSharedKeys);
        check(settings.Sharing.Blacklist.Length == 0 && settings.Sharing.Keys.Length == 3 && !settings.Sharing.Enabled,
            "Clearing the blacklist preserves the white list and global switch.");
        Click(ShareWhiteList);
        SaveSharing(settings.Sharing with { Keys = ["Alt+2"] });
        ShowHotKeys(); Settle();
        check(ButtonShortcutFeedback.Text.Length == 0 && !KeySharingView.IsVisible,
            "Changing shared keys updates conflict feedback back in Action Buttons.");
        KeySharingTab.IsChecked = true; Settle();
        check(ShareWhiteList.IsChecked == true && SharingKeys.Children.Count == 1 && !settings.Sharing.Includes("Fellwort"),
            "Reopening the top-level tab restores its selected mode, key list and character exclusions.");
        ResetSharedKeys_Click(this, new());
        check(SharingKeys.Children.Count == 12 && !settings.Sharing.Includes("Fellwort"), "Reset only replaces the keys.");
        SaveSharing(new());
        Settle(); RenderSettings(Path.Combine(directory, "key-pass-through.png"));
        var previousWidth = Width;
        Width = MinWidth;
        Settle();
        RenderSettings(Path.Combine(directory, "key-pass-through-narrow.png"));
        Width = previousWidth;
        Click(AddSharedKey);
        ShowHotKeys(); Settle();
        check(!IsRecordingKeyboardShortcut && !KeySharingView.IsVisible && EditorBody.IsVisible,
            "Switching tabs cancels key recording and restores the action button editor.");
        ShowGeneralSettings(true); ShortcutPreferences_Click(this, new()); Settle();
        RenderSettings(Path.Combine(directory, "keyboard-shortcuts.png"));
        Width = MinWidth; Settle();
        RenderSettings(Path.Combine(directory, "keyboard-shortcuts-narrow.png"));
        Width = previousWidth; Settle();
        SaveKeyboardShortcut(trigger[0], "");
        SaveKeyboardShortcut(trigger[1], "");
        SaveKeyboardShortcut(switchKey, "");
        var shortcut = KeyboardShortcuts.PageChoices.Single(c => c.Id == GroupCommand.Follow.Trigger);
        SaveKeyboardShortcut(shortcut, "Ctrl+Alt+F9");
        Settle();
        check(ShortcutPreferencePanel.IsVisible && ShortcutRows.Children.Count == 3 && FollowPanel.TriggerRows.Children.Count == 1
            && settingsStore.Load().KeyboardBindings.Single() is { Action: "follow-sender", Chord: "Ctrl+Alt+F9" },
            "Keyboard Shortcuts has three general controls and saves the separate Follow trigger.");
        // Collapsed expander content is attached to the logical tree before it has a visual parent.
        check(new[] { "TriggerRows", "Detections", "KeyRows", "CommandStatus" }
                .All(name => W.LogicalTreeHelper.FindLogicalNode(FollowPanel, name) != null),
            "All follow sender groups its trigger, detected grid, status and overrides apart from the other three controls.");
        check(!settingsStore.Load().RestoreAfterFollow && FollowPanel.Restore.IsVisible && !AssistPanel.Restore.IsVisible,
            "Restore is opt-in and only offered for Follow.");
        FollowPanel.Restore.IsChecked = true;
        FollowPanel.Restore.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        check(settingsStore.Load().RestoreAfterFollow && settingsStore.Load().KeyboardBindings.Single().Action == "follow-sender",
            "Toggling previous target restoration preserves shortcut bindings.");
        var assist = KeyboardShortcuts.PageChoices.Single(c => c.Id == GroupCommand.Assist.Trigger);
        SaveKeyboardShortcut(assist, "Ctrl+Alt+F9"); Settle();
        check(settingsStore.Load().KeyboardBindings.Length == 1 && SettingsFeedback.Text.Contains("All follow sender"),
            "A duplicate Assist trigger cannot steal the Follow shortcut.");
        SaveKeyboardShortcut(assist, "Alt+A"); Settle();
        check(AssistPanel.TriggerRows.Children.Count == 1 && ShortcutRows.Children.Count == 3 &&
            settingsStore.Load().KeyboardBindings.Any(b => b.Action == "assist-sender" && b.Chord == "Alt+A"),
            "Assist has an independent trigger beside Follow.");
        var invite = KeyboardShortcuts.PageChoices.Single(c => c.Id == GroupCommand.Invite.Trigger);
        SaveKeyboardShortcut(invite, "Alt+A"); Settle();
        check(settingsStore.Load().KeyboardBindings.Length == 2 && SettingsFeedback.Text.Contains("All assist sender"),
            "A duplicate Invite trigger cannot steal the Assist shortcut.");
        SaveKeyboardShortcut(invite, "Alt+I"); Settle();
        check(InvitePanel.TriggerRows.Children.Count == 1 && ShortcutRows.Children.Count == 3 && InvitePanel.Description.IsVisible &&
            !InvitePanel.DetectionGrid.IsVisible && !InvitePanel.Overrides.IsVisible && !InvitePanel.Restore.IsVisible &&
            settingsStore.Load().KeyboardBindings.Any(b => b.Action == "invite-sender" && b.Chord == "Alt+I"),
            "Invite saves its own trigger and offers no EQ hotbutton detection or overrides because it is always typed.");
        InvitePanel.Instructions.IsExpanded = true;
        ShowGroupShortcutStatus(GroupCommand.Invite, "Invite · 2 of 2 joined Oak."); Settle();
        InvitePanel.BringIntoView(); Settle();
        check(InvitePanel.CommandStatus.IsVisible && !AssistPanel.CommandStatus.IsVisible && InvitePanel.Example.Text.StartsWith("/invite "),
            "The Invite card shows its own result and example.");
        RenderSettings(Path.Combine(directory, "invite-card.png"));
        foreach (var command in GroupCommand.All)
        {
            FocusManagerReset();
            OpenGroupActionSettings(command); Settle();
            check(PanelFor(command).FirstControl is { IsVisible: true, IsEnabled: true } first && W.Input.FocusManager.GetFocusedElement(this) == first,
                $"Editing the shared {command.Name} settings moves focus to a usable control on its card.");
        }
        void FocusManagerReset() => W.Input.FocusManager.SetFocusedElement(this, this);
        InvitePanel.Instructions.IsExpanded = false;
        ShowGroupShortcutStatus(GroupCommand.Invite, "");
        ((C.ScrollViewer)ShortcutPreferencePanel.Child).ScrollToTop();
        SaveKeyboardShortcut(invite, ""); Settle();
        TestFollowGrid(directory, check);
        TestPersonaOverrides(directory, check);
        TestInventoryGuide(directory, check, Wait);
        SaveKeyboardShortcut(assist, "");
        SaveKeyboardShortcut(shortcut, "");
        ShowGeneralSettings(true); ShowFloatingPreferences(true);
        FloatingSize.Value = 115; FloatingOpacity.Value = 85;
        Wait(() => !floatingSaveTimer.IsEnabled);
        check(settingsStore.Load().Floating is { Scale: 1.15, Opacity: .85 }, "Floating size and opacity still autosave without palette controls.");
        check(!SettingsDescendants(FloatingPreferencePanel).OfType<C.ComboBox>().Any(), "Floating settings no longer offer a separate style selector.");
        Settle(); RenderSettings(Path.Combine(directory, "floating-controls-dark.png"));
        LightThemeChoice.IsChecked = true; Settle(); RenderSettings(Path.Combine(directory, "floating-controls-light.png"));
        check(FloatingThemes.ForApplication(settings).Selected == FloatingThemes.ForAppTheme(AppearanceTheme.Light), "Floating controls use the app's Light appearance.");
        DarkThemeChoice.IsChecked = true; ShowGeneralSettings(false);
        FloatingThemeTests.Export(directory);
        // Capture the complete combined window, including its new top navigation.
        Settle();
        check(EditorFooter.ActualHeight == 0 && !SaveState.IsVisible && !StatusText.IsVisible,
            "A saved button leaves all available height for the editor.");
        RenderSettings(Path.Combine(directory, "hot-keys-dark.png"));
        ShowSpellSettings(spells); Settle(); RenderSettings(Path.Combine(directory, "spell-overlays-dark.png"));
        spells.OpenColumnSettingsForReview(); Settle(); RenderSettings(Path.Combine(directory, "spell-overlays-expanded-dark.png"));
        var columnToggle = SettingsDescendants(SpellSettingsHost).OfType<C.Button>().Single(b => b.Name == "BarSettingsToggle");
        check(columnToggle.IsVisible && W.Automation.AutomationProperties.GetName(columnToggle) == "Collapse Column Settings",
            "The embedded column settings panel has a collapse arrow.");
        columnToggle.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent)); Settle();
        RenderSettings(Path.Combine(directory, "spell-overlays-collapsed-dark.png"));
        check(columnToggle.IsVisible && columnToggle.ActualWidth == 36 &&
            W.Automation.AutomationProperties.GetName(columnToggle) == "Expand Column Settings",
            $"The unified window returns to a wide preview with a narrow Column Settings button ({columnToggle.ActualWidth}px, {W.Automation.AutomationProperties.GetName(columnToggle)}).");
        LightThemeChoice.IsChecked = true; Settle(); RenderSettings(Path.Combine(directory, "spell-overlays-light.png"));
        check(((M.SolidColorBrush)spells.Resources["AppBackground"]).Color == ((M.SolidColorBrush)Resources["AppBackground"]).Color, "Theme changes reach both editors.");
        Width = 1020; Height = 760; Settle(); RenderSettings(Path.Combine(directory, "settings-compact.png"));
        Width = 1200; Height = 920; DarkThemeChoice.IsChecked = true; Settle();
        spells.TestMixedPreview(check, name => { Settle(); RenderSettings(Path.Combine(directory, name + ".png")); });
    }
    private void TestFollowGrid(string directory, Action<bool, string> check)
    {
        string[] social = ["[Socials]", "Page2Button6Name=Follow Target", "Page2Button6Line1=/follow",
            "[HotButtons4]", "Page1Button1=E17,@-1,0000000000000000,0,Follow Target,"];
        string[] map = ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=1610612756"];
        var simple = GroupHotbutton.Resolve(GroupCommand.Follow, social, map);
        var multi = GroupHotbutton.Resolve(GroupCommand.Follow, ["[Socials]", "Page1Button2Name=Move", "Page1Button2Line1=/stand",
            "Page1Button2Line2=/follow", "[HotButtons11]", "Page3Button12=E1,@-1,0000000000000000,0,Follow Leader,"],
            ["[KeyMaps]", "KEYMAPPING_HOT11_12_1=268435491"]);
        var missing = GroupHotbutton.Resolve(GroupCommand.Follow, social, []);
        var unbound = GroupDisplay.For(GroupCommand.Follow, new("Oak", 5, 130), missing, null);
        check(unbound is { Name: "Follow Target", Key: "/follow + Enter", Bar: "Hotbar 4", Issue: null, Source: "Typed in EQ chat" },
            "The grid preserves the unbound slot and identifies the typed Follow command.");
        check(GroupDisplay.For(GroupCommand.Follow, new("Oak", 5, 130), missing, "Alt+F") is
            { Key: "Alt+F", Source: "Manual override", Issue: null }, "A manual override takes priority over automatic typing.");
        check(GroupDisplay.For(GroupCommand.Assist, new("Oak", 5, 130), new(null, "Conflicting keys"), null) is
            { Key: null, Issue: "Conflicting keys" }, "An unresolved binding stays unavailable in the grid.");
        GroupDisplay[] rows = [
            GroupDisplay.For(GroupCommand.Follow, new("Ash", 5, 130), simple, null),
            GroupDisplay.For(GroupCommand.Follow, new("Elm", 16, 130), GroupHotbutton.Resolve(GroupCommand.Follow, [], []), null),
            GroupDisplay.For(GroupCommand.Follow, new("Fellwort", 10, 130), multi, null)
        ];
        FollowPanel.Detections.ItemsSource = rows;
        Settle();
        var labels = SettingsDescendants(FollowPanel.Detections).OfType<C.TextBlock>().Where(t => t.IsVisible)
            .Select(t => t.Text).ToArray();
        check(new[] { "Ash", "Shadowknight", "Follow Target", "Hotbar 4", "Page 1 · Button 1",
            "Ctrl+Shift+T", "/follow + Enter", "Typed in EQ chat", "Hotbar 11", "Follow Leader", "Move · Runs all 2 lines", "Alt+H" }
            .All(labels.Contains) && FollowPanel.Example.Text == "/follow" && FollowPanel.Description.Text.Contains("presses Enter"),
            "The Follow grid renders hotbutton locations and effective keys alongside automatic typing for a missing social.");
        RenderSettings(Path.Combine(directory, "follow-grid.png"));
        var detected = GroupHotbutton.Resolve(GroupCommand.Assist,
            ["[Socials]", "Page2Button6Name=Assist", "Page2Button6Line1=/assist", "[HotButtons4]",
                "Page1Button1=E17,@-1,0000000000000000,0,Assist Target,"], map);
        AssistPanel.Detections.ItemsSource = new[] { GroupDisplay.For(GroupCommand.Assist, new("Ash", 5, 130), detected, null),
            GroupDisplay.For(GroupCommand.Assist, new("Fellwort", 10, 130), GroupHotbutton.Resolve(GroupCommand.Assist, social, map), null) };
        ShowGroupShortcutStatus(GroupCommand.Assist, "Assist Oak · 1 of 1 hotkeys sent.");
        AssistPanel.BringIntoView(); Settle();
        check(AssistPanel.CommandStatus.IsVisible && !FollowPanel.CommandStatus.IsVisible &&
            SettingsDescendants(AssistPanel.Detections).OfType<C.TextBlock>().Any(t => t.Text == "Assist Target") &&
            SettingsDescendants(AssistPanel.Detections).OfType<C.TextBlock>().Any(t => t.Text == "/assist + Enter" && t.IsVisible) &&
            AssistPanel.Example.Text == "/assist\n/attack on\n/disc Ceremonial Bloodletting" &&
            AssistPanel.InstructionsText.Text.Contains("/assist") && !AssistPanel.InstructionsText.Text.Contains("/follow"),
            "The Assist card shows its own command, results and hotbuttons.");
        RenderSettings(Path.Combine(directory, "assist-grid.png"));
        ShowGroupShortcutStatus(GroupCommand.Assist, "");
        ((C.ScrollViewer)ShortcutPreferencePanel.Child).ScrollToTop();
        double previousWidth = Width;
        Width = MinWidth;
        FollowPanel.Detections.ItemsSource = new[] { unbound, GroupDisplay.For(GroupCommand.Follow, new("Longcharacter", 5, 130), multi, "Ctrl+Shift+Alt+F10") };
        Settle();
        check(SettingsDescendants(FollowPanel.Detections).OfType<C.TextBlock>().Any(t => t.Text == "Manual override\nEQ · Alt+H"),
            "A differing override distinguishes the saved EQ binding from the key sent.");
        RenderSettings(Path.Combine(directory, "follow-grid-compact.png"));
        Width = previousWidth;
        ShowGroupRows();
    }

    private void TestPersonaOverrides(string directory, Action<bool, string> check)
    {
        var original = team;
        team = team with
        {
            Characters = [.. team.Characters, new("ash", "Ash"), new("oak", "Oak")],
            Personas = [.. team.Personas, new("cleric", "fellwort", "Cleric"), new("bard", "fellwort", "Bard"),
                new("mage", "ash", "Magician"), new("knight", "oak", "Shadowknight")]
        };
        FollowPanel.Overrides.IsExpanded = true;
        ShowGroupRows();
        Settle();
        PersonaKeyAccordion Row() => FollowPanel.KeyRows.Children.OfType<PersonaKeyAccordion>().Single(c => c.Character == "Fellwort");
        C.CheckBox Box(string persona) => SettingsDescendants(Row()).OfType<C.CheckBox>().Single(c => (string)c.Content == persona);
        string? Key(int id) => GroupCommand.Follow.Key(settingsStore.Load().KeyboardBindings, new("Fellwort", id, 130));
        void Toggle(string persona)
        {
            var box = Box(persona);
            box.IsChecked = box.IsChecked != true;
            box.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, box));
            Settle();
        }
        void Assign(string persona, string chord)
        {
            Toggle(persona);
            var recording = KeyRecorder.Current ?? throw new InvalidOperationException("Checking a key did not start recording.");
            check(recording.Choice?.Id == GroupCommand.Follow.KeyId("Fellwort", persona == "Any class" ? null : persona)
                && recording.Button.IsVisible, "Checking " + persona + " starts recording for that selection.");
            KeyRecorder.Complete(chord);
            Settle();
        }
        check(FollowPanel.KeyRows.Children.Count == 3 && !Row().IsExpanded && Box("Any class").IsVisible,
            "Each character has a collapsed accordion with a visible Any class checkbox.");
        Assign("Any class", "Ctrl+Shift+T");
        check(!Row().IsExpanded && Key(10) == "Ctrl+Shift+T", "Recording the header default leaves the accordion closed.");
        Row().IsExpanded = true;
        Settle();
        Toggle("Bard");
        Row().IsExpanded = false;
        Settle();
        check(!IsRecordingKeyboardShortcut && Key(8) == "Ctrl+Shift+T", "Collapsing cancels an unfinished recording.");
        Row().IsExpanded = true;
        Settle();
        Assign("Cleric", "Alt+2");
        Assign("Shaman", "Alt+1");
        check(Row().IsExpanded && Box("Bard").IsChecked == false && Box("Shaman").IsChecked == true &&
            Box("Cleric").IsChecked == true && Box("Any class").IsChecked == true &&
            Key(10) == "Alt+1" && Key(2) == "Alt+2" && Key(8) == "Ctrl+Shift+T",
            "Several persona keys coexist with the character default after saves.");
        check(FollowPanel.Detections.Items.OfType<GroupDisplay>().Any(r => r.Character == "Fellwort" &&
            r.Key == "Alt+1" && r.Source == "Manual override"), "Saving a persona override updates its grid row.");
        AssistPanel.Overrides.IsExpanded = true;
        Settle();
        var assistBox = SettingsDescendants(AssistPanel.KeyRows).OfType<PersonaKeyAccordion>()
            .Single(c => c.Character == "Fellwort");
        assistBox.IsExpanded = true; Settle();
        var shaman = SettingsDescendants(assistBox).OfType<C.CheckBox>().Single(c => (string)c.Content == "Shaman");
        shaman.IsChecked = true;
        shaman.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, shaman));
        KeyRecorder.Complete("Alt+9"); Settle();
        check(Key(10) == "Alt+1" && GroupCommand.Assist.Key(settingsStore.Load().KeyboardBindings,
            new("Fellwort", 10, 130)) == "Alt+9" && AssistPanel.Detections.Items.OfType<GroupDisplay>()
            .Any(r => r.Character == "Fellwort" && r.Key == "Alt+9" && r.Source == "Manual override"),
            "Recording an Assist persona key leaves the same persona's Follow key intact.");
        PersonaKeyAccordion AssistRow() => AssistPanel.KeyRows.Children.OfType<PersonaKeyAccordion>().Single(c => c.Character == "Fellwort");
        KeyChoice Picker(PersonaKeyAccordion row, string label) => SettingsDescendants(row).OfType<KeyChoice>()
            .Single(p => W.Automation.AutomationProperties.GetName(p.Expand) == "Choose a key for Fellwort · " + label);
        string? AssistKey(int id) => GroupCommand.Assist.Key(settingsStore.Load().KeyboardBindings, new("Fellwort", id, 130));
        Picker(AssistRow(), "Any class").TestChoose("Home"); Settle();
        Picker(AssistRow(), "Cleric").TestChoose("Insert", alt: true); Settle();
        check(AssistKey(8) == "Home" && AssistKey(2) == "Alt+Insert" && AssistKey(10) == "Alt+9" && Key(8) == "Ctrl+Shift+T" && Key(2) == "Alt+2",
            "Choosing Assist keys by name saves them for Any class and the persona and leaves Follow keys intact.");
        var choosing = Picker(Row(), "Any class"); choosing.IsOpen = true;
        check(choosing.Selection == "Ctrl+Shift+T", "Choose a key opens on the saved Follow key.");
        choosing.Key.SelectedItem = "PageUp"; RefreshGroupRows(); Settle();
        check(choosing.IsOpen && choosing.Selection == "Ctrl+Shift+PageUp" && SettingsDescendants(Row()).Contains(choosing),
            "A background refresh keeps an open picker and its unsaved choice.");
        choosing.IsOpen = false; Settle();
        check(!SettingsDescendants(FollowPanel.KeyRows).Contains(choosing) && Key(8) == "Ctrl+Shift+T",
            "Closing the picker without Use applies the deferred refresh and saves nothing.");
        choosing = Picker(Row(), "Any class"); choosing.IsOpen = true;
        check(choosing.Selection == "Ctrl+Shift+T", "Reopening shows the saved key, not an abandoned choice.");
        choosing.IsOpen = false;
        SaveKeyboardShortcut(new(GroupCommand.Assist.KeyId("Fellwort", null), "Fellwort"), "");
        SaveKeyboardShortcut(new(GroupCommand.Assist.KeyId("Fellwort", "Cleric"), "Fellwort"), "");
        SaveKeyboardShortcut(new(GroupCommand.Assist.KeyId("Fellwort", "Shaman"), "Fellwort"), "");
        AssistPanel.Overrides.IsExpanded = false;
        var scroll = (C.ScrollViewer)ShortcutPreferencePanel.Child;
        FollowPanel.BringIntoView(); Settle();
        RenderSettings(Path.Combine(directory, "persona-overrides.png"));
        double previousWidth = Width;
        Width = MinWidth; Settle(); FollowPanel.BringIntoView(); Settle();
        RenderSettings(Path.Combine(directory, "persona-overrides-compact.png"));
        Width = previousWidth;
        Toggle("Shaman");
        check(Key(10) == "Ctrl+Shift+T" && Key(2) == "Alt+2", "Unchecking one persona preserves its siblings and restores the default.");
        Toggle("Any class");
        check(Key(10) is null && Key(2) == "Alt+2" && Row().IsExpanded, "Removing the default keeps independent persona keys.");
        Toggle("Cleric");
        check(Key(2) is null, "Clearing all overrides restores automatic detection.");
        FollowPanel.Overrides.IsExpanded = false;
        scroll.ScrollToTop();
        team = original;
        ShowGroupRows();
    }

    private void RenderSettings(string path)
    {
        var root = (W.FrameworkElement)Content;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, M.PixelFormats.Pbgra32);
        bitmap.Render(root); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var file = File.Create(path); encoder.Save(file);
    }
}

public partial class SpellOverlayManagerWindow
{
    internal void TestMixedPreview(Action<bool, string> check, Action<string> render)
    {
        var compact = OverlayButtonView.Compact;
        var icon = OverlayButtonView.IconOnly;
        var spells = new SpellWatch[] {
            new(100, "Breath of Pustim", IconId: 56, ClickKey: "Alt+4", Alias: "Slow") { View = compact },
            new(101, "Nectar of Pain XIII", IconId: 104, ClickKey: "Alt+2") { View = compact },
            new(102, "Chaotic Venom", IconId: 138, ClickKey: "Alt+3") { View = compact },
            new(103, "Healing", SpellTargetKind.Player, IconId: 131, ClickKey: "Alt+5"),
            new(104, "Staunch Recovery", SpellTargetKind.AlternateAbility, IconId: 129) { View = icon },
            new(105, "Spirit Call", SpellTargetKind.Cooldown, IconId: 150) { View = icon },
            new(106, "Turgur's Swarm", IconId: 84) { View = icon },
            new(107, "Blood of the Wolf", SpellTargetKind.Player, IconId: 46) { View = compact },
            new(108, "Malo", IconId: 122, ClickKey: "Alt+1")
        }.Select(ActionDocks.Identify).ToArray();
        var bar = selected! with { Spells = spells, ActionOrder = spells.Select(s => "a:" + s.ActionId).ToArray() };
        Replace(bar); RefreshRules(); ShowConfigure();
        render("dock-preview-npc");
        check(previewTiles.Count == 7 && previewTiles.Take(3).Select(C.Grid.GetColumn).SequenceEqual(new[]{0,1,2})
            && previewTiles.Skip(3).Take(3).All(t => t.Parent is C.WrapPanel) && C.Grid.GetColumnSpan(previewTiles.Last()) == 3,
            "The NPC preview mixes three compact spells, an icon run and a full-width row.");
        var before = selected!;
        PreviewPlayer.IsChecked = true;
        render("dock-preview-player");
        check(ReferenceEquals(selected, before) && previewTiles.Select(t => ((DockAction)t.Tag).Ability!.SpellId)
            .SequenceEqual(new[]{103,104,105,107}), "Player preview shows player and always-visible spells without editing the bar.");
        PreviewAlways.IsChecked = true;
        render("dock-preview-always");
        check(ReferenceEquals(selected, before) && previewTiles.Select(t => ((DockAction)t.Tag).Ability!.SpellId)
            .SequenceEqual(new[]{104,105}) && AddTargetChoice.SelectedIndex == 2,
            "Always visible isolates cooldown spells and AAs and defaults a new catalog action to that section.");
        PreviewNpc.IsChecked = true;
        MovePreviewAction(((DockAction)previewTiles[2].Tag).Key, 0);
        check(((DockAction)previewTiles[0].Tag).Ability!.SpellId == 102 && selected!.ActionOrder![3] == before.ActionOrder![3]
            && selected.Spells.SequenceEqual(before.Spells), "A preview move changes display order while keeping the hidden player slot and shortcut records.");
    }
    internal static SpellOverlayManagerWindow CreateSettingsFixture(string directory, IUserSettingsStore preferences)
    {
        string path = Path.Combine(directory, "overlays.json");
        SpellOverlayStore.Save(path, new(3, [new("fixture", "Shaman Bar", "Fellwort", [new(100, "Breath of Pustim", ClickKey: "Alt+E"), new(101, "Nectar of Pain XIII", ClickKey: "E")], PersonaClass: "Shaman")]), null);
        var manager = new SpellOverlayManagerWindow(path, userSettings: preferences) { runtimeInitialized = true, nextDiscovery = DateTime.MaxValue };
        manager.DiscoverCharacters = () => new([], []); manager.ReadDockButtons = () => [];
        manager.RequestSpellInput = _ => Task.FromResult<SpellClickReply?>(new(true, "Fixture", false, "fixture"));
        manager.SetCatalog(new SpellNames(new Dictionary<int, string>(), null, null));
        return manager;
    }
    internal void TestSettingsAutoSave(SetupWindow host, Action<bool, string> check)
    {
        SelectRule(0);
        PressRecordSpellKey();
        check(host.IsRecordingKeyboardShortcut && host.KeyRecorder.Current?.Button == AbilityPanel.RecordSpellKey,
            "The spell tab records on the host window and blocks application shortcuts.");
        PressRecordSpellKey();
        check(!host.IsRecordingKeyboardShortcut && AbilityPanel.RecordSpellKey.Content as string == "Alt+E",
            "Cancelling preserves the existing spell shortcut.");
        TestRecordSpellKey("H", System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift);
        check(AbilityPanel.SpellRepeatPanel.Visibility == W.Visibility.Visible && AbilityPanel.SpellRepeatMinimum.Text == "1" && AbilityPanel.SpellRepeatMaximum.Text == "2",
            "A mapped spell starts with the button repeat defaults.");
        AbilityPanel.PreviewView.SelectedIndex = (int)OverlayButtonView.IconOnly;
        AbilityPanel.SpellRepeatMinimum.Text = "4";
        check(AbilityPanel.SpellRepeatError.Visibility == W.Visibility.Visible && selected!.Spells[0].RepeatInterval is null,
            "An incomplete range keeps the previous spell timing while editing.");
        AbilityPanel.SpellRepeatMaximum.Text = ActionSequenceSettings.FormatPauseSeconds(5500);
        check(AbilityPanel.SpellRepeatError.Visibility == W.Visibility.Collapsed && selected!.Spells[0].RepeatInterval == new RepeatInterval(4000,5500),
            "Raising the maximum completes a valid range without resetting the minimum.");
        AbilityPanel.SpellAlias.Text = "Priority spell";
        long deadline = Environment.TickCount64 + 5000;
        while (dirty && Environment.TickCount64 < deadline)
        { Dispatcher.Invoke(() => { }, W.Threading.DispatcherPriority.ContextIdle); Thread.Sleep(10); }
        check(!dirty, "Spell edits save after the debounce without Save & show.");
        var saved = SpellOverlayStore.Load(path).Library.Overlays.Single();
        check(saved.Spells[0].ClickKey == "Ctrl+Shift+H" && saved.Spells[0].Alias == "Priority spell", "Spell overlays support two held modifiers and autosaved aliases.");
        check(saved.Spells[0].View == OverlayButtonView.IconOnly && saved.Spells[1].View != OverlayButtonView.IconOnly,
            "Only the selected spell changes to Icon only and the view survives reload.");
        check(saved.Spells[0].RepeatInterval == new RepeatInterval(4000,5500) && saved.Spells[1].RepeatInterval is null,
            "Autosave persists a custom repeat interval only for the edited spell.");
        AbilityPanel.SpellRepeatMinimum.Text = "0";
        check(FlushAutoSave() && AbilityPanel.SpellRepeatError.Visibility == W.Visibility.Visible &&
            SpellOverlayStore.Load(path).Library.Overlays.Single().Spells[0].RepeatInterval == new RepeatInterval(4000,5500),
            "Invalid edits cannot overwrite saved spell timing.");
        SelectRule(1);
        check(AbilityPanel.SpellRepeatMinimum.Text == "1" && AbilityPanel.SpellRepeatMaximum.Text == "2" && AbilityPanel.SpellRepeatError.Visibility == W.Visibility.Collapsed,
            "Selecting another spell loads independent timing without carrying over a validation error.");
        SelectRule(0);
        check(AbilityPanel.SpellRepeatMinimum.Text == "4" && AbilityPanel.SpellRepeatMaximum.Text == ActionSequenceSettings.FormatPauseSeconds(5500),
            "Reselecting the first spell restores its saved range.");
        var dock = containers.Single();
        OpenContainerSettings(dock);
        DockSettingsToggle.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
        host.UpdateLayout();
        check(DockSettingsToggle.IsVisible && DockInspector.ActualWidth == 36 &&
            W.Automation.AutomationProperties.GetName(DockSettingsToggle) == "Expand Dock Settings",
            $"The dock panel also collapses inside the unified window ({DockInspector.ActualWidth}px, {W.Automation.AutomationProperties.GetName(DockSettingsToggle)}).");
        DockSettingsToggle.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
        host.UpdateLayout();
        check(DockInspectorBody.IsVisible && DockInspector.ActualWidth >= 365, "Reopening the dock panel restores its full editor width.");
        var placement = containerBody.Children.OfType<C.ComboBox>().Single();
        placement.SelectedIndex = 0;
        FlushAutoSave();
        var free = SpellOverlayStore.Load(path).Library.Containers!.Single();
        check(!free.FollowCharacterWindow && free.FreePosition == dock.FreePosition && free.Locked == dock.Locked,
            "Dock placement autosaves while preserving its desktop position and movement lock.");
        placement.SelectedIndex = 1;
        FlushAutoSave();
        check(SpellOverlayStore.Load(path).Library.Containers!.Single().FollowCharacterWindow,
            "The dock can be switched back to following the character window.");
        SelectPreviewColumn("fixture", ColumnView.Actions);
        SelectRule(0);
        var window = floating["fixture"];
        AbilityPanel.SpellAlias.Text = "Breath"; FlushAutoSave();
        check(ReferenceEquals(window, floating["fixture"]), "Autosave preserves the floating window and input registration instead of recreating it.");
        AbilityPanel.NoSpellKey.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
        check(FlushAutoSave() && SpellOverlayStore.Load(path).Library.Overlays.Single().Spells[0] is
            { ClickKey: null, RepeatInterval.MinimumMilliseconds: 4000, RepeatInterval.MaximumMilliseconds: 5500 }
            && AbilityPanel.SpellRepeatPanel.Visibility == W.Visibility.Collapsed, "Do nothing saves a display-only spell without losing its timing.");
        TestRecordSpellKey("E", System.Windows.Input.ModifierKeys.Alt); FlushAutoSave();
        check(AbilityPanel.SpellRepeatMinimum.Text == "4" && AbilityPanel.SpellRepeatMaximum.Text == ActionSequenceSettings.FormatPauseSeconds(5500),
            "Recording again restores the original repeat range.");
        check(SpellOverlayStore.Load(path).Library.Overlays.Single().Spells.Select(s => s.ClickKey).SequenceEqual(["Alt+E", "E"]), "Spell entries also allow E and Alt+E together.");
        OverlayName.Text = "  ";
        check(FlushAutoSave() && SpellOverlayStore.Load(path).Library.Overlays.Single() is { Name: "", Id: "fixture", Spells.Length: 2 }
            && !string.IsNullOrWhiteSpace(selected!.EditorName), "Clearing a spell bar name saves its original ID and spells and leaves it selectable.");
        byte[] baseline = File.ReadAllBytes(path);
        Replace(selected! with { PersonaClass = null });
        check(!FlushAutoSave() && baseline.SequenceEqual(File.ReadAllBytes(path)), "Incomplete overlay settings preserve the last saved library.");
        SetColumnPersonas(["Shaman"]);
        OverlayName.Text = "Shaman Bar"; FlushAutoSave();
        Hide_Click(this, new()); AbilityPanel.SpellAlias.Text = "Breath of Pustim"; FlushAutoSave();
        check(applied.Length == 0 && overlaysHidden && !preferences.Load().SpellOverlaysLoaded, "Editing hidden overlays saves without reopening them.");
        host.ShowHotKeys(); OpenOverlaySettings("fixture");
        check(host.SpellOverlaysTab.IsChecked == true && !IsVisible && selected?.Id == "fixture", "The gear reopens the same combined window on the correct spell overlay.");
        var original = selected!;
        var other = original with { Id = "delete-fixture", Name = "Unselected bar" };
        definitions.Add(other); Dirty(); FlushAutoSave();
        var remove = new C.Button { DataContext = other };
        byte[] beforeDelete = File.ReadAllBytes(path);
        var confirmation = ConfirmOverlayDeletion;
        try
        {
            ConfirmOverlayDeletion = (_, _) => false;
            Delete_Click(remove, new(C.Button.ClickEvent)); FlushAutoSave();
            check(definitions.Count == 2 && beforeDelete.SequenceEqual(File.ReadAllBytes(path)), "Canceling inline overlay deletion leaves the library unchanged.");
            ConfirmOverlayDeletion = (_, _) => true;
            Delete_Click(remove, new(C.Button.ClickEvent)); FlushAutoSave();
            check(selected?.Id == original.Id && definitions.Count == 1 && definitions[0].Id == original.Id
                && SpellOverlayStore.Load(path).Library.Overlays.Length == 1,
                "The inline X deletes its own unselected bar and preserves the selected bar: " + StatusLabel.Text);
            remove.DataContext = selected;
            Delete_Click(remove, new(C.Button.ClickEvent)); FlushAutoSave();
            check(selected is null && !Editor.IsEnabled && SpellOverlayStore.Load(path).Library.Overlays.Length == 0,
                "Deleting the final bar saves an empty library and disables its editor.");
            definitions.Add(original); OverlayList.SelectedItem = original; Dirty(); FlushAutoSave();
        }
        finally { ConfirmOverlayDeletion = confirmation; }
    }
    internal void CloseSettingsFixture() { dirty = false; exiting = true; Close(); }
}
