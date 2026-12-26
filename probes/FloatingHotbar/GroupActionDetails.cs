using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

// Group commands share the keyboard shortcut mappings. Keep their editors
// read-only here so a change to a button cannot silently change every other one.
public sealed class GroupActionDetails : C.Border
{
    private readonly C.TextBlock description = Label("Text");
    private readonly C.TextBlock restore = Label("Muted");
    private readonly C.TextBlock path = Label("Muted");
    private readonly C.Button edit = new() { HorizontalAlignment = W.HorizontalAlignment.Left,
        Padding = new(10, 4, 10, 4), MinHeight = 28, Margin = new(0, 6, 0, 0) };
    private readonly C.Expander keys = new() { Header = "Detected keys and overrides", Margin = new(0, 6, 0, 2) };
    private readonly C.StackPanel rows = new();
    private GroupCommand? command;
    private SetupWindow? setup;
    internal string Text => command is null ? "" : $"{description.Text} {path.Text}";

    public GroupActionDetails()
    {
        Visibility = W.Visibility.Collapsed;
        var body = new C.StackPanel();
        Child = body;
        body.Children.Add(ActionEditor.CardHeading("When clicked"));
        body.Children.Add(description);
        body.Children.Add(restore);
        keys.SetResourceReference(C.Control.ForegroundProperty, "Text");
        keys.Content = rows;
        keys.Expanded += (_, _) => ShowKeys();
        body.Children.Add(keys);
        body.Children.Add(path);
        body.Children.Add(edit);
        edit.Click += (_, _) => { if (command is { } action) setup?.OpenGroupActionSettings(action); };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) ShowRestore();
            else keys.IsExpanded = false;
        };
    }

    private static C.TextBlock Label(string color, string text = "")
    {
        var label = new C.TextBlock { Text = text, TextWrapping = W.TextWrapping.Wrap,
            Margin = new(0, 4, 0, 0), FontSize = 12 };
        label.SetResourceReference(C.TextBlock.ForegroundProperty, color);
        return label;
    }

    internal void Load(GroupCommand? preset, SetupWindow? owner = null)
    {
        command = preset;
        setup = owner;
        keys.IsExpanded = false;
        rows.Children.Clear();
        Visibility = preset is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (preset is null) { description.Text = ""; return; }
        description.Text = (preset == GroupCommand.Invite ? "The character you’re playing invites your other connected characters. "
            : "Connected group members in your zone target the character you’re playing if needed. ") + preset.DeliveryHint;
        keys.Visibility = preset == GroupCommand.Invite ? W.Visibility.Collapsed : W.Visibility.Visible;
        ShowRestore();
        // A pencil popover would close on navigation, losing an in-progress edit.
        path.Visibility = owner is null ? W.Visibility.Visible : W.Visibility.Collapsed;
        path.Text = $"Settings → Keyboard Shortcuts → {preset.Title}";
        edit.Visibility = owner is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        edit.Content = $"Edit shared {preset.Name} settings";
        edit.ToolTip = path.Text;
        W.Automation.AutomationProperties.SetHelpText(this, Text);
    }

    private bool RestoreEnabled => command == GroupCommand.Follow &&
        (setup?.GroupPreferences.Restore ?? TeamBarApplication.Current?.RestoreAfterFollow ?? false);

    private void ShowRestore()
    {
        restore.Visibility = command == GroupCommand.Follow ? W.Visibility.Visible : W.Visibility.Collapsed;
        restore.Text = RestoreEnabled
            ? "Return to previous target · On when EQ’s Toggle Last Two Targets key is available."
            : "Return to previous target · Off";
    }

    // Read saved bindings only when requested. Never cache a detected key for execution.
    private void ShowKeys()
    {
        rows.Children.Clear();
        if (command is not { } action) return;
        var bindings = setup?.GroupPreferences.Bindings ?? TeamBarApplication.Current?.GroupActionOverrides ?? [];
        var connected = AppInputSession.Current?.ShortcutClients ?? [];
        // A first button may be created before its input session exists. Also
        // show the characters already discovered by the configuration window.
        var clients = connected.Concat(setup?.GroupActionClients ?? [])
            .Where(c => !c.UserAssigned && c.ClientChannel == "Live")
            .DistinctBy(c => c.ProcessId).OrderBy(c => c.Character.Name);
        bool includeRestore = RestoreEnabled;
        foreach (var client in clients)
        {
            var character = client.Character;
            string? manual = action.Key(bindings, character);
            GroupHotbutton.SavedBindings? saved = null;
            GroupHotbutton.SavedBindings Read() => saved ??= GroupHotbutton.ReadForGroup(client);
            string key = manual is not null ? "Manual override · " + manual : Read().Find(action) switch
            {
                { MissingHotkey: true, Key: null } => "Typed in EQ chat · " + action.TypedInput,
                var detected => "Automatic · " + detected.Detail
            };
            if (includeRestore) key += "\nLast target · " + (Read().LastTargetKey() ?? "No usable key");
            rows.Children.Add(Label("Text", $"{character.Name} · {character.Class}"));
            rows.Children.Add(Label("Muted", key));
        }
        if (rows.Children.Count == 0)
            rows.Children.Add(Label("Muted", "Connect a Live character to check saved EQ keys."));
    }
}

internal sealed partial class TeamBarApplication
{
    internal IReadOnlyList<ShortcutBinding> GroupActionOverrides => groupKeys;
}

public partial class SetupWindow
{
    internal IEnumerable<DetectedClient> GroupActionClients => clients.Select(c => c.Client);
    internal (bool Restore, ShortcutBinding[] Bindings) GroupPreferences =>
        (settings.RestoreAfterFollow, settings.KeyboardBindings);

    internal void OpenGroupActionSettings(GroupCommand action)
    {
        ShowGeneralSettings(true);
        ShortcutPreferences_Click(ShortcutPreferencesNav, new());
        var panel = PanelFor(action);
        Dispatcher.InvokeAsync(() =>
        {
            if (!panel.IsVisible) return;
            panel.RefreshBindings.Focus();
            if (ShortcutPreferencePanel.Child is C.ScrollViewer { Content: W.UIElement content } scroll)
                scroll.ScrollToVerticalOffset(panel.TranslatePoint(new(), content).Y);
            else panel.BringIntoView();
        }, W.Threading.DispatcherPriority.Loaded);
    }
}
