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
        shortcut = TypeTextStep.Parse(shortcut)?.Summary ?? shortcut;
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
        Color("SelectedSurface", theme.BarBorder); Color("ButtonSurface", theme.Button);
        Color("WarningSurface", theme.Button); Color("WarningText", theme.Text);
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
            if (e.Key == I.Key.Escape && !e.Handled && !Recording &&
                !Body.Children.OfType<AddActionPicker>().Any(p => p.IsKeyboardFocusWithin))
            { e.Handled = true; DismissPanel(); }
        };
        PreviewMouseDown += (_, e) =>
        {
            if (IsShortcutEditor && EditorDragHandle.IsMouseOver && e.ChangedButton == I.MouseButton.Left) return;
            if (recording?.Button.IsMouseOver != true) StopRecording();
        };
        Deactivated += (_, _) => { StopRecording(); consumedKeys.Clear(); };
        Closed += (_, _) => { StopRecording(); CancelIconWork(); };
    }

    internal void EnableArrowNavigation(Action<I.Key> move)
    {
        if (flushButtonEdit == null) return;
        // Start on a neutral part of the editor so the first arrow moves the
        // selection without a dotted focus rectangle on an unrelated control.
        EditorDragHandle.Focusable = true;
        EditorDragHandle.FocusVisualStyle = null;
        W.Automation.AutomationProperties.SetName(EditorDragHandle, "Edit adjacent buttons with the arrow keys");
        PreviewKeyDown += (_, e) =>
        {
            if (!ActionNavigation.IsArrow(e) || Recording || consumedKeys.Count != 0 || AbilityRecorder?.IsBusy == true ||
                IconBrowser.IsVisible || IsMouseCaptureWithin) return;
            // Text fields, dropdowns and other controls keep native navigation.
            if (e.OriginalSource != this && e.OriginalSource != EditorDragHandle &&
                e.OriginalSource is not (C.Button or C.CheckBox)) return;
            e.Handled = true;
            move(e.Key);
        };
        EditorDragHandle.Focus();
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

    internal static OverlayButtonEditor AddActions(FloatingTheme theme, string title = "Add an action") => new(theme, title, 406);
    internal void HostPicker(AddActionPicker picker)
    {
        Body.Children.Add(picker);
        ContentRendered += (_, _) => picker.FocusInitial();
    }
    internal void SubmitPicker(Action commit) => Commit(commit);

    internal static W.Window CreateEditor(FloatingTheme theme, StandaloneButton draft, bool creating, int placements,
        Action<StandaloneButton> save, Action? remove = null, Func<IReadOnlyDictionary<int,string>>? effects = null,
        OverlayButtonView? view = null, Action<OverlayButtonView?>? setView = null,
        Func<Action<C.Button,Action<string>>,W.UIElement>? advanced = null, string[]? places = null,
        Action? detach = null, bool review = false)
    {
        var window = new OverlayButtonEditor(theme, creating ? "Create button" : "Edit shortcuts", 544, shortcutEditor: !creating);
        window.SourceInitialized += window.AttachRecorder;
        window.BuildEditor(draft, creating, placements, save, remove, effects, view, setView, advanced, places, detach, review);
        return window;
    }

    internal static W.Window CreateMissing(FloatingTheme theme, Action remove)
    {
        var window = new OverlayButtonEditor(theme, "Missing saved button", 286);
        window.Body.Children.Add(window.Button("Remove from this bar", () => window.Commit(remove)));
        return window;
    }

    internal static W.Window ConfigurePlacement(FloatingTheme theme, StandaloneButton draft, string[] places,
        bool alreadyHere, Func<IReadOnlyDictionary<int,string>>? effects, OverlayButtonView? view,
        Action<bool, StandaloneButton?, OverlayButtonView?> place, bool review)
    {
        var window = new OverlayButtonEditor(theme, "Add saved button", 544, shortcutEditor: true);
        window.SourceInitialized += window.AttachRecorder;
        var hint = new C.TextBlock
        {
            Text = alreadyHere
                ? "This button is already here. Make an independent copy to add it again."
                : "Link to share edits everywhere this button is used. Make a copy to keep your changes here.",
            TextWrapping = W.TextWrapping.Wrap, Margin = new(0,0,0,8)
        };
        hint.SetResourceReference(C.TextBlock.ForegroundProperty, alreadyHere ? "Accent" : "Muted");
        window.Body.Children.Add(hint);
        if (places.Length > 0) window.Body.Children.Add(ActionUsage.Locations(places));
        var editor = window.AddSequenceEditor(draft, 0, effects, view, null, null, review);
        void Add(bool copy) => window.Commit(() =>
            place(copy, editor.DefinitionChanged ? editor.Capture() : null, editor.ViewChange(view)));
        var footer = new C.DockPanel { LastChildFill = false, Margin = new(0,12,0,0) };
        var cancel = window.Button("Cancel", window.Close);
        cancel.Background = M.Brushes.Transparent;
        footer.Children.Add(cancel);
        var link = window.Button("Add linked action", () => Add(false));
        link.IsEnabled = !alreadyHere;
        var independent = window.Button("Make independent copy", () => Add(true));
        independent.Margin = new(0,0,8,0);
        (alreadyHere ? independent : link).SetResourceReference(StyleProperty, "Primary");
        foreach (var button in new[] { link, independent })
        {
            C.DockPanel.SetDock(button, C.Dock.Right);
            footer.Children.Add(button);
        }
        window.Footer.Content = footer;
        return window;
    }

    private SequenceActionEditor AddSequenceEditor(StandaloneButton draft, int placements,
        Func<IReadOnlyDictionary<int,string>>? effects, OverlayButtonView? view,
        string[]? places, Action? detach, bool review)
    {
        var editor = new SequenceActionEditor(draft, placements, BeginRecording, StopRecording, Error,
            OpenIconBrowser, () => currentArtwork?.Invoke(), effects, view, places: places,
            detach: detach == null ? null : () => Commit(detach), review: review);
        Body.Children.Add(editor);
        return editor;
    }

    private void BuildEditor(StandaloneButton draft, bool creating, int placements, Action<StandaloneButton> save,
        Action? remove, Func<IReadOnlyDictionary<int,string>>? effects, OverlayButtonView? view,
        Action<OverlayButtonView?>? setView, Func<Action<C.Button,Action<string>>,W.UIElement>? advanced,
        string[]? places, Action? detach, bool review)
    {
        var editor = AddSequenceEditor(draft, placements, effects, view, places, detach, review);
        if (advanced != null && draft.CanRepeat) editor.Advanced = advanced(BeginRecording);
        void SaveDraft()
        {
            var edited = editor.Capture();
            var size = editor.ViewChange(view);
            setView?.Invoke(size);
            save(edited);
            view = size ?? view;
            editor.AcceptSaved(edited);
        }
        var footer = new C.DockPanel { LastChildFill = false, Margin = new(0, 12, 0, 0) };
        C.Button? drop = null;
        if (remove is not null)
        {
            drop = Button("Remove from this bar", () => Commit(remove));
            drop.Background = M.Brushes.Transparent;
            footer.Children.Add(drop);
        }
        var done = AddDoneButton(footer, creating ? SaveDraft : null);
        if (creating) ContentRendered += (_, _) => editor.LabelField.Focus();
        else if (!review)
        {
            var changed = EnableAutoSave(SaveDraft, footer, done, drop);
            editor.Changed += changed;
            Closed += (_, _) => editor.Changed -= changed;
        }
    }

    private C.Button AddDoneButton(C.DockPanel footer, Action? create = null)
    {
        var done = Button(create != null ? "Add to bar" : "Done", () =>
        {
            if (create != null) Commit(create);
            else if (FlushButtonEdit() && IsLoaded) Close();
        });
        done.MinWidth = 85; done.SetResourceReference(C.Control.BackgroundProperty, "Accent");
        done.SetResourceReference(C.Control.ForegroundProperty, "Surface"); done.FontWeight = W.FontWeights.SemiBold;
        C.DockPanel.SetDock(done, C.Dock.Right); footer.Children.Add(done); Footer.Content = footer;
        return done;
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
        if (!FlushButtonEdit()) return;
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
