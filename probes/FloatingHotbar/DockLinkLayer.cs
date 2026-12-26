using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace TeamBar;

// One noninteractive layer in the settings grid keeps the rims and lines
// the same thickness at every preview zoom. No changes to the preview hit areas.
internal sealed class DockLinkLayer : C.Canvas
{
    private readonly C.Border sourceRing = Ring(6);
    private readonly C.Border actionRing = Ring(6, platinum: true);
    private readonly C.Border inspectorRing = Ring(10, platinum: true);
    private readonly List<C.Border> previewRings = [];
    private readonly List<W.FrameworkElement> targets = [];
    private W.Rect[] destinations = [], blockers = [];
    private (W.Rect Source, W.Rect View, W.Rect List, double Gutter)? previous;
    internal IReadOnlyList<W.FrameworkElement> Targets => targets;
    internal W.FrameworkElement? Target { get; private set; }
    internal List<W.FrameworkElement> Obstacles { get; } = [];
    internal W.Point[][] Routes { get; private set; } = [];

    internal W.FrameworkElement? ActionTarget { get; set; }
    internal W.FrameworkElement? ActionFrame { get; set; }
    internal W.Point[] ActionRoute { get; private set; } = [];
    private (W.Rect Tile, W.Rect Frame, W.Rect Editor, W.Rect View, W.Rect Rail, W.Rect Scroll)? previousAction;

    public DockLinkLayer()
    {
        Children.Add(sourceRing);
        Children.Add(actionRing);
        Children.Add(inspectorRing);
    }

    // Each dock edge has one navigation anchor, even when several panels
    // belong to the same sidebar row. Never scroll to each panel in turn.
    internal void AddTarget(W.FrameworkElement element, bool active = true)
    {
        targets.Add(element);
        if (active || Target is null) Target = element;
    }

    private static C.Border Ring(double radius, bool platinum = false)
    {
        var border = new C.Border { CornerRadius = new(radius), Visibility = W.Visibility.Collapsed };
        ShortcutEditHighlight.Apply(border, platinum: platinum);
        return border;
    }

    internal void Reset()
    {
        Target = null;
        ActionTarget = ActionFrame = null;
        targets.Clear();
        Obstacles.Clear();
        previous = null;
    }

    private W.Rect Bounds(W.FrameworkElement element) =>
        element.TransformToVisual(this).TransformBounds(new W.Rect(element.RenderSize));

    internal void Update(C.ListBox list, W.FrameworkElement navigation, W.FrameworkElement pane, C.ScrollViewer scroll,
        W.FrameworkElement rail, W.FrameworkElement? inspector)
    {
        var presenter = scroll.IsVisible
            ? scroll.Template?.FindName("PART_ScrollContentPresenter", scroll) as W.FrameworkElement : null;
        var viewport = scroll.IsVisible ? Bounds(presenter ?? scroll) : W.Rect.Empty;
        bool moved = MeasureBounds(Obstacles, ref blockers);
        UpdateAction(viewport, scroll, rail, inspector, moved);
        if (targets.Count == 0 || !scroll.IsVisible || list.SelectedItem is not { } selection ||
            list.ItemContainerGenerator.ContainerFromItem(selection) is not C.ListBoxItem { IsVisible: true } row ||
            row.Template?.FindName("Card", row) is not C.Border card)
        {
            if (Routes.Length != 0)
            {
                sourceRing.Visibility = W.Visibility.Collapsed;
                foreach (var ring in previewRings) ring.Visibility = W.Visibility.Collapsed;
                Routes = [];
                InvalidateVisual();
            }
            previous = null;
            return;
        }
        var source = Bounds(card);
        var listBounds = Bounds(list);
        double gutter = (Bounds(navigation).Right + Bounds(pane).Left) / 2;
        var layout = (source, viewport, listBounds, gutter);
        moved |= MeasureBounds(targets, ref destinations);
        if (previous == layout && !moved) return;
        previous = layout;

        Position(sourceRing, source, listBounds);
        while (previewRings.Count < targets.Count)
        {
            var ring = Ring(7);
            previewRings.Add(ring);
            Children.Add(ring);
        }
        var start = W.Rect.Intersect(source, listBounds);
        Routes = new W.Point[targets.Count][];
        for (int i = 0; i < previewRings.Count; i++)
        {
            if (i >= destinations.Length)
            {
                previewRings[i].Visibility = W.Visibility.Collapsed;
                continue;
            }
            Position(previewRings[i], destinations[i], viewport);
            // Each branch must clear every other group, including selected ones.
            Routes[i] = DockLinkRoute.Find(start, destinations[i], gutter, viewport,
                destinations.Length == 1 ? blockers : [.. blockers, .. destinations.Where((_, j) => j != i)]);
        }
        InvalidateVisual();
    }

