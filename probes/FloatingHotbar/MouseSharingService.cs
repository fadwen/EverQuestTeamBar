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
        foreach(var client in roster)
        {
            if(!settings.ShowCursors || !backend.ReadMouse(client.ProcessId,out var s) || s.Active==0 || s.Width<2 || s.Height<2 || s.Epoch<=0)
            {if(cursors.TryGetValue(client.ProcessId,out var hidden))hidden.Hide();continue;}
            var surface=new InputSurface((long)s.Window,client.ProcessId,1,s.Epoch,
                new Rectangle(s.Left,s.Top,s.Width,s.Height),new Size(s.Width,s.Height),new Point(s.Left,s.Top));
            var point=new NormalizedPoint((s.X-s.Left)/(double)(s.Width-1),(s.Y-s.Top)/(double)(s.Height-1));
            if(!surface.Valid || !point.Valid)continue;
            if(!cursors.TryGetValue(client.ProcessId,out var cursor))cursors[client.ProcessId]=cursor=new VirtualCursorWindow(surface);
            cursor.Present(new PointerState(true,true,surface,point,0,0,(byte)s.Buttons,0,0,s.Sequence,PointerStopReason.None){Epoch=s.Epoch},false);
        }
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
