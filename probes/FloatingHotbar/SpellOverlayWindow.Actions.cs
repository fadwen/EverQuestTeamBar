using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private readonly List<(int Id,C.TextBlock Label)> trackedLabels = [];
    internal Action<string,string,string>? ReorderActions;
    private sealed record ActionMove(SpellOverlayWindow Owner,string Key);
    private void EnableReorder(C.Border border, SpellOverlayDefinition bar, string key)
    {
        if(ReorderActions is null) return;
        border.AllowDrop=true;
        W.Point? start=null;
        border.PreviewMouseLeftButtonDown+=(_,e)=>start=e.GetPosition(this);
        border.PreviewMouseMove+=(_,e)=>
        {
            if(start is not {} from || e.LeftButton!=System.Windows.Input.MouseButtonState.Pressed ||
                (e.GetPosition(this)-from).Length<6 || !editingButtons) return;
            start=null;
            System.Windows.Input.Mouse.Capture(null);
            W.DragDrop.DoDragDrop(border,new W.DataObject(typeof(ActionMove),new ActionMove(this,key)),W.DragDropEffects.Move);
        };
        border.DragOver+=(_,e)=>{
            e.Effects=e.Data.GetData(typeof(ActionMove)) is ActionMove move && move.Owner==this ? W.DragDropEffects.Move : W.DragDropEffects.None;
            e.Handled=true;
        };
        border.Drop+=(_,e)=>{
            if(!editingButtons || e.Data.GetData(typeof(ActionMove)) is not ActionMove move || move.Owner!=this || move.Key==key) return;
            try { ReorderActions(bar.Id,move.Key,key); buttonEditError=null; }
            catch(Exception error) { buttonEditError=error.Message; }
            UpdateClickHint(); e.Handled=true;
        };
    }

    // Reuse the registered hit targets, including child timers and repeat indicators.
    // Uncustomized columns retain their original group spacing and compact grids.
    private void PackActions(SpellOverlayDefinition bar,(WatchedSpellRow Row,bool Child)[] visible)
    {
        body.Children.Clear();
        var packed = new DockActionGrid();
        body.Children.Add(packed.Grid);
        var spells=visible.ToLookup(r=>r.Row.Priority);
        var buttons=dockRows.ToDictionary(r=>(r.Group,r.Button.Id));
        foreach(var item in ActionDocks.Items(bar))
        {
            if(item.Ability is { } a)
            {
                foreach(var (r,child) in spells[item.Index+1])
                    packed.Place(rows[(r.Priority,r.Rule.SpellId,child)].Border,child ? OverlayButtonView.SpellList : a.View, editingButtons);
            }
            else if(buttons.TryGetValue((item.Group!.Id,item.Placement!.ButtonId),out var button))
            {
                var saved=dockButtons.FirstOrDefault(b=>b.Value.Id==button.Button.Id)?.Value;
                packed.Place(button.Border, item.DisplayView(saved), editingButtons);
            }
        }
        foreach(var old in dockSides[SpellDockSide.Inline].Children.OfType<C.Grid>().ToArray())
            if(old.Children.Count==0) dockSides[SpellDockSide.Inline].Children.Remove(old);
    }
}

// The preview and live overlay pack the same sequence of list, compact and icon tiles.
internal sealed class DockActionGrid
{
    internal C.Grid Grid { get; } = new();
    internal DockActionGrid()
    {
        for (int i = 0; i < 3; i++) Grid.ColumnDefinitions.Add(new());
    }
    internal void BreakRow()
    {
        if (column != 0) row++;
        column = 0;
        icons = null;
    }
    private int row, column;
    private C.WrapPanel? icons;
    internal void Place(W.FrameworkElement border, OverlayButtonView view, bool editing = false)
    {
        if (border.Parent is C.Panel parent) parent.Children.Remove(border);
        if(view!=OverlayButtonView.Compact && column!=0) { row++; column=0; }
        if(view==OverlayButtonView.IconOnly)
        {
            if(icons is null)
            {
                icons=new C.WrapPanel();
                Grid.RowDefinitions.Add(new(){ Height=W.GridLength.Auto });
                C.Grid.SetRow(icons,row++); C.Grid.SetColumnSpan(icons,3);
                Grid.Children.Add(icons);
            }
            // Keep the pencil outline in the same cell as the icon. Adding
            // the outline to the WrapPanel would consume a separate slot.
            if (editing)
            {
                var cell = new C.Grid();
                cell.Children.Add(border);
                icons.Children.Add(cell);
            }
            else icons.Children.Add(border);
            return;
        }
        icons=null;
        while(Grid.RowDefinitions.Count<=row) Grid.RowDefinitions.Add(new(){ Height=W.GridLength.Auto });
        C.Grid.SetRow(border,row); C.Grid.SetColumn(border,column);
        C.Grid.SetColumnSpan(border,view==OverlayButtonView.Compact ? 1 : 3);
        Grid.Children.Add(border);
        if(view==OverlayButtonView.SpellList || ++column==3) { column=0; row++; }
    }
}
