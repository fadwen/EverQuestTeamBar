using W=System.Windows;
namespace TeamBar;

public partial class SetupWindow
{
    private void PassThroughTab_Changed(object sender,W.RoutedEventArgs e)
    {
        if(!initialized)return;
        if(KeySharingTab.IsChecked!=true)KeySharingTab.IsChecked=true;
        else SetSettingsTab();
    }
    private void ShowPassThroughLink()
    {
        LinkPassThroughs.IsChecked=settings.LinkPassThroughs;
        bool same=PassThroughSettings.SameShortcut(settings.KeyboardBindings);
        LinkPassThroughs.IsEnabled=!same;
        PassThroughLinkHint.Text=same
            ? "Both toggles use the same key, so Keys and Mouse Sharing are linked. Change or clear one shortcut to unlink."
            : "Linked switches turn on or off together. If their states differ when linked, both start off. Character selections stay separate.";
        AllowMouseToggleInChat.IsChecked=settings.Sharing.AllowToggleInChat;
    }
    private void LinkPassThroughs_Click(object sender,W.RoutedEventArgs e)
    {
        try
        {
            KeyRecorder.Stop();
            if(review)settings=PassThroughSettings.Normalize(settings with {LinkPassThroughs=LinkPassThroughs.IsChecked==true});
            else {settingsStore.SavePassThroughLink(LinkPassThroughs.IsChecked==true);settings=settingsStore.Load();}
            ApplyShortcuts();
            PassThroughsChanged(settings.Sharing,settings.MouseSharing,settings.LinkPassThroughs);
        }
        catch(Exception error) when(GroupCommandRunner.ReadFailure(error) || error is System.Text.Json.JsonException)
        {ShowPassThroughLink();PassThroughLinkHint.Text=error.Message;}
    }
    private void ShowMouseSharingToggle()
    {
        MouseToggleRow.Children.Clear();
        AddKeyRow(MouseToggleRow,KeyboardShortcuts.PageChoices.Single(c=>c.Id==KeyboardShortcuts.MouseSharing));
        AllowMouseToggleInChat.IsChecked=settings.Sharing.AllowToggleInChat;
    }
    private void AllowMouseToggleInChat_Click(object sender,W.RoutedEventArgs e) =>
        SaveSharing(settings.Sharing with {AllowToggleInChat=AllowMouseToggleInChat.IsChecked==true});
    internal void PassThroughsChanged(KeySharing keys,MouseSharing mouse,bool linked)
    {
        settings=settings with {Sharing=keys,MouseSharing=mouse,LinkPassThroughs=linked};
        SharingChanged(keys);MouseSharingChanged(mouse);ShowPassThroughLink();
    }
}
