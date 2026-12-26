using System.Collections.ObjectModel;
using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    internal void ShowStandaloneLibrary(string? buttonId = null)
    {
        ShowHotKeys(); StandaloneLibraryMode.IsChecked = true;
        if (buttonId is null) return;
        LibrarySearch.Clear();
        var button = standaloneDrafts.FirstOrDefault(b => b.Id == buttonId);
        if (button is null) { Status("This button is no longer in the library. Remove its reference from the group.", true); return; }
        ButtonList.SelectedItem = button; ButtonList.ScrollIntoView(button);
    }
    private readonly ObservableCollection<ButtonDraft> standaloneDrafts = [];
    private bool IsStandalone => StandaloneLibraryMode.IsChecked == true;
    private ObservableCollection<ButtonDraft> ActiveDrafts => IsStandalone ? standaloneDrafts : drafts;
    private void ChooseButtonIcon_Click(object sender, W.RoutedEventArgs e)
    {
        if (!IsStandalone || selected is not { } draft || review) return;
        var artwork = EqIconArtwork.Shared;
        var picker = OverlayButtonEditor.CreateIconPicker(this, FloatingThemes.ForAppTheme(settings.Theme), draft.Icon, icon =>
        {
            if (selected != draft)
            {
                Status("This button changed while the picker was open. Reopen it to choose an icon.", true);
                return;
            }
            if (draft.Icon == icon) return;
            draft.SetIcon(icon);
            MarkChanged();
        });
        picker.ShowDialog();
        if (!ReferenceEquals(artwork, EqIconArtwork.Shared)) RefreshButtonIconPreviews();
    }
    private void RefreshButtonIconPreviews()
    {
        foreach (var draft in standaloneDrafts) draft.RefreshIconPreview();
    }
    private void LoadStandaloneLibrary()
    {
        foreach (var saved in StandaloneButtons.Load(profilePath))
        {
            team = TeamEditing.IncludeButtonRecipients(team, saved.Value);
            standaloneDrafts.Add(DraftFromSavedButton(saved));
        }
    }
    private static ButtonDraft DraftFromSavedButton(SavedButton saved)
    {
        var doc = saved.Value;
        return new(doc.AsTeamButton())
        {
            Document = doc, ShowFor = doc.ShowFor, PersonaSpecific = doc.ShowFor.Length > 0, SavedBytes = saved.Bytes,
            FollowCharacterId = doc.FollowCharacterId, Floating = doc.Floating
        };
    }
    internal bool HasPendingButtonEdit(string id) => !closed && standaloneDrafts.Any(d => d.Id == id && d.Dirty);
    internal void ObserveSavedOverlayButton(SavedButton saved)
    {
        if (closed || HasPendingButtonEdit(saved.Value.Id)) return;
        team = TeamEditing.IncludeButtonRecipients(team, saved.Value);
        var old = standaloneDrafts.FirstOrDefault(d => d.Id == saved.Value.Id);
        var updated = DraftFromSavedButton(saved);
        filteringLibrary = true;
        try
        {
            if (old is null) standaloneDrafts.Add(updated);
            else standaloneDrafts[standaloneDrafts.IndexOf(old)] = updated;
        }
        finally { filteringLibrary = false; }
        FilterLibrary();
    }
    private StandaloneButton DocumentFor(ButtonDraft draft) => new(1, draft.Id, draft.Label, team.Characters, team.Personas, draft.Build().Rules, draft.ShowFor, draft.FollowCharacterId, draft.Floating)
    {
        GroupAction = draft.Document?.GroupAction, RepeatAssistCharacters = draft.Document?.RepeatAssistCharacters,
        RepeatAssistLeader = draft.Document?.RepeatAssistLeader,
        Cooldown = draft.Document?.Cooldown, TrackedEffect = draft.Document?.TrackedEffect,
        Extra = draft.Document?.Extra, Icon = draft.Document?.Icon, View = draft.View,
        TargetRequirement = draft.TargetRequirement, StopOnTargetChange = draft.StopOnTargetChange,
        RestoreHotbarPages = draft.RestoreHotbarPages, AllowRepeat = draft.AllowRepeat, RepeatInterval = draft.RepeatInterval
    };
    private void Library_Changed(object sender, W.RoutedEventArgs e)
    {
        if (!initialized) return;
        FilterLibrary(switchLibrary: true);
    }
    private void UpdateLibraryControls()
    {
        ButtonViewChoice.SelectedIndex = (int)(selected?.View ?? OverlayButtonView.Compact);
        LoadButtonVisibility();
        ButtonList.ItemTemplate = (W.DataTemplate)ButtonList.FindResource(IsStandalone ? "ButtonLibraryItem" : "GroupLibraryItem");
        int count = IsStandalone ? standaloneDrafts.Count : groupDrafts.Count;
        AddButtonControl.Content = IsStandalone ? "+ Add button" : "+ Add group";
        AddButtonControl.ToolTip = IsStandalone ? "Create a new button" : "Create a new group";
        bool searching = !string.IsNullOrWhiteSpace(LibrarySearch.Text);
        LibrarySearchPlaceholder.Text = IsStandalone ? "Search buttons…" : "Search groups…";
        W.Automation.AutomationProperties.SetName(LibrarySearch, IsStandalone ? "Search buttons" : "Search groups");
        ClearLibrarySearch.Visibility = searching ? W.Visibility.Visible : W.Visibility.Collapsed;
        DuplicateButtonControl.ToolTip = IsStandalone ? "Copy this button's mappings and visibility. The copy starts with floating display off."
            : "Copy this group's layout using the same saved buttons.";
        LibraryEmptyHint.Text = searching ? IsStandalone ? "No matching buttons" : "No matching groups" : IsStandalone ? "No buttons yet" : "No groups yet";
        LibraryEmptyHint.Visibility = ButtonList.Items.Count == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        ButtonHeading.Text = selected?.Document?.Preset?.Title ?? "Key sequence";
        ChooseButtonIcon.DataContext = selected;
        ChooseButtonIcon.IsEnabled = !review;
        ButtonEditor.Visibility = IsStandalone && selected is not null ? W.Visibility.Visible : W.Visibility.Collapsed;
        GroupEditor.Visibility = !IsStandalone && selectedGroup is not null ? W.Visibility.Visible : W.Visibility.Collapsed;
        EmptyButtonState.Visibility = (IsStandalone ? selected is null : selectedGroup is null) ? W.Visibility.Visible : W.Visibility.Collapsed;
        EmptyHeading.Text = searching ? "No matches" : IsStandalone ? "Create your first button" : "Create a button group";
        EmptyHint.Text = searching ? "Try a button name, character, class, or key combination. Your library is still here."
            : !HasButtonDrafts ? "Choose a group command or make a custom button, then choose where it appears."
            : IsStandalone ? "Configure a button, then float it on its own or place it in a group." : "Choose saved buttons, columns and an independent size.";
        EmptyAddControl.Content = IsStandalone ? "＋  Add button" : "＋  Add group";
        EmptyAddControl.Visibility = searching ? W.Visibility.Collapsed : W.Visibility.Visible;
        EmptyClearSearch.Visibility = searching ? W.Visibility.Visible : W.Visibility.Collapsed;
        SaveControl.Content = IsStandalone ? "Save button" : "Save groups";
        W.Automation.AutomationProperties.SetName(ButtonList, IsStandalone ? "Button library" : "Button groups");
    }
    private void ButtonView_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!initialized || selected is null || ButtonViewChoice.SelectedIndex < 0 || (int)selected.View == ButtonViewChoice.SelectedIndex) return;
        selected.View = (OverlayButtonView)ButtonViewChoice.SelectedIndex; MarkChanged();
    }
    private void SaveStandalone()
    {
        if (review) throw new InvalidOperationException("This review copy cannot save buttons.");
        if (selected is null) return;
        SaveStandaloneDraft(selected);
        libraryChanged = true;
        FlushAutoSave();
    }
    private void SaveStandaloneDraft(ButtonDraft draft)
    {
        var doc = ValidateStandaloneDraft(draft);
        bool isNew = draft.SavedBytes is null;
        draft.SavedBytes = StandaloneButtons.Save(StandaloneButtons.PathFor(profilePath, draft.Id), doc, draft.SavedBytes);
        // A new button starts checked. Existing buttons request connection from the checkbox itself.
        if (isNew && doc.Floating) pendingFloatingButtons.Add(draft.Id);
        draft.Document = doc; draft.Dirty = false;
    }
    private StandaloneButton ValidateStandaloneDraft(ButtonDraft draft)
    {
        if (draft.Document?.GroupAction is null && draft.Rules.Length == 0) throw new InvalidDataException("Add a key, text, group target or hotbar action for at least one character.");
        if (draft.PersonaSpecific && draft.ShowFor.Length == 0)
            throw new InvalidDataException("This button has incomplete saved visibility rules. Reopen its saved configuration.");
        var doc = DocumentFor(draft);
        StandaloneButtons.Validate(doc);
        return doc;
    }
    private void UpdateStandalonePreview()
    {
        ButtonValidationMessage.Text = "";
        ButtonValidationMessage.Visibility = W.Visibility.Collapsed;
        SaveControl.IsEnabled = CanConnectHotkeys = false;
        if (selected is null) { CanConnectHotkeys = !refreshing && !applying && (!HasButtonDrafts || SelectedClients().Length is > 0 and <= 6); return; }
        try
        {
            ValidateStandaloneDraft(selected); var doc = DocumentFor(selected); var active = SelectedClients();
            // Keep route validation even though the redundant send-preview UI is gone.
            _ = StandaloneButtons.Resolve(doc, active);
            SaveControl.IsEnabled = !refreshing && !applying;
            CanConnectHotkeys = SaveControl.IsEnabled && active.Length is > 0 and <= 6;
        }
        catch (Exception error) { ButtonValidationMessage.Text = error.Message; ButtonValidationMessage.Visibility = W.Visibility.Visible; }

        if (review) Status("Review copy. Your saved buttons are unchanged.");
    }
