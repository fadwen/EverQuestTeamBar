using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private void RenderInlineButtons(SpellOverlayDefinition definition, SpellDockGroup group,
        Dictionary<string, SpellDockButton> entries, EqIconArtwork artwork)
    {
        var grid = new C.Grid { Width = definition.Width - (unifiedContainer ? 44 : 28), Margin = new(0, 6, 0, 0) };
        for (int i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new());
        int row = 0, column = 0;
        foreach (var placement in group.PositionedLayout.OrderBy(p => p.Row).ThenBy(p => p.Column))
        {
            var entry = entries[placement.ButtonId];
            if (!entry.Visible && !editingButtons) continue;
            var saved = dockButtons.FirstOrDefault(b => b.Value.Id == entry.Id)?.Value;
            var view=placement.View ?? saved?.View;
            bool compact = view != OverlayButtonView.SpellList;
            if (!compact && column > 0) { column = 0; row++; }
            while (grid.RowDefinitions.Count <= row) grid.RowDefinitions.Add(new() { Height = W.GridLength.Auto });
            var border = new C.Border { MinHeight = 43, Background = Brush(theme.Button), BorderBrush = Brush(theme.ButtonBorder),
                BorderThickness = new(1), CornerRadius = new(5), Margin = new(0, 0, 4, 5), Padding = new(5),
                Opacity = entry.Available || editingButtons ? 1 : .55, ToolTip = dockError ?? entry.Hint };
            if(definition.TightSpacing) { border.Padding=new(3); border.MinHeight=34; border.Margin=new(0,0,2,2); }
            if (entry.HasConflict)
            {
                var conflict = FloatingPainter.ConflictColor(theme);
                border.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(conflict.R, conflict.G, conflict.B));
                border.BorderThickness = new(2); border.Opacity = 1;
            }
            W.Automation.AutomationProperties.SetName(border, saved?.ManagementName ?? entry.Label);
            bool iconOnly = view==OverlayButtonView.IconOnly && (artwork.Get(saved?.Icon)!=null || OverlayButtonIcons.Glyph(saved?.Icon).Length>0);
            var face = DockButtonFace(iconOnly ? "" : entry.Label, saved?.Icon, artwork, Brush(theme.Text), theme);
            if(saved?.TrackedEffect is { } effect)
            {
                var panel=new C.DockPanel();
                var timer=new C.TextBlock { FontSize=11,VerticalAlignment=W.VerticalAlignment.Center,
                    HorizontalAlignment=W.HorizontalAlignment.Center,Margin=new(3,0,0,0),ToolTip=effect.Name };
                C.DockPanel.SetDock(timer,compact ? C.Dock.Bottom : C.Dock.Right);
                panel.Children.Add(timer); panel.Children.Add(face); face=panel;
                trackedLabels.Add((effect.SpellId,timer));
            }
            if (editingButtons)
            {
                var editButton = new C.Button { Content = face, Template = EditControlTemplate(), Background = System.Windows.Media.Brushes.Transparent,
                    Foreground = Brush(theme.Text), BorderThickness = new(0), Padding = new(4) };
                W.Automation.AutomationProperties.SetName(editButton, "Edit " + (saved?.ManagementName ?? entry.Label));
                editButton.Click += (_, _) => RequestButtonEditor(border, SpellDockSide.Inline, group.Id, entry.Id, placement.Column);
                border.Child = editButton;
                EnableReorder(border,definition,ActionDocks.ButtonKey(group.Id,entry.Id));
            }
            else border.Child = face;
            C.Grid.SetRow(border, row); C.Grid.SetColumn(border, column); C.Grid.SetColumnSpan(border, compact ? 1 : 3);
            grid.Children.Add(border); dockRows.Add((border, group.Id, dockError is null ? entry : entry with { Available = false }));
            if (!compact || ++column == 3) { column = 0; row++; }
        }
        dockSides[SpellDockSide.Inline].Children.Add(grid);
        if (editingButtons) dockSides[SpellDockSide.Inline].Children.Add(MakeAddButton("Add a button in this character column", SpellDockSide.Inline, group.Id));
    }
}
