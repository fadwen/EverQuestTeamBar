using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;

namespace TeamBar;

internal static class OverlayButtonIcons
{
    internal sealed record Choice(string? Id, string Label, string Symbol);
    internal static readonly Choice[] Choices =
    [
        new(null, "No icon", "—"), new("swords", "Attack", "⚔"), new("shield", "Defend", "⛨"),
        new("follow", "Follow", "➜"), new("melody", "Melody", "♫"), new("heal", "Heal", "✚"),
        new("star", "Spell", "✦"), new("target", "Target", "◎"), new("flag", "Rally", "⚑"),
        new("heart", "Health", "♥"), new("sun", "Buff", "☀"), new("skull", "Debuff", "☠")
    ];
    internal static string Glyph(string? id) => id is null ? "" : Choices.FirstOrDefault(c => c.Id == id)?.Symbol ?? "";

    // Editors need a way to identify a saved action even when its face has no text.
    internal static string ManagementName(string? label, string? icon, string? shortcut = null)
    {
        if (!string.IsNullOrWhiteSpace(label)) return label;
        string? description = icon switch
        {
            null => null,
            _ when icon.StartsWith("eq:item:", StringComparison.Ordinal) => "Item icon #" + icon[8..],
            _ when icon.StartsWith("eq:spell:", StringComparison.Ordinal) => "Spell icon #" + icon[9..],
            _ => Choices.FirstOrDefault(c => c.Id == icon)?.Label
        };
        if (string.IsNullOrWhiteSpace(shortcut)) return description ?? "Unnamed button";
        return description is null ? shortcut : description + " · " + shortcut;
    }
}

internal partial class OverlayButtonEditor : W.Window
{
    internal bool IsShortcutEditor { get; }
    internal bool HasBeenMovedByUser { get; private set; }
    private W.Point? headerPress;

