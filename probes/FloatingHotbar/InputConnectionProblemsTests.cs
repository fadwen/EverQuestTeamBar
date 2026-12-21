namespace TeamBar;

internal static class InputConnectionProblemsTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var message in new[]{"Expected one restored EQ window", "A client did not begin reading input; finish loading into the game",
            "The input session has not finished connecting.", "A game client exited during connection", "Input device was replaced; reconnect the controls"})
        {
            var problem=InputConnectionProblems.Describe(new IOException(message));
            check(problem.RetryAutomatically && problem.Display(true).Contains("Retrying automatically") && !problem.Display(false).Contains("Retrying automatically"),
                "Temporary startup problems promise retries only on a retrying path: "+problem.Code);
        }
        foreach(var message in new[]{"A different TeamBridge build is loaded; restart this client", "Input API already redirected by another component",
            "Mouse experiment requires a client without earlier input modules", "DLL load timed out; arguments retained"})
        {
            var problem=InputConnectionProblems.Describe(new IOException(message));
            check(!problem.RetryAutomatically && !problem.Display(true).Contains("Retrying automatically") && !problem.Message.Contains("Mouse experiment"),
                "Input conflicts and incomplete loader calls require action instead of another attachment: "+problem.Code);
        }
        var denied=InputConnectionProblems.Describe(new System.ComponentModel.Win32Exception(5));
        check(denied.Code=="access_denied" && denied.Message.Contains("permission level"),"Access denial explains that read-only collection does not establish sender permissions.");
        check(InputConnectionProblems.Describe(new InputConnectionException(denied,new IOException("raw")))==denied,
            "A typed sender failure retains its cause through UI layers.");
        check(InputConnectionProblems.Describe(new TimeoutException()).RetryAutomatically,
            "Connection timeouts are recoverable without replaying an action.");
        using var self=System.Diagnostics.Process.GetCurrentProcess();
        var client=new DetectedClient(self.Id,self.StartTime.ToUniversalTime().Ticks,1,0,new("Fixture",10,130));
        var team=TeamEditing.MergeDetected(new(1,[],[],[]),[client]);
        var setup=new LiveSetup("unused",team,TeamEditing.Bind(team,[client]),[client]);
        InputConnectionProblems.VerifyProcessAccess(setup);
        check(true,"Sender access preflight can open and close the current fixture process without input or memory reads.");
        var missing=client with {ProcessId=0};
        try
        {
            InputConnectionProblems.VerifyProcessAccess(setup with { Clients=TeamEditing.Bind(team,[missing]),Identities=[missing] });
            check(false,"An inaccessible process cannot pass sender preflight.");
        }
        catch(InputConnectionException error)
        {
            check(error.Problem.Code=="process_unavailable" && error.Message.Contains("Fixture (PID 0)") && error.Message.Contains("Windows error"),
                "Sender access failure names the exact fixture client and retains the Windows error.");
        }
    }
}
