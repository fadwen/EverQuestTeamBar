using W=System.Windows;
using C=System.Windows.Controls;
using M=System.Windows.Media;
using D=System.Drawing;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private bool unifiedContainer,unifiedHost;
    private readonly C.Grid columnSurface=new();
    private readonly C.Border columnFrame=new() { CornerRadius=new(6) };
    internal const double ColumnGap=8;
    internal bool UnifiedMember=>unifiedContainer && !unifiedHost;
    internal bool CanHostSharedControls(SpellOverlayDefinition bar) =>
        dockClickContext is { } context && ActionReadingStatus() == ActionReading.Live
        && (sendClick is null || !ClickRegistrationStatus.Blocked)
        && dockClients.Any(c => c.ProcessId == context.ProcessId && c.StartedUtcTicks == context.Started
            && c.Character.Name.Equals(bar.Character, StringComparison.OrdinalIgnoreCase)
            && c.Character.Class == context.Class && bar.MatchesPersona(context.Class));
    private readonly C.StackPanel unifiedBody=new();
    private readonly C.Canvas unifiedColumns=new();
    private readonly C.TextBlock unifiedTitle=new() { FontSize=11,Margin=new(0,0,90,8),TextTrimming=W.TextTrimming.CharacterEllipsis };
    private double unifiedWidth;
    private string unifiedLayoutKey="";
    private readonly List<W.FrameworkElement> unifiedSlots=[];
    internal void ConfigureUnified(string name,bool host)
    {
        if(unifiedContainer && unifiedHost==host && unifiedTitle.Text==name) return;
        if (unifiedContainer && unifiedHost != host) CancelSpellClick();
        unifiedContainer=true;unifiedHost=host;unifiedTitle.Text=name;unifiedTitle.Foreground=Brush(theme.Accent);
        var root=(C.Grid)shell.Child;
        if(columnSurface.Parent is C.Panel old) old.Children.Remove(columnSurface);
        if(hint.Parent is C.Panel hintParent) hintParent.Children.Remove(hint);
        root.Children.Remove(unifiedBody);unifiedBody.Children.Clear();
        unifiedColumns.Children.Clear();unifiedSlots.Clear();
        if(host)
        {
            unifiedBody.Children.Add(unifiedTitle);unifiedBody.Children.Add(unifiedColumns);unifiedBody.Children.Add(hint);root.Children.Insert(0,unifiedBody);
            unifiedColumns.Children.Add(columnSurface);hint.Visibility=W.Visibility.Visible;
        }
        else { C.Grid.SetRow(columnSurface,0);C.Grid.SetColumn(columnSurface,0);root.Children.Insert(0,columnSurface);contentStack.Children.Add(hint);hint.Visibility=W.Visibility.Collapsed;layoutLock?.Hide(); }
        columnFrame.BorderThickness=new(1);columnFrame.Padding=new(6);columnFrame.BorderBrush=Brush(theme.ButtonBorder);
        shell.Padding=new(host?14:0);shell.BorderThickness=new(host?1:0);shell.CornerRadius=new(host?9:0);
        shell.Background=host?Brush(theme.Bar):M.Brushes.Transparent;
        dockLayoutKey="";unifiedLayoutKey="";measureNeeded=true;UpdateButtonChrome();
    }
    private double UnifiedShellWidth(SpellOverlayDefinition definition)=>!unifiedContainer?definition.Width:unifiedHost?Math.Max(definition.Width,unifiedWidth):definition.Width-30;
    internal W.Size MeasureInnerColumn(SpellOverlayDefinition definition)
    {
        columnSurface.Width=definition.Width-30;contentStack.Width=definition.Width-44;
        if(currentState is not null) Render(definition,currentState);
        columnSurface.Measure(new(columnSurface.Width,double.PositiveInfinity));
        return columnSurface.DesiredSize;
    }
    internal void ArrangeInnerColumns(double[] widths,double height,int ownIndex)
    {
        string key=string.Join(",",widths)+":"+height+":"+ownIndex;
        if(key==unifiedLayoutKey) return;unifiedLayoutKey=key;
        unifiedWidth=widths.Sum()+30;unifiedColumns.Width=widths.Sum();unifiedColumns.Height=height;
        foreach(var slot in unifiedSlots) unifiedColumns.Children.Remove(slot);
        unifiedSlots.Clear();double left=0,ownLeft=0;
        for(int i=0;i<widths.Length;i++)
        {
            var slot=new C.Border { Width=widths[i],Height=height,VerticalAlignment=W.VerticalAlignment.Top,IsHitTestVisible=false };
            C.Canvas.SetLeft(slot,left);unifiedColumns.Children.Add(slot);unifiedSlots.Add(slot);
            if(i==ownIndex) ownLeft=left;left+=widths[i];
        }
        C.Canvas.SetLeft(columnSurface,ownLeft);columnSurface.VerticalAlignment=W.VerticalAlignment.Top;
        if(!unifiedColumns.Children.Contains(columnSurface)) unifiedColumns.Children.Add(columnSurface);
        C.Panel.SetZIndex(columnSurface,1);measureNeeded=true;
        if(currentDefinition is {} d && currentState is {} state) Render(d,state);
    }
    internal D.Rectangle InnerSlotBounds(int index)
    {
        var element=unifiedSlots[index];var top=element.PointToScreen(new(0,0));var end=element.PointToScreen(new(element.ActualWidth,element.ActualHeight));
        return new((int)Math.Round(top.X),(int)Math.Round(top.Y),Math.Max(1,(int)Math.Round(end.X-top.X)),Math.Max(1,(int)Math.Round(end.Y-top.Y)));
    }
    internal void KeepAboveContainer(SpellOverlayWindow host)
    {
        // Owned character surfaces retain their own validated input handle while reading as one visual shell.
        if(!ReferenceEquals(Owner,host)) Owner=host;
    }
    internal void ReleaseContainerOwner() { if(Owner is SpellOverlayWindow) Owner=null; }
    internal W.Window?[] OverlaySurfaces => [this, layoutLock, characterFocusWindow, buttonEditor];
    internal static void KeepOwnedSurfaceAboveContainer(W.Window surface)
    {
        if(!TeamBarApplication.OverlayTopmost || !surface.IsVisible || surface.Owner is not SpellOverlayWindow { IsVisible:true } host) return;
        var handle=new System.Windows.Interop.WindowInteropHelper(surface).Handle;
        var owner=new System.Windows.Interop.WindowInteropHelper(host).Handle;
        if(handle==0 || owner==0) return;
        // Changing a visible HWND's owner does not necessarily reorder it. Check the
        // actual native stack after host swaps, and repair only an inverted surface.
        // Do not continually raise an otherwise correct container over other windows.
        var above=handle;
        for(int i=0;i<1024 && (above=GetStackedWindow(above,3))!=0;i++)
            if(above==owner)
            {
                SetWindowPos(handle,new(-1),0,0,0,0,0x213); // No activate, move, size, or owner reorder.
                return;
            }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindow")]
    private static extern nint GetStackedWindow(nint window,uint command);
}
