using TeamBar.InputVirtualization;
using F=System.Windows.Forms;

namespace TeamBar;

// One raw observer per application, sharing the existing input session. All
// routing and cursor work runs on the UI thread; native calls serialize teardown.
internal sealed class MouseSharingService : F.Form
{
    private readonly F.Timer pulse=new(){Interval=40};
    private readonly Action<string> statusChanged;
    private readonly Action<string> stopped;
    private readonly byte[] rawBuffer=new byte[48];
    private readonly Dictionary<int,VirtualCursorWindow> cursors=[];
    private readonly Dictionary<int,string> cursorStates=[];
    private long nextCursorUpdate;
    private InputRegistration? registration;
    private MouseSharing settings=new();
    private Backend? backend;
    private DetectedClient[] roster=[];
    private string status="Mouse sharing is off.";
    internal MouseSharingService(Action<string> statusChanged,Action<string> stopped)
    {
        this.statusChanged=statusChanged;this.stopped=stopped;
        ShowInTaskbar=false;
        pulse.Tick+=(_,_)=>UpdateRouting();pulse.Start();
    }
    internal void Configure(MouseSharing value)
    {
        MouseSharing.Validate(value);Reset();settings=value;
        if(!value.Enabled) {registration?.Dispose();registration=null;Report("Mouse sharing is off.");return;}
        try {registration??=InputRegistration.Start(Handle);UpdateRouting();}
        catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {StopWithMessage(error.Message);}
    }
    private void Report(string value) {if(status==value)return;status=value;statusChanged(value);}
    private void Reset()
    {
        backend?.ConfigureMouse(false,[]);backend=null;roster=[];
        foreach(var cursor in cursors.Values)cursor.Dispose();cursors.Clear();
        cursorStates.Clear();nextCursorUpdate=0;
    }
    private void StopWithMessage(string reason)
    {
        Reset();settings=settings with {Enabled=false};registration?.Dispose();registration=null;
        Report(reason);stopped(reason);
    }
    private void UpdateRouting()
    {
        if(!settings.Enabled)return;
        var session=AppInputSession.Current;
        if(session is not {SharingReady:true} || EqUiInputPause.Active || !GameDataAccess.IsEnabled(MemoryFeature.ScreenDetection))
        {Reset();Report("Waiting for the character sender connection.");return;}
        var selected=session.ShortcutClients.Where(c=>settings.Includes(c.Character.Name))
            .GroupBy(c=>c.Character.Name,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()==1)
            .Select(g=>g.Single()).OrderBy(c=>c.ProcessId).ToArray();
        if(selected.Length<2) {Reset();Report("Select at least two connected characters for mouse sharing.");return;}
        if(backend!=session.MouseBackend || roster.Length!=selected.Length || !roster.Zip(selected).All(pair=>Identity.SameCharacterSession(pair.First,pair.Second)))
        {
            Reset();backend=session.MouseBackend;
            if(backend?.ConfigureMouse(true,selected.Select(c=>c.ProcessId).ToArray())!=true)
            {StopWithMessage("Mouse sharing could not start. Check that Team Bar and EQ are using the updated sender.");return;}
            roster=selected;
        }
        int active=backend!.TickMouse();
        if(active<0) {Reset();Report("Mouse sharing paused while the sender reconnects.");return;}
        Report(active==1 ? "Mouse sharing is active." : "Mouse sharing is on · waiting for an included EQ window.");
        // Raw routing runs for every packet. Keep layout queries and drawing out of
        // high-frequency bursts. The timer still repairs stationary cursors.
        if(!settings.ShowCursors)return;
        long now=Environment.TickCount64;
        if(active==1 && now<nextCursorUpdate)return;
        nextCursorUpdate=active==1 ? now+8 : 0;
        foreach(var client in roster)
        {
            int pid=client.ProcessId;
            try
            {
                if(active!=1) RemoveCursor(pid,"paused");
                else UpdateCursor(backend,client);
            }
            catch(Exception error) when(GroupCommandRunner.ReadFailure(error) || error is System.Runtime.InteropServices.ExternalException)
            {
                // A disappearing preview or window is a display failure only.
                RemoveCursor(pid,"display error");
            }
        }
    }

    private void UpdateCursor(Backend host,DetectedClient client)
    {
        int pid=client.ProcessId;
        // A receiver can be publishing its next acknowledgement during this read.
        if(!host.ReadMouse(pid,out var s) && !host.ReadMouse(pid,out s))
        {RemoveCursor(pid,"snapshot unavailable");return;}
        if(s.Active==0) {RemoveCursor(pid,"inactive");return;}
        var source=(nint)client.Window;
        var surface=new InputSurface((long)s.Window,pid,client.StartedUtcTicks,s.Epoch,
            new Rectangle(s.Left,s.Top,s.Width,s.Height),new Size(s.Width,s.Height),new Point(s.Left,s.Top));
        if(surface.Window!=client.Window || !surface.TryNormalize(new Point(s.X,s.Y),false,out var point))
        {RemoveCursor(pid,"invalid position");return;}

        var viewport=surface.Display;
        if(TeamBarApplication.Current?.ActiveGameViewSession is {} layout && layout.ManagesSource(source))
        {
            if(!layout.TryGetTileGeometry(source,out var owner,out viewport,out var display))
            {RemoveCursor(pid,"layout changing");return;}
            surface=surface with {Window=owner,ProcessId=owner==source ? pid : Environment.ProcessId,Display=display};
        }
        if(!surface.Valid || !viewport.Contains(surface.DisplayPoint(point)))
        {RemoveCursor(pid,"outside view");return;}
        if(!cursors.TryGetValue(pid,out var cursor) || !cursor.Matches(surface))
        {
            cursor?.Dispose();
            cursors[pid]=cursor=new VirtualCursorWindow(surface);
        }
        var state=new PointerState(true,true,surface,point,0,0,(byte)s.Buttons,0,0,s.Sequence,PointerStopReason.None){Epoch=s.Epoch};
        if(cursor.Present(state,false,viewport)) RecordCursor(pid,surface.Window==client.Window ? "shown" : "shown on preview");
        else if(!cursor.Visible) RemoveCursor(pid,"waiting for display");
    }

    private void RemoveCursor(int pid,string reason)
    {
        if(cursors.Remove(pid,out var cursor))cursor.Dispose();
        RecordCursor(pid,reason);
    }

    private void RecordCursor(int pid,string state)
    {
        if(cursorStates.GetValueOrDefault(pid)==state)return;
        cursorStates[pid]=state;
        try {AppInputSession.Current?.RecordCursor(pid,state);}
        catch(IOException) { /* A diagnostic write must not disrupt sharing. */ }
    }
    protected override void WndProc(ref F.Message message)
    {
        if(message.Msg==0xFF && settings.Enabled)
        {
            uint size=48;
            if(MouseInputNative.GetRawInputData(message.LParam,0x10000003,rawBuffer,ref size,24)==48 && RawMouse.TryRead(rawBuffer,out var raw))
            {
                if(raw.Absolute)StopWithMessage("Mouse sharing stopped: this input device reports absolute positions.");
                else {UpdateRouting();if(backend is {} host && !host.RawMouse(raw.X,raw.Y,raw.Flags,false))Reset();}
            }
        }
        base.WndProc(ref message);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) {pulse.Stop();pulse.Dispose();Reset();registration?.Dispose();registration=null;}
        base.Dispose(disposing);
    }
}
