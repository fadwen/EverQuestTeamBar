using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using B = System.Windows.Media.Imaging;
using System.Text.Json;
namespace TeamBar;

internal static class SpellColumnTests
{
    internal static void Run(string? executable, string output)
    {
        var checks = new List<string>();
        void Check(bool ok, string reason) { if (!ok) throw new InvalidOperationException(reason); checks.Add(reason);File.AppendAllText(output+".progress",reason+Environment.NewLine); }
        void Reject(Action action, string reason)
        { bool failed = false; try { action(); } catch (InvalidDataException) { failed = true; } Check(failed, reason); }
        // Native layout fixtures can run in CI without redistributing game files.
        // Local candidate validation still exercises the real executable evidence.
        if (executable is not null)
        {
        var target = TargetLayoutResolver.FileLayout(executable); var health = TargetHealthReader.Resolve(target);
        Check(health.Current != health.Maximum && health.Evidence.Length == 3, "HP current and maximum agree across independent gauge and label code, with a verified percentage multiplier.");
        var changed = (byte[])target.Image.Image.Clone();
        int Raw(uint rva) { var section = target.Image.Sections.Single(s => rva >= s.Rva && rva - s.Rva < s.RawSize); return section.Raw + (int)(rva - section.Rva); }
        changed[Raw(health.Evidence[0].Rva)] ^= 1;
        Reject(() => TargetHealthReader.Resolve(target with { Image = target.Image with { Image = changed } }), "Missing health evidence is unavailable without weakening other target readers.");
        changed = (byte[])target.Image.Image.Clone();
        BitConverter.GetBytes(health.Current + 8).CopyTo(changed, Raw(health.Evidence[0].Rva) + 34);
        Reject(() => TargetHealthReader.Resolve(target with { Image = target.Image with { Image = changed } }), "Disagreeing current-HP fields fail closed.");
        BitConverter.GetBytes(health.Current + 8).CopyTo(changed, Raw(health.Evidence[1].Rva) + 53);
        var relocated = TargetHealthReader.Resolve(target with { Image = target.Image with { Image = changed, Hash = "unknown-build-fixture" } });
        Check(relocated.Current == health.Current + 8, "Consistently relocated HP fields resolve for a new build without a fixed-folder or hash grant.");
        }
        TestHealthReads(Check, Reject);
        CharacterResourceStateTests.Run(Check);
        Check(SpellColumnLayout.ClassBadge("Berserker") == "BER" && SpellColumnLayout.ClassBadge("Shadowknight") == "SHD", "Compact headers use the correct class short names.");
        using var access = GameDataAccess.FixtureScope(true);
        var app = new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
        try { SpellOverlayWindow.TestIconOnlySpellButtons(Check); SpellOverlayWindow.TestCharacterResourceNameplates(Check); SpellOverlayWindow.TestCharacterFocusBadge(Check); SpellOverlayWindow.TestCharacterFocusNativeHitTesting(Check); SpellOverlayManagerWindow.TestCharacterFocus(Check); SpellOverlayManagerWindow.TestCharacterColumns(Check, output); SpellOverlayWindow.TestInlineColumns(Check); SpellOverlayManagerWindow.TestContainers(Check,output); SpellOverlayManagerWindow.TestContainerReordering(Check,output); SpellOverlayManagerWindow.TestUnifiedContainers(Check,output); }
        finally { app.Shutdown(); }
        CollectorFormat.WriteNew(output, new { passed = true, checks, executableEvidenceChecked = executable is not null, gameInputSent = false, processMemoryRead = false, processMemoryWritten = false });
    }
    private static void TestHealthReads(Action<bool, string> check, Action<Action, string> reject)
    {
        var fixture = new SurfaceDecoderTests.Fixture();
        const ulong image = SurfaceDecoderTests.Fixture.Image, spawn = SurfaceDecoderTests.Fixture.Target;
        var layout = new TargetHealthReader.Layout(0x500, 0x598, [new("fixture-code", 0x100, [0x90])]);
        long current = 400, maximum = 1000; bool changedCode = false, changeDuringRead = false;
        int currentReads = 0;
        byte[] Read(ulong address, int count)
        {
            if (address == image + 0x100) return [changedCode ? (byte)0xcc : (byte)0x90];
            if (address == spawn + layout.Current) return BitConverter.GetBytes(current + (changeDuringRead ? currentReads++ : 0));
            if (address == spawn + layout.Maximum) return BitConverter.GetBytes(maximum);
            return fixture.Read(address, count);
        }
        var state = TargetDecoder.Decode(Read, image);
        double? Capture() => TargetHealthReader.Read(Read, image, TargetMemoryLayout.Legacy, state, layout);
        check(Capture() == 40, "Verified current and maximum HP produce the actual percentage.");
        current = 0; check(Capture() == 0, "Zero HP remains zero rather than being treated as unavailable.");
        current = 1000; check(Capture() == 100, "A full-health target displays 100 percent.");
        maximum = 0; reject(() => Capture(), "A zero maximum cannot produce a fabricated HP reading.");
        maximum = 999; reject(() => Capture(), "Current HP above maximum is rejected.");
        maximum = 1000; current = -1; reject(() => Capture(), "An unavailable negative HP value is rejected.");
        current = 400; changeDuringRead = true; reject(() => Capture(), "HP changing during the read is retried on the next poll.");
        changeDuringRead = false; changedCode = true; reject(() => Capture(), "Changed loaded instructions cannot supply HP.");
        changedCode = false; fixture.I32(spawn + TargetMemoryLayout.Legacy.SpawnId, 42);
        reject(() => Capture(), "HP from a different target cannot be attributed to the earlier selection.");
        check(TargetHealthReader.Read((_,_) => throw new Exception("Unexpected read"), image, TargetMemoryLayout.Legacy,
            state with { Target = null }, layout) is null, "No selected target leaves HP blank without memory reads.");
    }
}

