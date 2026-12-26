using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SetupWindow
{
    internal ShortcutRecorder KeyRecorder { get; }
    internal bool IsRecordingKeyboardShortcut => KeyRecorder.IsBusy;
    private bool groupRowsStale;
    private bool ChoosingGroupKey => FollowPanel.KeyRows.Children.OfType<PersonaKeyAccordion>()
        .Concat(AssistPanel.KeyRows.Children.OfType<PersonaKeyAccordion>()).Any(row => row.ChoosingKey);

    // A background refresh rebuilds the rows. Wait while a key is being chosen,
    // then catch up when the picker closes without Use.
    private void RefreshGroupRows()
    {
        if (ChoosingGroupKey) groupRowsStale = true;
        else ShowGroupRows();
    }

    private void InitializeKeyboardShortcuts()
    {
        foreach (var panel in new[] { FollowPanel, AssistPanel })
            panel.KeyRows.AddHandler(C.Primitives.ToggleButton.UncheckedEvent, new W.RoutedEventHandler((_, _) =>
                Dispatcher.InvokeAsync(() => { if (groupRowsStale && !ChoosingGroupKey) ShowGroupRows(); })));
        FollowPanel.Configure(GroupCommand.Follow, RefreshBindings_Click);
        FollowPanel.Restore.Visibility = W.Visibility.Visible;
        FollowPanel.Restore.IsChecked = settings.RestoreAfterFollow;
        FollowPanel.Restore.IsEnabled = !review;
        FollowPanel.Restore.Click += (_, _) =>
        {
            bool enabled = FollowPanel.Restore.IsChecked == true;
            try
            {
                if (review) return;
                settingsStore.SaveRestoreAfterFollow(enabled);
                settings = settings with { RestoreAfterFollow = enabled };
                if (TeamBarApplication.Current is { } host) host.RestoreAfterFollow = enabled;
                ShowGroupRows();
            }
            catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
            {
                FollowPanel.Restore.IsChecked = settings.RestoreAfterFollow;
                FollowPanel.ShowStatus(error.Message);
            }
        };
        if (!review && TeamBarApplication.Current is { } app) app.RestoreAfterFollow = settings.RestoreAfterFollow;
        AssistPanel.Configure(GroupCommand.Assist, RefreshBindings_Click);
        InvitePanel.Configure(GroupCommand.Invite, RefreshBindings_Click);
        try { if (!review) TeamBarApplication.Current?.ApplyPassThroughSettings(settings); }
        catch (System.ComponentModel.Win32Exception error) { ShortcutStatus.Text = error.Message; }
    }

    private void ShortcutPreferences_Click(object sender, W.RoutedEventArgs e)
    {
        FlushAutoSave();
        ShowPreferencePage(PreferencePage.Shortcuts);
        try
        {
            settings = settingsStore.Load();
            ShowKeyboardShortcutStatus(TeamBarApplication.Current?.KeyboardShortcutStatus ?? "");
            foreach (var command in GroupCommand.All)
                PanelFor(command).ShowStatus(TeamBarApplication.Current?.GroupStatus(command) ?? "");
            ShowShortcutRows();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        { SettingsFeedback.Text = error.Message; }
    }

    internal void ShowKeyboardShortcutStatus(string status)
    {
        ShortcutStatus.Text = status == "Keyboard shortcuts ready" ? "" : status;
        SharingStatus.Text = ShortcutStatus.Text;
    }

    private GroupShortcutPanel PanelFor(GroupCommand command) => command == GroupCommand.Assist ? AssistPanel
        : command == GroupCommand.Invite ? InvitePanel : FollowPanel;

    internal void ShowGroupShortcutStatus(GroupCommand command, string status) => PanelFor(command).ShowStatus(status);

    private async void RefreshBindings_Click(object sender, W.RoutedEventArgs e)
    {
        await RefreshClients(background: true);
        if (!closed && ShortcutPreferencePanel.IsVisible) ShowGroupRows();
    }

    private void ShowShortcutRows()
    {
        KeyRecorder.Stop();
        ShortcutRows.Children.Clear();
        ShowSwitchRows();
        foreach (var command in GroupCommand.All) PanelFor(command).TriggerRows.Children.Clear();
        foreach (var choice in KeyboardShortcuts.PageChoices.Where(c => !KeyboardShortcuts.IsSharingToggle(c.Id)))
            if (GroupCommand.FromTrigger(choice.Id) is { } group)
                PanelFor(group).RecordTrigger = AddKeyRow(PanelFor(group).TriggerRows, choice);
            else AddKeyRow(ShortcutRows, choice);
        ShowGroupRows();
    }

    private void ShowSwitchRows()
    {
        SwitchRows.Children.Clear();
        foreach (string name in ShortcutNames())
            AddKeyRow(SwitchRows, new(KeyboardShortcuts.SwitchTo(name), "Switch to " + name));
        if (SwitchRows.Children.Count == 0)
            SwitchRows.Children.Add(new C.TextBlock { Text = "Connect a character to record a switch shortcut." });
    }

    private sealed record GroupDisplay(string Character, string Class, string Name, string Caption,
        string Bar, string Position, string? Key, string Source, string? Issue, string RestoreKey = "")
    {
        internal static GroupDisplay For(GroupCommand command, CharacterIdentity character, GroupHotbutton detected, string? manual)
        {
            var slot = detected.Slot;
            bool typed = manual is null && detected is { MissingHotkey: true, Key: null };
            string? input = manual ?? detected.Key ?? (typed ? command.TypedInput : null);
            string caption = typed ? "No hotkey" : slot is { Lines: > 1 } ? $"Runs all {slot.Lines} lines" : "";
            if (slot is not null && detected.SocialName is { } social && social != slot.Label)
                caption = string.IsNullOrEmpty(caption) ? $"Social · {social}" : $"{social} · {caption}";
            string source = typed ? "Typed in EQ chat" : manual is not null ? "Manual override" : detected.Switch is { } change
                ? $"Select {change.SelectKey} · Restore {change.RestoreKey}" : "";
            if (manual is not null && detected.Key is not null && detected.Key != manual)
                source += $"\nEQ · {detected.Key}";
            return new(character.Name, character.Class, slot?.Label ?? detected.SocialName ?? "—", caption,
                slot is null ? "—" : $"Hotbar {slot.Bar}", slot is null ? "" : $"Page {slot.Page} · Button {slot.Button}",
                input, source, input is null ? detected.Detail : null);
        }
    }

    private void ShowGroupRows()
    {
        groupRowsStale = false;
        if (KeyRecorder.Current?.Choice is { } choice && GroupCommand.IsOverride(choice.Id))
            KeyRecorder.Stop();
        var connected = clients.Select(c => c.Client).Concat(AppInputSession.Current?.ShortcutClients ?? [])
            .Where(c => !c.UserAssigned).DistinctBy(c => c.ProcessId).OrderBy(c => c.Character.Name)
            .Select(c => (c.Character, Bindings: GroupHotbutton.ReadForGroup(c))).ToArray();
        ShowGroupRows(GroupCommand.Follow, FollowPanel, connected);
        ShowGroupRows(GroupCommand.Assist, AssistPanel, connected);
    }

    private void ShowGroupRows(GroupCommand command, GroupShortcutPanel panel,
        (CharacterIdentity Character, GroupHotbutton.SavedBindings Bindings)[] connected)
    {
        var expanded = panel.KeyRows.Children.OfType<PersonaKeyAccordion>().Where(row => row.IsExpanded)
            .Select(row => row.Character).ToHashSet(StringComparer.OrdinalIgnoreCase);
        panel.KeyRows.Children.Clear();
        panel.Detections.ItemsSource = connected.Select(c => GroupDisplay.For(command, c.Character, c.Bindings.Find(command),
            command.Key(settings.KeyboardBindings, c.Character)) with
            {
                RestoreKey = command == GroupCommand.Follow && settings.RestoreAfterFollow
                    ? "Last target · " + (c.Bindings.LastTargetKey() ?? "No usable key") : ""
            }).ToArray();
        var known = connected.Select(c => (c.Character.Name, Class: (string?)c.Character.Class));
        var profiles = team.Characters.SelectMany(character =>
            team.Personas.Where(p => p.CharacterId == character.Id).Select(p => p.Class).Append(null)
                .Select(persona => (character.Name, Class: persona)));
        var saved = settings.KeyboardBindings.Where(b => command.OwnsKey(b.Action))
            .Select(b => b.Action.Split(':')).Where(parts => parts.Length == 3)
            .Select(parts => (Name: parts[1], Class: parts[2] == "*" ? null : parts[2]));
        foreach (var character in known.Concat(profiles).Concat(saved).GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            string name = character.Key;
            ShortcutChoice Choice(string? persona) => new(command.KeyId(name, persona),
                name + " · " + (persona ?? "Any class"));
            panel.KeyRows.Children.Add(new PersonaKeyAccordion(name, character.Select(c => c.Class).OfType<string>(),
                persona => settings.KeyboardBindings.FirstOrDefault(b => b.Action == Choice(persona).Id)?.Chord,
                (persona, button, restore) => RecordShortcut(Choice(persona), button, restore),
                (persona, chord) => { KeyRecorder.Stop(); SaveKeyboardShortcut(Choice(persona), chord); },
                persona => SaveKeyboardShortcut(Choice(persona), ""), "Automatic")
                { IsExpanded = expanded.Contains(name) });
        }
        if (panel.KeyRows.Children.Count == 0)
            panel.KeyRows.Children.Add(new C.TextBlock { Text = $"Connect characters in Action Buttons to assign their {command.Name} keys." });
    }

    private C.Button AddKeyRow(C.StackPanel panel, ShortcutChoice choice) =>
        AddShortcutRow(panel, choice, settings.KeyboardBindings, button => RecordShortcut(choice, button),
            () => SaveKeyboardShortcut(choice, ""));

    // Returns the button that records the key.
    internal static C.Button AddShortcutRow(C.StackPanel panel, ShortcutChoice choice, ShortcutBinding[] bindings,
        Action<C.Button> record, Action clearShortcut)
    {
        var binding = bindings.SingleOrDefault(b => b.Action == choice.Id);
        var row = new C.DockPanel { Margin = new(0, 0, 0, 6) };
        var clear = new C.Button { Content = "Clear", IsEnabled = binding is not null, Margin = new(8, 0, 0, 0),
            MinHeight = 32, Padding = new(15, 5, 15, 5) };
        C.DockPanel.SetDock(clear, C.Dock.Right);
        clear.Click += (_, _) => clearShortcut();
        row.Children.Add(clear);
        var key = new C.Button { Content = binding?.Chord ?? "Record", MinWidth = 125, MinHeight = 32, Padding = new(15, 5, 15, 5) };
        C.DockPanel.SetDock(key, C.Dock.Right);
        key.Click += (_, _) => record(key);
        W.Automation.AutomationProperties.SetName(key, "Record " + choice.Label);
        W.Automation.AutomationProperties.SetName(clear, "Clear " + choice.Label);
        row.Children.Add(key);
        var description = new C.StackPanel { VerticalAlignment = W.VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
        var label = new C.TextBlock { Text = choice.IsButton ? (choice.Id.Contains(":run:") ? "Activate shortcut" : "Toggle repeat shortcut") : choice.Label, TextWrapping = W.TextWrapping.Wrap };
        if (GroupCommand.FromTrigger(choice.Id) != null)
        {
            label.FontSize = 18;
            label.FontWeight = W.FontWeights.SemiBold;
            label.SetResourceReference(C.TextBlock.ForegroundProperty, "Accent");
        }
        description.Children.Add(label);
        row.Children.Add(description);
        panel.Children.Add(row);
        return key;
    }

    internal void ReloadActionShortcuts()
    {
        settings = settingsStore.Load();
        ShowButtonShortcuts();
        ApplyShortcuts();
    }

    private void RecordShortcut(ShortcutChoice choice, C.Button button, Action? restore = null)
        => KeyRecorder.Start(button, chord => SaveKeyboardShortcut(choice, chord), restore, choice);

    private void SaveKeyboardShortcut(ShortcutChoice choice, string chord)
    {
        try
        {
            string prefix = KeyboardShortcuts.ProfilePrefix(profilePath);
            var bindings = settingsStore.UpdateKeyboardBindings(existing => KeyboardShortcuts.Change(
                existing, prefix, new(choice.Id, chord), CurrentShortcutChoices()));
            settings = settingsStore.Load();
            ApplyShortcuts();
            if (choice.IsButton) ButtonShortcutFeedback.Text = ShortcutOverlap(bindings, choice.Id);
            if (KeyboardShortcuts.IsSharingToggle(choice.Id)) SharingShortcutFeedback.Text = MouseShortcutFeedback.Text = "";
            SettingsState.Text = "";
            SettingsState.SetResourceReference(C.TextBlock.ForegroundProperty, "Success");
            SettingsFeedback.Text = "";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or System.ComponentModel.Win32Exception)
        {
            if (choice.IsButton) ButtonShortcutFeedback.Text = error.Message;
            if (KeyboardShortcuts.IsSharingToggle(choice.Id)) SharingShortcutFeedback.Text = MouseShortcutFeedback.Text = error.Message;
            else
            {
                SettingsState.Text = "Check the shortcut";
                SettingsState.SetResourceReference(C.TextBlock.ForegroundProperty, "Error");
                SettingsFeedback.Text = error.Message;
            }
        }
        if (choice.IsButton) ShowButtonShortcuts(false);
        else if (KeyboardShortcuts.IsSharingToggle(choice.Id))
        {
            ShowSharingToggle(); ShowMouseSharingToggle(); ShowPassThroughLink();
            ShareKeys.IsChecked = settings.Sharing.Enabled; ShareMouse.IsChecked = settings.MouseSharing.Enabled;
            SharingWarning.Text = ShortcutOverlap(settings.KeyboardBindings);
        }
        else { ShowShortcutRows(); ShowButtonShortcuts(); }
    }
}
