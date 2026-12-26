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
    private readonly Dictionary<(int, int, bool), SpellTile> rows = [];
    private readonly Dictionary<(SpellTargetKind, int), int> seenIcons = [];
    private readonly Dictionary<C.Border, (M.Brush Brush, W.Thickness Thickness, string? StatusColor)> normalSpellRepeatBorders = [];
    private readonly Dictionary<C.Border, (string Text, AbilityAction? Source, bool HasCountdown)> spellHints = [];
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
            if (editingButtons) return;
            if (currentDefinition is { } d) openSettings?.Invoke(d.Id);
        }, openSettings is not null, addBar is null ? null : () => { if(currentDefinition is {} d) addBar(d.Id); });
        IsVisibleChanged += (_, _) => { if (!IsVisible) { CancelCharacterFocus(); characterFocusWindow?.Hide(); EndButtonEditing(); CancelLayoutEdit(); CancelSpellClick(); layoutLock?.Hide(); } else UpdateInputMode(); };
        Closed += (_, _) => { autoLockTimer.Stop(); CancelCharacterFocus(); CloseCharacterFocusWindow(); EndButtonEditing(); CancelLayoutEdit(); CancelSpellClick(); clickShield?.Dispose(); clickShield = null; layoutLock?.CloseWithDisplay(); };
        Title = "Team Bar · Action dock"; ShowInTaskbar = false; ShowActivated = false; Topmost = TeamBarApplication.OverlayTopmost;
        WindowStyle = W.WindowStyle.None; ResizeMode = W.ResizeMode.NoResize; AllowsTransparency = true;
        Background = M.Brushes.Transparent; FontFamily = new("Segoe UI"); IsHitTestVisible = false;
        UseLayoutRounding = true; SnapsToDevicePixels = true;
        DpiChanged += (_, _) => measureNeeded = true;
        var stack = contentStack = new C.StackPanel();
        InitializeNameplate();
        nameplate.Margin = new(0, 0, saveLayout is null ? 0 : addBar is not null ? 112 : openSettings is null ? 32 : 62, 10);
        hint.FontSize = 11; hint.Foreground = Brush(theme.DetailText ?? theme.Text); hint.Opacity = .8;
        hint.TextWrapping = W.TextWrapping.Wrap; hint.Margin = new(0, 9, saveLayout is null ? 0 : 24, 0);
        stack.Children.Add(nameplate); InitializeContainerBarControls(stack); stack.Children.Add(targetNameplate); stack.Children.Add(body); stack.Children.Add(hint);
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
        UpdateNameplateTheme();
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
        UpdateCooldowns(state);
        UpdateContainerBarControls();
        RenderDockGroups(definition);
        ObserveLockState(); UpdateInputMode(); layoutLock?.SetDefinition(definition, layoutError);
        var allRows = state.Rows.SelectMany(row => new[] { (Row: row, Child: false) }
            .Concat((row.Rule.View is OverlayButtonView.Compact or OverlayButtonView.IconOnly ? [] : row.Children ?? []).Select(child => (Row: child, Child: true)))).ToArray();
        var parents = state.Rows.ToDictionary(row => row.Priority);
        SpellWatch EffectiveParent(int priority)
        {
            var rule = definition.Spells[priority - 1];
            return rule.AutoKey ? rule with { ClickKey = parents[priority].EffectiveKey } : rule;
        }
        foreach (var (row, _) in allRows)
            if (row.Rule.Alternatives is not { Length: > 0 } && row.IconId is { } id) seenIcons[(row.Rule.Target, row.Rule.SpellId)] = id;
        int? IconFor(WatchedSpellRow row) => row.IconId ?? (row.Rule.Alternatives is { Length: > 0 } ? row.Rule.IconId
            : seenIcons.TryGetValue((row.Rule.Target, row.Rule.SpellId), out int id) ? id : null);
        void SetLabel(C.TextBlock label, string value)
        { if (label.Text != value) { label.Text = value; measureNeeded = true; } }
        UpdateNameplate(definition, state);
        UpdateTargetNameplate(definition, state);
        bool hidePrompt = !definition.ShowTargetNameplate && state.TargetDisplay == SpellTargetDisplay.None
            && !HasClickMappings && !editingButtons && !CanEdit;
        var hintVisibility = UnifiedMember || hidePrompt ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (hint.Visibility != hintVisibility) { hint.Visibility = hintVisibility; measureNeeded = true; }
        if (!HasClickMappings && !editingButtons)
        {
            hint.TextWrapping = W.TextWrapping.Wrap;
            SetLabel(hint, state.Rows.Length == 0 ? state.Message : "Display only · Record a shortcut in Action settings");
            hint.ToolTip = hint.Text;
        }
        if (Opacity != definition.Opacity) Opacity = definition.Opacity;
        double shellWidth=UnifiedShellWidth(definition);
        if (shell.Width != shellWidth) { shell.Width = shellWidth; measureNeeded = true; }
        // Icon status changes only repaint the frame. Keep the same hit target under a held mouse.
        static string LayoutStatus(WatchedSpellRow row) =>
            row.Rule.View == OverlayButtonView.IconOnly ? "" : $"{row.State}:{row.Missing}";
        string key = definition.TightSpacing + ":" + string.Join(",",definition.ActionOrder ?? []) + ":" + definition.Width + ":" + editingButtons + ":" + string.Join("|", allRows.Select(r => $"{r.Row.Priority}:{r.Row.DisplayPriority}:{r.Row.Rule.SpellId}:{r.Row.Rule.ActionId}:{LayoutStatus(r.Row)}:{r.Row.Name}:{r.Child}:{r.Row.EffectiveKey}:{r.Row.SourceToken}:{r.Row.Rule.Target}:{r.Row.Rule.View}:{r.Row.Rule.ShowCompactName}:{r.Row.Rule.AllowRepeat}"));
        if (key != layoutKey || rows.Count != allRows.Length)
        {
            CancelSpellClick(); layoutKey = key; body.Children.Clear(); rows.Clear(); clickRows.Clear(); abilityTokens.Clear(); normalSpellRepeatBorders.Clear(); spellHints.Clear(); measureNeeded = true;
            var packed = definition.ActionOrder is null ? new DockActionGrid() : null;
            if (packed != null && allRows.Length > 0) body.Children.Add(packed.Grid);
            foreach (var (row, child) in allRows)
            {
                var parent = EffectiveParent(row.Priority);
                var tile = BuildSpellTile(theme, definition, row, parent, child, icons.Get(IconFor(row),row.Rule.Target));
                var rowBorder = tile.Border;
                normalSpellRepeatBorders[rowBorder] = (rowBorder.BorderBrush, rowBorder.BorderThickness, null);
                rowBorder.MouseEnter += (_, _) => { if (ClickSurface && CanClickSpell(parent)) rowBorder.BorderBrush = Brush(theme.Accent); };
                rowBorder.MouseLeave += (_, _) => rowBorder.BorderBrush = IsRepeatingSpell(parent) ? Brush(theme.Accent)
                    : normalSpellRepeatBorders.TryGetValue(rowBorder, out var normal) ? normal.Brush : rowBorder.BorderBrush;
                packed?.Place(rowBorder, child ? OverlayButtonView.SpellList : parent.View, editingButtons);
                if (editingButtons && !child)
                {
                    var watch = definition.Spells[row.Priority - 1];
                    rowBorder.Tag = watch;
                    rowBorder.Cursor = System.Windows.Input.Cursors.Hand;
                    if(parent.ActionId is {} actionId) EnableReorder(rowBorder,definition,"a:"+actionId);
                    rowBorder.MouseLeftButtonUp += (_, e) => { e.Handled = true; RequestAbilityEditor(watch); };
                }
                clickRows.Add((rowBorder, parent));
                abilityTokens[rowBorder] = parents[row.Priority].SourceToken;
                rows[(row.Priority, row.Rule.SpellId, child)] = tile;
            }
            if(definition.ActionOrder is not null) PackActions(definition,allRows);
            RefreshEditorSource();
        }
        foreach (var (timer, tile) in reuseTiles.Values)
        {
            var seconds = reuseSeconds?.GetValueOrDefault(timer);
            if (tile.SetTimer(seconds)) measureNeeded = true;
            W.Automation.AutomationProperties.SetName(tile.Time, $"{timer.Character} · {timer.Name} · {AbilityAction.FormatCountdown(seconds)}");
        }
        foreach(var (id,label) in trackedLabels)
        {
            var tracked=state.Tracked.GetValueOrDefault(id);
            SetLabel(label,tracked?.Time ?? "—");
            label.Foreground=Brush(tracked?.Missing==true ? "#FFB7BA" : theme.Accent);
        }
        var reading = ActionReadingStatus();
        foreach (var (row, child) in allRows)
        {
            var controls = rows[(row.Priority, row.Rule.SpellId, child)];
            // Expanded effects share one cast. Only missing children inherit its running timer.
            var source = parents[row.Priority];
            var cast = reading == ActionReading.Live ? source.Action : null;
            var action = child && !row.Missing ? null : cast;
            bool cooling = source.Rule.ShowCooldown && action?.OnCooldown == true;
            bool waiting = row.Missing && cooling;
            string countdown = source.Rule.ShowCooldown ? action?.Countdown ?? "Unknown" : "";
            // Three Compact tiles share a row. Keep the label clear of the icon at minimum width.
            bool narrow = row.Rule.View == OverlayButtonView.Compact && (definition.Width - (unifiedContainer ? 44 : 28)) / 3 < 110;
            bool reuseOnly = row.Rule.TimerOnly && (row.Rule.TrackSlow == null || row.State == "Cooldown");
            string timer = waiting ? (narrow ? "CD\n" : "On cooldown\n") + countdown : reuseOnly ? countdown : row.Time;
            bool secondaryCooldown = cooling && !waiting && !reuseOnly;
            bool ready = !child && row.Rule.ShowCooldown && action?.Seconds == 0;
            if (!child && row.Rule.View == OverlayButtonView.Compact && secondaryCooldown)
                timer += "\nCD " + countdown;
            if (controls.SetTimer(action?.Seconds, source.Rule.ShowCooldown, reuseOnly ? null : timer, waiting)) measureNeeded = true;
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
            var parent = EffectiveParent(row.Priority);
            string? command = parent.AutoKey ? ActionDisplayState.CommandLabel(source.Action) : null;
            string? shortcut = child ? null : command ?? parent.ClickKey ?? (parent.AutoKey ? "Key unavailable" : null);
            string detail = string.Join(" · ", new[] { shortcut, caster, secondaryCooldown ? "CD " + countdown : null }
                .Where(s => !string.IsNullOrEmpty(s)));
            bool iconOnly = !child && parent.View == OverlayButtonView.IconOnly;
            bool compact = !child && parent.View is OverlayButtonView.Compact or OverlayButtonView.IconOnly;
            SetDetail(controls.Present, compact ? "" : present); SetDetail(controls.Detail, compact ? "" : detail);
            string description = SpellHoverText(parent, row.Name, command);
            string hover = iconOnly && waiting ? description + "\nOn cooldown · " + countdown
                : iconOnly ? description + "\n" + timer + (secondaryCooldown ? " · CD " + countdown : "") : description;
            if (iconOnly || row.Missing) ShowSpellStatus(controls, row, iconOnly, waiting);
            spellHints[controls.Border] = (hover, cast, iconOnly && cooling);
            W.Automation.AutomationProperties.SetName(controls.Border, description + (ready || cooling || row.Rule.ShowCooldown && row.Rule.TimerOnly ? " · Cooldown " + countdown : ""));
            var icon = icons.Get(IconFor(row),row.Rule.Target);
            if (!ReferenceEquals(controls.Icon.Source, icon)) controls.Icon.Source = icon;
        }
        RefreshRepeatAppearance();
        UpdateClickHint();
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
    private const string CooldownBackground = "#303942", CooldownBorder = "#98A6B3", CooldownText = "#E2E8ED";
    private const string AppliedBackground = "#1E4A2E", AppliedBorder = "#4FB36D", MissingBackground = "#531F29", MissingBorder = "#BB5862";
    // Live tiles and the input-free column preview use the same face and spacing.
    internal sealed record SpellTile(C.Border Border, C.Grid Face, C.Image Icon, C.TextBlock Symbol, C.TextBlock Time,
        C.TextBlock Present, C.TextBlock Detail, C.Border ReadyMark, C.TextBlock Name, OverlayButtonView View,
        bool Child)
    {
        private readonly M.Brush normalTime = Time.Foreground;
        private readonly M.Brush? normalBackground = Time.Background;
        private bool wasWaiting;

        // Only the presentation is shared. A reuse timer never controls sequence delivery.
        // Target effects can have their own duration even while the cast is ready.
        internal bool SetTimer(int? seconds, bool enabled = true, string? effect = null, bool waiting = false)
        {
            bool ready = enabled && seconds == 0;
            bool cooling = enabled && seconds > 0;
            bool iconOnly = View == OverlayButtonView.IconOnly;
            string text = effect ?? (enabled && !ready ? AbilityAction.FormatCountdown(seconds) : "");
            if (iconOnly) text = cooling || enabled && effect is null ? ButtonCooldown.IconText(seconds) : "";
            var mark = !Child && ready ? W.Visibility.Visible : W.Visibility.Collapsed;
            var visibility = text.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
            bool changed = ReadyMark.Visibility != mark || Time.Visibility != visibility || Time.Text != text;
            if (ReadyMark.Visibility != mark) ReadyMark.Visibility = mark;
            if (Time.Visibility != visibility) Time.Visibility = visibility;
            if (Time.Text != text) Time.Text = text;
            double opacity = cooling ? .45 : 1;
            if (Icon.Opacity != opacity || wasWaiting != waiting)
            {
                Icon.Opacity = Symbol.Opacity = opacity;
                wasWaiting = waiting;
                Time.Foreground = !cooling ? normalTime : Brush(waiting && !iconOnly ? CooldownText : ButtonCooldown.CountdownColor);
                if (View == OverlayButtonView.SpellList) Time.FontSize = waiting ? 11 : 13;
                if (iconOnly) Time.Background = waiting ? Brush(CooldownBackground) : normalBackground;
                changed = true;
            }
            return changed;
        }
    }

    internal static SpellTile BuildSpellTile(
        FloatingTheme theme, SpellOverlayDefinition definition, WatchedSpellRow row, SpellWatch parent, bool child, M.ImageSource? artwork) =>
        BuildSpellTile<C.Border>(theme, definition, row, parent, child, artwork);

    // The editable preview supplies a focusable, invokable border around the same live artwork.
    internal static SpellTile BuildSpellTile<TBorder>(
        FloatingTheme theme, SpellOverlayDefinition definition, WatchedSpellRow row, SpellWatch parent, bool child, M.ImageSource? artwork)
        where TBorder : C.Border, new()
    {
        var border = new TBorder { Background = Brush(row.Missing ? MissingBackground : theme.Button),
            BorderBrush = Brush(row.Missing ? MissingBorder : theme.ButtonBorder), BorderThickness = new(1),
            CornerRadius = new(5), ToolTip = SpellHoverText(parent, row.Name) };
        W.Automation.AutomationProperties.SetName(border, border.ToolTip.ToString());
        var view = child ? OverlayButtonView.SpellList : parent.View;
        string text = child || view == OverlayButtonView.Compact || definition.ActionOrder is not null
            ? row.Name : $"{row.DisplayPriority ?? row.Priority}. {row.Name}";
        var tile = BuildActionTile(border, theme, view, text, artwork, definition.TightSpacing,
            child, row.Missing, row.Children is not null);
        if (view == OverlayButtonView.Compact && !parent.ShowCompactName) tile.Name.Visibility = W.Visibility.Collapsed;
        border.Child = tile.Face;
        return tile;
    }

    private static SpellTile BuildActionTile(C.Border rowBorder, FloatingTheme theme, OverlayButtonView view,
        string text, M.ImageSource? artwork, bool tight, bool child = false, bool missing = false,
        bool hasChildren = false, string glyph = "✦")
    {
        bool compact = view == OverlayButtonView.Compact;
        bool iconOnly = view == OverlayButtonView.IconOnly;
        var grid = new C.Grid { Margin = new(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new() { Width = new(34) }); grid.ColumnDefinitions.Add(new() { Width = new(1, W.GridUnitType.Star) });
        // Keep the name lane stable across 10:00 -> 9:59 and hour-format changes.
        grid.ColumnDefinitions.Add(new() { Width = new(72) });
        var image = new C.Image { Width = 28, Height = 28, Source = artwork, VerticalAlignment = W.VerticalAlignment.Center };
        var symbol = new C.TextBlock { Text = glyph, FontSize = 22, Foreground = Brush(theme.Accent),
            HorizontalAlignment = W.HorizontalAlignment.Center, VerticalAlignment = W.VerticalAlignment.Center };
        var iconFrame = new C.Grid(); iconFrame.Children.Add(symbol);
        iconFrame.Children.Add(image); grid.Children.Add(iconFrame);
        var name = new C.TextBlock { Text = text, FontSize = child ? 12 : 13, FontWeight = W.FontWeights.SemiBold,
            Foreground = Brush(missing ? "#FFB7BA" : theme.Text), TextTrimming = W.TextTrimming.CharacterEllipsis,
            VerticalAlignment = W.VerticalAlignment.Center, Margin = new(5, 0, 10, 0) };
        var labels = new C.StackPanel { VerticalAlignment = W.VerticalAlignment.Center }; labels.Children.Add(name);
        C.TextBlock DetailLabel() => new() { FontSize = 10, Foreground = Brush(missing ? "#FFB7BA" : theme.Accent),
            Margin = new(5, 2, 10, 0), TextTrimming = W.TextTrimming.CharacterEllipsis, Visibility = W.Visibility.Collapsed };
        var present = DetailLabel(); labels.Children.Add(present);
        var detail = DetailLabel(); labels.Children.Add(detail);
        C.Grid.SetColumn(labels, 1); grid.Children.Add(labels);
        var time = new C.TextBlock { FontFamily = new("Consolas"), FontSize = 13, VerticalAlignment = W.VerticalAlignment.Center,
            TextAlignment = W.TextAlignment.Right, TextWrapping = W.TextWrapping.Wrap,
            Foreground = Brush(missing ? "#FFB7BA" : theme.Accent) };
        C.Grid.SetColumn(time, 2); grid.Children.Add(time);
        rowBorder.Padding = new(7, 4, 7, 4);
        rowBorder.Margin = new(child ? 18 : 0, 0, 0, hasChildren ? 3 : 5);
        if (compact)
        {
            grid.ColumnDefinitions.Clear(); grid.ColumnDefinitions.Add(new() { Width = new(30) }); grid.ColumnDefinitions.Add(new());
            // The status and single-line alias share the space beside the icon.
            // With no timer the remaining label centers vertically on its own.
            iconFrame.Width = image.Width;
            iconFrame.Height = image.Height;
            iconFrame.VerticalAlignment = W.VerticalAlignment.Center;
            grid.Children.Remove(time);
            labels.Children.Insert(0, time);
            labels.Margin = new(3, 0, 0, 0);
            time.FontSize = 10;
            time.TextAlignment = W.TextAlignment.Left;
            name.FontSize = 11;
            name.TextWrapping = W.TextWrapping.NoWrap;
            name.Margin = new(0);
            grid.Margin = new(0);
            rowBorder.Padding = new(4, 3, 4, 3);
            rowBorder.Margin = new(0, 0, 4, 5);
        }
        else if (iconOnly)
        {
            grid.ColumnDefinitions.Clear(); grid.Margin = new(0);
            labels.Visibility = W.Visibility.Collapsed; time.Visibility = W.Visibility.Collapsed;
            time.VerticalAlignment = W.VerticalAlignment.Bottom;
            time.HorizontalAlignment = W.HorizontalAlignment.Center;
            time.Background = Brush(theme.Button);
            time.FontSize = 10;
            rowBorder.BorderThickness = new(IconOnlyFrame); rowBorder.Padding = new(IconOnlyPadding); rowBorder.Margin = new(0, 0, 4, 5);
        }
        if(tight)
        {
            rowBorder.Margin=new(rowBorder.Margin.Left,0,2,2);
            if(!iconOnly) rowBorder.Padding=new(4,1,4,1);
        }
        var mark = new C.Border
        {
            Background = Brush(ButtonCooldown.ReadyBackground), CornerRadius = new(7), Width = 14, Height = 14,
            HorizontalAlignment = W.HorizontalAlignment.Right, VerticalAlignment = W.VerticalAlignment.Top,
            Visibility = W.Visibility.Collapsed, IsHitTestVisible = false,
            Child = new System.Windows.Shapes.Path
            {
                Data = M.Geometry.Parse("M 3,7 L 6,10 L 11,4"), Stroke = Brush(ButtonCooldown.ReadyStroke),
                StrokeThickness = 2, StrokeLineJoin = M.PenLineJoin.Round
            }
        };
        W.Automation.AutomationProperties.SetName(mark, "Ready");
        if (!compact && !iconOnly)
        {
            // Reserve space for the mark before measuring the ellipsized text.
            var line = new C.DockPanel { HorizontalAlignment = W.HorizontalAlignment.Left };
            labels.Children.Remove(name);
            mark.VerticalAlignment = W.VerticalAlignment.Center;
            C.DockPanel.SetDock(mark, C.Dock.Right);
            line.Children.Add(mark);
            line.Children.Add(name);
            labels.Children.Insert(0, line);
        }
        else
        {
            C.Panel.SetZIndex(mark, 1);
            (compact ? iconFrame : grid).Children.Add(mark);
        }
        if (artwork == null && glyph.Length == 0 && !iconOnly)
        {
            // Text-only saved actions need the full label width. The ready mark
            // can still occupy the leading edge when there is no icon.
            grid.ColumnDefinitions[0].Width = W.GridLength.Auto;
            iconFrame.Width = double.NaN;
            iconFrame.Height = image.Height;
            image.Visibility = symbol.Visibility = W.Visibility.Collapsed;
            mark.VerticalAlignment = W.VerticalAlignment.Center;
        }
        return new(rowBorder, grid, image, symbol, time, present, detail, mark, name, view, child);
    }
    private const double IconOnlyFrame = 2, IconOnlyPadding = 3;
    // Red means missing. Unknown casters, unavailable data and unconfirmed parts keep the plain frame.
    private void ShowSpellStatus(SpellTile tile, WatchedSpellRow row, bool iconOnly, bool waiting)
    {
        var border = tile.Border;
        var (background, frame) = waiting ? (CooldownBackground, CooldownBorder)
            : row.Applied ? (AppliedBackground, AppliedBorder)
            : row.Missing ? (MissingBackground, MissingBorder) : (theme.Button, theme.ButtonBorder);
        if (normalSpellRepeatBorders[border].StatusColor == frame) return;
        border.Background = Brush(background);
        if (!iconOnly)
        {
            tile.Name.Foreground = Brush(waiting ? CooldownText : "#FFB7BA");
            tile.Detail.Foreground = Brush(waiting ? "#C4D0DC" : "#FFB7BA");
        }
        // Preserve the repeat outline and the original hit target across timer changes.
        normalSpellRepeatBorders[border] = (Brush(frame), normalSpellRepeatBorders[border].Thickness, frame);
    }
    private static string SpellHoverText(SpellWatch spell, string? name = null, string? command = null)
    {
        string? shortcut = command ?? spell.ClickKey?.Replace("+", " + ", StringComparison.Ordinal);
        return (name ?? spell.DisplayName) + (shortcut is null ? "" : $"  [{shortcut}]");
    }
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
            if (!TeamBarApplication.OverlayTopmost) GameViewStacking.SetOverlayBand(false, this);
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
                if (!TeamBarApplication.OverlayTopmost) GameViewStacking.SetOverlayBand(false, layoutLock);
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
