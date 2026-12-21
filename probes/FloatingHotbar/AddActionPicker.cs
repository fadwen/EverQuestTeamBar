using C = System.Windows.Controls;
using I = System.Windows.Input;
using W = System.Windows;

namespace TeamBar;

internal sealed record ReusableAction(string Name, string Kind, string Summary, string[] Places, string Search,
    Func<W.FrameworkElement> Icon, string? LinkProblem, string? CopyProblem, Action<bool> Choose)
{
    internal static ReusableAction ForButton(StandaloneButton button, string[] places, bool included, Action<bool> choose)
    {
        var info = PickerButtonInfo.From(button, included);
        var summary = string.Join("\n", info.Mappings.Take(3));
        if (info.Mappings.Length > 3) summary += $"\n+ {info.Mappings.Length - 3} more steps";
        return new(info.Name, button.Preset?.Name ?? "Key sequence", summary, places, info.SearchText,
            () => OverlayButtonEditor.IconPreview(button.Icon, 24, "◇"),
            info.Included ? "Already placed here. Choose a copy to configure a second button." : null, null, choose);
    }
}
internal sealed record PickerSpell(int Id, string Name, int Source, string Detail);

// A column and a shared edge use the same chooser. Only columns have a character
// whose spells can be tracked. Search and selection never change a placement.
internal sealed class AddActionPicker : C.StackPanel
{
    internal readonly C.TextBox Search = new() { MaxLength = 100, MinHeight = 32 };
    private readonly C.StackPanel create = new(), results = new(), details = new();
    private readonly C.TextBlock availability = Text("", "Muted");
    private readonly C.Button createTab, existingTab;
    private readonly C.TextBlock placeholder;
    private readonly C.ComboBox? libraryFilter;
    private readonly C.ScrollViewer resultScroll = new() { Focusable = false, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = C.ScrollBarVisibility.Disabled, MaxHeight = 290 };
    private readonly ReusableAction[] saved;
    private readonly Func<string,IEnumerable<PickerSpell>> find;
    private readonly Action<bool,PickerSpell?>? newSpell;
    private bool existing;
    private int limit = 40;
    private ReusableAction? selection;

