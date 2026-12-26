using C = System.Windows.Controls;
using I = System.Windows.Input;
using W = System.Windows;

namespace TeamBar;

internal sealed record ReusableAction(string Name, string Kind, string Summary, string[] Places, string Search,
    Func<W.FrameworkElement> Icon, string? LinkProblem, string? CopyProblem, Action<bool> Choose, bool OpenEditor = false)
{
    internal static ReusableAction ForButton(StandaloneButton button, string[] places, Action configure)
    {
        var info = PickerButtonInfo.From(button, false);
        var summary = string.Join("\n", info.Mappings.Take(3));
        if (info.Mappings.Length > 3) summary += $"\n+ {info.Mappings.Length - 3} more steps";
        return new(info.Name, button.Preset?.Name ?? "Key sequence", summary, places, info.SearchText,
            () => OverlayButtonEditor.IconPreview(button.Icon, 24, "◇"),
            null, null, _ => configure(), OpenEditor: true);
    }
}
internal sealed record PickerSpell(int Id, string Name, int Source, string Detail);

// A column and a shared edge use the same chooser. Only columns have a character
// whose spells can be tracked. Search and selection never change a placement.
internal sealed class AddActionPicker : C.StackPanel
{
    internal readonly C.TextBox Search = new() { MaxLength = 100, MinHeight = 32 };
    private readonly C.StackPanel create = new(), results = new(), details = new(), presets = new();
    private readonly C.Grid searchBox = new() { Margin = new(0,4,0,10) };
    private readonly C.TextBlock availability = Text("", "Muted");
    private readonly C.Button createTab, existingTab;
    private readonly C.TextBlock placeholder;
    private readonly C.ComboBox? libraryFilter;
    private readonly C.ScrollViewer resultScroll = new() { Focusable = false, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = C.ScrollBarVisibility.Disabled, MaxHeight = 290 };
    private readonly ReusableAction[] saved;
    private readonly Func<string,IEnumerable<PickerSpell>> find;
    private readonly Action<bool,PickerSpell?>? newSpell;
    private enum Mode { Choose, Create, Existing }
    private Mode mode;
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
        placeholder = Text("", "Muted");
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = W.VerticalAlignment.Center;
        placeholder.Margin = new(10,0,0,0);
        searchBox.Children.Add(Search);
        searchBox.Children.Add(placeholder);
        var tabs = new C.Primitives.UniformGrid { Columns = 2, Margin = new(0,10,0,8) };
        createTab = Button("Create new", () => Switch(Mode.Create));
        existingTab = Button("Use existing", () => Switch(Mode.Existing));
        createTab.Margin = new(0,0,3,0);
        existingTab.Margin = new(3,0,0,0);
        tabs.Children.Add(createTab);
        tabs.Children.Add(existingTab);
        Children.Add(tabs);
        Children.Add(searchBox);
        if (manageLibrary)
        {
            libraryFilter = new C.ComboBox
            {
                ItemsSource = new[] { "All actions", "Spells", "Alternate abilities", "Key sequences", "Group commands", "Items" },
                SelectedIndex = 0, Margin = new(0,0,0,8), MinHeight = 32
            };
            W.Automation.AutomationProperties.SetName(libraryFilter, "Action type");
            libraryFilter.SelectionChanged += (_, _) => ResetResults();
            Children.Add(libraryFilter);
        }
        Children.Add(create);
        if (newSpell != null) create.Children.Add(Option("Spell, AA or item", "Choose a spell, ability or clickable item", () => newSpell(false, null)));
        create.Children.Add(Option("Key sequence", "Send keys to characters or personas", () => newButton(null)));
        if (newSpell != null) create.Children.Add(Option("Display-only tracking", "Watch an effect or timer without sending a key", () => newSpell(true, null)));
        Children.Add(availability);
        Children.Add(presets);
        var heading = Text("Group commands", "Accent", true);
        heading.Margin = new(0,12,0,4);
        presets.Children.Add(heading);
        presets.Children.Add(Text("Follow and Assist target the character you’re playing when you click. Invite groups your connected characters with that character.", "Text"));
        var group = new C.Primitives.UniformGrid { Columns = GroupCommand.All.Length, Margin = new(-3,9,-3,2) };
        foreach (GroupCommand command in GroupCommand.All)
        {
            var button = Button(command.ButtonLabel, () => newButton(command));
            button.Margin = new(3,0,3,6);
            button.ToolTip = command.ButtonHint;
            group.Children.Add(button);
        }
        presets.Children.Add(group);
        presets.Children.Add(Text("Without an EQ hotkey, Team Bar types /follow or /assist and presses Enter. Invite types /invite with each name. The character’s chat must be clear.", "Muted"));
        presets.Children.Add(Examples());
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
        Switch(manageLibrary ? Mode.Existing : Mode.Choose);
    }

    internal void FocusInitial()
    {
        if (searchBox.Visibility == W.Visibility.Visible) Search.Focus();
        else createTab.Focus();
    }

    private static C.Expander Examples()
    {
        var examples = new C.Expander { Header = "How EQ hotkeys work", Margin = new(0,8,0,0) };
        examples.SetResourceReference(C.Control.ForegroundProperty, "Accent");
        examples.Expanded += (_, _) =>
        {
            if (examples.Content != null) return;
            var body = new C.StackPanel { Margin = new(0,6,0,0) };
            body.Children.Add(Text("Put the command on its own line in an EQ social, place it on a hotbar and assign a key. A mapped key runs every line. Automatic typing sends just the one command.", "Text"));
            foreach (var command in new[] { GroupCommand.Follow, GroupCommand.Assist })
            {
                using var stream = typeof(AddActionPicker).Assembly.GetManifestResourceStream($"TeamBar.Social.{command.Name}.png");
                if (stream == null) { body.Children.Add(Text(command.SocialExample, "Text")); continue; }
                var bitmap = new W.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = W.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                var image = new C.Image { Source = bitmap, MaxWidth = bitmap.PixelWidth, Margin = new(0,8,0,0),
                    HorizontalAlignment = W.HorizontalAlignment.Left, Stretch = W.Media.Stretch.Uniform };
                W.Automation.AutomationProperties.SetName(image, command.Name + " social\n" + command.SocialExample);
                body.Children.Add(image);
            }
            body.Children.Add(Text("Automatic typing requires Screen Detection and Spell Bar Data. If an EQ binding conflicts, check Keyboard Shortcuts.", "Muted"));
            examples.Content = body;
        };
        return examples;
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

    private void Switch(Mode next)
    {
        mode = next;
        bool reuse = next == Mode.Existing, creating = next == Mode.Create;
        searchBox.Visibility = reuse || creating && newSpell != null ? W.Visibility.Visible : W.Visibility.Collapsed;
        placeholder.Text = reuse ? "Search saved actions" : "Search spells, AAs and items";
        W.Automation.AutomationProperties.SetName(Search, placeholder.Text);
        if (libraryFilter != null) libraryFilter.Visibility = reuse ? W.Visibility.Visible : W.Visibility.Collapsed;
        SetTab(createTab, "Create New", creating);
        SetTab(existingTab, "Use Existing", reuse);
        if (Search.Text.Length > 0) Search.Clear();
        else ResetResults();
        if (IsLoaded && searchBox.IsVisible) Search.Focus();

        static void SetTab(C.Button button, string text, bool selected)
        {
            button.Content = selected ? "✓  " + text : text;
            W.Automation.AutomationProperties.SetItemStatus(button, selected ? "Selected" : "");
            button.SetResourceReference(C.Control.BackgroundProperty, selected ? "KeySurface" : "Field");
            button.SetResourceReference(C.Control.ForegroundProperty, selected ? "Accent" : "Text");
        }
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
        if (mode != Mode.Create) return;
        var focused = results.Children.OfType<C.Button>().FirstOrDefault(b => b.IsKeyboardFocused)?.Tag;
        Render();
        if (focused != null)
        {
            var restored = results.Children.OfType<C.Button>().FirstOrDefault(b => Equals(b.Tag, focused));
            if (restored != null) restored.Focus();
            else Search.Focus();
        }
    }

    private bool MatchesType(ReusableAction item) => libraryFilter?.SelectedIndex switch
    {
        1 => item.Kind == "Spell",
        2 => item.Kind == "AA",
        3 => item.Kind == "Key sequence",
        4 => item.Kind is "Follow" or "Assist",
        5 => item.Kind == "Item",
        _ => true
    };

    private void Render()
    {
        var query = Search.Text.Trim();
        bool searching = query.Length > 0;
        bool existing = mode == Mode.Existing;
        create.Visibility = mode == Mode.Create && !searching ? W.Visibility.Visible : W.Visibility.Collapsed;
        presets.Visibility = !existing && !searching ? W.Visibility.Visible : W.Visibility.Collapsed;
        availability.Visibility = mode == Mode.Create && newSpell != null && availability.Text.Length != 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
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
        var matches = existing ? saved.Where(s => MatchesType(s) && (!searching || s.Search.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || s.Kind.Contains(query, StringComparison.CurrentCultureIgnoreCase))).Take(limit + 1).ToArray() : [];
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
            results.Children.Add(row);
        }
        if (matches.Length > limit)
            results.Children.Add(Button("Show more saved actions", () =>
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
        if (libraryFilter != null || item.OpenEditor) { item.Choose(false); return; }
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
