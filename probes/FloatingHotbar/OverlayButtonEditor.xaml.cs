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
        ContentRendered += (_, _) => picker.Search.Focus();
    }
    internal void SubmitPicker(Action commit) => Commit(commit);

    internal static W.Window CreateEditor(FloatingTheme theme, StandaloneButton draft, bool creating, int placements,
        Action<StandaloneButton> save, Action? remove = null, Func<IReadOnlyDictionary<int,string>>? effects = null,
        OverlayButtonView? view = null, Action<OverlayButtonView?>? setView = null,
        Func<Action<C.Button,Action<string>>,W.UIElement>? advanced = null, string[]? places = null,
        Action<StandaloneButton,OverlayButtonView?>? detach = null)
    {
        var window = new OverlayButtonEditor(theme, creating ? "Create button" : "Edit shortcuts", 544, shortcutEditor: !creating);
        window.SourceInitialized += window.AttachRecorder;
        window.BuildEditor(draft, creating, placements, save, remove, effects, view, setView, advanced, places, detach);
        return window;
    }

    internal static W.Window CreateMissing(FloatingTheme theme, Action remove)
    {
        var window = new OverlayButtonEditor(theme, "Missing saved button", 286);
        window.Body.Children.Add(window.Button("Remove from this bar", () => window.Commit(remove)));
        return window;
    }

    private void BuildEditor(StandaloneButton draft, bool creating, int placements, Action<StandaloneButton> save,
        Action? remove, Func<IReadOnlyDictionary<int,string>>? effects, OverlayButtonView? view,
        Action<OverlayButtonView?>? setView, Func<Action<C.Button,Action<string>>,W.UIElement>? advanced,
        string[]? places, Action<StandaloneButton,OverlayButtonView?>? detach)
    {
        SequenceActionEditor? editor = null;
        editor = new SequenceActionEditor(draft, placements, BeginRecording, StopRecording, Error,
            OpenIconBrowser, () => currentArtwork?.Invoke(), effects, view, places: places,
            detach: detach == null ? null : () => Commit(() => detach(editor!.Capture(), editor.ViewChange(view))));
        if (advanced != null && draft.CanRepeat) editor.Advanced = advanced(BeginRecording);
        Body.Children.Add(editor);
        AddFooter(() =>
        {
            var edited = editor.Capture();
            setView?.Invoke(editor.ViewChange(view));
            save(edited);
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
            if (creating) ContentRendered += (_, _) => editor.LabelField.Focus();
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