public partial class SpellOverlayManagerWindow
{
    // Fit native HWNDs as well as logical placement into a hosted runner's small
    // desktop. Oversized native windows can be capped before the Viewbox renders.
    private static readonly System.Drawing.Rectangle ColumnTestDesktop = new(0, 0, 1024, 768);
    private const double ColumnTestScale = .5;
    private static SpellOverlayManagerWindow ColumnTestManager(string path) => new(path, true)
    { ReadDesktopAreas = () => [ColumnTestDesktop] };
    private SpellOverlayWindow CreateColumnTestOverlay(FloatingTheme theme)
    {
        var window = CreateFloatingOverlay(theme);
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        var dpi = M.VisualTreeHelper.GetDpi(window);
        window.MaxWidth = ColumnTestDesktop.Width / dpi.DpiScaleX;
        window.MaxHeight = ColumnTestDesktop.Height / dpi.DpiScaleY;
        return window;
    }
    private void CheckColumnTestBounds(Action<bool, string> check)
    {
        check(floating.Values.Where(w => w.IsVisible).All(w => w.ColumnBounds == w.ColumnNativeBounds
            && ColumnTestDesktop.Contains(w.ColumnBounds)),
            "Visible column HWNDs match their logical bounds and fit the 1024 by 768 fixture desktop.");
    }

