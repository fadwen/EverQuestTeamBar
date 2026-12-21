namespace TeamBar;

internal sealed partial class TeamBarApplication
{
    internal static void TestLinkedMouseStop(Action<bool,string> check)
    {
        var client = new DetectedClient(88, 12345, 44, 0, new("Elm", 1, 130));
        var window = new GameSession(88, 12345, 44, 0, "Fixture") { Installation = new("fixture", "eqgame.exe", "Live") };
        check(MatchesToggleWindow(client, window)
            && !MatchesToggleWindow(client with { UserAssigned = true }, window)
            && !MatchesToggleWindow(client, window with { ProcessId = 99 })
            && !MatchesToggleWindow(client, window with { StartedUtcTicks = 12346 })
            && !MatchesToggleWindow(client, window with { Window = 45 })
            && !MatchesToggleWindow(client, window with { Installation = null })
            && !MatchesToggleWindow(client, window with { Installation = new("fixture", "eqgame.exe", "Test") }),
            "A loading toggle requires the original detected Live client, process lifetime and window.");
        var initial=new UserSettings {LinkPassThroughs=true,Sharing=new(){Enabled=true},MouseSharing=new(){Enabled=true}};
        foreach(var failSave in new[]{false,true})
        {
            IUserSettingsStore store=failSave ? new UserSettingsTests.FailingStore(initial) : new MemoryUserSettingsStore(initial);
            using var host=new TeamBarApplication(System.Windows.Application.Current,preferences:store);
            host.keySharing=initial.Sharing;host.mouseSharing=initial.MouseSharing;host.passThroughsLinked=true;
            host.MouseSharingStopped("Fixture input failure");
            check(!host.keySharing.Enabled && !host.mouseSharing.Enabled,
                "Mouse input or startup failure disables both live linked channels even if saving fails.");
            check(failSave ? host.MouseSharingStatus.Contains("Could not save") :
                store.Load() is {Sharing.Enabled:false,MouseSharing.Enabled:false},
                "Linked mouse stop persists both disabled switches or reports the save failure.");
        }
    }
}
