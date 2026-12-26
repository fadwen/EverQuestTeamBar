using D = System.Drawing;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;
using System.Windows.Interop;

namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    // WPF templates belong to their dispatcher. Share one across the preview and overlays on each UI thread.
    [ThreadStatic] private static C.ControlTemplate? editControlTemplate;
    private static C.ControlTemplate EditControlTemplate() => editControlTemplate ??= (C.ControlTemplate)W.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Face" CornerRadius="5" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Face" Property="Opacity" Value=".78"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Face" Property="BorderBrush" Value="{Binding Foreground, RelativeSource={RelativeSource TemplatedParent}}"/><Setter TargetName="Face" Property="BorderThickness" Value="2"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    private bool editingButtons;
    internal bool ContainerEditing => editingButtons;
    internal Action<SpellOverlayWindow, bool>? ContainerEditingChanged;
    internal Action<SpellOverlayWindow, W.FrameworkElement, SpellWatch>? OpenSpellSettings;
    internal Func<SpellOverlayWindow, SpellOverlayWindow[]>? EditingGroup;
    private SpellOverlayWindow[] EditingWindows() => EditingGroup?.Invoke(this) ?? [this];
    internal bool FlushButtonEditor() => buttonEditor is not OverlayButtonEditor editor || editor.FlushButtonEdit();
    private bool FlushEditingGroup(SpellOverlayWindow[]? windows = null) =>
        (windows ?? EditingWindows()).All(window => window.FlushButtonEditor());
    internal void SetContainerEditing(bool value)
    { if(editingButtons != value) ToggleButtonEditing(); }
    private Action<SpellOverlayWindow, W.FrameworkElement, SpellDockSide, string?, string?, int, bool, int?>? openButtonEditor;
    private string? buttonEditError;
    private W.Window? buttonEditor;
    private W.FrameworkElement? editorAnchor;
    private (string Group, string Button)? editorSource;
    private SpellWatch? editorAbility;
    private bool HasEditorSource => editorSource.HasValue || editorAbility != null;
    private C.Border? sourceOutline;
    private ShortcutEditorConnector? sourceConnector;
    private SpellDockSide editorSide;
    private D.Rectangle lastAnchorInDisplay;
    private readonly record struct EditorPlacement(D.Rectangle Bounds, double Scale);
    private EditorPlacement? replacingEditor;
    private bool keepEditorPosition;
    private D.Point? editShellOrigin;
    private GameFrame? editAnchorFrame;

    internal string? ButtonEditorOverlayId => currentDefinition?.Id;
    internal Action<SpellOverlayWindow, W.FrameworkElement, SpellDockSide, string?, string?, int, bool, int?>? OpenButtonEditor
    {
        get => openButtonEditor;
        set
        {
            openButtonEditor = value;
            if (value is null) EndButtonEditing();
            UpdateButtonChrome();
        }
    }

    private void UpdateButtonChrome()
    {
        layoutLock?.SetButtonEditing(openButtonEditor is not null, editingButtons);
        nameplate.Margin = new(0, 0, unifiedContainer || layoutLock is null ? 0 : layoutLock.ButtonCount * 28 + 6, 10);
        measureNeeded = true;
    }

    internal void ToggleButtonEditing()
    {
        if (openButtonEditor is null || currentDefinition is null || clickBusy) return;
        CancelLayoutEdit(); CancelSpellClick();
        if (editingButtons)
        {
            if (!FlushEditingGroup() || !FinishDockTitle(save: true)) return;
            EndButtonEditing();
        }
        else
        {
            if (IsVisible && W.PresentationSource.FromVisual(shell) is not null)
            {
                var origin = shell.PointToScreen(new(0, 0));
                editShellOrigin = new((int)Math.Round(origin.X), (int)Math.Round(origin.Y));
                editAnchorFrame = currentFrame;
            }
            editingButtons = true;
            buttonEditError = null;
            UpdateButtonChrome();
        }
        RefreshLayout();
        ContainerEditingChanged?.Invoke(this,editingButtons);
    }

    private void EndButtonEditing()
    {
        if (!editingButtons) return;
        CancelColumnWidth();
        EndContainerBarPress();
        EndDockButtonDrag();
        FinishDockTitle(save: false);
        editingButtons = false; editShellOrigin = null; editAnchorFrame = null;
        buttonEditError = null; CancelSpellClick();
        buttonEditor?.Close();
        UpdateButtonChrome();
    }

    private void RequestButtonEditor(W.FrameworkElement anchor, SpellDockSide side, string? group, string? id, int column,
        bool addColumn = false, int? row = null, EditorPlacement? fromArrow = null)
        => RequestEditor(() => openButtonEditor?.Invoke(this, anchor, side, group, id, column, addColumn, row), fromArrow);

    private void RequestAbilityEditor(SpellWatch watch, EditorPlacement? fromArrow = null) => RequestEditor(() =>
    {
        // Editing the same action from a different placement can update its
        // definition during the flush. Never save an inferred cast key.
        if (FindAbilityTile(watch) is { } tile &&
            currentDefinition?.Spells.FirstOrDefault(rule => SameAbility(rule, watch)) is { } latest)
            OpenSpellSettings?.Invoke(this, tile, latest);
    }, fromArrow);

    private void RequestEditor(Action open, EditorPlacement? fromArrow)
    {
        if (!editingButtons || currentDefinition is null) return;
        try
        {
            // Arrows already measured and saved before finding the next tile.
            // A click can come from another column in this dock. Measure the
            // open editor before autosave can rebuild its owner or move it.
            var placement = fromArrow;
            if (placement == null)
            {
                var windows = EditingWindows();
                placement = windows.FirstOrDefault(w => w.editingButtons && w.HasEditorSource &&
                    w.buttonEditor is { IsVisible: true })?.CurrentEditorPlacement();
                if (!FlushEditingGroup(windows)) return;
            }
            buttonEditError = null; UpdateClickHint();
            replacingEditor = placement;
            open();
        }
        catch (Exception error)
        {
            buttonEditError = error.Message; UpdateClickHint();
        }
        finally { replacingEditor = null; }
    }

    internal bool TrackButtonEditor(W.Window editor)
    {
        if (ReferenceEquals(buttonEditor, editor)) return true;
        buttonEditor?.Close();
        if (buttonEditor != null) return false;
        buttonEditor = editor;
        editor.Closed += ButtonEditorClosed;
        return true;
    }
    internal void KeepButtonEditorAboveContainer()
    {
        if (!TeamBarApplication.OverlayTopmost || buttonEditor is not { IsVisible: true } editor) return;
        // Column/slot ownership can change during a poll. Editors are the top
        // layer of the container, without taking keyboard focus from the user.
        SetWindowPos(new WindowInteropHelper(editor).Handle, new(-1), 0, 0, 0, 0, 0x13);
    }

    private void ButtonEditorClosed(object? sender, EventArgs e)
    {
        if (sender is not W.Window editor || !ReferenceEquals(buttonEditor, editor)) return;
        editor.Closed -= ButtonEditorClosed;
        editor.SizeChanged -= ButtonEditorSizeChanged;
        editor.LocationChanged -= ButtonEditorLocationChanged;
        buttonEditor = null; editorAnchor = null; editorSource = null; editorAbility = null;
        keepEditorPosition = false;
        RemoveSourceOutline();
        sourceConnector?.Dispose(); sourceConnector = null;
    }

    internal void ShowButtonEditor(W.Window editor, W.FrameworkElement anchor, SpellDockSide side)
    {
        if (!editingButtons || !IsVisible) return;
        if (!TrackButtonEditor(editor)) return;
        editorAnchor = anchor; editorSide = side;
        lastAnchorInDisplay = D.Rectangle.Empty;
        if (editor is OverlayButtonEditor { IsShortcutEditor: true })
        {
            if (anchor.Tag is DockDropTarget { ButtonId: { } id } target)
                editorSource = (target.Group.Id, id);
            else if (anchor.Tag is SpellWatch watch)
                editorAbility = watch;
        }
        if (HasEditorSource)
        {
            RefreshEditorSource();
            editor.LocationChanged += ButtonEditorLocationChanged;
        }
        editor.Owner = this; editor.WindowStartupLocation = W.WindowStartupLocation.Manual;
        if (!TeamBarApplication.OverlayTopmost) editor.Topmost = false;
        // Only existing placements share a frame. Add and picker popups
        // continue to size and position themselves independently.
        var placement = HasEditorSource ? replacingEditor : null;
        keepEditorPosition = placement.HasValue;
        if (placement is { } previous)
        {
            // Different actions have different natural sizes. Keep the original
            // frame and let the settings scroll inside it as the selection moves.
            editor.SizeToContent = W.SizeToContent.Manual;
            editor.Left = previous.Bounds.Left / previous.Scale;
            editor.Top = previous.Bounds.Top / previous.Scale;
            editor.Width = previous.Bounds.Width / previous.Scale;
            editor.Height = previous.Bounds.Height / previous.Scale;
        }
        else
        {
            editor.Left = Left; editor.Top = Top;
            var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
            var dpi = M.VisualTreeHelper.GetDpi(this);
            editor.MaxWidth = Math.Min(editor.MaxWidth, area.Width / dpi.DpiScaleX);
            editor.MaxHeight = Math.Min(editor.MaxHeight, area.Height / dpi.DpiScaleY);
        }
        editor.SizeChanged += ButtonEditorSizeChanged;
        try
        {
            // Honor the previous editor's physical pixels even when the new
            // column belongs to another monitor or WPF rounds fractional DPI.
            if (placement is { } pinned)
                SetBounds(new WindowInteropHelper(editor).EnsureHandle(), pinned.Bounds, preserveZOrder: true);
            editor.Show(); PositionButtonEditor(); editor.Activate();
            if (HasEditorSource && editor is OverlayButtonEditor panel)
            {
                panel.EnableArrowNavigation(NavigateButtonEditor);
                // A dock may span several overlay windows. Keep one selected
                // placement after a successful click or arrow change.
                foreach (var sibling in EditingWindows())
                    if (sibling != this && sibling.HasEditorSource) sibling.buttonEditor?.Close();
            }
        }
        catch { editor.Close(); throw; }
    }

    private EditorPlacement? CurrentEditorPlacement()
    {
        if (buttonEditor is not { IsVisible: true } editor) return null;
        var handle = new WindowInteropHelper(editor).Handle;
        if (handle == 0 || !GetWindowRect(handle, out var r)) return null;
        return new(D.Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), M.VisualTreeHelper.GetDpi(editor).DpiScaleX);
    }

    private void NavigateButtonEditor(I.Key direction)
    {
        // Saving can rebuild the dock. Resolve both placements against the
        // latest layout, even when two cells link to the same saved hotkey.
        if (!editingButtons || CurrentEditorPlacement() is not { } placement || !FlushEditingGroup() ||
            editorAnchor is not C.Border source) return;
        var windows = EditingWindows().Where(w => w.editingButtons && w.IsVisible).ToArray();
        foreach (var window in windows) window.UpdateLayout();
        var buttons = windows.SelectMany(window => window.PencilTiles());
        static W.Rect Bounds(C.Border tile)
        {
            var r = ButtonScreenBounds(tile);
            return r.IsEmpty ? W.Rect.Empty : new(r.X, r.Y, r.Width, r.Height);
        }
        // Spells and hotkeys in the same column share a grid. Treat each
        // outer group separately when traversing a partially filled row.
        static object? Group(C.Border tile) => tile.Tag is DockDropTarget { Group.Side: not SpellDockSide.Inline } edge
            ? edge.Group : W.Window.GetWindow(tile);
        var current = Group(source);
        var next = ActionNavigation.Neighbor(direction, source, buttons, Bounds, tile => ReferenceEquals(current, Group(tile)));
        if (next == null || W.Window.GetWindow(next) is not SpellOverlayWindow owner) return;
        if (next.Tag is SpellWatch watch)
            owner.RequestAbilityEditor(watch, placement);
        else if (next.Tag is DockDropTarget { ButtonId: { } id } target)
            owner.RequestButtonEditor(next, target.Group.Side, target.Group.Id, id, target.Column, fromArrow: placement);
    }

    private IEnumerable<C.Border> PencilTiles()
    {
        foreach (var row in dockRows)
            if (row.Border.Tag is DockDropTarget && dockButtons.Any(b => b.Value.Id == row.Button.Id))
                yield return row.Border;
        if (OpenSpellSettings != null)
            foreach (var tile in rows.Values)
                if (tile.Border.Tag is SpellWatch) yield return tile.Border;
    }

    private static bool SameAbility(SpellWatch first, SpellWatch second) =>
        first.ActionId != null || second.ActionId != null
            ? first.ActionId == second.ActionId
            : first.SpellId == second.SpellId && first.Target == second.Target;

    private C.Border? FindAbilityTile(SpellWatch watch) =>
        rows.Values.FirstOrDefault(tile => tile.Border.Tag is SpellWatch placed && SameAbility(placed, watch))?.Border;

    internal void RetargetAbilityEditor(SpellWatch oldWatch, SpellWatch updated)
    {
        if (editorAbility is not { } current || !SameAbility(current, oldWatch)) return;
        editorAbility = updated;
        // Reconciliation can finish on either side of the save callback.
        // Keep the existing anchor until the replacement has actually drawn.
        if (!SameAbility(oldWatch, updated) && FindAbilityTile(updated) != null) RefreshEditorSource();
    }

    private void ButtonEditorSizeChanged(object sender, W.SizeChangedEventArgs e) => PositionButtonEditor();
    private void ButtonEditorLocationChanged(object? sender, EventArgs e) => RefreshSourceConnector();

    private void RemoveSourceOutline()
    {
        if (sourceOutline?.Parent is C.Grid grid) grid.Children.Remove(sourceOutline);
        sourceOutline = null;
    }

    // The same saved button can appear in several groups. Follow only the placement that opened this editor.
    private void RefreshEditorSource()
    {
        C.Border? button;
        if (editorAbility != null) button = FindAbilityTile(editorAbility);
        else if (editorSource is { } source)
            button = dockRows.FirstOrDefault(row => row.Group == source.Group && row.Button.Id == source.Button).Border;
        else return;
        RemoveSourceOutline();
        editorAnchor = button;
        if (button?.Parent is not C.Grid grid) { sourceConnector?.Hide(); return; }

        var pencil = new W.Shapes.Path
        {
            Data = M.Geometry.Parse(SpellOverlayLockWindow.PencilShape), Stroke = M.Brushes.Black,
            StrokeThickness = 1.7, StrokeLineJoin = M.PenLineJoin.Round, Stretch = M.Stretch.Uniform,
            Width = 10, Height = 10, HorizontalAlignment = W.HorizontalAlignment.Center, VerticalAlignment = W.VerticalAlignment.Center
        };
        var badge = new C.Border
        {
            Background = ShortcutEditHighlight.GoldBrush, CornerRadius = new(3), Width = 14, Height = 14, Margin = new(0, -3, -3, 0),
            HorizontalAlignment = W.HorizontalAlignment.Right, VerticalAlignment = W.VerticalAlignment.Top, Child = pencil
        };
        sourceOutline = new C.Border
        {
            CornerRadius = button.CornerRadius, Margin = button.Margin
        };
        ShortcutEditHighlight.Apply(sourceOutline, badge);
        W.Automation.AutomationProperties.SetName(sourceOutline, "Editing this button");
        C.Panel.SetZIndex(sourceOutline, 1);
        C.Grid.SetRow(sourceOutline, C.Grid.GetRow(button)); C.Grid.SetColumn(sourceOutline, C.Grid.GetColumn(button));
        C.Grid.SetColumnSpan(sourceOutline, C.Grid.GetColumnSpan(button));
        grid.Children.Add(sourceOutline);
    }

    private static D.Rectangle ButtonScreenBounds(W.FrameworkElement element)
    {
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0 || W.PresentationSource.FromVisual(element) is null)
            return D.Rectangle.Empty;
        var start = element.PointToScreen(new(0, 0));
        var end = element.PointToScreen(new(element.ActualWidth, element.ActualHeight));
        return D.Rectangle.FromLTRB((int)Math.Round(start.X), (int)Math.Round(start.Y), (int)Math.Round(end.X), (int)Math.Round(end.Y));
    }

    private void RefreshSourceConnector()
    {
        if (buttonEditor is OverlayButtonEditor { IsVisible: true, IsShortcutEditor: true } editor && HasEditorSource &&
            editorAnchor is { } anchor && ButtonScreenBounds(anchor) is { Width: > 0, Height: > 0 } source &&
            ButtonScreenBounds(editor.EditorOutline) is { Width: > 0, Height: > 0 } panel)
        {
            sourceConnector ??= new();
            sourceConnector.Show(editor, source, panel);
        }
        else sourceConnector?.Hide();
    }

    private void PositionButtonEditor()
    {
        if (buttonEditor is not { IsVisible: true } editor || editorAnchor is null) return;
        if (keepEditorPosition || editor is OverlayButtonEditor { HasBeenMovedByUser: true }) { RefreshSourceConnector(); return; }
        var handle = new WindowInteropHelper(editor).Handle;
        if (handle == 0 || !GetWindowRect(handle, out var actual)) return;
        // A normal live poll can rebuild the clicked row while its editor is open.
        // Retain the last position relative to the overlay across those rebuilds.
        if (ButtonScreenBounds(editorAnchor) is { Width: > 0, Height: > 0 } bounds)
        {
            bounds.Offset(-wholeBounds.X, -wholeBounds.Y);
            lastAnchorInDisplay = bounds;
        }
        if (lastAnchorInDisplay.IsEmpty) return;
        var anchor = lastAnchorInDisplay; anchor.Offset(wholeBounds.Location);
        var workArea = System.Windows.Forms.Screen.FromRectangle(anchor).WorkingArea;
        var size = new D.Size(actual.Right - actual.Left, actual.Bottom - actual.Top);
        if (size.Width <= 0 || size.Height <= 0) return;
        var point = EditorPosition(anchor, size, workArea, editorSide);
        if (HasEditorSource)
        {
            // Leave adjacent buttons exposed for navigation. If the dock fills
            // the screen, fall back to the usual position by the clicked tile.
            var dock = wholeBounds;
            foreach (var window in EditingWindows())
                if (window != this && window.IsVisible && !window.wholeBounds.IsEmpty)
                    dock = D.Rectangle.Union(dock, window.wholeBounds);
            point = BesideDock(point, size, workArea, dock);
        }
        if (point.X != actual.Left || point.Y != actual.Top)
            SetWindowPos(handle, 0, point.X, point.Y, 0, 0, 0x15); // Keep size, z-order and activation.
        RefreshSourceConnector();
    }

    private const int EditorGap = 5;
    private static D.Point BesideDock(D.Point preferred, D.Size size, D.Rectangle area, D.Rectangle dock)
    {
        if (!dock.IntersectsWith(new D.Rectangle(preferred, size))) return preferred;
        D.Point[] candidates = [new(dock.Right + EditorGap, preferred.Y), new(dock.Left - size.Width - EditorGap, preferred.Y),
            new(preferred.X, dock.Bottom + EditorGap), new(preferred.X, dock.Top - size.Height - EditorGap)];
        return candidates.Where(p => area.Contains(new D.Rectangle(p, size)))
            .OrderBy(p => Math.Abs(p.X - preferred.X) + Math.Abs(p.Y - preferred.Y)).FirstOrDefault(preferred);
    }

    private static D.Point EditorPosition(D.Rectangle anchor, D.Size panel, D.Rectangle area, SpellDockSide side)
    {
        int right = anchor.Right + EditorGap, left = anchor.Left - panel.Width - EditorGap;
        int below = anchor.Bottom + EditorGap, above = anchor.Top - panel.Height - EditorGap;
        int x = anchor.Left, y = anchor.Top;
        switch (side)
        {
            case SpellDockSide.Left: x = left >= area.Left || right + panel.Width > area.Right ? left : right; break;
            case SpellDockSide.Right: x = right + panel.Width <= area.Right || left < area.Left ? right : left; break;
            case SpellDockSide.Top: y = above >= area.Top || below + panel.Height > area.Bottom ? above : below; break;
            case SpellDockSide.Bottom: y = below + panel.Height <= area.Bottom || above < area.Top ? below : above; break;
            case SpellDockSide.Inline: x = right + panel.Width <= area.Right || left < area.Left ? right : left; break;
        }
        return new(Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - panel.Width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - panel.Height)));
    }

    private C.Button MakeAddButton(string action, SpellDockSide side, string? group = null,
        int column = 0, bool addColumn = false, int? row = null)
    {
        var button = CreateAddButton(theme, action, edge: group is null);
        button.Click += (_, _) => RequestButtonEditor(button, side, group, null, column, addColumn, row);
        return button;
    }

    internal static C.Button CreateAddButton(FloatingTheme theme, string action, bool edge)
    {
        var button = new C.Button { Content = "+", FontSize = edge ? 19 : 16, Padding = new(3, 0, 3, 0), Margin = new(1),
            MinWidth = 26, MinHeight = edge ? 26 : 24, Foreground = Brush(theme.Accent), Background = Brush(theme.Bar),
            BorderBrush = Brush(theme.ButtonBorder), BorderThickness = new(1), Template = EditControlTemplate(),
            ToolTip = action, Cursor = I.Cursors.Hand };
        W.Automation.AutomationProperties.SetName(button, action);
        return button;
    }
}
