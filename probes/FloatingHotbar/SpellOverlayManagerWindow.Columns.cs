using W = System.Windows;
using C = System.Windows.Controls;
using D = System.Drawing;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<D.Rectangle[]> ReadDesktopAreas = () => System.Windows.Forms.Screen.AllScreens.Select(s => s.WorkingArea).ToArray();
    private readonly C.TextBox columnGroupInput = new() { MaxLength = 60, MinWidth = 130 };
    private readonly C.TextBox columnOrderInput = new() { Width = 65, MaxLength = 3 };
    private readonly C.TextBox columnWidthInput = new() { Width = 65, MaxLength = 3 };
    private readonly C.CheckBox columnHealthInput = new() { Content = "Show target HP bar", Margin = new(0, 10, 0, 0) };
    private readonly C.ComboBox spellViewChoice = new() { ItemsSource = new[] { "Compact · three per row", "Spell list · full row", "Icon only · color shows status" }, MinHeight = 32, Margin = new(0, 6, 0, 0) };
    private readonly Dictionary<string, D.Point> columnOffsets = [];
    private readonly Dictionary<string, D.Size> columnSizes = [];
    private sealed record ColumnGroupLayout(SpellOverlayDefinition[] Members, SpellOverlayDefinition[] Visible,
        SpellOverlayDefinition[] Hidden, SpellBarContainer? Container);
    private ColumnGroupLayout[] ResolveColumnGroups(SpellOverlayDefinition[] configured, Dictionary<string, GameFrame?> frames) =>
        configured.GroupBy(SpellColumnLayout.Key).Select(group =>
        {
            var members = group.OrderBy(d => d.ColumnOrder).ThenBy(d => d.Id, StringComparer.Ordinal).ToArray();
            return new ColumnGroupLayout(members, members.Where(d => frames[d.Id] is not null).ToArray(),
                members.Where(d => frames[d.Id] is null).ToArray(), containers.FirstOrDefault(c => c.Id == members[0].ColumnGroup));
        }).ToArray();
    private void PruneColumnPlacements(SpellOverlayDefinition[] active)
    {
        var retained = active.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in columnOffsets.Keys.Where(id => !retained.Contains(id)).ToArray()) columnOffsets.Remove(id);
        foreach (var id in columnSizes.Keys.Where(id => !retained.Contains(id)).ToArray()) columnSizes.Remove(id);
    }
    private void InitializeColumnSettings()
    {
        var host = (C.StackPanel)BarSettingsPanel.Child;
        host.Children.Add(new C.TextBlock { Text = "BAR APPEARANCE", Margin = new(0, 14, 0, 5), FontWeight = W.FontWeights.SemiBold });
        var fields = new C.WrapPanel();
        void Field(string label, C.Control input)
        {
            var stack = new C.StackPanel { Margin = new(0, 0, 12, 0) };
            stack.Children.Add(new C.Label { Content = label, Target = input }); stack.Children.Add(input); fields.Children.Add(stack);
            W.Automation.AutomationProperties.SetName(input, label);
        }
        Field("Width", columnWidthInput);
        host.Children.Add(fields); host.Children.Add(columnHealthInput);
        columnGroupInput.LostKeyboardFocus += (_, _) => SaveColumnSettings();
        columnOrderInput.LostKeyboardFocus += (_, _) => SaveColumnSettings();
        columnWidthInput.LostKeyboardFocus += (_, _) => SaveColumnSettings();
        columnHealthInput.Checked += (_, _) => SaveColumnSettings(); columnHealthInput.Unchecked += (_, _) => SaveColumnSettings();
        var rules = (C.StackPanel)ExpandTriggered.Parent;
        rules.Children.Insert(rules.Children.IndexOf(ExpandTriggered), new C.TextBlock { Text = "Button view", Margin = new(0, 12, 0, 0) });
        rules.Children.Insert(rules.Children.IndexOf(ExpandTriggered), spellViewChoice);
        W.Automation.AutomationProperties.SetName(spellViewChoice, "Spell button view");
        spellViewChoice.SelectionChanged += Rule_Changed;
    }
    private void LoadColumnSettings()
    {
        columnGroupInput.Text = selected?.ColumnGroup ?? ""; columnOrderInput.Text = ((selected?.ColumnOrder ?? 0) + 1).ToString();
        columnWidthInput.Text = (selected?.Width ?? 390).ToString(); columnHealthInput.IsChecked = selected?.ShowTargetHealth ?? true;
    }
    private void SaveColumnSettings()
    {
        if (loading || !initialized || selected is null) return;
        if (!int.TryParse(columnOrderInput.Text, out int order) || order is < 1 or > 128
            || !int.TryParse(columnWidthInput.Text, out int width) || width is < 260 or > 700)
        { Status("Column position must be 1–128 and width 260–700.", true); return; }
        string? group = string.IsNullOrWhiteSpace(columnGroupInput.Text) ? null : columnGroupInput.Text.Trim();
        var value = selected with { ColumnGroup = group, ColumnOrder = order - 1, Width = width, ShowTargetHealth = columnHealthInput.IsChecked == true };
        if (SpellColumnLayout.Key(value) != SpellColumnLayout.Key(selected) && group is not null
            && SpellColumnLayout.Members(definitions, value).FirstOrDefault() is { } anchor)
            value = ShareColumnPlacement(value, anchor);
        if (value != selected) Replace(value);
    }
    private static SpellOverlayDefinition ShareColumnPlacement(SpellOverlayDefinition value, SpellOverlayDefinition anchor) => value with
    { FollowCharacterWindow = anchor.FollowCharacterWindow, FreePosition = anchor.FreePosition, X = anchor.X, Y = anchor.Y,
        Screens = anchor.Screens, Scale = anchor.Scale, Locked = anchor.Locked };
    private void OpenColumnSpellSettings(string id, int spellId, SpellTargetKind target)
    {
        OpenOverlaySettings(id);
        if (selected?.Id != id) return;
        int index = Array.FindIndex(selected.Spells, r => r.SpellId == spellId && r.Target == target);
        if (index >= 0) { SelectRule(index, target == SpellTargetKind.Player ? "Player" : "NPC"); ShowConfigure(); }
    }
    private bool refreshingColumnGesture;
    private void RefreshColumnGesture(SpellOverlayWindow owner)
    {
        if (closed || refreshingColumnGesture || !floating.Values.Contains(owner)) return;
        var active = ActiveBars().Where(d => floating.ContainsKey(d.Id) && lastColumnFrames.ContainsKey(d.Id)).ToArray();
        if (!active.Any(d => d.ColumnGroup is not null && ReferenceEquals(floating[d.Id], owner))) return;
        // Mouse movement already has everything needed to place the container.
        // Reuse cached frames; never wait for discovery, target reads or the poll timer.
        refreshingColumnGesture = true;
        try { PlaceCharacterColumns(active, lastColumnFrames); }
        finally { refreshingColumnGesture = false; }
    }
    private void PlaceCharacterColumns(SpellOverlayDefinition[] configured, Dictionary<string, GameFrame?> frames)
    {
        configured=PreviewColumnWidths(configured);
        var previews = floating.Values.Select(w => w.ColumnLayoutPreview).OfType<SpellOverlayDefinition>()
            .Where(d => d.ColumnGroup is not null).GroupBy(d => d.ColumnGroup!).ToDictionary(g => g.Key, g => g.First());
        configured = configured.Select(d => d.ColumnGroup is { } group && previews.TryGetValue(group, out var preview)
            ? d with { Scale = preview.Scale } : d).ToArray();
        lastColumnDefinitions=configured;lastColumnFrames=frames;
        var liveSlots=new HashSet<(string Container,string? Before)>();
        // Ownership and placement must agree on the first visible column, including
        // persona changes and host removal. Resolve their shared ordering once per pass.
        var groups = ResolveColumnGroups(configured, frames);
        ReconcileColumnOwners(groups);
        foreach (var group in groups)
        {
            var members = group.Members; var visible = group.Visible;
            // Restoring one EQ client can change the host or expose a sibling
            // whose own state did not change. Refresh the whole affected group.
            if (visible.Any(d => !floating[d.Id].IsVisible) || group.Hidden.Any(d => floating[d.Id].IsVisible))
                foreach (var bar in visible) floating[bar.Id].QueueSurfaceRepaint();
            foreach (var hidden in group.Hidden) { floating[hidden.Id].ClearColumnPlacement(); floating[hidden.Id].Place(hidden, null); }
            if (visible.Length == 0) { if(members[0].ColumnGroup is {} absent) editingContainers.Remove(absent); continue; }
            if (members[0].ColumnGroup is null) { floating[members[0].Id].ClearColumnPlacement(); floating[members[0].Id].Place(members[0], frames[members[0].Id]); continue; }
            var root = members[0]; var anchor = frames[root.Id] ?? frames[visible[0].Id]!;
            var container=group.Container;
            bool adding=container is not null && editingContainers.Contains(container.Id);
            if(container is not null)
            {
                syncingContainerEdit=true;
                try { foreach(var d in visible) floating[d.Id].SetContainerEditing(adding); }
                finally { syncingContainerEdit=false; }
            }
            if(container?.DockGroups is not null)
            { PlaceUnifiedContainer(container,visible,anchor!,adding,liveSlots);continue; }
            // Keep each character's HWND, input registration and target context.
            // The shared layout controls their contiguous column positions.
            var natural = visible.ToDictionary(d => d.Id, d => floating[d.Id].ColumnNaturalSize(d));
            var areas = ReadDesktopAreas();
            var area = root.FollowCharacterWindow ? anchor!.Area : SpellOverlayLayout.DesktopFrame(
                root.FreePosition is { } location ? new(location.X, location.Y) : anchor!.Area.Location, areas).Area;
            double sampleScale=floating[visible[0].Id].ColumnDeviceScale(root);
            int sampleWidth=adding?(int)Math.Ceiling(SpellContainerSlotWindow.StripWidth*sampleScale):0;
            bool reordering=adding && activeContainerBarDrag?.ContainerId==container!.Id;
            int slotCount=adding?(reordering?visible.Length+1:1):0;
            int height=Math.Max(natural.Values.Max(s=>s.Height),adding?(int)Math.Ceiling(240*sampleScale):0);
            double fit = Math.Min(1, Math.Min((double)area.Width / (natural.Values.Sum(s => s.Width)+sampleWidth*slotCount), (double)area.Height / height));
            var sizes = natural.ToDictionary(p => p.Key, p => new D.Size(Math.Max(1, (int)(p.Value.Width * fit)), Math.Max(1, (int)(p.Value.Height * fit))));
            sampleWidth=adding?Math.Max(1,(int)(sampleWidth*fit)):0;
            var size = new D.Size(sizes.Values.Sum(s => s.Width)+sampleWidth*slotCount, Math.Max(1,(int)(height*fit)));
            var origin = root.FollowCharacterWindow
                ? AnchorPositions.Resolve(new(root.Character, new(root.X, root.Y), root.Screens ?? []), size, anchor!)
                : root.FreePosition is { } free ? new D.Point(free.X, free.Y) : AnchorPositions.Project(new(root.X, root.Y), size, area);
            var editing = visible.FirstOrDefault(d => floating[d.Id].ColumnGestureActive);
            int x = reordering?sampleWidth:0;
            foreach (var d in visible)
            {
                columnOffsets[d.Id] = new(x, 0); columnSizes[d.Id] = size;
                if (d == editing) origin = new(floating[d.Id].ColumnBounds.X - x, floating[d.Id].ColumnBounds.Y);
                x += sizes[d.Id].Width+(reordering?sampleWidth:0);
            }
            origin = WindowLayouts.Clamp(origin, size, [area]);
            if(reordering) PlaceContainerSlot(container!,visible[0].Id,"Before "+visible[0].EditorName,
                new(origin,new(sampleWidth,size.Height)),liveSlots);
            foreach (var d in visible)
            {
                var offset = columnOffsets[d.Id];
                floating[d.Id].PlaceColumn(d, anchor!, new(new D.Point(origin.X + offset.X, origin.Y), sizes[d.Id]));
                if(adding && (reordering || d==visible[^1]))
                {
                    int index=Array.IndexOf(visible,d);var next=index+1<visible.Length?visible[index+1]:null;
                    PlaceContainerSlot(container!,next?.Id,next is null?"After "+d.EditorName:"Before "+next.EditorName,
                        new(new D.Point(origin.X+offset.X+sizes[d.Id].Width,origin.Y),new(sampleWidth,size.Height)),liveSlots);
                }
            }
        }
        PlaceEmptyContainerSlots(liveSlots);
        foreach(var key in containerSlots.Keys.Where(k=>!liveSlots.Contains(k)).ToArray()) { containerSlots[key].Close();containerSlots.Remove(key); }
        foreach(var window in floating.Values) SpellOverlayWindow.KeepOwnedSurfaceAboveContainer(window);
        foreach(var slot in containerSlots.Values) SpellOverlayWindow.KeepOwnedSurfaceAboveContainer(slot);
        foreach(var window in floating.Values) window.KeepButtonEditorAboveContainer();
    }
    private SpellOverlayDefinition SaveColumnLayout(SpellOverlayDefinition original, SpellOverlayLayoutChange change)
    {
        if (savedLibrary.Containers is not null) return SaveContainerPlacement(original, change);
        if (!FlushAutoSave()) throw new IOException("Finish saving column settings first.");
        var baseline = savedLibrary.Overlays.Single(d => d.Id == original.Id);
        var members = SpellColumnLayout.Members(savedLibrary.Overlays, baseline);
        if (baseline.Locked && (change.Scale is not null || change.Position is not null || change.FreePosition is not null))
            throw new InvalidDataException("Unlock the column group before moving it.");
        var shared = change;
        if (change.Position is not null || change.FreePosition is not null)
        {
            var point = floating[original.Id].ColumnBounds.Location;
            var offset = columnOffsets.GetValueOrDefault(original.Id);
            point.Offset(-offset.X, -offset.Y);
            shared = baseline.FollowCharacterWindow && change.Frame is { } frame
                ? change with { Position = SpellOverlayLayout.Position(point, columnSizes.GetValueOrDefault(original.Id, floating[original.Id].ColumnBounds.Size), frame) }
                : change with { FreePosition = new(point.X, point.Y) };
        }
        var changed = members.ToDictionary(d => d.Id, d => shared.Apply(d));
        var library = savedLibrary with { Overlays = savedLibrary.Overlays.Select(d => changed.GetValueOrDefault(d.Id, d)).ToArray() };
        savedBytes = SpellOverlayStore.Save(path, library, savedBytes); savedLibrary = library;
        loading = true;
        try
        {
            for (int i = 0; i < definitions.Count; i++) if (changed.TryGetValue(definitions[i].Id, out var updated)) definitions[i] = updated;
            if (selected is not null) { selected = definitions.First(d => d.Id == selected.Id); OverlayList.SelectedItem = selected; }
        }
        finally { loading = false; }
        generation++; applied = applied.Select(d => changed.GetValueOrDefault(d.Id, d)).ToArray();
        foreach (var member in changed.Values)
            if (floating.TryGetValue(member.Id, out var window)) window.AcceptColumnLayout(member);
        Status("Column layout saved"); return changed[original.Id];
    }
}