    private OverlayButtonEditor(FloatingTheme theme, string title, double width, bool shortcutEditor = false)
    {
        InitializeComponent();
        IsShortcutEditor = shortcutEditor;
        if (IsShortcutEditor)
        {
            // Leave transparent space inside the native window for the outer glow.
            EditorChrome.Margin = new(8);
            ShortcutEditHighlight.Apply(EditorOutline);
            EditorOutline.Visibility = W.Visibility.Visible;
            width += EditorChrome.Margin.Left + EditorChrome.Margin.Right;
            EnableHeaderDrag();
        }
        void Color(string key, string hex) => Resources[key] = new M.SolidColorBrush((M.Color)M.ColorConverter.ConvertFromString(hex));
        Color("Surface", theme.Bar); Color("Edge", theme.BarBorder); Color("Text", theme.Text);
        var muted = FloatingPainter.Mix(FloatingThemes.Color(theme.Text), FloatingThemes.Color(theme.Bar), .3f);
        Color("Muted", theme.DetailText ?? $"#{muted.R:X2}{muted.G:X2}{muted.B:X2}");
        Color("Field", theme.Button); Color("Line", theme.ButtonBorder);
        Color("Accent", theme.Accent); Color("HoverSurface", theme.Bar); Color("SelectedOption", theme.Button);
        Color("PopupBorder", theme.BarBorder); Color("PopupSurface", theme.Bar); Color("HoverBorder", theme.Accent);
        Color("Scrollbar", theme.ButtonBorder); Color("ScrollbarHover", theme.Accent);
        var feedback = FloatingPainter.ConflictColor(theme);
        Resources["Feedback"] = new M.SolidColorBrush(M.Color.FromRgb(feedback.R, feedback.G, feedback.B));
        Color("PanelLine", theme.ButtonBorder); Color("KeyBorder", theme.ButtonBorder);
        var key = FloatingPainter.Mix(FloatingThemes.Color(theme.Button), FloatingThemes.Color(theme.Accent), .18f);
        Color("KeySurface", $"#{key.R:X2}{key.G:X2}{key.B:X2}"); Color("KeyText", theme.Text);
        Resources["CheckBorder"] = Resources["Muted"]; Color("OnAccent", theme.Bar);
        Resources["Error"] = Resources["Feedback"];
        Title = title;
        Heading.Text = title;
        Width = width;
        BodyScroll.MaxHeight = Math.Max(220, Math.Min(660, W.SystemParameters.WorkArea.Height - 160));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == I.Key.Escape && !e.Handled && !Recording) { e.Handled = true; DismissPanel(); }
        };
        PreviewMouseDown += (_, e) =>
        {
            if (IsShortcutEditor && EditorDragHandle.IsMouseOver && e.ChangedButton == I.MouseButton.Left) return;
            if (recording?.Button.IsMouseOver != true) StopRecording();
        };
        Deactivated += (_, _) => { StopRecording(); consumedKeys.Clear(); };
        Closed += (_, _) => { StopRecording(); CancelIconWork(); };
    }

    private void EnableHeaderDrag()
    {
        HeaderGrip.Visibility = W.Visibility.Visible;
        EditorDragHandle.Cursor = I.Cursors.SizeAll;
        W.Automation.AutomationProperties.SetHelpText(EditorDragHandle, "Drag to move the shortcut editor.");
        EditorDragHandle.MouseLeftButtonDown += (_, e) =>
        {
            if (EditorDragHandle.CaptureMouse()) headerPress = e.GetPosition(EditorDragHandle);
            e.Handled = true;
        };
        EditorDragHandle.LostMouseCapture += (_, _) => headerPress = null;
        EditorDragHandle.MouseLeftButtonUp += (_, _) => EditorDragHandle.ReleaseMouseCapture();
        EditorDragHandle.MouseMove += (_, e) =>
        {
            if (headerPress is not { } start || e.LeftButton != I.MouseButtonState.Pressed) return;
            var delta = e.GetPosition(EditorDragHandle) - start;
            if (Math.Abs(delta.X) < W.SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < W.SystemParameters.MinimumVerticalDragDistance) return;
            EditorDragHandle.ReleaseMouseCapture();
            e.Handled = true;
            DragShortcutEditor(() =>
            {
                try { DragMove(); }
                catch (InvalidOperationException) when (!IsVisible || I.Mouse.LeftButton == I.MouseButtonState.Released)
                { /* The mouse was released before Windows took over the drag. */ }
            });
        };
    }

    private void DragShortcutEditor(Action moveWindow)
    {
        // DragMove enters a native message loop. Overlay refreshes during it must respect the user's position.
        bool alreadyMoved = HasBeenMovedByUser;
        var origin = new W.Point(Left, Top);
        HasBeenMovedByUser = true;
        try
        {
            moveWindow();
        }
        finally
        {
            HasBeenMovedByUser = alreadyMoved || Left != origin.X || Top != origin.Y;
        }
    }

    internal static W.Window CreatePicker(FloatingTheme theme, SavedButton[] saved, IEnumerable<string> placedIds,
        Action<SavedButton> add, Action create, string title = "Add a button", Action<GroupCommand>? addPreset = null,
        SpellWatch[]? abilities = null, Action<SpellWatch>? linkAbility = null, Action? newAbility = null, Func<SpellWatch,string>? usage=null)
    {
        var window = new OverlayButtonEditor(theme, title, linkAbility is null ? 318 : 390);
        var placed = placedIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var choices = saved.OrderBy(s => s.Value.ManagementName, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => (Saved: s, Info: PickerButtonInfo.From(s.Value, placed.Contains(s.Value.Id)))).ToArray();
        var searchGrid = new C.Grid { Margin = new(0, 0, 0, 6) };
        var search = new C.TextBox(); NameControl(search, "Search saved buttons");
        var placeholder = new C.TextBlock { Text = "Search saved buttons…", Margin = new(10, 0, 0, 0), Opacity = .65,
            VerticalAlignment = W.VerticalAlignment.Center, IsHitTestVisible = false };
        searchGrid.Children.Add(search); searchGrid.Children.Add(placeholder); window.Body.Children.Add(searchGrid);
        var list = new C.StackPanel();
        var filter=new C.ComboBox { ItemsSource=new[]{"All actions","Spells","Alternate abilities","Key sequences","Group commands"},
            SelectedIndex=0, Margin=new(0,0,0,6), MinHeight=32 };
        NameControl(filter,"Action type");
        if(linkAbility is not null) window.Body.Children.Add(filter);
        window.Body.Children.Add(Scroll(list, linkAbility is null ? 250 : 320));
        void Filter()
        {
            list.Children.Clear();
            placeholder.Visibility = search.Text.Length == 0 ? W.Visibility.Visible : W.Visibility.Hidden;
            foreach (var ability in abilities ?? [])
            {
                string kind = ability.Target == SpellTargetKind.AlternateAbility ? "AA" : "Spell";
                if(filter.SelectedIndex!=0 && filter.SelectedIndex!=(kind=="AA"?2:1)) continue;
                string name = $"{ability.DisplayName}   ·   {kind}   ·   {ability.KeyLabel}";
                if(usage is not null) name+="\n"+usage(ability);
                if (!(name+" "+ability.Name).Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)) continue;
                var row = window.Button(name, () => window.Commit(() => linkAbility!(ability)));
                row.Margin = new(0,2,0,2);
                row.ToolTip = $"{ability.Name} · {ability.Target} · {ability.KeyLabel}\nUses this column’s character. Edits apply to linked copies.";
                row.HorizontalContentAlignment = W.HorizontalAlignment.Left;
                list.Children.Add(row);
            }
            foreach (var choice in choices.Where(c => c.Info.SearchText.Contains(search.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                if(filter.SelectedIndex!=0 && filter.SelectedIndex!=(choice.Saved.Value.GroupAction is null ? 3 : 4)) continue;
                var row = window.Button(choice.Info.Name, () => window.Commit(() => add(choice.Saved)));
                var content = new C.StackPanel { Orientation = C.Orientation.Horizontal };
                content.Children.Add(IconPreview(choice.Saved.Value.Icon, 23, artwork: window.currentArtwork?.Invoke()));
                content.Children.Add(new C.TextBlock { Text = choice.Info.Name, VerticalAlignment = W.VerticalAlignment.Center });
                row.Content = content; row.Padding = new(10, 6, 10, 6); row.Margin = new(0, 2, 0, 2);
                row.HorizontalContentAlignment = W.HorizontalAlignment.Left;
                row.IsEnabled = !choice.Info.Included;
                row.ToolTip = !row.IsEnabled ? "Already in this group" : string.Join("\n", choice.Info.Mappings);
                list.Children.Add(row);
            }
            if (list.Children.Count == 0) list.Children.Add(new C.TextBlock { Text = choices.Length == 0 && abilities?.Length is not >0 ? "No saved buttons yet." : "No matching buttons.", Margin = new(4, 6, 4, 8) });
        }
        filter.SelectionChanged+=(_,_)=>Filter();
        search.TextChanged += (_, _) => Filter();
        Filter();
        var createButton = window.Button("+  Create button…", () => window.Commit(create));
        createButton.Margin = new(0, 9, 0, 0); createButton.SetResourceReference(C.Control.BorderBrushProperty, "Accent");
        window.Body.Children.Add(createButton);
        if (newAbility is not null)
        {
            var spell = window.Button("+  Choose spell or AA…", () => window.Commit(newAbility));
            spell.Margin = new(0,6,0,0);
            window.Body.Children.Add(spell);
        }
        if (addPreset is not null)
        {
            var presets = new C.WrapPanel { Margin = new(0, 6, 0, 0) };
            foreach (var preset in new[] { GroupCommand.Follow, GroupCommand.Assist })
            {
                var option = window.Button("+ " + preset.ButtonLabel, () => window.Commit(() => addPreset(preset)));
                option.ToolTip = preset.ButtonHint;
                option.Margin = new(0, 0, 6, 0);
                presets.Children.Add(option);
            }
            window.Body.Children.Add(presets);
        }
        window.ContentRendered += (_, _) => search.Focus();
        return window;
    }

    internal static W.Window CreateEditor(FloatingTheme theme, StandaloneButton draft, bool creating, int placements,
        Action<StandaloneButton> save, Action? remove = null, IReadOnlyDictionary<int,string>? effects=null)
    {
        var window = new OverlayButtonEditor(theme, creating ? "Create button" : "Edit shortcuts", 544, shortcutEditor: !creating);
        window.SourceInitialized += window.AttachRecorder;
        window.BuildEditor(draft, creating, placements, save, remove,effects);
        return window;
    }

    internal static W.Window CreateMissing(FloatingTheme theme, Action remove)
    {
        var window = new OverlayButtonEditor(theme, "Missing saved button", 286);
        window.Body.Children.Add(window.Button("Remove from this bar", () => window.Commit(remove)));
        return window;
    }

    private void BuildEditor(StandaloneButton draft, bool creating, int placements, Action<StandaloneButton> save, Action? remove,IReadOnlyDictionary<int,string>? effects)
    {
        var team = draft.AsTeam();
        var info = new C.DockPanel();
        var name = new C.TextBox { Text = draft.Label, MaxLength = 24, VerticalContentAlignment = W.VerticalAlignment.Center };
        NameControl(name, "Button name");
        var nameLabel = new C.Label { Content = "Name (optional)", Target = name, Foreground = Foreground, Padding = new(0, 0, 8, 0), VerticalContentAlignment = W.VerticalAlignment.Center };
        info.Children.Add(nameLabel);
        string? icon = draft.Icon;
        var iconButton = Button("Choose button icon");
        iconButton.Padding = new(2); iconButton.Width = 38; iconButton.Height = 36;
        iconButton.Margin = new(0, 0, 5, 0); iconButton.ToolTip = "Choose button icon";
        void UpdateIcon() => iconButton.Content = IconPreview(icon, 28, "◇", currentArtwork?.Invoke());
        iconButton.Click += (_, _) => OpenIconBrowser(iconButton, icon, selected => { icon = selected; UpdateIcon(); });
        UpdateIcon(); info.Children.Add(iconButton); info.Children.Add(name); Body.Children.Add(info);
        if (placements > 1)
            Body.Children.Add(new C.TextBlock { Text = $"Shared across {placements} placements", Margin = new(0, 9, 0, 0) });
        if (draft.Preset is { } preset)
        {
            Body.Children.Add(new C.TextBlock { Text = preset.ButtonHint, TextWrapping = W.TextWrapping.Wrap, Margin = new(0, 12, 0, 0) });
            AddFooter(() => save(draft with { Label = name.Text.Trim(), Icon = icon }));
            return;
        }
        var sequences = new ButtonSequenceEditor { Margin = new(0, 12, 0, 0) };
        Body.Children.Add(sequences);
        sequences.RecordKey += BeginRecording;
        sequences.CancelRecording += StopRecording;
        sequences.ReportError += Error;
        sequences.LoadButton(team, draft.Id, draft.Rules);
        void RefreshConflicts()
        {
            var conflicts = Routing.Conflicts((draft with { Rules = sequences.Capture() }).AsTeam());
            sequences.SetConflicts(conflicts);
            Error(string.Join("\n", conflicts.Select(c => c.Message)));
        }
        sequences.Changed += RefreshConflicts;
        RefreshConflicts();

        var repeatPanel = new C.StackPanel { Orientation = C.Orientation.Horizontal, Margin = new(0, 11, 0, 0) };
        repeatPanel.Children.Add(new C.TextBlock { Text = "Repeat every", Foreground = Foreground,
            VerticalAlignment = W.VerticalAlignment.Center, Margin = new(0, 0, 9, 0),
            ToolTip = "Hold the button to repeat every action in order. All action pauses are kept, then a fresh random wait is added within this range. Click again to stop. Loading or reconnecting never starts repeat." });
        var repeatRange = new C.StackPanel { Orientation = C.Orientation.Horizontal };
        var repeatMinimum = new C.TextBox { Text = ActionSequenceSettings.FormatPauseSeconds(draft.RepeatInterval?.MinimumMilliseconds ?? 1000), Width = 57, MaxLength = 12,
            ToolTip = "Shortest interval in seconds, at least 1." };
        var repeatMaximum = new C.TextBox { Text = ActionSequenceSettings.FormatPauseSeconds(draft.RepeatInterval?.MaximumMilliseconds ?? 2000), Width = 57, MaxLength = 12,
            ToolTip = "Longest interval in seconds, no more than 600." };
        NameControl(repeatMinimum, "Minimum repeat seconds"); NameControl(repeatMaximum, "Maximum repeat seconds");
        repeatRange.Children.Add(repeatMinimum);
        repeatRange.Children.Add(new C.TextBlock { Text = "to", VerticalAlignment = W.VerticalAlignment.Center, Margin = new(6, 0, 6, 0) });
        repeatRange.Children.Add(repeatMaximum);
        repeatRange.Children.Add(new C.TextBlock { Text = "seconds", VerticalAlignment = W.VerticalAlignment.Center, Margin = new(6, 0, 0, 0) });
        repeatPanel.Children.Add(repeatRange); Body.Children.Add(repeatPanel);
        Body.Children.Add(new C.TextBlock { Text = "Click once to run all actions. Hold the button to repeat; click it again to stop. Each cycle adds a fresh random wait.",
            TextWrapping = W.TextWrapping.Wrap, FontSize = 11, Margin = new(0, 5, 0, 0) });
        var targetGroup = new C.StackPanel();
        var targetFrame = new C.Border { Child = targetGroup, Padding = new(10), Margin = new(0, 11, 0, 0),
            CornerRadius = new(6), BorderThickness = new(1) };
        targetFrame.SetResourceReference(C.Border.BorderBrushProperty, "Line");
        Body.Children.Add(targetFrame);
        targetGroup.Children.Add(new C.TextBlock { Text = "Cast on", Margin = new(0, 0, 0, 3) });
        var targetRequirement = new C.ComboBox
        {
            ItemsSource = new[] { "Any target", "Players and player pets", "NPCs (excluding player pets)" },
            SelectedIndex = (int)draft.TargetRequirement, MinHeight = 30,
            ToolTip = "Target filters require Settings → Memory Reading → Enable Spell Bar Data. NPC filtering includes friendly NPCs; it checks target type, not faction."
        };
        NameControl(targetRequirement, "Target requirement"); targetGroup.Children.Add(targetRequirement);
        var targetOptions = new C.StackPanel();
        NameControl(targetOptions, "Target stop options"); targetGroup.Children.Add(targetOptions);
        var stopOnTargetChange = new C.CheckBox
        {
            Content = "Stop when target changes or dies", IsChecked = draft.StopOnTargetChange,
            Margin = new(0, 8, 0, 0), Foreground = Foreground,
            ToolTip = "Requires Enable Spell Bar Data. Cancels remaining keypresses for this recipient; a spell already casting continues."
        };
        NameControl(stopOnTargetChange, "Stop when target changes or dies"); targetOptions.Children.Add(stopOnTargetChange);
        targetOptions.Children.Add(new C.TextBlock { Text = "Uses each recipient's own target. Nonmatching targets are skipped. Stop cancels that recipient's remaining keypresses if its target changes, is lost or dies. When off, a repeat waits for the next matching target.",
            TextWrapping = W.TextWrapping.Wrap, FontSize = 11, Margin = new(0, 5, 0, 0) });
        void UpdateTargetOptions() => targetOptions.Visibility = targetRequirement.SelectedIndex > 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        targetRequirement.SelectionChanged += (_, _) => UpdateTargetOptions();
        UpdateTargetOptions();
        var tracked=draft.TrackedEffect;
        if(effects is not null)
        {
            var tracking=new C.Expander { Header="Track an effect on this column’s target", Margin=new(0,10,0,0), IsExpanded=tracked!=null };
            var panel=new C.StackPanel { Margin=new(3,6,3,0) }; tracking.Content=panel; Body.Children.Add(tracking);
            var label=new C.TextBlock { Margin=new(0,4,0,6), TextWrapping=W.TextWrapping.Wrap };
            var query=new C.TextBox { MaxLength=100 };
            NameControl(query,"Find target effect");
            var results=new C.StackPanel();
            void Update()
            {
                label.Text=tracked?.Name ?? (effects.Count==0 ? "Spell catalog unavailable" : "Enter at least three letters. Only this character’s casts count.");
                query.Text="";results.Children.Clear();
            }
            query.TextChanged+=(_,_)=>{
                results.Children.Clear();
                var text=query.Text.Trim();
                if(text.Length<3) return;
                foreach(var pair in effects.Where(p=>p.Value.Contains(text,StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(p=>p.Value.Equals(text,StringComparison.OrdinalIgnoreCase)).ThenBy(p=>p.Value.Length).Take(8))
                    results.Children.Add(Button(pair.Value+" · "+pair.Key,()=>{ tracked=new(pair.Key,pair.Value); Update(); }));
            };
            panel.Children.Add(label); panel.Children.Add(query); panel.Children.Add(Scroll(results,130));
            panel.Children.Add(Button("Clear effect",()=>{ tracked=null; Update(); }));
            Update();
        }
        AddFooter(() =>
        {
            var rules = sequences.Capture();
            if (rules.Length == 0) throw new InvalidDataException("Click + to record a key or target a group member.");
            if (rules.Any(r => r.PauseAfterMilliseconds < 0))
                throw new InvalidDataException("Enter a pause between 0 and 600 seconds for each key.");
            var interval = ActionSequenceSettings.ParseRepeatInterval(repeatMinimum.Text, repeatMaximum.Text);
            var edited = draft with
            {
                TrackedEffect=tracked,
                Label = name.Text.Trim(), Icon = icon,
                Rules = rules,
                TargetRequirement = (TargetRequirement)targetRequirement.SelectedIndex,
                StopOnTargetChange = stopOnTargetChange.IsChecked == true,
                RepeatInterval = draft.RepeatInterval is null && interval == ActionSequenceSettings.DefaultRepeatInterval ? null : interval
            };
            StandaloneButtons.Validate(edited); save(edited);
        });

        void AddFooter(Action submit)
        {
            var footer = new C.DockPanel { LastChildFill = false, Margin = new(0, 12, 0, 0) };
            if (remove is not null)
            {
                var drop = Button("Remove from this bar", () => Commit(remove));
                drop.Background = M.Brushes.Transparent; footer.Children.Add(drop);
            }
            var done = Button(creating ? "Add to bar" : "Done", () => Commit(submit));
            done.MinWidth = 85; done.SetResourceReference(C.Control.BackgroundProperty, "Accent");
            done.SetResourceReference(C.Control.ForegroundProperty, "Surface"); done.FontWeight = W.FontWeights.SemiBold;
            C.DockPanel.SetDock(done, C.Dock.Right); footer.Children.Add(done); Footer.Content = footer;
            if (creating) ContentRendered += (_, _) => name.Focus();
        }
    }

    private C.Button Button(string label, Action? click = null)
    {
        var button = new C.Button { Content = label };
        NameControl(button, label);
        button.Click += (_, _) => { Error(""); click?.Invoke(); };
        return button;
    }
    private static void NameControl(W.UIElement element, string name) => W.Automation.AutomationProperties.SetName(element, name);
    private static C.TextBlock IconLabel(string glyph) => new() { Text = glyph, FontFamily = new("Segoe UI Symbol"), FontSize = 18,
        MinWidth = 20, TextAlignment = W.TextAlignment.Center, VerticalAlignment = W.VerticalAlignment.Center, Margin = new(0, 0, 3, 0) };
    private static C.ScrollViewer Scroll(C.StackPanel content, double max) => new() { Content = content, MaxHeight = max,
        VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = C.ScrollBarVisibility.Disabled };
    private void ClosePanel(object sender, W.RoutedEventArgs e) => DismissPanel();
    private void DismissPanel()
    {
        if (IconBrowser.Visibility == W.Visibility.Visible) LeaveIconBrowser();
        else Close();
    }
    private void Commit(Action action)
    {
        try { action(); if (IsLoaded) Close(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or InvalidDataException or System.Text.Json.JsonException)
        { Error(e.Message); }
    }
    private void Error(string message)
    {
        ErrorMessage.Text = message;
        ErrorMessage.Visibility = message.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
    }
}
