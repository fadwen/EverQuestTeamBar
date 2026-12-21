using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SetupWindow
{
    private bool NeedsKeyboardSession => settings.MouseSharing.Enabled || settings.Sharing.Enabled || settings.Sharing.ShowCharacterIcons ||
        settings.KeyboardBindings.Any(b => KeyboardShortcuts.IsSwitch(b.Action) ||
            KeyboardShortcuts.IsSharingToggle(b.Action) || GroupCommand.FromTrigger(b.Action) != null ||
            b.Action.StartsWith(KeyboardShortcuts.ProfilePrefix(profilePath), StringComparison.Ordinal));

    private string[] ShortcutNames() => clients.Select(c => c.Client.Character.Name)
        .Concat((AppInputSession.Current?.ShortcutClients ?? []).Select(c => c.Character.Name))
        .Concat(team.Characters.Select(c => c.Name))
        .Concat(settings.KeyboardBindings.Where(b => KeyboardShortcuts.IsSwitch(b.Action))
            .Select(b => b.Action[KeyboardShortcuts.Switch.Length..]))
        .Concat(settings.Sharing.Excluded).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    private ShortcutChoice[] CurrentShortcutChoices()
    {
        string prefix = KeyboardShortcuts.ProfilePrefix(profilePath);
        return KeyboardShortcuts.PageChoices
            .Concat(ShortcutNames().Select(name => new ShortcutChoice(KeyboardShortcuts.SwitchTo(name), "Switch to " + name)))
            .Concat(standaloneDrafts.SelectMany(d => KeyboardShortcuts.ButtonChoices(prefix, d.Id, d.ManagementName))).ToArray();
    }

    private void ApplyShortcuts()
    {
        if (review) return;
        TeamBarApplication.Current?.ApplyPassThroughSettings(settings);
        if (NeedsKeyboardSession) { restoreFloatingPending = true; TryConnectFloating(); }
    }

    private void ShowButtonShortcuts(bool refreshFeedback = true)
    {
        ButtonShortcutRows.Children.Clear();
        if (refreshFeedback) ButtonShortcutFeedback.Text = "";
        if (!IsStandalone || selected is null || selected.Document?.CanRepeat == false) return;
        var choices = KeyboardShortcuts.ButtonChoices(KeyboardShortcuts.ProfilePrefix(profilePath), selected.Id, selected.ManagementName);
        foreach (var choice in choices) AddKeyRow(ButtonShortcutRows, choice);
        if (refreshFeedback) ButtonShortcutFeedback.Text = ShortcutOverlap(settings.KeyboardBindings, choices.Select(c => c.Id).ToArray());
    }

    private void RemoveButtonShortcuts(string id)
    {
        var ids = KeyboardShortcuts.ButtonChoices(KeyboardShortcuts.ProfilePrefix(profilePath), id, "")
            .Select(c => c.Id).ToHashSet();
        if (!settings.KeyboardBindings.Any(b => ids.Contains(b.Action))) return;
        var bindings = settingsStore.UpdateKeyboardBindings(existing => existing.Where(b => !ids.Contains(b.Action)).ToArray());
        settings = settings with { KeyboardBindings = bindings };
        settings = settingsStore.Load();
        if (!review) TeamBarApplication.Current?.ApplyPassThroughSettings(settings);
    }

    private string ShortcutOverlap(ShortcutBinding[] bindings, params string[] actions)
    {
        var prefix = KeyboardShortcuts.ProfilePrefix(profilePath);
        var triggers = bindings.Where(b => KeyboardShortcuts.Applies(b.Action, prefix) &&
            (actions.Length == 0 || actions.Contains(b.Action))).Select(b => SpellOverlayKey.Parse(b.Chord)).ToHashSet();
        var overlaps = triggers.Select(k => SpellOverlayKey.Format(k.Key, k.Modifiers))
            .Where(settings.Sharing.Shares).ToArray();
        if (overlaps.Length == 0) return "";
        var label = overlaps.Length > 5 ? $"{overlaps.Length} matching keys" : string.Join(", ", overlaps);
        return label + " · Assigned shortcuts take priority during gameplay.";
    }

    private void ShowKeySharingPage()
    {
        KeyRecorder.Stop();
        try
        {
            if (!review) settings = settingsStore.Load();
            SharingShortcutFeedback.Text = "";
            ShowSharingToggle();
            ShowSharingRows();
            ShowKeyboardShortcutStatus(TeamBarApplication.Current?.KeyboardShortcutStatus ?? "");
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error) || error is System.Text.Json.JsonException)
        { SharingShortcutFeedback.Text = error.Message; }
    }

    private void ShowSharingToggle()
    {
        SharingToggleRow.Children.Clear();
        AddKeyRow(SharingToggleRow, KeyboardShortcuts.PageChoices.Single(choice => choice.Id == KeyboardShortcuts.Sharing));
    }

    private void ShowSharingCharacters()
    {
        SharingCharacters.Children.Clear();
        foreach (string name in ShortcutNames())
        {
            var include = new C.CheckBox { Content = name, IsChecked = settings.Sharing.Includes(name), Margin = new(0, 0, 18, 6) };
            include.Click += (_, _) => SaveSharing(settings.Sharing.WithIncluded(name, include.IsChecked == true));
            SharingCharacters.Children.Add(include);
        }
        SharingEmpty.Visibility = SharingCharacters.Children.Count == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
    }

    private void ShowSharingRows()
    {
        var sharing = settings.Sharing;
        ShareKeys.IsChecked = sharing.Enabled;
        AllowToggleInChat.IsChecked = sharing.AllowToggleInChat;
        ShowSharingBadge.IsChecked = sharing.ShowIndicator;
        ShowCharacterKeyIcons.IsChecked = sharing.ShowCharacterIcons;
        SharingWarning.Text = ShortcutOverlap(settings.KeyboardBindings);
        ShowSharingCharacters();
        ShareAll.IsChecked = sharing.Mode == KeySharingMode.All;
        ShareWhiteList.IsChecked = sharing.Mode == KeySharingMode.WhiteListOnly;
        ShareExceptBlacklist.IsChecked = sharing.Mode == KeySharingMode.AllExceptBlacklist;
        SharingModeHint.Text = sharing.Mode switch
        {
            KeySharingMode.All => "Share every supported key, including Shift, Ctrl and Alt combinations.",
            KeySharingMode.AllExceptBlacklist => "Share every supported key except the exact combinations listed below.",
            _ => "Share only the exact combinations listed below."
        };
        SharingKeyEditor.Visibility = sharing.Mode == KeySharingMode.All ? W.Visibility.Collapsed : W.Visibility.Visible;
        bool blocking = sharing.Mode == KeySharingMode.AllExceptBlacklist;
        if (KeyRecorder.Current?.Button != AddSharedKey) AddSharedKey.Content = blocking ? "+ Block key" : "+ Add key";
        ResetSharedKeys.Content = blocking ? "Clear blacklist" : "Reset to default";
        ResetSharedKeys.IsEnabled = !blocking || sharing.Blacklist.Length > 0;
        SharingKeys.Children.Clear();
        foreach (var key in sharing.EditableKeys)
        {
            var remove = new C.Button { Content = key + "  ×", ToolTip = "Remove " + key,
                Padding = new(9, 4, 9, 4), Margin = new(0, 0, 5, 6) };
            W.Automation.AutomationProperties.SetName(remove, "Remove " + key);
            remove.Click += (_, _) => SaveSharing(sharing.WithEditedKeys(sharing.EditableKeys.Where(k => k != key).ToArray()));
            SharingKeys.Children.Add(remove);
        }
    }

    private void SharingMode_Click(object sender, W.RoutedEventArgs e)
    {
        var mode = sender == ShareAll ? KeySharingMode.All :
            sender == ShareExceptBlacklist ? KeySharingMode.AllExceptBlacklist : KeySharingMode.WhiteListOnly;
        if (mode == settings.Sharing.Mode) return;
        KeyRecorder.Stop();
        SaveSharing(settings.Sharing with { Mode = mode });
    }

    private void ShareKeys_Click(object sender, W.RoutedEventArgs e) => SaveSharing(settings.Sharing with
        {
            Enabled = ShareKeys.IsChecked == true, ShowIndicator = ShowSharingBadge.IsChecked == true,
            AllowToggleInChat = AllowToggleInChat.IsChecked == true,
            ShowCharacterIcons = ShowCharacterKeyIcons.IsChecked == true
        });

    private void AddSharedKey_Click(object sender, W.RoutedEventArgs e) => KeyRecorder.Start((C.Button)sender, key =>
    {
        var list = settings.Sharing.EditableKeys;
        if (list.Any(k => SpellOverlayKey.Parse(k) == SpellOverlayKey.Parse(key)))
        { SharingWarning.Text = key + " is already in the list."; return; }
        SaveSharing(settings.Sharing.WithEditedKeys([.. list, key]));
    });

    private void ResetSharedKeys_Click(object sender, W.RoutedEventArgs e) =>
        SaveSharing(settings.Sharing.WithEditedKeys(settings.Sharing.Mode == KeySharingMode.AllExceptBlacklist ? [] : new KeySharing().Keys));

    internal void SharingChanged(KeySharing sharing)
    {
        settings = settings with { Sharing = sharing };
        if (KeySharingView.Visibility == W.Visibility.Visible) ShowSharingRows();
        if (ButtonEditor.IsVisible) ShowButtonShortcuts();
        if (NeedsKeyboardSession && !review) { restoreFloatingPending = true; TryConnectFloating(); }
    }

    private void SaveSharing(KeySharing sharing)
    {
        try
        {
            if (review) settings = PassThroughSettings.Keys(settings, sharing);
            else { settingsStore.SaveSharing(sharing); settings = settingsStore.Load(); }
            ApplyShortcuts();
            ShowSharingRows();
            ShowPassThroughLink();
            ShareMouse.IsChecked = settings.MouseSharing.Enabled;
            ShowButtonShortcuts();
            ShowKeyboardShortcutStatus(TeamBarApplication.Current?.KeyboardShortcutStatus ?? "");
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error) || error is System.Text.Json.JsonException)
        { ShowSharingRows(); SharingWarning.Text = error.Message; }
    }
}