    internal static void TestCharacterColumns(Action<bool, string> check, string output)
    {
        var store = output + ".library.json";
        var initial = SpellOverlayTests.Fixture();
        var bars = new[] { ("Alder", "Berserker"), ("Runa", "Shadowknight"), ("Fellwort", "Shaman") }.Select((c,i) =>
            initial.Definition with { Id = "column" + i, Name = "Column " + i, Character = c.Item1, PersonaClass = c.Item2,
                ColumnGroup = "Team", ColumnOrder = i, Width = 300, Scale = ColumnTestScale, FollowCharacterWindow = false, FreePosition = new(100,100),
                Spells = initial.Definition.Spells.Select((s,n) => s with {
                    View = n < 3 ? OverlayButtonView.Compact : OverlayButtonView.SpellList,
                    Alias = n == 1 ? "Short alias" : s.Alias, ShowCompactName = n != 2 || i != 1
                }).ToArray() }).ToArray();
        SpellOverlayStore.Save(store, new(3, bars), null);
        var loaded = SpellOverlayStore.Load(store).Library;
        check(loaded.Overlays.Select(d=>d.ColumnOrder).SequenceEqual([0,1,2]) && loaded.Overlays[0].Spells[0].View == OverlayButtonView.Compact,
            "Column grouping, order and mixed button views survive save/reload.");
        var manager = ColumnTestManager(store);
        try
        {
            var frame = new GameFrame("fixture", "Fixture", ColumnTestDesktop);
            var frames = bars.ToDictionary(d=>d.Id, _=>(GameFrame?)frame);
            foreach (var bar in bars)
            {
                var window = manager.CreateColumnTestOverlay(FloatingThemes.ForAppTheme(AppearanceTheme.Dark));
                manager.floating.Add(bar.Id,window);
                var capture = initial.Capture with { CharacterName = bar.Character, CharacterClass = bar.PersonaClass!, TargetHealthPercent = 100 - bar.ColumnOrder * 20,
                    Buffs = initial.Capture.Buffs! with { CharacterName = bar.Character, CharacterClass = bar.PersonaClass! } };
                var state = SpellOverlayRules.Evaluate(bar,capture);
                check(state.TargetHealthPercent == capture.TargetHealthPercent, "Each column keeps its own target HP reading.");
                window.Render(bar,state);
                window.TestColumnRows(check);
            }
            manager.PlaceCharacterColumns(bars,frames);
            manager.CheckColumnTestBounds(check);
            var first = manager.floating[bars[0].Id].ColumnBounds; var second = manager.floating[bars[1].Id].ColumnBounds;
            check(first.Right == second.Left && first.Top == second.Top, "Visible character columns form one contiguous horizontal layout.");
            var before = manager.floating.Values.Select(w=>w.ColumnBounds).ToArray();
            manager.PlaceCharacterColumns(bars,frames);
            check(before.SequenceEqual(manager.floating.Values.Select(w=>w.ColumnBounds)), "Unchanged polls preserve column bounds without placement jitter.");
            manager.floating[bars[1].Id].ToggleLayoutLock(false);
            bars = manager.savedLibrary.Overlays;
            check(bars.All(b => !b.Locked), "Unlocking one column unlocks the whole group.");
            var movedWindow = manager.floating[bars[1].Id];
            var start = movedWindow.ColumnBounds.Location;
            check(movedWindow.BeginLayoutEdit(false, start), "A joined column can start a shared move.");
            movedWindow.UpdateLayoutEdit(new(start.X + 50, start.Y + 35)); movedWindow.EndLayoutEdit(false);
            bars = manager.savedLibrary.Overlays; manager.PlaceCharacterColumns(bars, frames);
            check(manager.floating[bars[0].Id].ColumnBounds.X == first.X + 50
                && manager.floating[bars[1].Id].ColumnBounds.X == second.X + 50
                && bars.All(b => b.FreePosition == bars[0].FreePosition), "Dragging a later column moves and saves the whole group without changing spacing.");
            var resized = manager.floating[bars[0].Id]; start = resized.ColumnBounds.Location;
            resized.BeginLayoutEdit(true, start); resized.UpdateLayoutEdit(new(start.X + 30, start.Y + 30)); resized.EndLayoutEdit(false);
            bars = manager.savedLibrary.Overlays; manager.PlaceCharacterColumns(bars, frames);
            check(bars[0].Scale > ColumnTestScale && bars.All(b => b.Scale == bars[0].Scale), "Resizing one column saves the same scale for every member.");
            manager.CheckColumnTestBounds(check);
            var smallDesktop = new System.Drawing.Rectangle(0, 0, 800, 600);
            manager.ReadDesktopAreas = () => [smallDesktop];
            manager.PlaceCharacterColumns(bars, frames);
            check(manager.floating.Values.All(w => w.ReadDesktopAreas().Single() == smallDesktop
                && smallDesktop.Contains(w.ColumnBounds)), "The manager and existing columns share an 800 by 600 desktop and keep the complete group inside it.");
            foreach (int direction in new[] { 1, -1 })
            {
                var bounds = manager.floating.Values.Select(w => w.ColumnBounds).ToArray();
                int groupWidth = bounds.Sum(b => b.Width);
                var moving = manager.floating[bars[1].Id]; start = moving.ColumnBounds.Location;
                check(moving.BeginLayoutEdit(false, start), "A later column can start a constrained desktop move.");
                moving.UpdateLayoutEdit(new(start.X + direction * 5000, start.Y)); moving.EndLayoutEdit(false);
                bars = manager.savedLibrary.Overlays; manager.PlaceCharacterColumns(bars, frames);
                int expectedX = direction > 0 ? smallDesktop.Right - groupWidth : smallDesktop.Left;
                var actual = bars.Select(b => manager.floating[b.Id].ColumnBounds).ToArray();
                var savedPosition = SpellOverlayStore.Load(store).Library.Overlays[0].FreePosition!;
                var savedOrigin = WindowLayouts.Clamp(new(savedPosition.X, savedPosition.Y),
                    new(groupWidth, actual.Max(b => b.Height)), [smallDesktop]);
                CollectorFormat.WriteNew(output + ".small-desktop-" + direction + ".json", new
                { desktop = smallDesktop, direction, groupWidth, expectedX, before = bounds, actual, savedPosition, savedOrigin });
                check(actual[0].X == expectedX && actual.All(smallDesktop.Contains)
                    && actual.Skip(1).Select((b, i) => b.Left == actual[i].Right && b.Top == actual[0].Top).All(v => v)
                    && savedOrigin == actual[0].Location && bars.All(b => b.FreePosition == savedPosition),
                    "Dragging past a small desktop edge clamps the group without gaps and preserves its shared saved placement: " + direction);
                manager.CheckColumnTestBounds(check);
            }
            manager.ReadDesktopAreas = () => [ColumnTestDesktop]; manager.PlaceCharacterColumns(bars, frames);
            manager.floating[bars[0].Id].ToggleLayoutLock(true); bars = manager.savedLibrary.Overlays;
            check(SpellOverlayStore.Load(store).Library.Overlays.All(b => b.Locked), "Group lock state survives a library reload.");
            int width = manager.floating.Values.Sum(w => (int)Math.Ceiling(w.ActualWidth));
            int height = manager.floating.Values.Max(w => (int)Math.Ceiling(w.ActualHeight));
            var drawing = new M.DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                int x=0;
                foreach(var w in manager.floating.Values)
                {
                    w.UpdateLayout(); var image = new B.RenderTargetBitmap((int)Math.Ceiling(w.ActualWidth),(int)Math.Ceiling(w.ActualHeight),96,96,M.PixelFormats.Pbgra32);
                    image.Render(w); dc.DrawImage(image,new W.Rect(x,0,image.PixelWidth,image.PixelHeight)); x+=image.PixelWidth;
                }
            }
            var bitmap = new B.RenderTargetBitmap(width,height,96,96,M.PixelFormats.Pbgra32);bitmap.Render(drawing);
            var png = new B.PngBitmapEncoder();png.Frames.Add(B.BitmapFrame.Create(bitmap));using(var file=File.Create(output+".png"))png.Save(file);
            frames[bars[1].Id]=null;manager.PlaceCharacterColumns(bars,frames);
            check(!manager.floating[bars[1].Id].IsVisible && manager.floating[bars[0].Id].ColumnBounds.Right == manager.floating[bars[2].Id].ColumnBounds.Left,
                "An unavailable character/persona hides and remaining columns close the gap.");
            var hidden = SpellOverlayRules.Evaluate(bars[0],initial.Capture with { CharacterName=bars[0].Character,CharacterClass="Shaman",TargetHealthPercent=100 });
            check(hidden.TargetHealthPercent is null && hidden.Rows.Length==0,"A different persona cannot supply HP or spell rows to the configured column.");
            manager.selected=manager.definitions[0];manager.LoadEditor();
            int savedWidth=manager.selected!.Width;
            manager.columnResourcesInput.IsChecked=false;manager.columnTargetNameplateInput.IsChecked=false;
            manager.LoadEditor();
            check(manager.selected is { ShowNameplateResources:false, ShowTargetNameplate:false }
                && manager.columnResourcesInput.IsChecked==false && manager.columnTargetNameplateInput.IsChecked==false
                && manager.definitions[1] is { ShowNameplateResources:true, ShowTargetNameplate:true },
                "Visibility controls reload independently for each bar without changing adjacent bars.");
            manager.columnGroupInput.Text="Raid";manager.columnOrderInput.Text="3";manager.SaveColumnSettings();
            check(manager.selected is { ColumnGroup:"Raid",ColumnOrder:2,ShowTargetNameplate:false },"Column controls save group, position and target nameplate visibility together.");
            check(manager.selected!.Width==savedWidth,"Changing both appearance options preserves the saved column width.");
        }
        finally { manager.StopOverlays(); manager.Close(); }
    }
}

