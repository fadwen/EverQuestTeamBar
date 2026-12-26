using W = System.Windows;
using C = System.Windows.Controls;
using D = System.Windows.Documents;
using I = System.Windows.Input;
using M = System.Windows.Media;
using A = System.Windows.Automation;
using P = System.Windows.Automation.Peers;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // One entry per placement, not per saved action. A linked action can appear
    // several times in the same preview, including on both sides of the dock.
    private readonly Dictionary<string, W.FrameworkElement> previewControls = [];
    private readonly Dictionary<W.FrameworkElement, (object Group, Action Edit)> previewActions = [];
    private (object Revision, string Control)? undoPreviewFocus;
    private static string ActionControl(string column, string key) => $"action:{column}:{key}";
    private static string ColumnControl(string column) => "column:" + column;
    private static string AddActionControl(string column) => "add-action:" + column;

    private void BeginPreviewRefresh()
    {
        if (I.Keyboard.FocusedElement is W.FrameworkElement source && source.IsDescendantOf(ActionRows) &&
            A.AutomationProperties.GetAutomationId(source) is { Length: > 0 } id && previewControls.ContainsKey(id))
        {
            // A single edit can rebuild the visual tree more than once. Resolve
            // the replacement after layout, unless focus has since moved on.
            Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                if (!closed && (I.Keyboard.FocusedElement is null || I.Keyboard.FocusedElement == source))
                    FocusPreview(id);
            }));
        }
        previewControls.Clear();
        previewActions.Clear();
    }

    private void RegisterPreviewAction(W.FrameworkElement tile, object group, Action edit)
    {
        previewActions.Add(tile, (group, edit));
        tile.PreviewKeyDown += NavigatePreviewAction;
    }

    private void NavigatePreviewAction(object sender, I.KeyEventArgs e)
    {
        if (!ActionNavigation.IsArrow(e)) return;
        W.FrameworkElement? source;
        if (sender == AttachedInspector)
        {
            // Continue navigating after a checkbox or key button click. Text,
            // dropdowns and an active shortcut recorder keep their arrow keys.
            if (e.OriginalSource is not (C.CheckBox or C.Button) ||
                (settingsOwner?.KeyRecorder ?? standaloneRecorder)?.IsBusy == true) return;
            source = previewActions.Keys.FirstOrDefault(tile => A.AutomationProperties.GetItemStatus(tile) == "Selected");
        }
        else
        {
            source = sender as W.FrameworkElement;
            if (source == null || e.OriginalSource != source || !source.IsKeyboardFocused) return;
        }
        if (source == null || !previewActions.TryGetValue(source, out var current)) return;

        // At the edge of the layout keep the selection, rather than letting WPF
        // move focus to an add button, a resize grip or the inspector.
        e.Handled = true;
        if (!PreviewPane.IsEnabled || source.IsMouseCaptureWithin) return;
        ActionRows.UpdateLayout();
        if (!source.IsDescendantOf(ActionRows)) return;

        var next = ActionNavigation.Neighbor(e.Key, source, previewActions.Keys,
            tile => tile.IsDescendantOf(ActionRows)
                ? tile.TransformToAncestor(ActionRows).TransformBounds(new W.Rect(tile.RenderSize)) : W.Rect.Empty,
            tile => ReferenceEquals(current.Group, previewActions[tile].Group));
        if (next != null) previewActions[next].Edit();
    }

    private void FocusPreview(string id)
    {
        if (!previewControls.TryGetValue(id, out var next) || !next.IsEnabled) return;
        // A shared action lives in the group button's template. Immediately
        // after a rebuild its content presenter may not yet have been laid out.
        if (!next.IsVisible && ActionRows.IsVisible) ActionRows.UpdateLayout();
        if (next.IsDescendantOf(ActionRows) && next.Focus()) next.BringIntoView();
    }

    private object? PreviewUndoRevision => (object?)lastActionUndo ?? lastRemoval;

    private bool IsPreviewDelete(W.FrameworkElement control, I.KeyEventArgs e)
    {
        if (e.Key != I.Key.Delete || I.Keyboard.Modifiers != I.ModifierKeys.None || e.OriginalSource != control)
            return false;
        e.Handled = true;
        return !e.IsRepeat && control.IsEnabled && control.IsKeyboardFocused && control.IsDescendantOf(ActionRows);
    }

    private void RemoveFromPreview(string id, Action remove)
    {
        if (!PreviewPane.IsEnabled || !LeaveAttached()) return;
        var previous = PreviewUndoRevision;
        remove();
        if (PreviewUndoRevision is not { } revision || ReferenceEquals(revision, previous)) return;
        undoPreviewFocus = (revision, id);
        // Keeping Delete held must never walk through adjoining placements.
        if (UndoColumn.Focus()) UndoColumn.BringIntoView();
    }

    private void ReturnFromPreviewUndo(object? revision)
    {
        if (PreviewUndoRevision != null || undoPreviewFocus is not { } location ||
            !ReferenceEquals(location.Revision, revision)) return;
        undoPreviewFocus = null;
        FocusPreview(location.Control);
    }

    private void RegisterPreviewControl(W.FrameworkElement control, string id, bool selectedHere = false)
    {
        previewControls[id] = control;
        control.FocusVisualStyle = null;
        A.AutomationProperties.SetAutomationId(control, id);
        if (selectedHere) A.AutomationProperties.SetItemStatus(control, "Selected");
        // A cue inside the preview scales and scrolls with the tile without
        // taking up any of its usable width or intercepting drag gestures.
        D.AdornerLayer? layer = null;
        PreviewCue? cue = null;
        void Update()
        {
            bool show = selectedHere || control.IsKeyboardFocused;
            if (show && cue == null && control.IsLoaded && D.AdornerLayer.GetAdornerLayer(control) is { } host)
            {
                layer = host;
                layer.Add(cue = new(control, selectedHere) { IsHitTestVisible = false });
            }
            else if (!show) Clear();
            cue?.InvalidateVisual();
        }
        void Clear()
        {
            if (cue != null) layer?.Remove(cue);
            cue = null;
            layer = null;
        }
        control.Loaded += (_, _) => Update();
        control.Unloaded += (_, _) => Clear();
        control.IsKeyboardFocusedChanged += (_, _) => Update();
    }

    private sealed class PreviewCue(W.FrameworkElement control, bool selectedHere) : D.Adorner(control)
    {
        protected override void OnRender(M.DrawingContext context)
        {
            var size = AdornedElement.RenderSize;
            if (size.Width <= 4 || size.Height <= 4) return;
            if (!selectedHere && AdornedElement.IsKeyboardFocused)
            {
                var bounds = new W.Rect(1.5, 1.5, size.Width - 3, size.Height - 3);
                var accent = ((W.FrameworkElement)AdornedElement).TryFindResource("Accent") as M.Brush ?? M.Brushes.White;
                context.DrawRoundedRectangle(null, new(accent, 2), bounds, 3, 3);
            }
            if (!selectedHere) return;
            double middle = size.Height / 2;
            foreach (var pen in new M.Pen[] { new(M.Brushes.Black, 4), new(M.Brushes.White, 2) })
            {
                context.DrawLine(pen, new(2, middle - 5), new(7, middle));
                context.DrawLine(pen, new(7, middle), new(2, middle + 5));
            }
        }
    }

    // A plain Border has no UI Automation peer even when given a name.
    private sealed class PreviewTile : C.Border
    {
        internal Action? Edit;
        protected override P.AutomationPeer OnCreateAutomationPeer() => new TilePeer(this);
        private sealed class TilePeer(PreviewTile owner) : P.FrameworkElementAutomationPeer(owner), A.Provider.IInvokeProvider
        {
            protected override P.AutomationControlType GetAutomationControlTypeCore() => P.AutomationControlType.Button;
            protected override string GetClassNameCore() => "Button";
            public override object? GetPattern(P.PatternInterface pattern) =>
                pattern == P.PatternInterface.Invoke ? this : base.GetPattern(pattern);
            public void Invoke()
            {
                var tile = (PreviewTile)Owner;
                if (!tile.IsEnabled) throw new A.ElementNotEnabledException();
                tile.Dispatcher.BeginInvoke(new Action(() => { if (tile.IsEnabled) tile.Edit?.Invoke(); }));
            }
        }
    }
}