    internal AddActionPicker(string destination, ReusableAction[] actions,
        Action<GroupCommand?> newButton, Action<bool,PickerSpell?>? newAbility,
        Func<string,IEnumerable<PickerSpell>> findSpells, Action cancel, bool manageLibrary = false)
    {
        saved = actions.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        newSpell = newAbility;
        find = findSpells;
        if (destination.Length > 0) Children.Add(Text(destination, "Accent", true));
        var searchBox = new C.Grid { Margin = new(0,8,0,10) };
        placeholder = Text("", "Muted");
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = W.VerticalAlignment.Center;
        placeholder.Margin = new(10,0,0,0);
        searchBox.Children.Add(Search);
        searchBox.Children.Add(placeholder);
        Children.Add(searchBox);
        var tabs = new C.Primitives.UniformGrid { Columns = 2, Margin = new(0,0,0,8) };
        createTab = Button("Create new", () => Switch(false));
        existingTab = Button("Use existing", () => Switch(true));
        createTab.Margin = new(0,0,3,0);
        existingTab.Margin = new(3,0,0,0);
        tabs.Children.Add(createTab);
        tabs.Children.Add(existingTab);
        Children.Add(tabs);
        if (manageLibrary)
        {
            libraryFilter = new C.ComboBox
            {
                ItemsSource = new[] { "All actions", "Spells", "Alternate abilities", "Key sequences", "Group commands" },
                SelectedIndex = 0, Margin = new(0,0,0,8), MinHeight = 32
            };
            W.Automation.AutomationProperties.SetName(libraryFilter, "Action type");
            libraryFilter.SelectionChanged += (_, _) => ResetResults();
            Children.Add(libraryFilter);
        }
        Children.Add(create);
        if (newSpell != null) create.Children.Add(Option("Spell or AA", "Choose a spell, gem or hotbutton", () => newSpell(false, null)));
        create.Children.Add(Option("Key sequence", "Send keys to characters or personas", () => newButton(null)));
        var group = new C.Primitives.UniformGrid { Columns = 2 };
        foreach (var command in new[] { GroupCommand.Follow, GroupCommand.Assist })
        {
            var button = Button(command.ButtonLabel, () => newButton(command));
            button.Margin = command == GroupCommand.Follow ? new(0,0,3,6) : new(3,0,0,6);
            button.ToolTip = command.ButtonHint;
            group.Children.Add(button);
        }
        create.Children.Add(group);
        if (newSpell != null) create.Children.Add(Option("Display-only tracking", "Watch an effect or timer without sending a key", () => newSpell(true, null)));
        Children.Add(availability);
        resultScroll.Content = results;
        Children.Add(resultScroll);
        Children.Add(details);
        var close = Button("Cancel", cancel);
        close.HorizontalAlignment = W.HorizontalAlignment.Left;
        close.Margin = new(0,10,0,0);
        Children.Add(close);
        Search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = Search.Text.Length == 0 ? W.Visibility.Visible : W.Visibility.Hidden;
            ResetResults();
        };
        Search.KeyDown += (_, e) =>
        {
            if (e.Key is not (I.Key.Down or I.Key.Enter) || I.Keyboard.Modifiers != I.ModifierKeys.None) return;
            if (results.Children.OfType<C.Button>().FirstOrDefault(b => b.IsVisible) is { } first)
            { first.Focus(); e.Handled = true; }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != I.Key.Escape || e.Handled || libraryFilter?.IsDropDownOpen == true) return;
            e.Handled = true;
            cancel();
        };
        Switch(manageLibrary);
    }

    private static C.TextBlock Text(string label, string color, bool bold = false)
    {
        var text = new C.TextBlock { Text = label, TextWrapping = W.TextWrapping.Wrap, FontSize = bold ? 13 : 12,
            FontWeight = bold ? W.FontWeights.SemiBold : W.FontWeights.Normal };
        text.SetResourceReference(C.TextBlock.ForegroundProperty, color);
        return text;
    }

    private static C.Button Button(string name, Action click)
    {
        var button = new C.Button { Content = name, MinHeight = 34, Padding = new(9,6,9,6) };
        W.Automation.AutomationProperties.SetName(button, name);
        button.Click += (_, e) => { e.Handled = true; click(); };
        return button;
    }

    private static C.Button Option(string title, string detail, Action click, W.FrameworkElement? icon = null)
    {
        var button = Button(title, click);
        button.HorizontalContentAlignment = W.HorizontalAlignment.Stretch;
        button.Margin = new(0,0,0,6);
        var content = new C.DockPanel();
        if (icon != null)
        {
            icon.Margin = new(0,0,9,0);
            content.Children.Add(icon);
        }
        var lines = new C.StackPanel();
        lines.Children.Add(Text(title, "Text", true));
        lines.Children.Add(Text(detail, "Muted"));
        content.Children.Add(lines);
        button.Content = content;
        return button;
    }

    private void Switch(bool reuse)
    {
        existing = reuse;
        placeholder.Text = reuse || newSpell == null ? "Search saved actions" : "Search spells, AAs and saved actions";
        W.Automation.AutomationProperties.SetName(Search, placeholder.Text);
        if (libraryFilter != null) libraryFilter.Visibility = reuse ? W.Visibility.Visible : W.Visibility.Collapsed;
        createTab.Content = reuse ? "Create new" : "✓  Create new";
        existingTab.Content = reuse ? "✓  Use existing" : "Use existing";
        W.Automation.AutomationProperties.SetItemStatus(createTab, reuse ? "" : "Selected");
        W.Automation.AutomationProperties.SetItemStatus(existingTab, reuse ? "Selected" : "");
        createTab.SetResourceReference(C.Control.BackgroundProperty, reuse ? "Field" : "KeySurface");
        existingTab.SetResourceReference(C.Control.BackgroundProperty, reuse ? "KeySurface" : "Field");
        createTab.SetResourceReference(C.Control.ForegroundProperty, reuse ? "Text" : "Accent");
        existingTab.SetResourceReference(C.Control.ForegroundProperty, reuse ? "Accent" : "Text");
        if (!reuse && Search.Text.Length > 0) Search.Clear();
        else ResetResults();
    }

    private void ResetResults()
    {
        selection = null;
        limit = 40;
        resultScroll.ScrollToTop();
        Render();
    }

    internal void RefreshSources(string hint)
    {
        availability.Text = hint;
        if (existing || selection != null) return;
        var focused = results.Children.OfType<C.Button>().FirstOrDefault(b => b.IsKeyboardFocused)?.Tag;
        Render();
        if (focused != null)
        {
            var restored = results.Children.OfType<C.Button>().FirstOrDefault(b => Equals(b.Tag, focused));
            if (restored != null) restored.Focus();
            else Search.Focus();
        }
    }

    private bool MatchesType(ReusableAction item) => !existing || (libraryFilter?.SelectedIndex switch
    {
        1 => item.Kind == "Spell",
        2 => item.Kind == "AA",
        3 => item.Kind == "Key sequence",
        4 => item.Kind is "Follow" or "Assist",
        _ => true
    });

    private void Render()
    {
        var query = Search.Text.Trim();
        bool searching = query.Length > 0;
        create.Visibility = !existing && !searching ? W.Visibility.Visible : W.Visibility.Collapsed;
        availability.Visibility = !existing && availability.Text.Length != 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        results.Children.Clear();
        details.Children.Clear();
        resultScroll.MaxHeight = selection == null ? 345 : 174;
        resultScroll.Visibility = existing || searching ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (!existing && !searching) return;
        if (!existing && newSpell != null)
        {
            foreach (var spell in find(query).Take(15))
            {
                var option = Option(spell.Name, spell.Detail, () => newSpell(false, spell));
                option.Tag = spell;
                results.Children.Add(option);
            }
        }
        var matches = saved.Where(s => MatchesType(s) && (!searching || s.Search.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || s.Kind.Contains(query, StringComparison.CurrentCultureIgnoreCase))).Take(limit + 1).ToArray();
        if (matches.Length > 0 && searching && !existing)
            results.Children.Insert(0, ActionEditor.Heading("Saved actions"));
        int at = matches.Length > 0 && searching && !existing ? 1 : 0;
        if (at == 1 && results.Children.Count > 1) results.Children.Insert(1, ActionEditor.Heading("Spells and AAs"));
        foreach (var item in matches.Take(limit))
        {
            var row = Option(item.Name, $"{item.Kind} · {ActionReferences.Summary(item.Places)}",
                () => Select(item), item.Icon());
            row.Tag = item;
            row.ToolTip = string.Join("\n", new[] { item.Summary }.Concat(item.Places));
            if (item == selection)
            {
                row.SetResourceReference(C.Control.BorderBrushProperty, "Accent");
                W.Automation.AutomationProperties.SetItemStatus(row, "Selected");
            }
            results.Children.Insert(at++, row);
        }
        if (matches.Length > limit)
            results.Children.Insert(at, Button("Show more saved actions", () =>
            {
                int firstNew = limit;
                limit += 40;
                Render();
                results.Children.OfType<C.Button>().Where(b => b.Tag is ReusableAction).Skip(firstNew).FirstOrDefault()?.Focus();
            }));
        if (results.Children.Count == 0)
            results.Children.Add(Text(searching ? "No matches. Clear the search to browse actions." :
                saved.Length == 0 ? "No saved actions yet. Choose Create new to start." : "No saved actions of this type.", "Muted"));
        if (selection is { } current) ShowDetails(current);
    }

    private void Select(ReusableAction item)
    {
        if (libraryFilter != null) { item.Choose(false); return; }
        selection = item;
        Render();
        var choice = details.Children.OfType<C.Button>().FirstOrDefault(b => b.IsEnabled)
            ?? results.Children.OfType<C.Button>().FirstOrDefault(b => ReferenceEquals(b.Tag, item));
        choice?.Focus();
        details.BringIntoView();
    }

    private void ShowDetails(ReusableAction item)
    {
        var title = ActionEditor.Heading(item.Name + " · " + item.Kind);
        title.Margin = new(0,8,0,4);
        details.Children.Add(title);
        details.Children.Add(Text(item.Summary, "Text"));
        var usage = ActionUsage.Locations(item.Places);
        usage.IsExpanded = item.Places.Length > 0;
        details.Children.Add(usage);
        var link = Button("Add linked action", () => item.Choose(false));
        link.IsEnabled = item.LinkProblem == null;
        var copy = Button("Make independent copy", () => item.Choose(true));
        copy.IsEnabled = item.CopyProblem == null;
        copy.Margin = new(0,5,0,5);
        details.Children.Add(link);
        details.Children.Add(copy);
        if (item.LinkProblem != null) details.Children.Add(Text(item.LinkProblem, "Accent"));
        details.Children.Add(Text("Linked actions share edits. Copies have their own settings. Size and compact labels stay local.", "Muted"));
    }
}

