using W=System.Windows;
using C=System.Windows.Controls;
using M=System.Windows.Media;
using System.Text.Json;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestColumnWidths(Action<bool,string> check,Action draw)
    {
        void Preview(SpellOverlayWindow window,double screenX)
        { MoveFloatingColumnWidth(window,screenX);CheckColumnTestBounds(check); }
        var host=floating["shared0"];var middle=floating["shared1"];
        check(floating.Values.All(w=>w.ColumnWidthGrip.IsVisible && w.ColumnLeftBorder.IsVisible),"Pencil mode enables both border resize targets on every character column.");
        foreach(var window in floating.Values) window.TestColumnBorderControls(check);
        double expectedGap=SpellOverlayWindow.ColumnGap*middle.ColumnWidthPixelsPerDip;
        check(Math.Abs(middle.ColumnBounds.Left-host.CharacterFrameBounds.Right-expectedGap)<=2
            && Math.Abs(floating["shared2"].ColumnBounds.Left-middle.ColumnBounds.Right-expectedGap)<=2,
            "The configured gap separates the framed character columns at their displayed scale.");
        check(containerSlots.Values.All(s=>s.Bounds.Width<50 && s.Add.Content is C.TextBlock { Text:"+ Add Column",LayoutTransform:M.RotateTransform { Angle:-90 } }),
            "Insertion controls are thin vertical strips with sideways Add Column text.");
        byte[] before=File.ReadAllBytes(path);var original=savedLibrary;double scale=original.Containers![0].Scale;
        check(BeginFloatingColumnWidth(host,100),"The first column can begin an independent width gesture.");
        var factor=columnWidthEdit!.Factor;
        check(host.ColumnWidthGrip.CaptureMouse(),"The width handle can capture its drag without game input.");
        Preview(host,100+90*factor);
        check(host.ColumnWidthGrip.IsMouseCaptured && columnWidthEdit?.Preview==390 && File.ReadAllBytes(path).SequenceEqual(before),
            "Live width preview preserves pointer capture and does not write settings mid-drag.");
        host.ColumnWidthGrip.ReleaseMouseCapture();EndFloatingColumnWidth(host,true);draw();
        check(savedLibrary.Overlays.Select(b=>b.Width).SequenceEqual([300,300,300]) && File.ReadAllBytes(path).SequenceEqual(before),
            "Cancelling a width drag restores the saved layout without writing.");
        check(BeginFloatingColumnWidth(middle,200),"A later character column has its own width gesture.");
        factor=columnWidthEdit!.Factor;Preview(middle,200+80*factor);draw();
        check(columnWidthEdit?.Preview==380,"A reader poll preserves the active width preview.");
        EndFloatingColumnWidth(middle,false);draw();
        var loaded=SpellOverlayStore.Load(path).Library;
        check(loaded.Overlays.Select(b=>b.Width).SequenceEqual([300,380,300]) && loaded.Containers![0].Scale==scale,
            "Releasing saves only the selected column's width and keeps the other widths and shared scale.");
        check(JsonSerializer.Serialize(loaded with { Overlays=loaded.Overlays.Select(b=>b with { Width=300 }).ToArray() },SpellOverlayStore.Json)
            ==JsonSerializer.Serialize(original,SpellOverlayStore.Json),"A width save preserves spells, actions, container placement, and every unrelated setting.");
        before=File.ReadAllBytes(path);BeginFloatingColumnWidth(middle,0);Preview(middle,100000);
        check(columnWidthEdit!.Preview==700,"Dragging wider respects the saved width maximum.");
        Preview(middle,-100000);check(columnWidthEdit!.Preview==260,"Dragging narrower respects the saved width minimum.");
        EndFloatingColumnWidth(middle,true);draw();
        BeginFloatingColumnWidth(middle,0);Preview(middle,30*columnWidthEdit!.Factor);
        var external=SpellOverlayStore.Load(path).Library;
        external=external with { Containers=external.Containers!.Select(c=>c with { Name="Edited elsewhere" }).ToArray() };
        SpellOverlayStore.Save(path,external,before);var externalBytes=File.ReadAllBytes(path);EndFloatingColumnWidth(middle,false);draw();
        check(File.ReadAllBytes(path).SequenceEqual(externalBytes) && savedLibrary.Overlays.Single(b=>b.Id=="shared1").Width==380,
            "A concurrent file edit rejects a stale width save and preserves the last saved width.");
        File.WriteAllBytes(path,before);
        BeginFloatingColumnWidth(middle,0);Preview(middle,20*columnWidthEdit!.Factor);
        host.ToggleButtonEditing();draw();EndFloatingColumnWidth(middle,false);
        check(columnWidthEdit is null && File.ReadAllBytes(path).SequenceEqual(before) && !middle.ColumnWidthGrip.IsVisible,
            "Leaving pencil mode cancels an unfinished width change and hides its handles.");
        host.ToggleButtonEditing();draw();
        BeginFloatingColumnWidth(host,0);Preview(host,30*columnWidthEdit!.Factor);EndFloatingColumnWidth(host,false);draw();
        check(SpellOverlayStore.Load(path).Library.Overlays.Select(b=>b.Width).SequenceEqual([330,380,300]),
            "The first and later columns retain different independent widths across save/reload.");
        before=File.ReadAllBytes(path);var bounds=floating.ToDictionary(p=>p.Key,p=>p.Value.ColumnBounds);
        check(BeginFloatingColumnWidth(middle,400,left:true),"The left border begins a resize with the opposite edge anchored.");
        factor=columnWidthEdit!.Factor;Preview(middle,400-40*factor);draw();
        check(columnWidthEdit!.Preview==420 && Math.Abs(middle.ColumnWidthPixelsPerDip-factor)<=.01
            && Math.Abs(middle.ColumnBounds.Right-bounds["shared1"].Right)<=2
            && Math.Abs(floating["shared2"].ColumnBounds.Left-bounds["shared2"].Left)<=2 && middle.ColumnBounds.Left<bounds["shared1"].Left,
            "Dragging the left border outward widens only that column toward the left, keeping its right edge and later columns in place. "
            + JsonSerializer.Serialize(new { factor, preview=columnWidthEdit?.Preview, before=bounds, after=floating.ToDictionary(p=>p.Key,p=>p.Value.ColumnBounds), hostWidth=host.ActualWidth, hostBounds=host.ColumnBounds }));
        EndFloatingColumnWidth(middle,true);draw();
        check(File.ReadAllBytes(path).SequenceEqual(before) && floating.All(p=>p.Value.ColumnBounds==bounds[p.Key]),
            "Cancelling a left-border resize restores widths and the container origin without saving.");
        BeginFloatingColumnWidth(middle,400,left:true);factor=columnWidthEdit!.Factor;Preview(middle,400-40*factor);
        var preview=floating.ToDictionary(p=>p.Key,p=>p.Value.ColumnBounds);EndFloatingColumnWidth(middle,false);draw();
        check(SpellOverlayStore.Load(path).Library.Overlays.Select(b=>b.Width).SequenceEqual([330,420,300])
            && floating.All(p=>p.Value.ColumnBounds==preview[p.Key]),"Saving a left-border resize preserves the preview origin and independent widths without a jump.");
    }
}

