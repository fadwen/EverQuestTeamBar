using W=System.Windows;
using C=System.Windows.Controls;
using M=System.Windows.Media;
using B=System.Windows.Media.Imaging;
using System.Text.Json;
namespace TeamBar;
public partial class SpellOverlayManagerWindow
{
    internal static void TestUnifiedContainers(Action<bool,string> check,string output)
    {
        var fixture=SpellOverlayTests.Fixture();var buttons=SpellDockTests.Buttons();var groups=SpellDockTests.Groups();
        var bars=new[]{("Alder","Berserker"),("Runa","Shadowknight"),("Fellwort","Shaman")}.Select((c,i)=>fixture.Definition with
        {
            Id="shared"+i,Name=c.Item1+" spells",Character=c.Item1,PersonaClass=c.Item2,Width=300,
            DockGroups=i==0?groups:i==1?[groups[0] with { Id="copied-support" },new("inline","Personal",SpellDockSide.Inline,["heal"])]:[],
            Spells=Enumerable.Range(0,4).Select(n=>fixture.Definition.Spells[0] with { SpellId=fixture.Definition.Spells[0].SpellId+n,Name=new[]{"Slow","Weakness","Disease","Poison"}[n],ClickKey="Alt+"+(n+1) }).ToArray()
        }).ToArray();
        var library=new SpellOverlayLibrary(3,bars) { Containers=[new("shared","Party spells",bars.Select(b=>b.Id).ToArray(),FreePosition:new(80,80),Scale:ColumnTestScale)] };
        var path=output+".shared.json";SpellOverlayStore.Save(path,library,null);
        var manager=ColumnTestManager(path);var frame=new GameFrame("fixture","Fixture",ColumnTestDesktop);
        var hidden=new HashSet<string>();
        void Draw()
        {
            var active=manager.ActiveBars();
            var removed=manager.floating.Where(p=>!active.Any(b=>b.Id==p.Key)).Select(p=>p.Value).ToHashSet();
            foreach(var w in manager.floating.Values.Where(w=>w.Owner is SpellOverlayWindow owner && removed.Contains(owner))) w.ReleaseContainerOwner();
            foreach(var s in manager.containerSlots.Values.Where(s=>s.Owner is SpellOverlayWindow owner && removed.Contains(owner))) s.Owner=null;
            foreach(var id in manager.floating.Keys.Where(id=>!active.Any(b=>b.Id==id)).ToArray()) { manager.floating[id].Close();manager.floating.Remove(id); }
            manager.PruneContainerSlots(active);
            foreach(var bar in active)
            {
                if(!manager.floating.TryGetValue(bar.Id,out var window)) { window=manager.CreateColumnTestOverlay(FloatingThemes.Presets[1]);manager.floating.Add(bar.Id,window); }
                window.SetDockButtons(buttons,SpellDockTests.Clients());
                window.Render(bar,new("a practice target","Connected",bar.Spells.Select((s,i)=>new WatchedSpellRow(i+1,s,i%2==0?"Active":"Missing",i%2==0?90000:null,s.IconId)).ToArray())
                    { CharacterClass=bar.PersonaClass,TargetHealthPercent=100-bar.ColumnOrder*23,
                        CharacterHealthPercent=bar.Character=="Alder"?92:bar.Character=="Runa"?64:38,
                        CharacterManaPercent=bar.PersonaClass=="Berserker"?null:bar.Character=="Runa"?48:76,
                        CharacterEndurancePercent=bar.Character=="Alder"?57:bar.Character=="Runa"?83:32 });
            }
            manager.PlaceCharacterColumns(active,active.ToDictionary(b=>b.Id,b=>hidden.Contains(b.Id)?null:(GameFrame?)frame));
            manager.CheckColumnTestBounds(check);
            var currentHost=manager.floating.Values.SingleOrDefault(w=>w.IsVisible && !w.UnifiedMember);
            if(currentHost is not null)
                check(manager.floating.Values.Where(w=>w.IsVisible && w!=currentHost).All(w=>ReferenceEquals(w.Owner,currentHost) && ContainerWindowAbove(w,currentHost)),
                    "Native character windows remain owned by and above the current host across refresh, resize, reorder and visibility changes.");
        }
        void Snapshot(string suffix)
        {
            var windows=manager.floating.Values.Where(w=>w.IsVisible).Cast<W.Window>().Concat(manager.containerSlots.Values.Where(w=>w.IsVisible))
                .Concat(manager.floating.Values.Select(w=>w.LayoutLock).OfType<W.Window>().Where(w=>w.IsVisible)).ToArray();
            var bounds=windows.Select(w=>{ var p=w.PointToScreen(new(0,0));return new W.Rect(p,new W.Size(w.ActualWidth,w.ActualHeight)); }).Aggregate(W.Rect.Union);
            var visual=new M.DrawingVisual();using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(new M.SolidColorBrush(M.Color.FromRgb(19,27,33)),null,new W.Rect(0,0,bounds.Width,bounds.Height));
                foreach(var w in windows)
                {
                    w.UpdateLayout();var bitmap=new B.RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth),(int)Math.Ceiling(w.ActualHeight),96,96,M.PixelFormats.Pbgra32);bitmap.Render(w);
                    var p=w.PointToScreen(new(0,0));dc.DrawImage(bitmap,new W.Rect(p.X-bounds.X,p.Y-bounds.Y,w.ActualWidth,w.ActualHeight));
                }
            }
            var image=new B.RenderTargetBitmap((int)Math.Ceiling(bounds.Width),(int)Math.Ceiling(bounds.Height),96,96,M.PixelFormats.Pbgra32);image.Render(visual);
            var png=new B.PngBitmapEncoder();png.Frames.Add(B.BitmapFrame.Create(image));using(var stream=File.Create(output+suffix)) png.Save(stream);
        }
        try
        {
            check(manager.savedLibrary.Containers![0].DockGroups!.Length==2 && manager.savedLibrary.Overlays.All(b=>(b.DockGroups ?? []).All(g=>g.Side==SpellDockSide.Inline)),
                "Migration preserves outside groups once on the container, deduplicates copied groups, and retains personal inline actions.");
            check(ReferenceEquals(SpellContainers.Normalize(manager.savedLibrary),manager.savedLibrary),"Shared-button migration is idempotent.");
            Draw();var host=manager.floating["shared0"];
            check(manager.floating.Values.Count(w=>w.LayoutLock?.IsVisible==true)==1 && host.LayoutLock!.ButtonCount==3,"Three character columns share exactly one settings, pencil and padlock toolbar.");
            check(manager.floating.Values.Where(w=>w!=host).All(w=>host.ColumnBounds.Contains(w.ColumnBounds)),"All other character columns fit inside the host's shared frame.");
            check(host.VisibleOuterGroupCount==2 && manager.floating.Values.Where(w=>w!=host).All(w=>w.VisibleOuterGroupCount==0),"The entire container has one set of outer groups with none repeated between character columns.");
            check(manager.floating["shared1"].VisibleInlineGroupCount==1,"Character-specific inline actions remain inside their own column.");
            var firstBounds=manager.floating.Values.Select(w=>w.ColumnBounds).ToArray();Draw();
            check(firstBounds.SequenceEqual(manager.floating.Values.Select(w=>w.ColumnBounds)),"Repeated unchanged polls keep the unified shell and character hit areas stable.");
            // ReadFrame returns null while a client is minimized. Cycle through every
            // combination, including a new host, all hidden, and reversed restore order.
            void FlushPaint()
            {
                manager.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
            }
            FlushPaint();
            Draw();
            check(manager.floating.Values.All(w => !w.SurfaceRepaintPending),
                "Unchanged polling never requests another full surface repaint.");
            var restored = manager.floating.ToDictionary(p => p.Key, p => p.Value.ColumnBounds);
            foreach (int mask in new[] { 1, 3, 7, 5, 4, 0, 2, 6, 7, 3, 1, 0, 4, 5, 7, 6, 2, 0 })
            {
                hidden.Clear();
                for (int i = 0; i < bars.Length; i++) if ((mask & (1 << i)) != 0) hidden.Add(bars[i].Id);
                Draw();
                var visible = manager.floating.Values.Where(w => w.IsVisible).ToArray();
                check(visible.All(w => w.SurfaceRepaintPending), "A membership change queues paint for each exposed column.");
                FlushPaint();
                check(manager.floating.Values.All(w => !w.SurfaceRepaintPending), "Deferred repaints finish after placement.");
                check(manager.floating.All(p => p.Value.IsVisible == !hidden.Contains(p.Key)) &&
                    visible.Sum(w => w.VisibleOuterGroupCount) == (mask == 7 ? 0 : 2) &&
                    visible.Count(w => w.LayoutLock?.IsVisible == true) == (mask == 7 ? 0 : 1),
                    $"Minimize mask {mask} keeps exactly the visible characters and one set of shared buttons.");
                if (mask == 0) check(manager.floating.All(p => p.Value.ColumnBounds == restored[p.Key]) &&
                    manager.floating["shared1"].VisibleInlineGroupCount == 1,
                    "Restoring all three characters recovers every column and inline button on the first draw.");
            }
            host.ToggleLayoutLock(false);Draw();
            var beforeDrag=manager.floating.ToDictionary(p=>p.Key,p=>p.Value.ColumnBounds);
            var beforeDragBytes=File.ReadAllBytes(path);
            var dragStart=host.ColumnBounds.Location;
            check(host.BeginLayoutEdit(false,dragStart),"The shared container can begin a live move.");
            foreach(var delta in new[]{new System.Drawing.Point(24,16),new System.Drawing.Point(48,32),new System.Drawing.Point(12,8)})
            {
                host.UpdateLayoutEdit(new(dragStart.X+delta.X,dragStart.Y+delta.Y));
                check(manager.floating.All(p=>p.Value.ColumnBounds.Location==new System.Drawing.Point(beforeDrag[p.Key].X+delta.X,beforeDrag[p.Key].Y+delta.Y)),
                    "Every column moves in the same mouse update without a timer tick or extra draw: "+delta);
                check(File.ReadAllBytes(path).SequenceEqual(beforeDragBytes),"Live movement does not persist intermediate positions.");
            }
            host.EndLayoutEdit(true);
            check(manager.floating.All(p=>p.Value.ColumnBounds==beforeDrag[p.Key]),"Cancelling a drag restores every column immediately.");
            var member=manager.floating["shared1"];dragStart=member.ColumnBounds.Location;
            check(member.BeginLayoutEdit(false,dragStart),"A non-host character column can move its whole container.");
            member.UpdateLayoutEdit(new(dragStart.X+30,dragStart.Y+20));
            check(manager.floating.All(p=>p.Value.ColumnBounds.Location==new System.Drawing.Point(beforeDrag[p.Key].X+30,beforeDrag[p.Key].Y+20)),
                "Dragging a non-host column moves the host and all siblings immediately.");
            member.EndLayoutEdit(false);
            var movedBounds=manager.floating.ToDictionary(p=>p.Key,p=>p.Value.ColumnBounds);
            check(manager.savedLibrary.Containers![0].FreePosition==new OverlayDesktopPosition(beforeDrag["shared0"].X+30,beforeDrag["shared0"].Y+20)
                && manager.floating.All(p=>p.Value.ColumnBounds.Location==new System.Drawing.Point(beforeDrag[p.Key].X+30,beforeDrag[p.Key].Y+20)),
                "Releasing a non-host drag saves one container origin without a delayed jump.");
            Draw();
            check(manager.floating.All(p=>p.Value.ColumnBounds==movedBounds[p.Key]),"The next regular layout refresh preserves the completed drag.");
            var start=host.ColumnBounds.Location;
            check(host.BeginLayoutEdit(true,start),"The shared padlock enables the container's single resize handle.");
            host.UpdateLayoutEdit(new(start.X+30,start.Y+20));host.EndLayoutEdit(false);Draw();
            check(manager.savedLibrary.Containers![0].Scale>ColumnTestScale && manager.floating.Values.Where(w=>w!=host).All(w=>host.ColumnBounds.Contains(w.ColumnBounds)),
                "Resizing the shared frame saves one scale and keeps every character column inside it.");
            host.ToggleLayoutLock(true);Draw();
            Snapshot(".shared-normal.png");
            bool detachedDuringPlacement=false;
            var source=System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(host).Handle);
            nint ObservePlacement(nint hwnd,int message,nint w,nint l,ref bool handled)
            {
                if(message==0x46) // WM_WINDOWPOSCHANGING: ownership must survive even while the host changes size.
                    detachedDuringPlacement |= manager.floating.Values.Where(window=>window!=host).Any(window=>
                        ContainerTestGetWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle,4)!=hwnd);
                return 0;
            }
            source.AddHook(ObservePlacement);
            try { host.ToggleButtonEditing();Draw(); }
            finally { source.RemoveHook(ObservePlacement); }
            check(!detachedDuringPlacement,"Host resizing never detaches the character windows during a normal layout refresh.");
            check(manager.floating.Values.Where(w=>w!=host).All(w=>ContainerWindowAbove(w,host)),"Every character remains above the container after its frame changes size.");
            check(manager.containerSlots.Count==1 && manager.containerSlots.Keys.Single().Before is null
                && manager.containerSlots.Values.All(s=>host.ColumnBounds.Contains(s.Bounds) && s.Bounds.Left>=manager.floating["shared2"].ColumnBounds.Right-1),
                "Pencil mode has one add strip at the right edge of the character columns inside the shared frame.");
            var addStrip=manager.containerSlots.Values.Single();
            check(addStrip.Add.Margin==new W.Thickness(6,4,6,4) && addStrip.Add.Content is C.TextBlock { FontWeight: var weight }
                && weight==W.FontWeights.Normal,"The add strip has breathing room around a normal-weight label.");
            foreach(var editorOwner in new[]{host,manager.floating["shared1"]})
            {
                var editor=new W.Window { Width=240,Height=160,WindowStyle=W.WindowStyle.None,ShowInTaskbar=false,ShowActivated=false,
                    Topmost=true,Owner=editorOwner,Left=addStrip.Left-100,Top=addStrip.Top,Background=M.Brushes.DarkSlateGray };
                editorOwner.TrackButtonEditor(editor);editor.Show();
                try
                {
                    for(int poll=0;poll<3;poll++)
                    {
                        Draw();
                        check(ContainerWindowAbove(editor,addStrip) && manager.floating.Values.All(w=>ContainerWindowAbove(editor,w)),
                            "Shortcut editors from any character stay above the add strip and every character after each layout refresh.");
                    }
                }
                finally { editor.Close(); }
            }
            check(manager.floating.Values.All(w=>w.ContainerEditing) && manager.floating.Values.Count(w=>w.LayoutLock?.IsVisible==true)==1,"The single pencil edits all character columns and their outer groups together.");
            manager.TestColumnWidths(check,Draw);
            Snapshot(".shared-pencil.png");
            manager.selectedContainerId="shared";manager.savedDockButtons=buttons;manager.ShowContainerEditor();
            check(manager.DockContextGroups.SequenceEqual(manager.savedLibrary.Containers[0].DockGroups!) && manager.dockContainerId=="shared","Container settings and pencil editing use the same shared-button groups.");
            var renamed=manager.DockContextGroups[0] with { Name="Party actions" };manager.UpdateDock(renamed);
            check(manager.DraftLibrary().Containers![0].DockGroups![0].Name=="Party actions","Settings changes update the container group without copying it into a character bar.");
            manager.savedLibrary=manager.DraftLibrary();manager.savedBytes=SpellOverlayStore.Save(path,manager.savedLibrary,manager.savedBytes);manager.RestoreSavedDraft();
            var projected=SpellContainers.Editable(manager.savedLibrary,"shared1");
            var updated=manager.SaveSharedDockLayout(projected,new(GroupId:renamed.Id,GroupName:"Shared utilities",ExpectedGroupName:"Party actions"));
            check(SpellOverlayStore.Load(path).Library.Containers![0].DockGroups![0].Name=="Shared utilities" && updated.DockGroups!.Any(g=>g.Name=="Shared utilities"),"Pencil group renaming saves to the same container settings.");
            Draw();host=manager.floating["shared0"];host.ToggleButtonEditing();Draw();
            hidden.Add("shared0");Draw();
            var next=manager.floating["shared1"];
            check(!host.IsVisible && next.LayoutLock?.IsVisible==true && next.VisibleOuterGroupCount==2 && manager.floating["shared2"].IsVisible,"When the first persona hides, shared controls and buttons remain on the remaining character columns.");
            check(manager.columnOffsets.ContainsKey("shared0") && manager.columnSizes.ContainsKey("shared0"),
                "A temporarily hidden persona retains its saved placement context until it returns or leaves the active configuration.");
            hidden.Clear();Draw();host=manager.floating["shared0"];host.ToggleButtonEditing();Draw();
            var savedGroups=JsonSerializer.Serialize(manager.savedLibrary.Containers![0].DockGroups);
            manager.RemoveFloatingContainerBar(host);Draw();
            check(manager.floating["shared1"].IsVisible && manager.floating["shared2"].IsVisible && JsonSerializer.Serialize(manager.savedLibrary.Containers![0].DockGroups)==savedGroups,
                "Removing the first column preserves other live windows and the container's shared buttons.");
            check(manager.savedLibrary.Overlays.Length==3 && SpellContainers.Active(manager.savedLibrary).All(b=>b.DockGroups!.Any(g=>g.Id==renamed.Id)),
                "Remaining input projections include the shared group while removed spell sets stay saved.");
            check(!manager.columnOffsets.ContainsKey("shared0") && !manager.columnSizes.ContainsKey("shared0")
                && manager.columnOffsets.Count==2 && manager.columnSizes.Count==2,
                "Removing a column also removes its cached offset and size without retaining deleted placement entries.");
            var clients=SpellDockTests.Clients();var owner=clients.Single(c=>c.Character.Name=="Runa");
            var capture=fixture.Capture with { CharacterName=owner.Character.Name,CharacterClass=owner.Character.Class,ProcessId=owner.ProcessId,ProcessStartedUtcTicks=owner.StartedUtcTicks };
            var entry=SpellDockRules.Describe("invis",buttons,clients);
            var request=new SpellClickRequest("dock-tap",OverlayId:"shared1",ProcessId:owner.ProcessId,Started:owner.StartedUtcTicks,Class:owner.Character.Class,
                ZoneId:capture.Zone.Id,TargetId:capture.Target!.SpawnId,TargetName:capture.Target.Name,GroupId:renamed.Id,ButtonId:"invis",ButtonRevision:entry.Revision,Recipients:entry.Recipients);
            var projectedLibrary=manager.savedLibrary with { Overlays=SpellContainers.Active(manager.savedLibrary) };
            var taps=SpellDockRules.Resolve(projectedLibrary,buttons,request,clients,(_,_)=>capture);
            check(taps.Select(t=>t.ProcessId).SequenceEqual([101,202]),"After the host column changes, a shared button still resolves both original recipients using the current owner's validated context.");
        }
        finally { manager.StopOverlays();manager.Close(); }
        check(manager.columnOffsets.Count==0 && manager.columnSizes.Count==0,
            "Stopping the container clears all placement caches before the manager can show overlays again.");
    }
    private static bool ContainerWindowAbove(W.Window upper,W.Window lower)
    {
        var wanted=new System.Windows.Interop.WindowInteropHelper(upper).Handle;
        var handle=new System.Windows.Interop.WindowInteropHelper(lower).Handle;
        for(int i=0;i<1024 && handle!=0;i++) { handle=ContainerTestGetWindow(handle,3);if(handle==wanted) return true; }
        return false;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindow")]
    private static extern nint ContainerTestGetWindow(nint window,uint command);
}
internal sealed partial class SpellOverlayWindow
{
    internal int VisibleOuterGroupCount=>dockPanels.Count;
    internal int VisibleInlineGroupCount=>dockSides[SpellDockSide.Inline].Children.Count;
}
