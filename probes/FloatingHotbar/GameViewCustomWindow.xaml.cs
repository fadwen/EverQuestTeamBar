using C = System.Windows.Controls;
using W = System.Windows;
using I = System.Windows.Input;
using M = System.Windows.Media;

namespace TeamBar;

public partial class GameViewCustomWindow : W.Window
{
    private sealed record Choice(string Label, string Character, GameViewWindow? Window = null);
    private readonly GameViewCustomDraft draft;
    private readonly bool hideTitleBars;
    private readonly bool quickSwap;
    private readonly Dictionary<string, string> badges = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Choice> choices = [];
    private readonly List<C.Button> rows = [];
    private bool refreshing = true;
    private bool IsPreview => Preview.IsChecked == true;
    private int Step => GridStep.SelectedItem is int step ? step : 40;

    internal GameViewCustomWindow(W.Window owner, GameViewCustomDraft draft, string label,
        bool hideTitleBars, bool alwaysOnTop, bool quickSwap, IEnumerable<string> names, IEnumerable<DetectedClient> clients,
        IEnumerable<(GameViewWindow Key, string Label, string? Character)> windows,
        IEnumerable<string> otherNames, IEnumerable<GameViewWindow?> otherWindows)
    {
        this.draft = draft;
        this.hideTitleBars = hideTitleBars;
        this.quickSwap = quickSwap;
        Owner = owner;
        Resources.MergedDictionaries.Add(owner.Resources);
        InitializeComponent();
        Icon = AppBranding.WindowIcon;
        Topmost = owner.Topmost || alwaysOnTop;
        var work = Screen.FromHandle(new W.Interop.WindowInteropHelper(owner).Handle).WorkingArea;
        var scale = M.VisualTreeHelper.GetDpi(owner);
        Width = Math.Clamp(work.Width / scale.DpiScaleX - 24, MinWidth, Width);
        Height = Math.Clamp(work.Height / scale.DpiScaleY - 24, MinHeight, Height);
        ScreenDescription.Text = $"{label}  ·  {draft.Width} × {draft.Height}";
        TopHint.Text = alwaysOnTop ? "Always on top keeps the group above other apps."
            : "Always on top is off. Other apps can cover the group.";
        GridStep.ItemsSource = new[] { 10, 20, 40, 80 };
        GridStep.SelectedItem = 40;
        foreach (var client in clients)
            badges[client.Character.Name] = SpellColumnLayout.ClassBadge(client.Character.Class);
        var reserved = otherNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pinned = otherWindows.ToHashSet();
        choices.Add(new("Unassigned", ""));
        foreach (var name in names.Concat(badges.Keys).Concat(draft.Characters)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !reserved.Contains(n))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
            choices.Add(new(badges.TryGetValue(name, out var badge) ? $"{name} · {badge}" : name, name));
        foreach (var item in windows)
            if (!pinned.Contains(item.Key) && (string.IsNullOrEmpty(item.Character) || !reserved.Contains(item.Character)))
                choices.Add(new(item.Label, item.Character ?? "", item.Key));
        foreach (var seat in draft.Seats)
            if (seat.Window is { } window && !choices.Any(c => Matches(c, seat)))
                choices.Add(new(Label(seat) + $" · PID {window.ProcessId}", seat.Character, window));

        Surface.Selected += SelectSeat;
        Surface.Changed += (index, rect, finished) =>
        {
            if (IsPreview || draft.Selected != index) return;
            draft.Resize(rect, finished);
            ShowFields();
            Draw();
        };
        RefreshEditor();
    }

    private static bool Matches(Choice choice, GameViewCustomDraft.Seat seat) =>
        choice.Window == seat.Window && StringComparer.OrdinalIgnoreCase.Equals(choice.Character, seat.Character);

    private static string Label(GameViewCustomDraft.Seat seat) => seat.Character.Length > 0 ? seat.Character :
        seat.Window is null ? "Unassigned" : $"Window {seat.Window.ProcessId}";

    private void Draw()
    {
        Undo.IsEnabled = draft.CanUndo;
        Redo.IsEnabled = draft.CanRedo;
        Surface.Present(draft.Width, draft.Height, draft.Geometry.Slots, draft.Seats.Select(Label).ToArray(),
            draft.Seats.Select(s => s.Color).ToArray(), draft.Order, IsPreview, Snap.IsChecked == true, Step, hideTitleBars);
    }

