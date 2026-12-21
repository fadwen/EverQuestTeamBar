using W=System.Windows;
using C=System.Windows.Controls;
using I=System.Windows.Input;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    internal readonly C.Primitives.Thumb ColumnWidthGrip=new() { Width=6,HorizontalAlignment=W.HorizontalAlignment.Right,Cursor=I.Cursors.SizeWE,Focusable=true };
    internal readonly C.Primitives.Thumb ColumnLeftBorder=new() { Width=6,HorizontalAlignment=W.HorizontalAlignment.Left,Cursor=I.Cursors.SizeWE,Focusable=true };
    internal Func<SpellOverlayWindow,double,bool,bool>? BeginColumnWidth;
    internal Action<SpellOverlayWindow,double>? MoveColumnWidth;
    internal Action<SpellOverlayWindow,bool>? EndColumnWidth;
    private bool resizingColumn;
    private C.Primitives.Thumb? resizingColumnEdge;
    internal double ColumnWidthPixelsPerDip
    {
        get
        {
            var start=contentStack.PointToScreen(new(0,0));var end=contentStack.PointToScreen(new(contentStack.ActualWidth,0));
            return Math.Max(.01,(end.X-start.X)/Math.Max(1,contentStack.ActualWidth));
        }
    }
    internal static C.ControlTemplate ColumnEdgeTemplate() =>
        (C.ControlTemplate)W.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Thumb">
              <Border Background="Transparent"><Border x:Name="Edge" Width="2" CornerRadius="1" Background="{TemplateBinding Foreground}" Opacity="0"/></Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Edge" Property="Opacity" Value=".7"/></Trigger>
                <Trigger Property="IsDragging" Value="True"><Setter TargetName="Edge" Property="Opacity" Value="1"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Edge" Property="Opacity" Value=".7"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
    private void InitializeColumnWidthGrip()
    {
        var template=ColumnEdgeTemplate();
        foreach(var edge in new[]{ColumnLeftBorder,ColumnWidthGrip})
        {
            bool left=ReferenceEquals(edge,ColumnLeftBorder);edge.Template=template;
            W.Automation.AutomationProperties.SetName(edge,"Resize column from "+(left?"left":"right")+" border");
            edge.ToolTip="Drag this border to resize only this character column · Esc cancels";
            columnSurface.Children.Add(edge);
            edge.DragStarted+=(_,e)=>
            {
                if(!editingButtons || !GetCursorPos(out var cursor) || BeginColumnWidth?.Invoke(this,cursor.X,left)!=true) { edge.CancelDrag();return; }
                resizingColumn=true;resizingColumnEdge=edge;edge.Focus();e.Handled=true;
            };
            edge.DragDelta+=(_,e)=>
            { if(resizingColumn && GetCursorPos(out var cursor)) MoveColumnWidth?.Invoke(this,cursor.X);e.Handled=true; };
            edge.DragCompleted+=(_,e)=>
            { if(resizingColumn) { resizingColumn=false;resizingColumnEdge=null;EndColumnWidth?.Invoke(this,e.Canceled); } e.Handled=true; };
        }
        PreviewKeyDown+=(_,e)=> { if(resizingColumn && e.Key==I.Key.Escape) { CancelColumnWidth();e.Handled=true; } };
        Deactivated+=(_,_)=>CancelColumnWidth();
    }
    private void CancelColumnWidth()
    { if(resizingColumn) resizingColumnEdge?.CancelDrag(); }
}
