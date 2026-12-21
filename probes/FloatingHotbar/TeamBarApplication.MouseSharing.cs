namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    private MouseSharingService? mouseSharingService;
    private MouseSharing mouseSharing=new();
    private bool passThroughsLinked;
    internal void ApplyPassThroughSettings(UserSettings settings)
    {
        settings=PassThroughSettings.Normalize(settings);
        passThroughsLinked=settings.LinkPassThroughs;
        SetKeyboardBindings(settings.KeyboardBindings,settings.Sharing);
        if(mouseSharingService is null || mouseSharing!=settings.MouseSharing) SetMouseSharing(settings.MouseSharing);
        // Configure can synchronously stop on a registration failure. Publish the final state.
        foreach(var setup in setups.Values) setup.PassThroughsChanged(keySharing,mouseSharing,passThroughsLinked);
    }
    internal string MouseSharingStatus {get;private set;}="Mouse sharing is off.";
    internal void SetMouseSharing(MouseSharing settings)
    {
        mouseSharing=settings;
        mouseSharingService??=new MouseSharingService(message=>
        {
            MouseSharingStatus=message;
            foreach(var setup in setups.Values)setup.RefreshMouseSharingStatus();
        },MouseSharingStopped);
        mouseSharingService.Configure(settings);
    }
    private void MouseSharingStopped(string reason)
    {
        mouseSharing=mouseSharing with {Enabled=false};
        try
        {
            preferences.SaveMouseSharing(mouseSharing);
            ApplyPassThroughSettings(preferences.Load());
            MouseSharingStatus=reason;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            if(passThroughsLinked)
            {
                keySharing=keySharing with {Enabled=false};
                shortcutListener?.ResetSharing();RefreshSharingIndicator();
            }
            MouseSharingStatus=reason+" Could not save the disabled setting: "+error.Message;
        }
        foreach(var setup in setups.Values)setup.PassThroughsChanged(keySharing,mouseSharing,passThroughsLinked);
    }
}
