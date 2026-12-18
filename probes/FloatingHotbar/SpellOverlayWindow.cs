using System.Runtime.InteropServices;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using System.Windows.Interop;
namespace TeamBar;

// Locked display: mouse-transparent, with a small interactive corner lock. Unlocked: drag anywhere.
internal sealed partial class SpellOverlayWindow : W.Window
{
    private readonly SpellIcons icons = new();
    private readonly C.StackPanel body = new();
    private readonly C.StackPanel contentStack;
    private readonly C.TextBlock heading = new(), target = new(), hint = new();
    private readonly C.Border shell;
    private FloatingTheme theme;
    private readonly Dictionary<(int, int, bool), (C.TextBlock Time, C.Image Icon, C.TextBlock Present, C.TextBlock Detail, C.Border Border)> rows = [];
    private readonly Dictionary<int, int> seenIcons = [];
    private readonly Dictionary<C.Border, (M.Brush Brush, W.Thickness Thickness, string? StatusColor)> normalSpellRepeatBorders = [];
    private readonly Dictionary<C.Border, string> normalSpellRepeatHints = [];
    private string layoutKey = "";
    private W.Size naturalSize;
    private bool followsFrame, measureNeeded = true;
    internal SpellOverlayWindow(FloatingTheme theme,
        Func<SpellOverlayDefinition, SpellOverlayLayoutChange, SpellOverlayDefinition>? saveLayout = null, Action<string>? openSettings = null, Action<string>? addBar = null)
    {
        this.theme = theme;
        this.saveLayout = saveLayout;
        if (saveLayout is not null) layoutLock = new(this, theme, () =>
        {
            CancelSpellClick(); if (editingButtons) ToggleButtonEditing();
            if (currentDefinition is { } d) openSettings?.Invoke(d.Id);
        }, openSettings is not null, addBar is null ? null : () => { if(currentDefinition is {} d) addBar(d.Id); });
        IsVisibleChanged += (_, _) => { if (!IsVisible) { CancelCharacterFocus(); characterFocusWindow?.Hide(); EndButtonEditing(); CancelLayoutEdit(); CancelSpellClick(); layoutLock?.Hide(); } else UpdateInputMode(); };
        Closed += (_, _) => { autoLockTimer.Stop(); CancelCharacterFocus(); CloseCharacterFocusWindow(); EndButtonEditing(); CancelLayoutEdit(); CancelSpellClick(); clickShield?.Dispose(); clickShield = null; layoutLock?.CloseWithDisplay(); };
        Title = "Team Bar · Spell overlay"; ShowInTaskbar = false; ShowActivated = false; Topmost = TeamBarApplication.OverlayTopmost;
        WindowStyle = W.WindowStyle.None; ResizeMode = W.ResizeMode.NoResize; AllowsTransparency = true;
        Background = M.Brushes.Transparent; FontFamily = new("Segoe UI"); IsHitTestVisible = false;
        UseLayoutRounding = true; SnapsToDevicePixels = true;
        DpiChanged += (_, _) => measureNeeded = true;
        var stack = contentStack = new C.StackPanel();
        InitializeNameplate();
        nameplate.Margin = new(0, 0, saveLayout is null ? 0 : addBar is not null ? 112 : openSettings is null ? 32 : 62, 10);
        target.FontSize = 17; target.FontWeight = W.FontWeights.SemiBold; target.Foreground = Brush(theme.Text);
        target.TextTrimming = W.TextTrimming.CharacterEllipsis; target.Margin = new(0, 0, 0, 10);
        hint.FontSize = 11; hint.Foreground = Brush(theme.DetailText ?? theme.Text); hint.Opacity = .8;
        hint.TextWrapping = W.TextWrapping.Wrap; hint.Margin = new(0, 9, saveLayout is null ? 0 : 24, 0);
        stack.Children.Add(nameplate); InitializeContainerBarControls(stack); stack.Children.Add(target); stack.Children.Add(targetHealth); stack.Children.Add(body); stack.Children.Add(hint);
        InitializeTargetHealth();
        columnFrame.Child=stack;columnSurface.Children.Insert(0,columnFrame);
        var content = new C.Grid(); content.Children.Add(columnSurface);
        resizeGrip = new C.Border { Width = 22, Height = 22, HorizontalAlignment = W.HorizontalAlignment.Right,
            VerticalAlignment = W.VerticalAlignment.Bottom, Background = M.Brushes.Transparent,
            Cursor = System.Windows.Input.Cursors.SizeNWSE, Visibility = W.Visibility.Collapsed,
            ToolTip = "Drag to resize the overlay and its text",
            Child = new C.TextBlock { Text = "⤢", FontSize = 20, Foreground = Brush(theme.Accent), HorizontalAlignment = W.HorizontalAlignment.Center } };
        W.Automation.AutomationProperties.SetName(resizeGrip, "Resize overlay"); content.Children.Add(resizeGrip);
        shell = new C.Border { Background = Brush(theme.Bar), BorderBrush = Brush(theme.BarBorder), BorderThickness = new(1),
            CornerRadius = new(9), Padding = new(14), Child = content };
        InitializeDockLayout();
        Content = WithDockDragPreview(new C.Viewbox { Stretch = M.Stretch.Uniform, StretchDirection = C.StretchDirection.Both, Child = dockRoot });
        InitializeLayoutInput();
        InitializeDockButtonDrag();
        SourceInitialized += (_, _) =>
        {
            var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            UpdateInputMode();
            source.AddHook((nint hwnd, int message, nint w, nint l, ref bool handled) =>
            {
                if (message == MouseShield.RoutedMouse)
                {
                    long packed = l.ToInt64(); RoutedSpellMouse((int)w, new(unchecked((short)packed), unchecked((short)(packed >> 16))));
                    handled = true; return 0;
                }
                if (!CanEdit && !editingButtons && message == 0x21) { handled = true; return 3; } // MA_NOACTIVATE
                if (!CanEdit && !editingButtons && !ClickSurface && message == 0x84) { handled = true; return -1; } // HTTRANSPARENT
                return 0;
            });
        };
    }
    private static M.SolidColorBrush Brush(string color) => new((M.Color)M.ColorConverter.ConvertFromString(color));
    internal void SetTheme(FloatingTheme value)
    {
        // Keep the current hit geometry intact until a click or layout gesture finishes.
        if (theme == value || edit is not null || pressedSpell is not null || characterFocusPress is not null || clickBusy) return;
        theme = value;
        if(unifiedContainer) { unifiedTitle.Foreground=Brush(theme.Accent);unifiedLayoutKey=""; }
        shell.Background = UnifiedMember ? M.Brushes.Transparent : Brush(theme.Bar); shell.BorderBrush = Brush(theme.BarBorder);
        UpdateNameplateTheme(); target.Foreground = Brush(theme.Text);
        columnFrame.BorderBrush=Brush(theme.ButtonBorder);
        hint.Foreground = Brush(theme.DetailText ?? theme.Text);
        if (resizeGrip.Child is C.TextBlock glyph) glyph.Foreground = Brush(theme.Accent);
        layoutLock?.SetTheme(theme);
        layoutKey = ""; dockLayoutKey = ""; measureNeeded = true;
    }
    internal void Render(SpellOverlayDefinition definition, SpellOverlayState state)
    {
        if (edit is { } active && active.Original.FollowCharacterWindow != definition.FollowCharacterWindow) CancelLayoutEdit();
        definition = EffectiveDefinition(edit?.Preview ?? definition); currentDefinition = definition; currentState = state;
        UpdateContainerBarControls();
        RenderDockGroups(definition);
        ObserveLockState(); UpdateInputMode(); layoutLock?.SetDefinition(definition, layoutError);
        var allRows = state.Rows.SelectMany(row => new[] { (Row: row, Child: false) }
            .Concat((row.Rule.View is OverlayButtonView.Compact or OverlayButtonView.IconOnly ? [] : row.Children ?? []).Select(child => (Row: child, Child: true)))).ToArray();
        foreach (var (row, _) in allRows)
            if (row.Rule.Alternatives is not { Length: > 0 } && row.IconId is { } id) seenIcons[row.Rule.SpellId] = id;
        int? IconFor(WatchedSpellRow row) => row.IconId ?? (row.Rule.Alternatives is { Length: > 0 } ? row.Rule.IconId
            : seenIcons.TryGetValue(row.Rule.SpellId, out int id) ? id : null);
        void SetLabel(C.TextBlock label, string value)
        { if (label.Text != value) { label.Text = value; measureNeeded = true; } }
        UpdateNameplate(definition, state);
        UpdateTargetHealth(definition, state);
        SetLabel(target, state.Target);
        // Keep the reading reason discoverable even when the footer shows the
        // connected sender's status for clickable bars.
        if (!Equals(target.ToolTip, state.Message)) target.ToolTip = state.Message;
        if (!HasClickMappings) { hint.TextWrapping = W.TextWrapping.Wrap; SetLabel(hint, state.Message); }
        else UpdateClickHint();
        if (Opacity != definition.Opacity) Opacity = definition.Opacity;
        double shellWidth=UnifiedShellWidth(definition);
        if (shell.Width != shellWidth) { shell.Width = shellWidth; measureNeeded = true; }
        // Icon status changes only repaint the frame. Keep the same hit target under a held mouse.
        static string LayoutStatus(WatchedSpellRow row) =>
            row.Rule.View == OverlayButtonView.IconOnly ? "" : $"{row.State}:{row.Missing}";
        string key = definition.Width + ":" + editingButtons + ":" + string.Join("|", allRows.Select(r => $"{r.Row.Priority}:{r.Row.DisplayPriority}:{r.Row.Rule.SpellId}:{LayoutStatus(r.Row)}:{r.Row.Name}:{r.Child}:{r.Row.Rule.ClickKey}:{r.Row.Rule.View}"));
        if (key != layoutKey || rows.Count != allRows.Length)
        {
            CancelSpellClick(); layoutKey = key; body.Children.Clear(); rows.Clear(); clickRows.Clear(); normalSpellRepeatBorders.Clear(); normalSpellRepeatHints.Clear(); measureNeeded = true;
            var packed = new C.Grid();
            for (int i = 0; i < 3; i++) packed.ColumnDefinitions.Add(new());
            if (allRows.Length > 0) body.Children.Add(packed);
            int packedRow = 0, packedColumn = 0;
            C.WrapPanel? iconRun = null;
            foreach (var (row, child) in allRows)
            {
                var grid = new C.Grid { Margin = new(0, 3, 0, 3) };
                grid.ColumnDefinitions.Add(new() { Width = new(34) }); grid.ColumnDefinitions.Add(new() { Width = new(1, W.GridUnitType.Star) });
                // Keep the name lane stable across 10:00 -> 9:59 and hour-format changes.
                grid.ColumnDefinitions.Add(new() { Width = new(72) });
                var image = new C.Image { Width = 28, Height = 28, Source = icons.Get(IconFor(row)), VerticalAlignment = W.VerticalAlignment.Center };
                var iconFrame = new C.Grid(); iconFrame.Children.Add(new C.TextBlock { Text = "✦", FontSize = 22, Foreground = Brush(theme.Accent), HorizontalAlignment = W.HorizontalAlignment.Center });
                iconFrame.Children.Add(image); grid.Children.Add(iconFrame);
                var parent = definition.Spells[row.Priority - 1];
                var name = new C.TextBlock { Text = child ? row.Name : $"{row.DisplayPriority ?? row.Priority}. {row.Name}", FontSize = child ? 12 : 13, FontWeight = W.FontWeights.SemiBold,
                    Foreground = Brush(row.Missing ? "#FFB7BA" : theme.Text), TextTrimming = W.TextTrimming.CharacterEllipsis,
                    VerticalAlignment = W.VerticalAlignment.Center, Margin = new(5, 0, 10, 0) };
                var labels = new C.StackPanel { VerticalAlignment = W.VerticalAlignment.Center }; labels.Children.Add(name);
                C.TextBlock DetailLabel() => new() { FontSize = 10, Foreground = Brush(row.Missing ? "#FFB7BA" : theme.Accent),
                    Margin = new(5, 2, 10, 0), TextTrimming = W.TextTrimming.CharacterEllipsis, Visibility = W.Visibility.Collapsed };
                var present = DetailLabel(); labels.Children.Add(present);
                var detail = DetailLabel(); labels.Children.Add(detail);
                C.Grid.SetColumn(labels, 1); grid.Children.Add(labels);
                var time = new C.TextBlock { FontFamily = new("Consolas"), FontSize = 13, VerticalAlignment = W.VerticalAlignment.Center,
                    TextAlignment = W.TextAlignment.Right, TextWrapping = W.TextWrapping.Wrap,
                    Foreground = Brush(row.Missing ? "#FFB7BA" : theme.Accent) };
                C.Grid.SetColumn(time, 2); grid.Children.Add(time);
                var rowBorder = new C.Border { Background = row.Missing ? Brush(MissingBackground) : Brush(theme.Button),
                    BorderBrush = row.Missing ? Brush(MissingBorder) : Brush(theme.ButtonBorder), BorderThickness = new(1),
                    CornerRadius = new(5), Padding = new(7, 4, 7, 4), Margin = new(child ? 18 : 0, 0, 0, row.Children is null ? 5 : 3), Child = grid,
                    ToolTip = SpellHoverText(parent, row.Name) };
                W.Automation.AutomationProperties.SetName(rowBorder, rowBorder.ToolTip.ToString());
                normalSpellRepeatBorders[rowBorder] = (rowBorder.BorderBrush, rowBorder.BorderThickness, null);
                rowBorder.MouseEnter += (_, _) => { if (ClickSurface && parent.ClickKey is not null) rowBorder.BorderBrush = Brush(theme.Accent); };
                rowBorder.MouseLeave += (_, _) => rowBorder.BorderBrush = IsRepeatingSpell(parent) ? Brush(theme.Accent)
                    : normalSpellRepeatBorders.TryGetValue(rowBorder, out var normal) ? normal.Brush : rowBorder.BorderBrush;
                bool compact = !child && parent.View == OverlayButtonView.Compact;
                bool iconOnly = !child && parent.View == OverlayButtonView.IconOnly;
                if (!iconOnly && iconRun is not null) { iconRun = null; packedRow++; }
                if (compact)
                {
                    grid.ColumnDefinitions.Clear(); grid.ColumnDefinitions.Add(new() { Width = new(30) }); grid.ColumnDefinitions.Add(new());
                    C.Grid.SetColumn(time, 1); labels.Visibility = W.Visibility.Collapsed; time.FontSize = 10;
                    rowBorder.Margin = new(0, 0, 4, 5);
                }
                else if (iconOnly)
                {
                    grid.ColumnDefinitions.Clear(); grid.Margin = new(0);
                    labels.Visibility = W.Visibility.Collapsed; time.Visibility = W.Visibility.Collapsed;
                    rowBorder.BorderThickness = new(IconOnlyFrame); rowBorder.Padding = new(IconOnlyPadding); rowBorder.Margin = new(0, 0, 4, 5);
                }
                else if (packedColumn > 0) { packedRow++; packedColumn = 0; }
                if (iconOnly)
                {
                    if (iconRun is null)
                    {
                        if (packedColumn > 0) { packedRow++; packedColumn = 0; }
                        iconRun = new C.WrapPanel();
                        while (packed.RowDefinitions.Count <= packedRow) packed.RowDefinitions.Add(new() { Height = W.GridLength.Auto });
                        C.Grid.SetRow(iconRun, packedRow); C.Grid.SetColumnSpan(iconRun, 3);
                        packed.Children.Add(iconRun);
                    }
                    iconRun.Children.Add(rowBorder);
                }
                else
                {
                    while (packed.RowDefinitions.Count <= packedRow) packed.RowDefinitions.Add(new() { Height = W.GridLength.Auto });
                    C.Grid.SetRow(rowBorder, packedRow); C.Grid.SetColumn(rowBorder, packedColumn); C.Grid.SetColumnSpan(rowBorder, compact ? 1 : 3);
                    packed.Children.Add(rowBorder);
                    if (!compact || ++packedColumn == 3) { packedRow++; packedColumn = 0; }
                }
                if (editingButtons && !child)
                {
                    rowBorder.Cursor = System.Windows.Input.Cursors.Hand;
                    rowBorder.MouseLeftButtonUp += (_, e) => { OpenSpellSettings?.Invoke(definition.Id, parent.SpellId, parent.Target); e.Handled = true; };
                }
                clickRows.Add((rowBorder, parent));
                rows[(row.Priority, row.Rule.SpellId, child)] = (time, image, present, detail, rowBorder);
            }
        }
        UpdateClickHint();
        foreach (var (row, child) in allRows)
        {
            var controls = rows[(row.Priority, row.Rule.SpellId, child)];
            if (controls.Time.Text != row.Time) controls.Time.Text = row.Time;
            void SetDetail(C.TextBlock label, string text)
            {
                SetLabel(label, text);
                var visibility = text.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
                if (label.Visibility != visibility) { label.Visibility = visibility; measureNeeded = true; }
                label.ToolTip = null;
            }
            string present = row.State == "Active" && row.Rule.Alternatives is { Length: > 0 }
                && !string.IsNullOrWhiteSpace(row.MatchedSpellName) ? "Present: " + row.MatchedSpellName : "";
            string caster = row.State == "Active" && row.Rule.Caster == SpellCasterKind.Anyone
                ? string.IsNullOrWhiteSpace(row.CasterName) ? "Caster unknown" : "Cast by " + row.CasterName : "";
            string detail = string.Join(" · ", new[] { child ? null : row.Rule.ClickKey, caster }.Where(s => !string.IsNullOrEmpty(s)));
            var parent = definition.Spells[row.Priority - 1];
            bool iconOnly = !child && parent.View == OverlayButtonView.IconOnly;
            bool compact = !child && parent.View is OverlayButtonView.Compact or OverlayButtonView.IconOnly;
            SetDetail(controls.Present, compact ? "" : present); SetDetail(controls.Detail, compact ? "" : detail);
            string description = SpellHoverText(parent, row.Name);
            string hover = iconOnly ? description + "\n" + row.Time : description;
            if (iconOnly) ShowIconOnlyStatus(controls.Border, row);
            controls.Border.ToolTip = hover;
            normalSpellRepeatHints[controls.Border] = hover;
            W.Automation.AutomationProperties.SetName(controls.Border, description);
            var icon = icons.Get(IconFor(row));
            if (!ReferenceEquals(controls.Icon.Source, icon)) controls.Icon.Source = icon;
        }
        RefreshRepeatAppearance();
        if (measureNeeded)
        {
            contentStack.InvalidateMeasure(); columnFrame.InvalidateMeasure(); columnSurface.InvalidateMeasure();
            // Child invalidations normally bubble during the next layout pass. Resolve them now so
            // placement uses the new content height on this poll, not the previous row count.
            foreach (W.UIElement child in ((C.Grid)shell.Child).Children) child.InvalidateMeasure();
            shell.Child.InvalidateMeasure(); shell.InvalidateMeasure();
            shell.Measure(new(shellWidth, double.PositiveInfinity));
            dockRoot.InvalidateMeasure(); dockRoot.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            naturalSize = dockRoot.DesiredSize; measureNeeded = false;
            // Previews use natural dimensions. Live placement owns the HWND size once attached to a frame.
            // Reassigning these every poll expands a fitted window before Place shrinks it again.
            if (!followsFrame) { Width = naturalSize.Width * definition.Scale; Height = naturalSize.Height * definition.Scale; }
        }
    }
    private const string AppliedBackground = "#1E4A2E", AppliedBorder = "#4FB36D", MissingBackground = "#531F29", MissingBorder = "#BB5862";
    private const double IconOnlyFrame = 2, IconOnlyPadding = 3;
    // Red means missing. Unknown casters, unavailable data and unconfirmed parts keep the plain frame.
    private void ShowIconOnlyStatus(C.Border border, WatchedSpellRow row)
    {
        var (background, frame) = row.Applied ? (AppliedBackground, AppliedBorder)
            : row.Missing ? (MissingBackground, MissingBorder) : (theme.Button, theme.ButtonBorder);
        if (normalSpellRepeatBorders[border].StatusColor == frame) return;
        border.Background = Brush(background);
        normalSpellRepeatBorders[border] = (Brush(frame), new(IconOnlyFrame), frame);
    }
    private static string SpellHoverText(SpellWatch spell, string? name = null) => (name ?? spell.DisplayName)
        + (spell.ClickKey is { } key ? "  [" + key.Replace("+", " + ", StringComparison.Ordinal) + "]" : "");
    internal void Place(SpellOverlayDefinition definition, GameFrame? frame)
    {
        if (frame is null) { CancelLayoutEdit(); currentFrame = null; if (IsVisible) Hide(); return; }
        if (edit is { } gesture && definition.FollowCharacterWindow && frame != gesture.Frame) CancelLayoutEdit();
        currentFrame = frame; definition = EffectiveDefinition(edit?.Preview ?? definition); currentDefinition = definition;
        followsFrame = true;
        if (!IsVisible)
        {
            Show();
            QueueSurfaceRepaint();
            if (!TeamBarApplication.OverlayTopmost) GameViewStacking.SetOverlayBand(this, false);
        }
        nint handle = new WindowInteropHelper(this).Handle;
        double dpi = GetDpiForWindow(handle) / 96.0;
        var areas = ReadDesktopAreas();
        var free = definition.FreePosition ?? freeSeed;
        if (!definition.FollowCharacterWindow && free is null)
        {
            var initialSize = SpellOverlayLayout.Size(naturalSize.Width, naturalSize.Height, dpi, definition.Scale, frame);
            var initial = AnchorPositions.Project(new(definition.X, definition.Y), initialSize, frame.Area);
            free = freeSeed = new(initial.X, initial.Y);
        }
        var placementFrame = definition.FollowCharacterWindow ? frame : SpellOverlayLayout.DesktopFrame(new(free!.X, free.Y), areas,
            SpellOverlayLayout.NaturalPixels(naturalSize.Width, naturalSize.Height, dpi, definition.Scale));
        var size = SpellOverlayLayout.Size(naturalSize.Width, naturalSize.Height, dpi, definition.Scale, placementFrame);
        var positions = new CharacterPositions(definition.Character, new(definition.X, definition.Y), definition.Screens ?? []);
        var point = definition.FollowCharacterWindow ? AnchorPositions.Resolve(positions, size, frame)
            : WindowLayouts.Clamp(new(free!.X, free.Y), size, [placementFrame.Area]);
        // While arranging buttons, keep the center bar under the same screen point
        // as side controls appear. Clamp the complete display to its placement area.
        if (editingButtons && editShellOrigin is not null) point = wholeBounds.Location;
        if (columnPlacement is { } grouped && edit is null) { point = grouped.Location; size = grouped.Size; }
        if (wholeBounds != new System.Drawing.Rectangle(point, size)) { CancelSpellClick(); CancelCharacterFocus(); }
        wholeBounds = new(point, size);
        SetBounds(handle, wholeBounds, unifiedContainer);
        UpdateLayout();
        if (columnPlacement is null && editingButtons && editShellOrigin is { } origin)
        {
            if (definition.FollowCharacterWindow && editAnchorFrame is { } initial)
                origin.Offset(frame.Area.Left - initial.Area.Left, frame.Area.Top - initial.Area.Top);
            var actual = shell.PointToScreen(new(0, 0));
            point.Offset(origin.X - (int)Math.Round(actual.X), origin.Y - (int)Math.Round(actual.Y));
            wholeBounds = new(WindowLayouts.Clamp(point, size, [placementFrame.Area]), size);
            SetBounds(handle, wholeBounds, unifiedContainer);
        }
        PositionButtonEditor();
        if (!UnifiedMember && layoutLock is not null && size.Width >= 40 && size.Height >= 32)
        {
            // Ownership keeps the corner above the body when an unlocked body takes focus.
            if (layoutLock.Owner is null) layoutLock.Owner = this;
            layoutLock.SetDefinition(definition, layoutError);
            if (!layoutLock.IsVisible)
            {
                layoutLock.Show();
                if (!TeamBarApplication.OverlayTopmost) GameViewStacking.SetOverlayBand(layoutLock, false);
            }
            var shellBounds = shell.TransformToAncestor(this).TransformBounds(new(0, 0, shell.ActualWidth, shell.ActualHeight));
            double factor = size.Width / naturalSize.Width;
            int side = Math.Max(1, (int)Math.Round(28 * factor)), inset = Math.Max(1, (int)Math.Round(4 * factor));
            var corner = PointToScreen(new(shellBounds.Right, shellBounds.Top));
            SetBounds(new WindowInteropHelper(layoutLock).Handle, new((int)corner.X - side * layoutLock.ButtonCount - inset, (int)corner.Y + inset, side * layoutLock.ButtonCount, side));
        }
        else layoutLock?.Hide();
    }
    // Layered windows can have the correct bounds and unchanged WPF content after
    // a restore while their desktop surface is stale. Request a full paint once
    // the new owner, bounds and layout have settled, without erasing or activating.
    internal bool SurfaceRepaintPending { get; private set; }
    internal void QueueSurfaceRepaint()
    {
        if (SurfaceRepaintPending || Dispatcher.HasShutdownStarted) return;
        SurfaceRepaintPending = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            SurfaceRepaintPending = false;
            if (!IsVisible || W.PresentationSource.FromVisual(this) is not HwndSource source ||
                source.IsDisposed || source.Handle == 0) return;
            shell.InvalidateVisual();
            dockRoot.InvalidateVisual();
            InvalidateRect(source.Handle, 0, false);
        }));
    }

    [DllImport("user32.dll")]
    private static extern bool InvalidateRect(nint window, nint rectangle, bool erase);

    private static void SetBounds(nint handle, System.Drawing.Rectangle bounds, bool preserveZOrder = false)
    {
        if (!GetWindowRect(handle, out var current) || current.Left != bounds.X || current.Top != bounds.Y
            || current.Right - current.Left != bounds.Width || current.Bottom - current.Top != bounds.Height)
            SetWindowPos(handle, new(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height,
                preserveZOrder || !TeamBarApplication.OverlayTopmost ? 0x14u : 0x10u);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Bounds { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Bounds bounds);
    [DllImport("user32.dll")] private static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] private static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
}