    private void RefreshEditor()
    {
        refreshing = true;
        try
        {
            var edit = IsPreview ? W.Visibility.Collapsed : W.Visibility.Visible;
            var preview = IsPreview ? W.Visibility.Visible : W.Visibility.Collapsed;
            EditTools.Visibility = Inspector.Visibility = edit;
            PreviewTools.Visibility = FocusInfo.Visibility = preview;
            WindowHeading.Text = IsPreview ? "Focus window" : "Windows";
            WindowCount.Text = $"{draft.Seats.Length} / {GameViewCustomDraft.Limit}";
            string current = draft.Current.Character.Length > 0 ? draft.Current.Character : $"Window {draft.Selected + 1}";
            OrderHint.Text = quickSwap ? $"{current} is in front here. In game, Quick Swap moves the selected character to the master slot."
                : $"{current} is in front. Changing focus keeps every window in its slot.";
            Hint.Text = IsPreview ? "Preview only. Your EQ windows stay in place."
                : draft.Seats.Length == 1 ? "Drag an edge or corner to resize. Drag inside the window to move it."
                : quickSwap ? "Turn off Quick Swap in Screens to switch focus without swapping slots."
                : "Where windows overlap, the focused window comes to the front.";
            AddWindow.IsEnabled = draft.Seats.Length < GameViewCustomDraft.Limit;
            RemoveWindow.IsEnabled = draft.Seats.Length > 1;
            RefreshRows();
            var others = draft.Seats.Where((_, i) => i != draft.Selected).ToArray();
            Character.ItemsSource = choices.Where(c => !others.Any(s =>
                (c.Window is not null && c.Window == s.Window) ||
                (c.Character.Length != 0 && StringComparer.OrdinalIgnoreCase.Equals(c.Character, s.Character)))).ToArray();
            Character.SelectedItem = choices.FirstOrDefault(c => Matches(c, draft.Current));
            Character.ToolTip = (Character.SelectedItem as Choice)?.Label;
            ShowFields();
            Draw();
        }
        finally { refreshing = false; }
    }

    private void RefreshRows()
    {
        while (rows.Count > draft.Seats.Length)
        {
            WindowList.Children.Remove(rows[^1]);
            rows.RemoveAt(rows.Count - 1);
        }
        bool light = TryFindResource("AppBackground") is M.SolidColorBrush bg && bg.Color.R > 128;
        for (int i = 0; i < draft.Seats.Length; i++)
        {
            if (i == rows.Count)
            {
                int index = i;
                var button = new C.Button { Height = 40, Margin = new W.Thickness(0, 1, 0, 3),
                    Padding = new W.Thickness(8, 4, 8, 4), HorizontalContentAlignment = W.HorizontalAlignment.Stretch };
                button.Click += (_, _) => SelectSeat(index);
                WindowList.Children.Add(button);
                rows.Add(button);
            }
            var seat = draft.Seats[i];
            var row = rows[i];
            bool active = i == draft.Selected;
            var tint = GameViewCustomCanvas.ColorFor(seat.Color, light);
            var accent = new M.SolidColorBrush(tint);
            var wash = new M.SolidColorBrush(tint) { Opacity = 0.13 };
            row.BorderBrush = active ? new M.SolidColorBrush(tint) { Opacity = 0.65 } : M.Brushes.Transparent;
            row.Background = active ? wash : M.Brushes.Transparent;
            var panel = new C.DockPanel { Width = 186 };
            var number = new C.Border { Width = 22, Height = 22, CornerRadius = new W.CornerRadius(5),
                BorderThickness = new W.Thickness(1), BorderBrush = accent, Background = active ? accent : wash,
                Margin = new W.Thickness(0, 0, 9, 0), Child = new C.TextBlock { Text = (i + 1).ToString(),
                    HorizontalAlignment = W.HorizontalAlignment.Center, VerticalAlignment = W.VerticalAlignment.Center,
                    FontWeight = W.FontWeights.SemiBold, Foreground = !active ? accent : light ? M.Brushes.White : M.Brushes.Black } };
            panel.Children.Add(number);
            var badge = new C.TextBlock { Text = active && IsPreview ? "FRONT" : badges.GetValueOrDefault(seat.Character, ""),
                FontSize = 11, FontWeight = W.FontWeights.SemiBold, Margin = new W.Thickness(5, 0, 0, 0),
                VerticalAlignment = W.VerticalAlignment.Center };
            if (active) badge.Foreground = accent;
            else badge.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
            C.DockPanel.SetDock(badge, C.Dock.Right);
            panel.Children.Add(badge);
            panel.Children.Add(new C.TextBlock { Text = Label(seat), TextTrimming = W.TextTrimming.CharacterEllipsis,
                FontWeight = W.FontWeights.SemiBold, VerticalAlignment = W.VerticalAlignment.Center });
            row.Content = panel;
            row.ToolTip = $"Window {i + 1} · {Label(seat)}";
            W.Automation.AutomationProperties.SetName(row, row.ToolTip.ToString());
        }
    }

