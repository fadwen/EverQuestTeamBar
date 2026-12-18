using W=System.Windows;
using C=System.Windows.Controls;
using I=System.Windows.Input;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private readonly C.DockPanel containerBarTools=new() { Margin=new(0,0,0,8),Visibility=W.Visibility.Collapsed };
    internal readonly C.Border ContainerBarGrip=new() { Padding=new(7,4,7,4),CornerRadius=new(4),Cursor=I.Cursors.SizeAll };
    internal readonly C.Button RemoveContainerBarButton=new() { Content="×",Width=28,Padding=new(0),Margin=new(6,0,0,0),FontSize=19 };
    private W.Point? containerBarPress;
    internal Action<SpellOverlayWindow,W.DependencyObject>? DragContainerBar;
    internal Action<SpellOverlayWindow>? RemoveContainerBar;
    private void InitializeContainerBarControls(C.StackPanel stack)
    {
        C.DockPanel.SetDock(RemoveContainerBarButton,C.Dock.Right);containerBarTools.Children.Add(RemoveContainerBarButton);
        ContainerBarGrip.Child=new C.TextBlock { Text="⠿  Drag column",FontSize=12 };
        containerBarTools.Children.Add(ContainerBarGrip);stack.Children.Add(containerBarTools);
        InitializeColumnWidthGrip();
        RemoveContainerBarButton.Template=EditControlTemplate();
        RemoveContainerBarButton.ToolTip="Remove this bar from the container · keep its saved spells and buttons";
        W.Automation.AutomationProperties.SetName(RemoveContainerBarButton,"Remove column from container");
        W.Automation.AutomationProperties.SetName(ContainerBarGrip,"Reorder column");
        ContainerBarGrip.ToolTip="Drag to reveal reorder positions in this dock. Esc cancels.";
        RemoveContainerBarButton.Click+=(_,e)=> { e.Handled=true; if(editingButtons) RemoveContainerBar?.Invoke(this); };
        ContainerBarGrip.MouseLeftButtonDown+=(_,e)=>
        { if(!editingButtons || DragContainerBar is null) return; containerBarPress=e.GetPosition(ContainerBarGrip);ContainerBarGrip.CaptureMouse();e.Handled=true; };
        ContainerBarGrip.MouseLeftButtonUp+=(_,e)=> { EndContainerBarPress();e.Handled=true; };
        ContainerBarGrip.LostMouseCapture+=(_,_)=>containerBarPress=null;
        ContainerBarGrip.MouseMove+=(_,e)=>
        {
            if(containerBarPress is not {} start || !editingButtons || e.LeftButton!=I.MouseButtonState.Pressed) return;
            var delta=e.GetPosition(ContainerBarGrip)-start;
            if(Math.Abs(delta.X)<W.SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y)<W.SystemParameters.MinimumVerticalDragDistance) return;
            EndContainerBarPress();e.Handled=true;DragContainerBar?.Invoke(this,ContainerBarGrip);
        };
    }
    private void EndContainerBarPress() { containerBarPress=null;if(ContainerBarGrip.IsMouseCaptured) ContainerBarGrip.ReleaseMouseCapture(); }
    private void UpdateContainerBarControls()
    {
        var visibility=editingButtons && DragContainerBar is not null && RemoveContainerBar is not null?W.Visibility.Visible:W.Visibility.Collapsed;
        if(containerBarTools.Visibility!=visibility) { containerBarTools.Visibility=visibility;measureNeeded=true; }
        ContainerBarGrip.Background=Brush(theme.Button);((C.TextBlock)ContainerBarGrip.Child).Foreground=Brush(theme.Accent);
        RemoveContainerBarButton.Background=Brush(theme.Button);RemoveContainerBarButton.Foreground=Brush(theme.Text);RemoveContainerBarButton.BorderBrush=Brush(theme.ButtonBorder);
        foreach(var edge in new[]{ColumnLeftBorder,ColumnWidthGrip})
        {
            edge.Visibility=editingButtons && unifiedContainer && BeginColumnWidth is not null?W.Visibility.Visible:W.Visibility.Collapsed;
            edge.Foreground=Brush(theme.Accent);
        }
    }
    internal void ShowContainerEditError(string message) { buttonEditError=message;UpdateClickHint(); }
}
