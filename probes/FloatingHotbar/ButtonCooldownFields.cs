using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

// The displayed timer is independent of the keys in the sequence. Browsing
// another character, or losing an EQ connection, must never change the choice.
public sealed class ButtonCooldownFields : C.StackPanel
{
    private readonly C.Expander section = new() { Header = "Reuse timer", Margin = new(0,12,0,0) };
    private readonly C.DockPanel chosen = new() { Margin = new(3,4,3,0), Visibility = W.Visibility.Collapsed };
    private readonly C.TextBlock summary = new() { TextWrapping = W.TextWrapping.Wrap, VerticalAlignment = W.VerticalAlignment.Center };
    private readonly C.Button clear = new() { Content = "Clear timer", Margin = new(6,0,0,0) };
    private readonly C.ComboBox character = new() { MinHeight = 32 };
    private readonly C.ComboBox kind = new() { ItemsSource = new[] { "All", "Spells", "AAs", "Items" }, SelectedIndex = 0, Margin = new(6,0,6,0), MinWidth = 88 };
    private readonly C.Button refresh = new() { Content = "↻", ToolTip = "Refresh characters and abilities", MinWidth = 32 };
    private readonly C.TextBox search = new() { MaxLength = 100, Margin = new(0,5,0,0) };
    private readonly C.TextBlock status = new() { TextWrapping = W.TextWrapping.Wrap, Margin = new(0,4,0,0) };
    private readonly C.StackPanel results = new();
    private Action<ButtonCooldown?>? save;
    private AbilitySnapshot? catalog;
    private int request;
    private bool reviewOnly;
    internal ButtonCooldown? Selection { get; private set; }

    public ButtonCooldownFields()
    {
        C.DockPanel.SetDock(clear, C.Dock.Right);
        chosen.Children.Add(clear);
        chosen.Children.Add(summary);
        summary.SetResourceReference(C.TextBlock.ForegroundProperty, "Accent");
        section.SetResourceReference(C.Control.ForegroundProperty, "Text");
        status.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        var body = new C.StackPanel { Margin = new(3,6,3,0) };
        section.Content = body;
        Children.Add(section);
        Children.Add(chosen);
        body.Children.Add(new C.TextBlock
        {
            Text = "Show one character’s cooldown on this button. Search by spell, AA or item name.",
            TextWrapping = W.TextWrapping.Wrap, Margin = new(0,0,0,5)
        });
        var filter = new C.DockPanel();
        C.DockPanel.SetDock(refresh, C.Dock.Right);
        C.DockPanel.SetDock(kind, C.Dock.Right);
        filter.Children.Add(refresh);
        filter.Children.Add(kind);
        filter.Children.Add(character);
        body.Children.Add(filter);
        body.Children.Add(search);
        body.Children.Add(status);
        body.Children.Add(new C.ScrollViewer { Content = results, MaxHeight = 145, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto });
        W.Automation.AutomationProperties.SetName(character, "Timer character");
        W.Automation.AutomationProperties.SetName(kind, "Timer source type");
        W.Automation.AutomationProperties.SetName(refresh, "Refresh timer sources");
        W.Automation.AutomationProperties.SetName(search, "Search timer sources");
        clear.Click += (_, _) => Choose(null);
        section.Expanded += (_, _) => Refresh();
        section.Collapsed += (_, _) => ResetCatalog();
        refresh.Click += (_, _) => Refresh();
        character.SelectionChanged += (_, _) => ReadCharacter();
        kind.SelectionChanged += (_, _) => Search();
        search.TextChanged += (_, _) => Search();
    }

    internal void Load(ButtonCooldown? value, Action<ButtonCooldown?> changed, bool review)
    {
        save = changed;
        reviewOnly = review;
        section.IsExpanded = false;
        ResetCatalog();
        kind.SelectedIndex = 0;
        search.Clear();
        Show(value);
    }

    private void Show(ButtonCooldown? value)
    {
        Selection = value;
        chosen.Visibility = value is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        summary.Text = value is null ? "" : $"{value.Character} · {Label(value.Target)} · {value.Name}";
    }