    private void SelectSeat(int index)
    {
        draft.Select(index);
        RefreshEditor();
    }

    private void ShowFields()
    {
        var rect = draft.Current.Bounds;
        LeftField.Text = rect.X.ToString();
        TopField.Text = rect.Y.ToString();
        WidthField.Text = rect.Width.ToString();
        HeightField.Text = rect.Height.ToString();
        FieldHint.Visibility = W.Visibility.Collapsed;
    }

    private void SetValue(C.TextBox field, int increment = 0)
    {
        if (refreshing || IsPreview) return;
        var r = draft.Current.Bounds;
        bool x = field == LeftField, y = field == TopField, width = field == WidthField;
        int min = x || y ? 0 : width ? Math.Min(r.Width, 320) : Math.Min(r.Height, 240);
        int max = x ? draft.Width - r.Width : y ? draft.Height - r.Height : width ? draft.Width : draft.Height;
        bool parsed = int.TryParse(field.Text, out int input);
        long value = (long)input + increment;
        if (parsed)
        {
            int n = (int)Math.Clamp(value, min, max);
            if (x) r.X = n;
            else if (y) r.Y = n;
            else if (width) { r.Width = n; r.X = Math.Min(r.X, draft.Width - n); }
            else { r.Height = n; r.Y = Math.Min(r.Y, draft.Height - n); }
            draft.Resize(r, true);
            Draw();
        }
        ShowFields();
        if (!parsed || value < min || value > max)
        {
            FieldHint.Text = $"Use a whole number from {min} to {max} px.";
            FieldHint.Visibility = W.Visibility.Visible;
        }
    }

    private void Field_Key(object sender, I.KeyEventArgs e)
    {
        if (sender is not C.TextBox field || e.Key is not (I.Key.Enter or I.Key.Up or I.Key.Down)) return;
        int delta = e.Key == I.Key.Enter ? 0 : e.Key == I.Key.Up ? 1 : -1;
        SetValue(field, delta * (I.Keyboard.Modifiers.HasFlag(I.ModifierKeys.Shift) ? 10 : 1));
        field.SelectAll();
        e.Handled = true;
    }

    private void Field_LostFocus(object sender, I.KeyboardFocusChangedEventArgs e) => SetValue((C.TextBox)sender);

    private void Window_Key(object sender, I.KeyEventArgs e)
    {
        if (IsPreview || I.Keyboard.Modifiers != I.ModifierKeys.Control || e.OriginalSource is C.TextBox) return;
        if (e.Key == I.Key.Z) draft.Undo();
        else if (e.Key == I.Key.Y) draft.Redo();
        else return;
        RefreshEditor();
        e.Handled = true;
    }

    private void Character_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (refreshing || IsPreview || Character.SelectedItem is not Choice choice) return;
        draft.Assign(choice.Character, choice.Window);
        RefreshEditor();
    }

    private void Mode_Changed(object sender, W.RoutedEventArgs e) { if (!refreshing) RefreshEditor(); }
    private void Grid_Changed(object sender, W.RoutedEventArgs e) { if (!refreshing) Draw(); }
    private void Add_Click(object sender, W.RoutedEventArgs e) { draft.Add(Snap.IsChecked == true ? Step : 1); RefreshEditor(); }
    private void Remove_Click(object sender, W.RoutedEventArgs e) { draft.Remove(); RefreshEditor(); }
    private void Undo_Click(object sender, W.RoutedEventArgs e) { draft.Undo(); RefreshEditor(); }
    private void Redo_Click(object sender, W.RoutedEventArgs e) { draft.Redo(); RefreshEditor(); }
    private void Done_Click(object sender, W.RoutedEventArgs e) => DialogResult = true;
}