internal sealed partial class SpellOverlayWindow
{
    internal System.Drawing.Rectangle ColumnNativeBounds
    {
        get
        {
            if (!GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle, out var bounds))
                throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
            return new(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        }
    }
    internal static void TestInlineColumns(Action<bool,string> check)
    {
        var (original,capture) = SpellOverlayTests.Fixture();
        var buttons = SpellDockTests.Buttons().Select((b,i) => b with { Value = b.Value with { View = i == 3 ? OverlayButtonView.SpellList : OverlayButtonView.Compact } }).ToArray();
        var definition = original with { DockGroups = [new("inline", "Actions", SpellDockSide.Inline, buttons.Select(b=>b.Value.Id).ToArray())] };
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            window.SetDockButtons(buttons,SpellDockTests.Clients());
            window.Render(definition,SpellOverlayRules.Evaluate(definition,capture));
            var grid = (C.Grid)window.dockSides[SpellDockSide.Inline].Children[0];
            var rows = grid.Children.OfType<C.Border>().ToArray();
            check(rows.Length == 4 && rows.Take(3).Select(C.Grid.GetColumn).SequenceEqual([0,1,2])
                && C.Grid.GetRow(rows[3]) == 1 && C.Grid.GetColumnSpan(rows[3]) == 3,
                "Saved action buttons support three compact cells followed by one full spell-list row.");
            check(window.dockRows.Select(r=>r.Button.Id).SequenceEqual(buttons.Select(b=>b.Value.Id))
                && window.dockRows.All(r=>r.Group=="inline" && r.Button.Available), "Inline buttons retain original saved IDs, recipient routing and availability.");
            window.Render(definition with { Width = 500 },SpellOverlayRules.Evaluate(definition,capture));
            check(((C.Grid)window.dockSides[SpellDockSide.Inline].Children[0]).Width == 472,"Changing the character column width also resizes inline buttons.");
            buttons[0] = buttons[0] with { Value = buttons[0].Value with { ShowFor = [new(PersonaId:"shaman")] } };
            window.SetDockButtons(buttons,SpellDockTests.Clients().Select(c=>c.Character.Name=="Fellwort" ? c with { Character = new("Fellwort",16,130) } : c).ToArray());
            window.Render(definition,SpellOverlayRules.Evaluate(definition,capture));
            check(window.dockRows.All(r=>r.Button.Id!="invis"),"An inline button hides when its configured character switches away from the selected persona.");
        }
        finally { window.Close(); }
        TestPencilColumnNavigation(check);
    }

    private static void TestPencilColumnNavigation(Action<bool, string> check)
    {
        var (original, capture) = SpellOverlayTests.Fixture();
        var theme = FloatingThemes.Presets[1];
        var buttons = SpellDockTests.Buttons().Select((b, i) => b with { Value = b.Value with
        {
            Icon = "star", View = i < 2 ? OverlayButtonView.IconOnly : OverlayButtonView.SpellList
        } }).ToArray();
        var left = new SpellOverlayWindow(theme);
        var right = new SpellOverlayWindow(theme);
        try
        {
            void SetUp(SpellOverlayWindow window, int x, string[] ids)
            {
                var bar = original with
                {
                    X = 0, Y = 0, FollowCharacterWindow = true, Width = 300, Locked = false,
                    DockGroups = [new("inline", "Actions", SpellDockSide.Inline, ids)],
                    ActionOrder = ids.Select(id => ActionDocks.ButtonKey("inline", id)).ToArray()
                };
                window.EditingGroup = _ => [left, right];
                window.OpenButtonEditor = (owner, anchor, side, group, id, column, add, row) =>
                    owner.ShowButtonEditor(OverlayButtonEditor.CreateEditor(theme,
                        buttons.Single(b => b.Value.Id == id).Value, false, 1, _ => { }), anchor, side);
                window.SetDockButtons(buttons, SpellDockTests.Clients());
                window.Render(bar, SpellOverlayRules.Evaluate(bar, capture));
                window.Place(bar, new GameFrame("pencil", "Fixture", new(x, 0, 1200, 1200)));
                window.ToggleButtonEditing();
                window.UpdateLayout();
            }
            SetUp(left, 0, ["invis", "assist", "heal"]);
            SetUp(right, 650, ["assist", "cure"]);
            var face = (C.Button)left.dockRows[0].Border.Child;
            face.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, face));
            var origin = left.PencilBounds;
            void Arrow(SpellOverlayWindow window, System.Windows.Input.Key key) =>
                PencilArrow(((OverlayButtonEditor)window.buttonEditor!).EditorDragHandle, key);
            Arrow(left, System.Windows.Input.Key.Right);
            check(left.editorSource == ("inline", "assist") && left.sourceOutline?.Parent == left.dockRows[1].Border.Parent &&
                left.sourceOutline?.Parent is C.Grid { Parent: C.WrapPanel wrap } && wrap.Children.Count == 2,
                "Right moves the gold pencil within an icon row without inserting another tile.");
            Arrow(left, System.Windows.Input.Key.Down);
            check(left.editorSource == ("inline", "heal") && left.sourceOutline != null && C.Grid.GetColumnSpan(left.sourceOutline) == 3,
                "Down moves the pencil to a full-width hotkey and highlights the entire placement.");
            Arrow(left, System.Windows.Input.Key.Right);
            check(left.buttonEditor == null && left.sourceOutline == null && right.editorSource == ("inline", "cure"),
                "Right moves the pencil to the adjacent character window and closes the old popup.");
            check(right.PencilBounds == origin, "Crossing to a separate character window keeps the settings frame in place.");
            face = (C.Button)left.dockRows[0].Border.Child;
            face.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, face));
            check(left.PencilBounds == origin && left.editorSource == ("inline", "invis") &&
                left.sourceOutline != null && right.buttonEditor == null && right.sourceOutline == null && right.sourceConnector == null,
                "Clicking into the other column transfers the selection and clears the previous outline and line.");
        }
        finally { left.Close(); right.Close(); }
    }
    internal void TestColumnRows(Action<bool,string> check)
    {
        var grid=(C.Grid)body.Children[0];var controls=grid.Children.OfType<C.Border>().ToArray();
        check(controls.Take(3).Select(C.Grid.GetColumn).SequenceEqual([0,1,2]) && controls.Take(3).All(c=>C.Grid.GetRow(c)==0&&C.Grid.GetColumnSpan(c)==1),
            "Three compact spell buttons share one row.");
        check(C.Grid.GetRow(controls[3])==1&&C.Grid.GetColumnSpan(controls[3])==3,"A spell-list button occupies the next full row.");
        C.StackPanel Labels(C.Border cell) => ((C.Grid)cell.Child).Children.OfType<C.StackPanel>().Single();
        check(controls.Take(3).Select((cell, i) =>
        {
            var labels = Labels(cell);
            var rule = currentDefinition!.Spells[i];
            return C.Grid.GetColumn(labels) == 1 && C.Grid.GetColumnSpan(labels) == 1
                && labels.Children[0] is C.TextBlock status && status.Visibility == W.Visibility.Visible
                && labels.Children[1] is C.TextBlock { TextTrimming: W.TextTrimming.CharacterEllipsis, TextWrapping: W.TextWrapping.NoWrap } name
                && name.Text == rule.DisplayName
                && name.Visibility == (rule.ShowCompactName ? W.Visibility.Visible : W.Visibility.Collapsed)
                && labels.Children.OfType<C.TextBlock>().Skip(2).All(t => t.Visibility == W.Visibility.Collapsed);
        }).All(matches => matches) && Labels(controls[3]).Visibility == W.Visibility.Visible,
            "Compact status and optional name or alias share the column beside the icon.");
        check(rows.Where(p=>!p.Key.Item3 && currentDefinition!.Spells[p.Key.Item1-1].View==OverlayButtonView.Compact).All(p=>
        {
            var rule=currentDefinition!.Spells[p.Key.Item1-1];var tooltip=p.Value.Border.ToolTip?.ToString() ?? "";
            return tooltip==rule.DisplayName+(rule.ClickKey is { } key?"  ["+key.Replace("+"," + ")+"]":"");
        }),"Compact spell tooltips contain only the spell name and bracketed shortcut.");
        check(heading.Text==currentDefinition!.Character && !heading.Text.Contains('<') && classBadgeText.Text==SpellColumnLayout.ClassBadge(currentState!.CharacterClass ?? currentDefinition.PersonaClass)
            && classBadge.Child==classBadgeText && nameplate.Child is C.Grid && targetHealthText.Text.Contains("HP"),
            "A distinct character nameplate contains a separate class badge above the target nameplate.");
    }
}