    internal void Choose(ButtonCooldown? value)
    {
        section.IsExpanded = false;
        if (value == Selection) return;
        Show(value);
        save?.Invoke(value);
    }

    private void ResetCatalog()
    {
        request++;
        catalog = null;
        results.Children.Clear();
        character.ItemsSource = null;
        refresh.IsEnabled = true;
        search.IsEnabled = kind.IsEnabled = false;
    }

    private async void Refresh()
    {
        var previous = character.SelectedItem as string ?? Selection?.Character;
        ResetCatalog();
        int ticket = request;
        if (reviewOnly || System.ComponentModel.DesignerProperties.GetIsInDesignMode(this))
        {
            status.Text = "Live timers are unavailable in preview.";
            return;
        }
        refresh.IsEnabled = false;
        status.Text = "Checking connected characters…";
        try
        {
            var names = await Task.Run(ButtonCooldownCatalog.Characters);
            if (ticket != request) return;
            refresh.IsEnabled = true;
            character.ItemsSource = names;
            if (names.Length == 0)
            {
                status.Text = "Connect a character and enable game-data reading, then refresh.";
                return;
            }
            character.SelectedItem = names.FirstOrDefault(n => n.Equals(previous, StringComparison.OrdinalIgnoreCase)) ?? names[0];
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
        {
            if (ticket != request) return;
            refresh.IsEnabled = true;
            status.Text = "Couldn’t read connected characters. Try refreshing.";
        }
    }

    private async void ReadCharacter()
    {
        if (character.SelectedItem is not string name) return;
        int ticket = ++request;
        catalog = null;
        results.Children.Clear();
        search.IsEnabled = kind.IsEnabled = false;
        status.Text = $"Reading {name}’s abilities…";
        try
        {
            var snapshot = await Task.Run(() => ButtonCooldownCatalog.Read(name));
            if (ticket != request) return;
            catalog = snapshot;
            search.IsEnabled = kind.IsEnabled = snapshot.Sources.Length > 0;
            Search();
        }
        catch (Exception error) when (GroupCommandRunner.ReadFailure(error))
        {
            if (ticket == request) status.Text = $"Couldn’t read {name}’s abilities. Try refreshing.";
        }
    }

    private static string Label(SpellTargetKind type) => type switch
    {
        SpellTargetKind.Item => "Item", SpellTargetKind.AlternateAbility => "AA", _ => "Spell"
    };

    internal static ButtonCooldown[] Matches(string name, AbilitySnapshot snapshot, string term, SpellTargetKind? filter) =>
        snapshot.Sources
            .Where(a => (filter == null || filter == a.Kind) && a.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
            .DistinctBy(a => (a.Kind, a.Id))
            .OrderByDescending(a => a.Name.StartsWith(term, StringComparison.OrdinalIgnoreCase))
            .ThenBy(a => a.Name).ThenBy(a => a.Id).Take(13)
            .Select(a => new ButtonCooldown(name, a.Kind, a.Id, a.Name)).ToArray();

    private void Search()
    {
        results.Children.Clear();
        if (catalog is null || character.SelectedItem is not string name) return;
        var filter = kind.SelectedIndex switch
        {
            1 => SpellTargetKind.Cooldown, 2 => SpellTargetKind.AlternateAbility,
            3 => SpellTargetKind.Item, _ => (SpellTargetKind?)null
        };
        var matches = Matches(name, catalog, search.Text.Trim(), filter);
        status.Text = matches.Length switch
        {
            0 => catalog.Problem ?? "No matching spells, AAs or items.",
            > 12 => "Showing the first 12 matches. Type more to narrow the list.",
            _ => ""
        };
        foreach (var entry in matches.Take(12))
        {
            var label = $"{entry.Name} · {Label(entry.Target)}";
            var button = new C.Button
            {
                Content = new C.TextBlock { Text = label, TextTrimming = W.TextTrimming.CharacterEllipsis },
                HorizontalContentAlignment = W.HorizontalAlignment.Left, ToolTip = $"{label} · {entry.Id}", Margin = new(0,3,0,0)
            };
            W.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) => Choose(entry);
            results.Children.Add(button);
        }
    }
}