internal sealed partial class SpellOverlayWindow
{
    internal System.Drawing.Rectangle CharacterFrameBounds
    {
        get { var p=columnSurface.PointToScreen(new(0,0));var q=columnSurface.PointToScreen(new(columnSurface.ActualWidth,columnSurface.ActualHeight));
            return new((int)Math.Round(p.X),(int)Math.Round(p.Y),(int)Math.Round(q.X-p.X),(int)Math.Round(q.Y-p.Y)); }
    }
    internal void TestColumnBorderControls(Action<bool,string> check)
    {
        check(columnFrame.BorderThickness==new W.Thickness(1) && columnFrame.Padding==new W.Thickness(6)
            && !containerBarTools.Children.Contains(ColumnWidthGrip) && !containerBarTools.Children.Contains(ColumnLeftBorder),
            "Each column has a padded frame, and the old resize toolbar control is absent.");
        foreach(var edge in new[]{ColumnLeftBorder,ColumnWidthGrip})
        {
            var p=edge.TranslatePoint(new(edge.ActualWidth/2,edge.ActualHeight/2),columnSurface);
            var hit=columnSurface.InputHitTest(p) as W.DependencyObject;
            while(hit is not null && !ReferenceEquals(hit,edge)) hit=M.VisualTreeHelper.GetParent(hit);
            check(ReferenceEquals(hit,edge),"The visible column border is a working resize hit target.");
        }
    }
}