internal sealed class ActionUsage : C.StackPanel
{
    internal ActionUsage(string[] places, Action detach)
    {
        if (places.Length < 2) return;
        var usage = Locations(places);
        usage.IsExpanded = true;
        Children.Add(usage);
        var copy = new C.Button { Content = "Make independent here", HorizontalAlignment = W.HorizontalAlignment.Left,
            Margin = new(0,0,0,8), Padding = new(10,5,10,5), ToolTip = "Keep this placement and its size. Future edits here affect only this copy." };
        W.Automation.AutomationProperties.SetName(copy, "Make independent here");
        copy.Click += (_, e) => { e.Handled = true; detach(); };
        Children.Add(copy);
    }

    internal static C.Expander Locations(string[] places)
    {
        var text = new C.TextBlock { Text = string.Join("\n", places), TextWrapping = W.TextWrapping.Wrap, Margin = new(6,5,0,0) };
        text.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        var summary = new C.Expander { Header = ActionReferences.Summary(places), Margin = new(0,6,0,8),
            IsEnabled = places.Length > 0, Content = new C.ScrollViewer { Content = text, MaxHeight = 96, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto } };
        summary.SetResourceReference(C.Control.ForegroundProperty, "Text");
        summary.ToolTip = places.Length == 0 ? "Unused action" : text.Text;
        return summary;
    }
}