    // The inspector link is independent of the sidebar link. A scrolled-away
    // navigation row must not break the connection between tile and editor.
    private void UpdateAction(W.Rect viewport, C.ScrollViewer scroll, W.FrameworkElement rail,
        W.FrameworkElement? inspector, bool moved)
    {
        if (inspector is not { IsVisible: true } || ActionTarget is not { IsVisible: true } tile ||
            ActionFrame is not { IsVisible: true } owner || viewport.IsEmpty)
        {
            if (previousAction is null) return;
            previousAction = null;
            actionRing.Visibility = inspectorRing.Visibility = W.Visibility.Collapsed;
            ActionRoute = [];
            InvalidateVisual();
            return;
        }
        var button = Bounds(tile);
        var frame = Bounds(owner);
        var editor = Bounds(inspector);
        var add = rail.IsVisible ? Bounds(rail) : W.Rect.Empty;
        var area = Bounds(scroll);
        var layout = (button, frame, editor, viewport, add, area);
        if (previousAction == layout && !moved) return;
        previousAction = layout;
        Position(actionRing, button, viewport);
        editor.Inflate(-1, -1); // Keep the far rim inside the settings grid.
        Position(inspectorRing, editor, new W.Rect(RenderSize));
        double scale = tile.ActualWidth > 0 ? button.Width / tile.ActualWidth : 1;
        ActionRoute = DockLinkRoute.FindAction(button, frame, editor, viewport, area, add,
            scale, tile.Margin, blockers);
        InvalidateVisual();
    }

    // LayoutUpdated runs for the entire window. Only route again when geometry changes.
    private bool MeasureBounds(List<W.FrameworkElement> elements, ref W.Rect[] bounds)
    {
        bool changed = bounds.Length != elements.Count;
        if (changed) bounds = new W.Rect[elements.Count];
        for (int i = 0; i < elements.Count; i++)
        {
            var area = elements[i].IsVisible ? Bounds(elements[i]) : W.Rect.Empty;
            changed |= bounds[i] != area;
            bounds[i] = area;
        }
        return changed;
    }

    private static void Position(C.Border ring, W.Rect bounds, W.Rect clip)
    {
        var visible = W.Rect.Intersect(bounds, clip);
        if (visible.Width < 4 || visible.Height < 4)
        {
            ring.Visibility = W.Visibility.Collapsed;
            return;
        }
        ring.Visibility = W.Visibility.Visible;
        // Center the rim over the original border. Clip scrolled edges instead
        // of drawing a new border through the middle of the preview.
        bounds.Inflate(1, 1);
        SetLeft(ring, bounds.Left);
        SetTop(ring, bounds.Top);
        ring.Width = bounds.Width;
        ring.Height = bounds.Height;
        clip.Offset(-bounds.X, -bounds.Y);
        clip.Inflate(1, 1);
        ring.Clip = new M.RectangleGeometry(clip);
    }

    protected override void OnRender(M.DrawingContext context) =>
        ShortcutEditorConnector.DrawPreviewLinks(context, Routes, ActionRoute);
}
