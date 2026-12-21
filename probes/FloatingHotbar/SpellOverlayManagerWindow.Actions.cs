using M = System.Windows.Media;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void AddAction_Click(object sender,W.RoutedEventArgs e) => Act(() =>
    {
        if (selected is null) return;
        if (!LeaveAttached()) return;
        OpenInlinePicker();
    });
    private void OpenInlinePicker()
    {
        if(selected is null || !FlushAutoSave()) return;
        var group=selected.DockGroups?.FirstOrDefault(g=>g.Side==SpellDockSide.Inline);
        OpenActionPicker(null,null,selected.Id,SpellDockSide.Inline,group?.Id,null,0,false,null);
    }
    private void LinkAbility(string barId, SpellWatch action, bool copy = false)
    {
        if (!FlushAutoSave()) throw new IOException("Finish saving this column first.");
        var bar = definitions.Single(d => d.Id == barId);
        var latest = (review ? DraftLibrary() : savedLibrary).ActionButtons?.SingleOrDefault(w => w.ActionId == action.ActionId)
            ?? throw new InvalidOperationException("That saved action changed. Reopen the picker.");
        if (PlacementProblem(bar, latest) is { } problem) throw new InvalidOperationException(problem);
        var watch = copy ? ActionDocks.Identify(latest with { ActionId = null }) : latest;
        var updated = bar with { Spells = [..bar.Spells, watch] };
        if (bar.ActionOrder != null) updated = updated with { ActionOrder = [..bar.ActionOrder, "a:" + watch.ActionId] };
        ApplySpellPlacement(updated, bar.Spells.Length);
    }

    private static string? PlacementProblem(SpellOverlayDefinition bar, SpellWatch watch)
    {
        if (bar.Spells.Any(w => w.ActionId == watch.ActionId ||
            w.SpellId == watch.SpellId && (w.Target == watch.Target ||
            !w.TimerOnly && !watch.TimerOnly && (w.Target == SpellTargetKind.Either || watch.Target == SpellTargetKind.Either))))
            return "Already in this column. Use Make independent here on the placed action to separate it.";
        return bar.Spells.Length >= 24 ? "This column already has 24 spells and AAs." : null;
    }

    private void ShowSpellUsage(SpellWatch? watch)
    {
        SpellUsage.Content = null;
        if (watch?.ActionId is not { } id || selected is null) return;
        var places = ActionReferences.Spell(new(3, definitions.ToArray()) { Containers = containers.ToArray() }, watch);
        if (places.Length < 2) return;
        var column = selected.Id;
        SpellUsage.Content = new ActionUsage(places, () => Act(() => DetachAbility(column, id)));
        SelectedSpellHint.Text += " · Shared behavior, local size and label visibility";
    }

    private void DetachAbility(string column, string id)
    {
        if (!FlushAutoSave()) return;
        if (selected?.Id != column || CurrentRuleIndex < 0 || selected.Spells[CurrentRuleIndex].ActionId != id)
            throw new InvalidOperationException("Select the linked action again.");
        int index = CurrentRuleIndex;
        var rules = selected.Spells.ToArray();
        rules[index] = ActionDocks.Identify(rules[index] with { ActionId = null });
        var order = selected.ActionOrder?.Select(key => key == "a:" + id ? "a:" + rules[index].ActionId : key).ToArray();
        ApplySpellPlacement(selected with { Spells = rules, ActionOrder = order }, index);
    }

    // Publish a new identity and its placement in one checked write. Selection
    // changes only after the write succeeds, so a failed copy is safe to retry.
    private void ApplySpellPlacement(SpellOverlayDefinition updated, int index)
    {
        if (!review)
        {
            var next = ActionDocks.Compose(savedLibrary, savedLibrary with
            {
                Overlays = savedLibrary.Overlays.Select(b => b.Id == updated.Id ? updated : b).ToArray()
            });
            PersistLibrary(next, savedBytes);
        }
        SelectPreviewColumn(updated.Id, settings: false);
        if (review) Replace(updated);
        else
        {
            loading = true;
            try
            {
                definitions[definitions.IndexOf(selected!)] = updated;
                selected = updated;
                OverlayList.SelectedItem = updated;
            }
            finally { loading = false; }
            savedRefreshPending = true;
            FlushAutoSave();
        }
        RefreshRules(index);
        ShowConfigure();
    }

    private void ChangeTracking(Func<SpellWatch,SpellWatch> update)
    {
        int index=CurrentRuleIndex;
        if(loading || selected is null || index<0) return;
        Replace(selected with { Spells=selected.Spells.Select((w,i)=>i==index?update(w):w).ToArray() });
        RefreshRules(index);
    }
    private void ShowCompactName_Click(object sender, W.RoutedEventArgs e) =>
        ChangeTracking(w => w with { ShowCompactName = ShowCompactName.IsChecked == true });
    private void ShowActionCooldown_Click(object sender,W.RoutedEventArgs e) =>
        ChangeTracking(w=>w with { ShowCooldown=ShowActionCooldown.IsChecked==true });
    private void LoadActionTracking(SpellWatch? rule)
    {
        ShowCompactName.Visibility = rule?.View == OverlayButtonView.Compact ? W.Visibility.Visible : W.Visibility.Collapsed;
        ShowCompactName.IsChecked = rule?.ShowCompactName ?? true;
        ShowActionCooldown.IsChecked=rule?.ShowCooldown!=false;
        TrackedParts.Children.Clear();
        if(rule is null || rule.TimerOnly || !rule.ExpandTriggered || rule.Alternatives?.Length>0 ||
            spellCatalog?.Resolve(rule.SpellId).Children is not { Length: >0 } parts) return;
        foreach(var part in parts)
        {
            int id=part.SpellIds[0];
            var check=new C.CheckBox { Content="Track "+part.Name, IsChecked=rule.HiddenEffects?.Contains(id)!=true,Margin=new(0,7,0,0) };
            check.Click+=(_,_)=>ChangeTracking(w=>w with { HiddenEffects= check.IsChecked==true
                ? (w.HiddenEffects??[]).Where(x=>x!=id).ToArray() : [..w.HiddenEffects??[],id] });
            TrackedParts.Children.Add(check);
        }
    }
    private FloatingTheme previewTheme = FloatingThemes.ForAppTheme(AppearanceTheme.Dark);
    private SpellTargetKind PreviewTarget => SampleMode == DockSample.NoTarget || PreviewAlways.IsChecked == true ? SpellTargetKind.Cooldown : PreviewPlayer.IsChecked == true ? SpellTargetKind.Player : SpellTargetKind.Npc;
    private bool syncingPreview;
    private string? previewInlineKey;
    private DockAction? previewSelection;
    private readonly List<C.Border> previewTiles = [];

    private void FollowPreviewSelection()
    {
        if (syncingPreview || selectedRule is not SpellWatchChoice choice || choice.Rule.TimerOnly ||
            choice.Rule.Target == SpellTargetKind.Either && PreviewTarget != SpellTargetKind.Cooldown) return;
        syncingPreview = true;
        try { (choice.Rule.Target == SpellTargetKind.Player ? PreviewPlayer : PreviewNpc).IsChecked = true; }
        finally { syncingPreview = false; }
    }

    private int FirstVisibleRule()
    {
        if (selected is null) return -1;
        return ActionDocks.Items(selected).Where(a => a.Ability is not null && a.VisibleFor(PreviewTarget))
            .Select(a => a.Index).DefaultIfEmpty(-1).Min();
    }

    private void PreviewTarget_Changed(object sender, W.RoutedEventArgs e)
    {
        if (!initialized || syncingPreview) return;
        if (selected is not null && CurrentRuleIndex >= 0 && previewInlineKey is null)
        {
            var current = ActionDocks.Items(selected).FirstOrDefault(a => a.Index == CurrentRuleIndex);
            var index = current?.VisibleFor(PreviewTarget) == true ? current.Index : FirstVisibleRule();
            refreshingRules = true;
            try { SelectRule(index, PreviewTarget == SpellTargetKind.Player ? "Player" : "NPC"); }
            finally { refreshingRules = false; }
            LoadRule();
        }
        if (SpellSourceChoice.SelectedIndex == 0)
            AddTargetChoice.SelectedIndex = PreviewAlways.IsChecked == true ? 2 : PreviewPlayer.IsChecked == true ? 1 : 0;
        RefreshActionRows();
        ActionScroll.ScrollToTop();
    }

    private StandaloneButton? PreviewSaved(DockAction action) =>
        savedDockButtons.FirstOrDefault(b => b.Value.Id == action.Placement?.ButtonId)?.Value;
    private string PreviewName(DockAction action) =>
        action.Ability?.DisplayName ?? PreviewSaved(action)?.ManagementName ?? "Missing button";

    private static M.SolidColorBrush PreviewBrush(string color) => new((M.Color)M.ColorConverter.ConvertFromString(color));
    private PreviewTile PreviewSpell(SpellOverlayDefinition bar, SpellWatch spell, int priority)
    {
        int? icon = spell.IconId;
        if (icon is null && spell.Target != SpellTargetKind.AlternateAbility)
        {
            if (selected?.Id == bar.Id) icon = spellSource?.Records?.GetValueOrDefault(spell.SpellId)?.Icon;
            else if (previewIcons.TryGetValue((bar.Character, spell.SpellId), out int cached)) icon = cached;
        }
        var sample = new WatchedSpellRow(priority, spell, "Preview", null, icon);
        var face = SpellOverlayWindow.BuildSpellTile<PreviewTile>(previewTheme, bar, sample, spell, false, spellIcons.Get(icon));
        RenderSampleTimer(face, spell);
        if (spell.View == OverlayButtonView.SpellList && spell.HasAction)
        {
            face.Detail.Text = spell.KeyLabel;
            face.Detail.Visibility = W.Visibility.Visible;
        }
        return (PreviewTile)face.Border;
    }
    private PreviewTile PreviewButton(StandaloneButton? button, OverlayButtonView view, bool tight)
    {
        var icon = view == OverlayButtonView.IconOnly;
        var face = SpellOverlayWindow.DockButtonFace(icon ? "" : button?.Label ?? "Missing button",
            button?.Icon, EqIconArtwork.Shared, PreviewBrush(previewTheme.Text), previewTheme);
        if (button?.TrackedEffect is not null)
        {
            var panel = new C.DockPanel();
            var timer = new C.TextBlock { Text = "—", Foreground = PreviewBrush(previewTheme.Accent), FontSize = 11, HorizontalAlignment = W.HorizontalAlignment.Center };
            C.DockPanel.SetDock(timer, view == OverlayButtonView.SpellList ? C.Dock.Right : C.Dock.Bottom);
            panel.Children.Add(timer); panel.Children.Add(face); face = panel;
        }
        return new PreviewTile { Child = face, MinHeight = tight ? 34 : 43, Padding = new(tight ? 3 : 5),
            Margin = tight ? new(0,0,2,2) : new(0,0,4,5), BorderThickness = new(1), CornerRadius = new(5),
            Background = PreviewBrush(previewTheme.Button), BorderBrush = PreviewBrush(previewTheme.ButtonBorder) };
    }
    private void PreviewView_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (syncingPreview || loading || selected is null || PreviewView.SelectedIndex < 0 || previewSelection is not { } item) return;
        var updated = ActionDocks.SetView(selected, item, (OverlayButtonView)PreviewView.SelectedIndex);
        Replace(updated);
        if (item.Ability is null) previewInlineKey = item.Key;
        else RefreshRules(item.Index);
        LoadDockEditor();
    }
    private void RemovePreviewAction_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (selected is null || previewSelection is not { } item) return;
        RemovePreviewPlacement(selected, item);
    });

    private void RemovePreviewPlacement(SpellOverlayDefinition owner, DockAction item) =>
        RemoveFromPreview(ActionControl(owner.Id, item.Key), () =>
    {
        SelectPreviewColumn(owner.Id, settings: false);
        if (selected?.Id != owner.Id || !ActionDocks.Items(selected).Contains(item)) return;
        previewInlineKey = null;
        if (item.Ability is not null)
        {
            SelectRule(item.Index);
            RemoveSpell_Click(this, new());
        }
        else if (!review && FlushAutoSave())
            SaveOverlayButton(null, selected.Id, ButtonProfile(), new(OverlayButtonAction.Remove, SpellDockSide.Inline, item.Group!.Id,
                savedDockButtons.FirstOrDefault(b => b.Value.Id == item.Placement!.ButtonId), null, PlacementId: item.Placement!.ButtonId));
    });

    private sealed record ActionDrag(SpellOverlayDefinition Bar, SpellTargetKind Target, string Key);
    private void MovePreviewAction(string key, int position)
    {
        if (selected is null) return;
        var moved = ActionDocks.MoveVisible(selected, PreviewTarget, key, position);
        if (ReferenceEquals(moved, selected)) return;
        ReplaceUndoable(moved);
        var item = ActionDocks.Items(moved).Single(a => a.Key == key);
        previewInlineKey = item.Ability is null ? key : null;
        SelectRule(item.Index);
        RefreshActionRows();
        FocusPreview(ActionControl(moved.Id, key));
    }
    private void WirePreviewTile(PreviewTile tile, DockAction item, OverlayButtonView view, SpellOverlayDefinition owner, List<C.Border> tiles)
    {
        tile.Tag = item;
        tile.Focusable = true;
        tile.Cursor = I.Cursors.Hand;
        string name = PreviewName(item);
        DescribeSample(tile, item.Ability, PreviewSaved(item), name);
        string id = ActionControl(owner.Id, item.Key);
        RegisterPreviewControl(tile, id, selected?.Id == owner.Id && item == previewSelection);
        W.Automation.AutomationProperties.SetName(tile, "Edit " + name + " · " + owner.CharacterPersona);
        tile.ToolTip += "\nEnter to edit · Alt + arrows to reorder · Delete to remove from this column";
        W.Automation.AutomationProperties.SetHelpText(tile, tile.ToolTip.ToString());
        var normal = tile.BorderBrush;
        tile.MouseEnter += (_, _) => tile.BorderBrush = PreviewBrush(previewTheme.Accent);
        tile.MouseLeave += (_, _) => { if (!tile.IsKeyboardFocused) tile.BorderBrush = normal; };
        tile.GotKeyboardFocus += (_, _) => tile.BorderBrush = PreviewBrush(previewTheme.Accent);
        tile.LostKeyboardFocus += (_, _) => tile.BorderBrush = normal;
        void Edit() => Act(() =>
        {
            if (!tile.IsEnabled || !tile.IsDescendantOf(ActionRows) || !LeaveAttached()) return;
            SelectPreviewColumn(owner.Id, settings: false);
            if (selected?.Id != owner.Id) return;
            previewInlineKey = item.Ability is null ? item.Key : null;
            SelectRule(item.Index, PreviewTarget == SpellTargetKind.Player ? "Player" : "NPC");
            ShowConfigure();
            RefreshActionRows();
            FocusPreview(id);
            if (item.Placement is { } placement) OpenAttached(item.Group!, placement.ButtonId);
        });
        tile.Edit = Edit;
        void MoveHere(string key, int index)
        {
            if (!tile.IsEnabled || !tile.IsDescendantOf(ActionRows) || index < 0 || index >= tiles.Count) return;
            SelectPreviewColumn(owner.Id, settings: false);
            if (ReferenceEquals(owner, selected)) MovePreviewAction(key, index);
        }
        tile.KeyDown += (_, e) =>
        {
            var key = e.Key == I.Key.System ? e.SystemKey : e.Key;
            if (I.Keyboard.Modifiers == I.ModifierKeys.Alt && key is I.Key.Up or I.Key.Down or I.Key.Left or I.Key.Right)
            {
                int to = tiles.IndexOf(tile) + (key is I.Key.Up or I.Key.Left ? -1 : 1);
                Act(() => MoveHere(item.Key, to));
                e.Handled = true;
            }
            else if (IsPreviewDelete(tile, e)) Act(() => RemovePreviewPlacement(owner, item));
            else if (e.Key is I.Key.Enter or I.Key.Space) { Edit(); e.Handled = true; }
        };
        W.Point? start = null;
        tile.MouseLeftButtonDown += (_, e) =>
        {
            tile.Focus();
            if (tile.CaptureMouse()) start = e.GetPosition(tile);
            e.Handled = true;
        };
        tile.LostMouseCapture += (_, _) => start = null;
        tile.MouseLeftButtonUp += (_, e) =>
        {
            if (start is null) return;
            start = null;
            tile.ReleaseMouseCapture();
            if (tile.IsMouseOver) Edit();
            e.Handled = true;
        };
        tile.MouseMove += (_, e) =>
        {
            if (start is not { } from || e.LeftButton != I.MouseButtonState.Pressed || !tile.IsDescendantOf(ActionRows) ||
                (e.GetPosition(tile) - from).Length < 5) return;
            start = null;
            tile.ReleaseMouseCapture();
            var drag = new ActionDrag(owner, PreviewTarget, item.Key);
            try { W.DragDrop.DoDragDrop(tile, new W.DataObject(typeof(ActionDrag), drag), W.DragDropEffects.Move); }
            finally { ClearDropLine(); }
        };
        tile.AllowDrop = true;
        bool horizontal = view != OverlayButtonView.SpellList;
        void Drag(W.DragEventArgs e, bool drop)
        {
            ClearDropLine();
            e.Handled = true;
            e.Effects = W.DragDropEffects.None;
            if (e.Data.GetData(typeof(ActionDrag)) is not ActionDrag drag || !ReferenceEquals(drag.Bar, owner) ||
                drag.Target != PreviewTarget || !tiles.Contains(tile)) return;
            int source = tiles.FindIndex(t => t.Tag is DockAction a && a.Key == drag.Key);
            if (source < 0) return;
            var at = e.GetPosition(tile);
            bool after = horizontal ? at.X >= tile.ActualWidth / 2 : at.Y >= tile.ActualHeight / 2;
            int slot = tiles.IndexOf(tile) + (after ? 1 : 0);
            int to = slot > source ? slot - 1 : slot;
            e.Effects = W.DragDropEffects.Move;
            if (drop) { Act(() => MoveHere(drag.Key, to)); return; }
            if (source != to)
            {
                dropLine = new(tile, after, PreviewBrush(previewTheme.Accent), horizontal) { IsHitTestVisible = false };
                System.Windows.Documents.AdornerLayer.GetAdornerLayer(tile)?.Add(dropLine);
            }
            if (Environment.TickCount64 - lastDragScroll < 75) return;
            lastDragScroll = Environment.TickCount64;
            double y = e.GetPosition(ActionScroll).Y;
            if (y < 28) ActionScroll.ScrollToVerticalOffset(ActionScroll.VerticalOffset - 20);
            else if (y > ActionScroll.ActualHeight - 28) ActionScroll.ScrollToVerticalOffset(ActionScroll.VerticalOffset + 20);
        }
        tile.DragOver += (_, e) => Drag(e, false);
        tile.DragLeave += (_, _) => ClearDropLine();
        tile.Drop += (_, e) => Drag(e, true);
    }
}
