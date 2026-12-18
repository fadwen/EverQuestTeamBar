using W=System.Windows;
using C=System.Windows.Controls;
using M=System.Windows.Media;
using D=System.Drawing;
using System.Windows.Interop;
namespace TeamBar;

// An editor-only sample: never registered with the game-input sender.
internal sealed class SpellContainerSlotWindow : W.Window
{
    internal const double StripWidth=44; // 32-pixel control plus breathing room on both sides.
    internal readonly C.Button Add;
    internal W.Window? Picker;
    internal D.Rectangle Bounds;
    private readonly C.TextBlock action;
    private readonly M.Brush normalBorder;
    internal string LocationLabel { get; private set; }
    internal readonly C.Button Done=new() { Content="✓",Width=26,Height=26,ToolTip="Done editing this empty container",HorizontalAlignment=W.HorizontalAlignment.Center,VerticalAlignment=W.VerticalAlignment.Top,Margin=new(0,3,0,0),Visibility=W.Visibility.Collapsed };
    private readonly C.Grid surface=new();
    internal SpellContainerSlotWindow(FloatingTheme theme, string location, Action<SpellContainerSlotWindow> choose)
    {
        Title="Team Bar · Add column"; ShowActivated=false;ShowInTaskbar=false;Topmost=TeamBarApplication.OverlayTopmost;
        WindowStyle=W.WindowStyle.None;AllowsTransparency=true;ResizeMode=W.ResizeMode.NoResize;
        Background=M.Brushes.Transparent;FontFamily=new("Segoe UI");UseLayoutRounding=true;
        M.Brush Brush(string color)=>new M.SolidColorBrush((M.Color)M.ColorConverter.ConvertFromString(color));
        Resources["Surface"]=Brush(theme.Bar);
        LocationLabel=location;
        action=new C.TextBlock { Text="+ Add Column",FontSize=12,FontWeight=W.FontWeights.Normal,Foreground=Brush(theme.DetailText ?? theme.Text),
            TextAlignment=W.TextAlignment.Center,LayoutTransform=new M.RotateTransform(-90) };
        Add=new C.Button { Content=action,Cursor=System.Windows.Input.Cursors.Hand,Background=Brush(theme.Button),BorderBrush=Brush(theme.ButtonBorder),BorderThickness=new(1),Padding=new(0),Margin=new(6,4,6,4),ToolTip="Choose a preconfigured column · "+location };
        normalBorder=Add.BorderBrush;Done.Background=Brush(theme.Button);Done.Foreground=Brush(theme.Accent);Done.BorderBrush=normalBorder;
        Add.Template=(C.ControlTemplate)W.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Button">
              <Border Background="{TemplateBinding Background}" CornerRadius="4" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
              </Border>
            </ControlTemplate>
            """);
        W.Automation.AutomationProperties.SetName(Add,"Add column here · "+location);
        W.Automation.AutomationProperties.SetName(Done,"Done editing empty container");
        Add.Click+=(_,_)=>choose(this);
        surface.Children.Add(Add);surface.Children.Add(Done);
        Content=new C.Viewbox { Child=surface,Stretch=M.Stretch.Fill };
        Closed+=(_,_)=>Picker?.Close();
    }
    internal void ConfigureBarDrop(Func<W.IDataObject,bool> canDrop,Func<W.IDataObject,bool> drop)
    {
        AllowDrop=true;
        DragEnter+=Over;DragOver+=Over;
        DragLeave+=(_,e)=> { ShowDropHint(false);e.Handled=true; };
        Drop+=(_,e)=> { e.Effects=canDrop(e.Data) && drop(e.Data)?W.DragDropEffects.Move:W.DragDropEffects.None;ShowDropHint(false);e.Handled=true; };
        void Over(object sender,W.DragEventArgs e)
        { bool valid=canDrop(e.Data);e.Effects=valid?W.DragDropEffects.Move:W.DragDropEffects.None;ShowDropHint(valid);e.Handled=true; }
    }
    internal void ShowDropHint(bool active)
    { Add.BorderThickness=new(active?3:1);Add.BorderBrush=active?action.Foreground:normalBorder;action.Text=active?"Drop Column Here":"+ Add Column"; }
    internal void SetLocation(string location)
    { LocationLabel=location;Add.ToolTip="Choose a preconfigured column · "+location;W.Automation.AutomationProperties.SetName(Add,"Add column here · "+location); }
    internal void Place(D.Rectangle bounds)
    {
        Bounds=bounds;Width=bounds.Width;Height=bounds.Height;
        surface.Width=StripWidth;surface.Height=Math.Max(1,bounds.Height*StripWidth/Math.Max(1,bounds.Width));
        if(!IsVisible)
        {
            Show();
            if (!TeamBarApplication.OverlayTopmost) GameViewStacking.SetOverlayBand(this, false);
        }
        // Placement must not raise this helper above an already open editor.
        SetWindowPos(new WindowInteropHelper(this).Handle,0,bounds.X,bounds.Y,bounds.Width,bounds.Height,0x14);
        if(Picker is { IsVisible:true }) PositionPicker();
    }
    internal void ShowPicker(W.Window picker)
    {
        Picker?.Close();Picker=picker;picker.Owner=this;picker.WindowStartupLocation=W.WindowStartupLocation.Manual;
        picker.Closed+=(_,_)=> { if(ReferenceEquals(Picker,picker)) Picker=null; };
        picker.Show();PositionPicker();picker.Activate();
    }
    private void PositionPicker()
    {
        if(Picker is not {} picker) return;
        var dpi=M.VisualTreeHelper.GetDpi(picker);var area=System.Windows.Forms.Screen.FromRectangle(Bounds).WorkingArea;
        int width=(int)Math.Ceiling(picker.ActualWidth*dpi.DpiScaleX),height=(int)Math.Ceiling(picker.ActualHeight*dpi.DpiScaleY);
        var point=WindowLayouts.Clamp(new(Bounds.Right+6,Bounds.Top),new(width,height),[area]);
        SetWindowPos(new WindowInteropHelper(picker).Handle,0,point.X,point.Y,0,0,0x15);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int width,int height,uint flags);
}
