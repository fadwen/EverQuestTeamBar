using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private readonly Dictionary<string, List<C.Border>> columnTiles = [];
    private readonly M.ScaleTransform previewAddScale = new();
    private double previewColumnWidth;
    private bool ActualSize => ActionScroll.HorizontalScrollBarVisibility == C.ScrollBarVisibility.Auto;

    private void ToggleZoom_Click(object sender, W.RoutedEventArgs e)
    {
        ActionScroll.HorizontalScrollBarVisibility = ActualSize ? C.ScrollBarVisibility.Disabled : C.ScrollBarVisibility.Auto;
        DockFit.Stretch = ActualSize ? M.Stretch.None : M.Stretch.Uniform;
        UpdateZoomLabel();
        if (ActualSize && selected is not null)
            Dispatcher.BeginInvoke(new Action(() => (previewTiles.FirstOrDefault(t => Equals(t.Tag, previewSelection))
                ?? previewTiles.FirstOrDefault())?.BringIntoView()));
    }

    private void UpdateZoomLabel()
    {
        // Keep the free-standing pluses usable in Fit mode. Base the adjustment on
        // the columns alone so it never feeds their added width back into layout.
        double factor = ActualSize || ActionScroll.ActualWidth <= 0 ? 1 :
            Math.Clamp(previewColumnWidth / ActionScroll.ActualWidth, 1, 2);
        previewAddScale.ScaleX = previewAddScale.ScaleY = factor;
        var scale = ActionRows.ActualWidth > 0 ? Math.Min(1, DockFit.ActualWidth / ActionRows.ActualWidth) : 1;
        PreviewZoom.Content = ActualSize ? "Fit to width" : "Actual size";
        PreviewZoom.ToolTip = ActualSize ? "Show the entire dock width" : $"Fit to width ({scale:P0}) · Click for actual size";
        PreviewZoomStatus.Text = ActualSize ? "100%" : $"Fit · {scale:P0}";
    }

    private void PreviewBackground_Down(object sender, I.MouseButtonEventArgs e)
    {
        if (SelectedContainer is not { } dock || e.OriginalSource is not M.Visual source) return;
        for (W.DependencyObject? part = source; part != null && part != ActionScroll; part = M.VisualTreeHelper.GetParent(part))
        {
            if (part is C.Primitives.ButtonBase or C.Primitives.ScrollBar or C.Border { Tag: DockAction } ||
                part is C.Border { Tag: SpellOverlayDefinition }) return;
            if (part is C.DockPanel { Tag: SpellBarContainer header } && header.Id == dock.Id)
            {
                OpenContainerSettings(dock);
                e.Handled = true;
                return;
            }
        }
        if (selected is not null || sharedGroupsSelected) OpenContainerSettings(dock, expand: false);
    }

    // Only use presentation elements. No live overlay handles, focus commands, timers or input registrations.
    private void RefreshActionRows()
    {
        if (!initialized) return;
        RefreshNavigation();
        RefreshActionDiagnosis();
        RefreshPickerSample?.Invoke();
        BeginPreviewRefresh();
        DockLink.Reset();
        ActionRows.Children.Clear();
        columnTiles.Clear();
        previewTiles.Clear();
        previewSelection = null;
        AbilityPanel.PreviewTools.Visibility = W.Visibility.Collapsed;
        var dock = SelectedContainer;
        var columns = new C.StackPanel { Orientation = C.Orientation.Horizontal };
        if (dock is not null)
        {
            foreach (var id in dock.BarIds)
                if (definitions.FirstOrDefault(b => b.Id == id) is { } bar)
                    columns.Children.Add(PreviewColumn(bar, dock, columns.Children.Count));
        }
        else if (selected is not null) columns.Children.Add(PreviewColumn(selected, null, 0));

        ShowDockStart(dock, columns.Children.Count != 0);
        if (columns.Children.Count == 0)
        {
            RefreshAttachedSelection();
            return;
        }
        previewColumnWidth = columns.Children.OfType<C.Border>().Sum(c => c.Width + c.Margin.Left);
        var main = new C.StackPanel();
        if (dock is not null)
        {
            var header = new C.DockPanel { Margin = new(0,0,0,8), Tag = dock, Background = M.Brushes.Transparent,
                Cursor = I.Cursors.Hand, ToolTip = "Open dock settings" };
            var rail = new C.TextBlock { Text = dock.Locked ? "⚙    ✎    🔒" : "⚙    ✎    🔓", FontSize = 14, Foreground = PreviewBrush(previewTheme.Accent) };
            C.DockPanel.SetDock(rail, C.Dock.Right);
            header.Children.Add(rail);
            var title = new C.TextBlock { Text = dock.Name + (dock.Enabled ? "" : "  ·  Hidden"), FontSize = 11,
                TextTrimming = W.TextTrimming.CharacterEllipsis, TextWrapping = W.TextWrapping.NoWrap,
                HorizontalAlignment = W.HorizontalAlignment.Left, VerticalAlignment = W.VerticalAlignment.Center,
                Foreground = PreviewBrush(previewTheme.Accent) };
            header.Children.Add(title);
            if (selected is not null)
            {
                DockLink.Obstacles.Add(title);
                DockLink.Obstacles.Add(rail);
            }
            main.Children.Add(header);
            main.Width = previewColumnWidth;
        }
        main.Children.Add(columns);
        var shell = new C.Border { Child = main, Padding = new(14), CornerRadius = new(9), BorderThickness = new(1),
            Background = PreviewBrush(previewTheme.Bar), BorderBrush = PreviewBrush(previewTheme.BarBorder),
            HorizontalAlignment = W.HorizontalAlignment.Left, VerticalAlignment = W.VerticalAlignment.Top };
        if (sharedGroupsSelected) DockLink.Obstacles.Add(shell);
        else if (selected is null && dock is not null) DockLink.AddTarget(shell);
        var visual = dock is null ? shell : WrapPreviewGroups(dock, shell);
        var scale = dock?.Scale ?? selected!.Scale;
        visual.LayoutTransform = new M.ScaleTransform(scale, scale);
        ActionRows.Children.Add(visual);
        UpdateZoomLabel();

        RefreshAttachedSelection();
        if (previewSelection is null) return;
        AbilityPanel.PreviewTools.Visibility = W.Visibility.Visible;
        PreviewSelection.Text = "›  " + PreviewName(previewSelection);
        PreviewSelection.ToolTip = PreviewSelection.Text;
        syncingPreview = true;
        try { AbilityPanel.PreviewView.SelectedIndex = (int)previewSelection.View(PreviewSaved(previewSelection)); }
        finally { syncingPreview = false; }
    }

    private C.Border PreviewColumn(SpellOverlayDefinition bar, SpellBarContainer? dock, int index, bool sample = false)
    {
        var display = dock is null ? bar : SpellContainers.Project(bar, dock, index);
        var allActions = ActionDocks.Items(bar);
        var actions = allActions.Where(a => a.VisibleFor(PreviewTarget)).ToArray();
        bool currentColumn = !sample && selected?.Id == bar.Id;
        if (currentColumn)
            previewSelection = actions.FirstOrDefault(a => a.Key == previewInlineKey)
                ?? actions.FirstOrDefault(a => a.Ability is not null && a.Index == CurrentRuleIndex);
        var body = new C.StackPanel();
        var nameplate = SampleNameplate(display, false, sample, currentColumn && previewSelection is null);
        body.Children.Add(nameplate);
        if (display.ShowTargetNameplate) body.Children.Add(SampleNameplate(display, true, sample));

        List<C.Border> tiles = currentColumn ? previewTiles : [];
        if (!sample) columnTiles[bar.Id] = tiles;
        var packed = new DockActionGrid();
        body.Children.Add(packed.Grid);
        string? group = null;
        int priority = 0;
        foreach (var item in actions)
        {
            var saved = PreviewSaved(item);
            var view = item.DisplayView(saved);
            if (bar.ActionOrder is null && item.Group?.Id != group)
            {
                packed.BreakRow();
                group = item.Group?.Id;
            }
            var tile = item.Ability is { } spell ? PreviewSpell(display, spell, ++priority) :
                PreviewButton(saved, view, display.TightSpacing);
            if (currentColumn && item == previewSelection) DockLink.ActionTarget = tile;
            if (!sample) WirePreviewTile(tile, item, view, bar, tiles);
            tiles.Add(tile);
            packed.Place(tile, view);
        }
        if (actions.Length == 0 && (sample || allActions.Length > 0)) body.Children.Add(new C.TextBlock
        {
            Text = sample && allActions.Length == 0 ? "Add actions after placing this column" :
                PreviewTarget == SpellTargetKind.Cooldown ? "No always-visible actions" : "No actions for this view",
            Foreground = PreviewBrush(previewTheme.Text), Margin = new(6,12,6,12), TextAlignment = W.TextAlignment.Center, TextWrapping = W.TextWrapping.Wrap
        });
        if (!sample) body.Children.Add(AddColumnAction(bar));
        body.Children.Add(ColumnAvailabilityNote(bar));
        var frame = new C.Border
        {
            Tag = bar, Child = body, Width = bar.Width - 30, Padding = new(6), BorderThickness = new(1), CornerRadius = new(6),
            VerticalAlignment = W.VerticalAlignment.Top, Background = M.Brushes.Transparent,
            BorderBrush = PreviewBrush(currentColumn && dock is null && previewSelection is null ? previewTheme.Accent : previewTheme.ButtonBorder),
            Margin = new(index > 0 ? SpellOverlayWindow.ColumnGap : 0,0,0,0)
        };
        if (sample)
        {
            frame.IsHitTestVisible = false;
            System.Windows.Input.KeyboardNavigation.SetTabNavigation(frame, I.KeyboardNavigationMode.None);
            return frame;
        }
        if (currentColumn) DockLink.ActionFrame = frame;
        if (dock is not null)
        {
            if (currentColumn) DockLink.AddTarget(frame);
            else if (selected is not null) DockLink.Obstacles.Add(frame);
            WireColumnEdges(frame, nameplate, bar, dock);
        }
        frame.MouseLeftButtonDown += (_, e) => { e.Handled = true; SelectPreviewColumn(bar.Id); };
        return frame;
    }

    private C.Button SampleNameplate(SpellOverlayDefinition bar, bool target, bool sample, bool selectedHere = false)
    {
        var fill = new CharacterNameplateResources(healthOnly: target);
        fill.SetTheme(previewTheme);

        string label = string.IsNullOrWhiteSpace(bar.Character) ? bar.EditorName : bar.Character;
        var name = new C.TextBlock { Foreground = PreviewBrush(previewTheme.Text), TextWrapping = W.TextWrapping.NoWrap,
            Text = !target ? label : PreviewTarget switch
            {
                SpellTargetKind.Npc => "NPC target",
                SpellTargetKind.Player => "Player target",
                _ => "Sample target"
            } };
        W.FrameworkElement detail;
        if (target)
        {
            fill.SetValues(76, null, null, null);
            detail = new C.TextBlock { Text = "76%", Foreground = name.Foreground, VerticalAlignment = W.VerticalAlignment.Center, Margin = new(6,0,0,0) };
        }
        else
        {
            if (bar.ShowNameplateResources) fill.SetValues(88, 62, 75, PreviewPersona(bar));
            else fill.Visibility = W.Visibility.Collapsed;
            var badge = new C.TextBlock { Text = SpellColumnLayout.ClassBadge(PreviewPersona(bar)), FontSize = 11,
                FontWeight = W.FontWeights.Bold, TextAlignment = W.TextAlignment.Center, Foreground = PreviewBrush(previewTheme.Accent) };
            badge.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            detail = new C.Border { Child = badge, Width = 2 * (badge.DesiredSize.Width + 18), CornerRadius = new(10),
                BorderBrush = badge.Foreground, BorderThickness = new(1), Padding = new(8,2,8,2), Margin = new(8,0,0,0) };
        }
        var button = new C.Button { Content = SpellOverlayWindow.NameplateContent(fill, name, detail),
            Padding = new(0), Margin = new(0,0,0,10), Background = PreviewBrush(previewTheme.Button),
            HorizontalContentAlignment = W.HorizontalAlignment.Stretch, ToolTip = "Edit column · " + bar.EditorName };
        button.Resources["Line"] = PreviewBrush(previewTheme.ButtonBorder);
        button.Resources["Accent"] = PreviewBrush(previewTheme.Accent);
        W.Automation.AutomationProperties.SetName(button, "Edit column " + label + (target ? " · target" : ""));
        if (sample) return button;
        string id = target ? "target:" + bar.Id : ColumnControl(bar.Id);
        RegisterPreviewControl(button, id, selectedHere);
        button.Click += (_, e) =>
        {
            e.Handled = true;
            if (!button.IsEnabled || !button.IsDescendantOf(ActionRows)) return;
            SelectPreviewColumn(bar.Id);
            FocusPreview(id);
        };
        return button;
    }
}