#if !TEAMBAR_PUBLIC_RELEASE
    internal void StandaloneSelfTest()
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));
        Show(); var until = Environment.TickCount64 + 10000;
        while ((refreshing || clients.Count == 0) && Environment.TickCount64 < until) { Settle(); Thread.Sleep(5); }
        StandaloneTests.Check(clients.Count == 2, "Standalone editor discovery failed.");
        StandaloneLibraryMode.IsChecked = true;
        StandaloneTests.Check(EmptyButtonState.Visibility == W.Visibility.Visible, "Empty standalone library needs an add state.");
        AddButton_Click(this, new()); NameField.Text = "Persona action"; AddSequenceKey("5");
        StandaloneTests.Check(SaveControl.IsEnabled && selected?.Document is not null, "Standalone creation failed.");
        StandaloneTests.Check(!selected!.AllowRepeat && SequenceControls.AllowRepeat.IsChecked == false,
            "New Action Buttons start with long press disabled.");
        KeyPickerSelfTest(StandaloneTests.Check);
        SequenceEditorSelfTest(StandaloneTests.Check);
        StandaloneTests.Check(selected!.ShowFor.Length == 0 && !selected.PersonaSpecific, "New buttons must not require a second persona selection.");
        // Simulate a saved button from an older editor: unrelated edits must preserve its existing rules.
        selected.ShowFor = [new(Class: "Cleric"), new(PersonaId: "runa-sk")]; selected.PersonaSpecific = true;
        MarkChanged(); LoadButton();
        string id = selected!.Id; SaveStandalone();
        var savedVisibility = StandaloneButtons.Load(profilePath).Single().Value.ShowFor;
        StandaloneTests.Check(savedVisibility.Length == 2, "The simplified editor lost saved visibility rules.");
        NameField.Text = "Renamed persona action";
        ShowGeneralSettings(true); LightThemeChoice.IsChecked = true; ShowGeneralSettings(false);
        BarLibraryMode.IsChecked = true; StandaloneLibraryMode.IsChecked = true;
        var renamed = StandaloneButtons.Load(profilePath).Single().Value;
        StandaloneTests.Check(selected!.Id == id && selected.Label == "Renamed persona action" && !selected.Dirty
            && selected.ShowFor.SequenceEqual(savedVisibility) && renamed.Label == selected.Label && renamed.ShowFor.SequenceEqual(savedVisibility),
            "Navigating through settings must autosave the rename while preserving existing visibility rules.");
        selected.ShowFor = []; MarkChanged();
        StandaloneTests.Check(!SaveControl.IsEnabled, "Empty persona-specific visibility must not silently become Always.");
        BarLibraryMode.IsChecked = true; StandaloneLibraryMode.IsChecked = true;
        StandaloneTests.Check(!SaveControl.IsEnabled && selected!.PersonaSpecific && ButtonValidationMessage.Visibility == W.Visibility.Visible, "Reload lost invalid conditional draft state or its validation message.");
        selected.ShowFor = savedVisibility; MarkChanged(); SaveStandalone();

        foreach (var client in clients) client.Included = false;
        StandaloneTests.Check(SaveControl.IsEnabled && !CanConnectHotkeys, "Offline standalone save should work without enabling Apply.");
        SaveStandalone(); ReferenceDeletionSelfTest(StandaloneTests.Check);
        StandaloneTests.Check(StandaloneButtons.Load(profilePath).Length == 0 && !File.Exists(StandaloneButtons.PathFor(profilePath, id)),
            "Deleting the last standalone must leave an empty library without restoring archived buttons.");
        foreach (var command in new[] { GroupCommand.Follow, GroupCommand.Assist })
        {
            AddLibraryButton(command); Settle();
            bool assist = command == GroupCommand.Assist;
            StandaloneTests.Check(Sequences.Visibility == W.Visibility.Collapsed &&
                (SequenceControls.Visibility == W.Visibility.Visible) == assist &&
                ButtonGuard.Visibility == W.Visibility.Collapsed && ButtonEffect.Visibility == W.Visibility.Collapsed &&
                ButtonReuse.Visibility == W.Visibility.Collapsed &&
                (ButtonAdvanced.Visibility == W.Visibility.Visible) == assist && ButtonHeading.Text == command.Title &&
                ButtonShortcutRows.Children.Count == (assist ? 2 : 0) &&
                GroupButtonHint.Visibility == W.Visibility.Visible && GroupButtonHint.Text.Contains(command.Title) && SaveControl.IsEnabled,
                "Only Assist among the group commands offers repeat timing, recipients and saved-button shortcuts.");
            NameField.Text = "Group " + command.Name;
            StandaloneTests.Check(!selected!.AllowRepeat && !DocumentFor(selected).CanRepeatOnHold,
                "New Assist and Follow buttons both start as single clicks.");
            if (assist)
            {
                SequenceControls.AllowRepeat.IsChecked = true;
                StandaloneTests.Check(selected.AllowRepeat && DocumentFor(selected).CanRepeatOnHold,
                    "Checking Allow repeat on long press enables the gesture for Assist.");
                RepeatMinimumSeconds.Text = "0";
                StandaloneTests.Check(!SaveControl.IsEnabled, "An invalid Assist repeat range blocks saving.");
                RepeatMinimumSeconds.Text = "2";
                RepeatMaximumSeconds.Text = "4";
                var healer = SettingsDescendants(SequenceControls).OfType<C.CheckBox>()
                    .Single(box => W.Automation.AutomationProperties.GetName(box) == "Repeat Assist for Runa");
                var leaderChoice = SettingsDescendants(SequenceControls).OfType<C.ComboBox>()
                    .Single(box => W.Automation.AutomationProperties.GetName(box) == "Repeat Assist leader");
                StandaloneTests.Check(leaderChoice.SelectedIndex == 0 && SequenceControls.AssistLeader == null &&
                    healer.IsChecked == true && SequenceControls.AssistCharacters == null, "Assist starts from the active character and includes everyone by default.");
                leaderChoice.SelectedItem = "Runa";
                StandaloneTests.Check(healer.Visibility == W.Visibility.Collapsed && selected!.Document?.RepeatAssistLeader == "Runa",
                    "A fixed leader is saved on the draft and omitted from repeat recipients.");
                leaderChoice.SelectedIndex = 0;
                StandaloneTests.Check(healer.Visibility == W.Visibility.Visible && healer.IsChecked == true && selected!.Document?.RepeatAssistLeader == null,
                    "The active-character option restores the original recipient choices.");
                healer.IsChecked = false;
                healer.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, healer));
                leaderChoice.SelectedItem = "Runa";
                LoadButton();
                StandaloneTests.Check(SequenceControls.AssistLeader == "Runa" && SequenceControls.AssistCharacters is ["Fellwort"] && selected!.Dirty,
                    "Refreshing the roster keeps offline choices on the draft.");
            }
            SaveStandalone();
            var preset = StandaloneButtons.Load(profilePath).Single().Value;
            StandaloneTests.Check(preset.Preset == command && preset.Label == NameField.Text && preset.Icon == command.ButtonIcon,
                "Preset, icon and edited label survive the standalone library round trip.");
            if (assist)
            {
                StandaloneTests.Check(preset.CanRepeatOnHold && preset.RepeatAssistLeader == "Runa" && preset.RepeatAssistCharacters is ["Fellwort"] &&
                    preset.RepeatInterval == new RepeatInterval(2000,4000), "The standalone editor persists Assist leader, recipients and timing.");
                SequenceControls.AllowRepeat.IsChecked = false;
                SaveStandalone();
                var singleClick = StandaloneButtons.Load(profilePath).Single().Value;
                StandaloneTests.Check(!singleClick.CanRepeatOnHold && singleClick.CanRepeat && singleClick.RepeatAssistLeader == "Runa" &&
                    singleClick.RepeatAssistCharacters is ["Fellwort"] && singleClick.RepeatInterval == preset.RepeatInterval,
                    "Disabling long press keeps Assist's keyboard repeat options and its saved range.");
            }
            RemoveSelectedLibraryItem();
        }
        EmptyApplySelfTest(StandaloneTests.Check); Close();
    }
#endif
}
