using C=System.Windows.Controls;
using W=System.Windows;
namespace TeamBar;

public partial class SetupWindow
{
    private void ShowMouseSharingPage()
    {
        KeyRecorder.Stop();
        if(!review)settings=settingsStore.Load();
        ShareMouse.IsChecked=settings.MouseSharing.Enabled;
        ShowMouseCursors.IsChecked=settings.MouseSharing.ShowCursors;
        ShowMouseSharingCharacters();RefreshMouseSharingStatus();ShowMouseSharingToggle();
    }
    private void ShowMouseSharingCharacters()
    {
        MouseSharingCharacters.Children.Clear();
        foreach(var name in ShortcutNames().Concat(settings.MouseSharing.Excluded).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            var include=new C.CheckBox {Content=name,IsChecked=settings.MouseSharing.Includes(name),Margin=new(0,0,18,8)};
            include.Click+=(_,_)=>SaveMouseSharing(settings.MouseSharing.WithIncluded(name,include.IsChecked==true));
            MouseSharingCharacters.Children.Add(include);
        }
        MouseSharingEmpty.Visibility=MouseSharingCharacters.Children.Count==0?W.Visibility.Visible:W.Visibility.Collapsed;
    }
    private void ShareMouse_Click(object sender,W.RoutedEventArgs e)=>SaveMouseSharing(settings.MouseSharing with
        {Enabled=ShareMouse.IsChecked==true,ShowCursors=ShowMouseCursors.IsChecked==true});
    private void SaveMouseSharing(MouseSharing value)
    {
        try
        {
            if(review)settings=PassThroughSettings.Mouse(settings,value);
            else {settingsStore.SaveMouseSharing(value);settings=settingsStore.Load();}
            if(!review)TeamBarApplication.Current?.ApplyPassThroughSettings(settings);
            ShareKeys.IsChecked=settings.Sharing.Enabled;
            ShowPassThroughLink();
            if(NeedsKeyboardSession && !review){restoreFloatingPending=true;TryConnectFloating();}
            ShareMouse.IsChecked=settings.MouseSharing.Enabled;
            ShowMouseCursors.IsChecked=settings.MouseSharing.ShowCursors;
            RefreshMouseSharingStatus();
        }
        catch(Exception error) when(GroupCommandRunner.ReadFailure(error) || error is System.Text.Json.JsonException)
        {ShareMouse.IsChecked=settings.MouseSharing.Enabled;MouseSharingFeedback.Text=error.Message;}
    }
    internal void MouseSharingChanged(MouseSharing value)
    {
        settings=settings with {MouseSharing=value};
        ShareMouse.IsChecked=value.Enabled;ShowMouseCursors.IsChecked=value.ShowCursors;
        RefreshMouseSharingStatus();
    }
    internal void RefreshMouseSharingStatus()=>MouseSharingFeedback.Text=TeamBarApplication.Current?.MouseSharingStatus??"Mouse sharing is off.";
}
