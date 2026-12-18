using M = System.Windows.Media;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void AddAction_Click(object sender,W.RoutedEventArgs e) => Act(()=>EditInlineAction(null));
    private void EditInlineAction(DockAction? action)
    {
        if(selected is null || !FlushAutoSave()) return;
        if(review) { ShowAdd_Click(this,new()); return; }
        var group=action?.Group ?? selected.DockGroups?.FirstOrDefault(g=>g.Side==SpellDockSide.Inline);
        OpenActionPicker(null,null,selected.Id,SpellDockSide.Inline,group?.Id,action?.Placement?.ButtonId,action?.Placement?.Column ?? 0,false,null);
    }
    private void LinkAbility(string barId,SpellWatch action)
    {
        if(!FlushAutoSave()) throw new IOException("Finish saving this column first.");
        var bar=definitions.Single(d=>d.Id==barId);
        if(bar.Spells.Length>=24) throw new InvalidOperationException("Use up to 24 spell and AA buttons per column.");
        var latest=savedLibrary.ActionButtons!.Single(w=>w.ActionId==action.ActionId);
        if(bar.Spells.Any(w=>w.ActionId==latest.ActionId || w.SpellId==latest.SpellId && w.Target==latest.Target))
            throw new InvalidOperationException("This action is already in the column.");
        OverlayList.SelectedItem=bar;
        if(selected?.Id!=barId) throw new InvalidOperationException("Select the column again.");
        Replace(bar with { Spells=[..bar.Spells,latest] });
        RefreshRules(bar.Spells.Length);
        ShowConfigure();
        FlushAutoSave();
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
    private SpellTargetKind PreviewTarget => PreviewPlayer.IsChecked == true ? SpellTargetKind.Player : SpellTargetKind.Npc;
    private bool syncingPreview;
    private string? previewInlineKey;
    private DockAction? previewSelection;
    private readonly List<C.Border> previewTiles = [];

    private void FollowPreviewSelection()
    {
        if (syncingPreview || WatchList.SelectedItem is not SpellWatchChoice choice || choice.Rule.TimerOnly ||
            choice.Rule.Target == SpellTargetKind.Either) return;
        syncingPreview = true;
        try { (choice.Rule.Target == SpellTargetKind.Player ? PreviewPlayer : PreviewNpc).IsChecked = true; }
        finally { syncingPreview = false; }
    }

    private void PreviewTarget_Changed(object sender, W.RoutedEventArgs e)
    {
        if (!initialized || syncingPreview || selected is null) return;
        previewInlineKey = null;
        var visible = ActionDocks.Items(selected).Where(a => a.VisibleFor(PreviewTarget)).ToArray();
        var next = visible.FirstOrDefault(a => a.Ability?.Target == PreviewTarget) ??
            visible.FirstOrDefault(a => a.Ability is not null);
        refreshingRules = true;
        try { SelectRule(next?.Index ?? -1, PreviewTarget == SpellTargetKind.Player ? "Player" : "NPC"); }
        finally { refreshingRules = false; }
        if (SpellSourceChoice.SelectedIndex == 0) AddTargetChoice.SelectedIndex = PreviewPlayer.IsChecked == true ? 1 : 0;
        LoadRule();
        RefreshActionRows();
        ActionScroll.ScrollToTop();
    }

    private StandaloneButton? PreviewSaved(DockAction action) =>
        savedDockButtons.FirstOrDefault(b => b.Value.Id == action.Placement?.ButtonId)?.Value;
    private string PreviewName(DockAction action) =>
        action.Ability?.DisplayName ?? PreviewSaved(action)?.ManagementName ?? "Missing button";

    private void RefreshActionRows()
    {
        if (ActionRows is null) return;
        ActionRows.Children.Clear();
        previewTiles.Clear();
        previewSelection = null;
        PreviewTools.Visibility = W.Visibility.Collapsed;
        if (selected is not { } bar) return;
        var container = containers.FirstOrDefault(c => c.BarIds.Contains(bar.Id));
        var display = bar with { TightSpacing = container?.TightSpacing ?? bar.TightSpacing };
        var actions = ActionDocks.Items(bar).Where(a => a.VisibleFor(PreviewTarget)).ToArray();
        previewSelection = actions.FirstOrDefault(a => a.Key == previewInlineKey)
            ?? actions.FirstOrDefault(a => a.Ability is not null && a.Index == CurrentRuleIndex)
            ?? actions.FirstOrDefault();
        PreviewShell.Width = Math.Max(140, bar.Width - (container is null ? 8 : 22));
        PreviewShell.Background = PreviewBrush(previewTheme.Bar);
        PreviewShell.BorderBrush = PreviewBrush(previewTheme.BarBorder);
        PreviewCharacter.Text = string.IsNullOrWhiteSpace(bar.Character) ? bar.EditorName : bar.Character;
        PreviewCharacter.Foreground = PreviewTargetName.Foreground = PreviewHealth.Foreground = PreviewBrush(previewTheme.Text);
        PreviewBadge.BorderBrush = PreviewClass.Foreground = PreviewBrush(previewTheme.Accent);
        PreviewNameplate.Background = PreviewTargetPlate.Background = PreviewBrush(previewTheme.Button);
        PreviewNameplate.BorderBrush = PreviewTargetPlate.BorderBrush = PreviewBrush(previewTheme.ButtonBorder);
        PreviewTargetPlate.Visibility = bar.ShowTargetNameplate ? W.Visibility.Visible : W.Visibility.Collapsed;
        PreviewTargetName.Text = PreviewTarget == SpellTargetKind.Player ? "Player target" : "NPC target";
        PreviewClass.Text = SpellColumnLayout.ClassBadge(bar.PersonaClass);
        NoSpells.Foreground = PreviewBrush(previewTheme.Text);
        NoSpells.Text = PreviewTarget == SpellTargetKind.Player ? "No player actions yet." : "No NPC actions yet.";
        NoSpells.Visibility = actions.Length == 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (previewSelection is null) return;
        PreviewTools.Visibility = W.Visibility.Visible;
        PreviewSelection.Text = PreviewName(previewSelection);
        PreviewSelection.ToolTip = PreviewSelection.Text;
        syncingPreview = true;
        try { PreviewView.SelectedIndex = (int)previewSelection.View(PreviewSaved(previewSelection)); }
        finally { syncingPreview = false; }

        var packed = new DockActionGrid();
        ActionRows.Children.Add(packed.Grid);
        string? group = null;
        int priority = 0;
        foreach (var item in actions)
        {
            var saved = PreviewSaved(item);
            var view = item.DisplayView(saved);
            if (bar.ActionOrder is null && item.Group?.Id != group)
            {
                packed.BreakRow();
                group = item.Group?.Id;
            }
            var tile = item.Ability is { } spell ? PreviewSpell(display, spell, ++priority)
                : PreviewButton(saved, view, display.TightSpacing);
            if (item == previewSelection) tile.BorderBrush = PreviewBrush(previewTheme.Accent);
            WirePreviewTile(tile, item, view);
            previewTiles.Add(tile);
            packed.Place(tile, view);
        }
    }
    private static M.SolidColorBrush PreviewBrush(string color) => new((M.Color)M.ColorConverter.ConvertFromString(color));
    private C.Border PreviewSpell(SpellOverlayDefinition bar, SpellWatch spell, int priority)
    {
        var icon = spell.IconId ?? (spell.Target == SpellTargetKind.AlternateAbility ? null : spellSource?.Records?.GetValueOrDefault(spell.SpellId)?.Icon);
        var sample = new WatchedSpellRow(priority, spell, "Preview", null, icon);
        var face = SpellOverlayWindow.BuildSpellTile(previewTheme, bar, sample, spell, false, spellIcons.Get(icon));
        // Like the preview target, this is a layout sample, independent of the live character.
        face.SetReady(spell.ShowCooldown);
        if (spell.TimerOnly) face.Time.Visibility = W.Visibility.Collapsed;
        else face.Time.Text = "—";
        if (spell.View == OverlayButtonView.SpellList && spell.HasAction)
        {
            face.Detail.Text = spell.KeyLabel;
            face.Detail.Visibility = W.Visibility.Visible;
        }
        return face.Border;
    }
    private C.Border PreviewButton(StandaloneButton? button, OverlayButtonView view, bool tight)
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
        return new C.Border { Child = face, MinHeight = tight ? 34 : 43, Padding = new(tight ? 3 : 5),
            Margin = tight ? new(0,0,2,2) : new(0,0,4,5), BorderThickness = new(1), CornerRadius = new(5),
            Background = PreviewBrush(previewTheme.Button), BorderBrush = PreviewBrush(previewTheme.ButtonBorder) };
    }
    private void PreviewView_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (syncingPreview || loading || selected is null || PreviewView.SelectedIndex < 0 || previewSelection is not { } item) return;
        var updated = ActionDocks.SetView(selected, item, (OverlayButtonView)PreviewView.SelectedIndex);
        if (updated.ActionOrder is null && item.Placement is not null)
            updated = updated with { ActionOrder = ActionDocks.Items(updated).Select(x => x.Key).ToArray() };
        Replace(updated);
        if (item.Ability is null) previewInlineKey = item.Key;
        else RefreshRules(item.Index);
        LoadDockEditor();
    }
    private void RemovePreviewAction_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (selected is null || previewSelection is not { } item) return;
        previewInlineKey = null;
        if (item.Ability is not null)
        {
            SelectRule(item.Index);
            RemoveSpell_Click(this, new());
        }
        else if (FlushAutoSave())
            SaveOverlayButton(null, selected.Id, ButtonProfile(), new(OverlayButtonAction.Remove, SpellDockSide.Inline, item.Group!.Id,
                savedDockButtons.FirstOrDefault(b => b.Value.Id == item.Placement!.ButtonId), null, PlacementId: item.Placement!.ButtonId));
    });

    private sealed record ActionDrag(SpellOverlayDefinition Bar, SpellTargetKind Target, string Key);
    private void MovePreviewAction(string key, int position)
    {
        if (selected is null) return;
        var moved = ActionDocks.MoveVisible(selected, PreviewTarget, key, position);
        if (ReferenceEquals(moved, selected)) return;
        Replace(moved);
        var item = ActionDocks.Items(moved).Single(a => a.Key == key);
        previewInlineKey = item.Ability is null ? key : null;
        if (item.Ability is not null) SelectRule(item.Index);
        RefreshActionRows();
        var tile = previewTiles.FirstOrDefault(t => t.Tag is DockAction a && a.Key == key);
        tile?.Focus();
        tile?.BringIntoView();
    }
    private void WirePreviewTile(C.Border tile, DockAction item, OverlayButtonView view)
    {
        tile.Tag = item;
        tile.Focusable = true;
        tile.Cursor = I.Cursors.Hand;
        string name = PreviewName(item);
        tile.ToolTip = name + (item.Ability is { } spell ? "  ·  " + spell.KeyLabel : "")
            + (item.Ability?.ShowCooldown == true ? "\nPreview of the ready state" : "");
        W.Automation.AutomationProperties.SetName(tile, "Edit " + name);
        var normal = tile.BorderBrush;
        tile.MouseEnter += (_, _) => tile.BorderBrush = PreviewBrush(previewTheme.Accent);
        tile.MouseLeave += (_, _) => { if (!tile.IsKeyboardFocused) tile.BorderBrush = normal; };
        tile.GotKeyboardFocus += (_, _) => tile.BorderBrush = PreviewBrush(previewTheme.Accent);
        tile.LostKeyboardFocus += (_, _) => tile.BorderBrush = normal;
        void Edit() => Act(() =>
        {
            if (!previewTiles.Contains(tile)) return;
            if (item.Ability is null)
            {
                previewInlineKey = item.Key;
                RefreshActionRows();
                EditInlineAction(item);
            }
            else
            {
                previewInlineKey = null;
                SelectRule(item.Index);
                ShowConfigure();
                RefreshActionRows();
            }
        });
        tile.KeyDown += (_, e) =>
        {
            if (I.Keyboard.Modifiers == I.ModifierKeys.Alt && e.SystemKey is I.Key.Up or I.Key.Down or I.Key.Left or I.Key.Right)
            {
                int to = previewTiles.IndexOf(tile) + (e.SystemKey is I.Key.Up or I.Key.Left ? -1 : 1);
                Act(() => MovePreviewAction(item.Key, to));
                e.Handled = true;
            }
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
            if (start is not { } from || e.LeftButton != I.MouseButtonState.Pressed || selected is null ||
                (e.GetPosition(tile) - from).Length < 5) return;
            start = null;
            tile.ReleaseMouseCapture();
            var drag = new ActionDrag(selected, PreviewTarget, item.Key);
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
            if (e.Data.GetData(typeof(ActionDrag)) is not ActionDrag drag || !ReferenceEquals(drag.Bar, selected) ||
                drag.Target != PreviewTarget || !previewTiles.Contains(tile)) return;
            int source = previewTiles.FindIndex(t => t.Tag is DockAction a && a.Key == drag.Key);
            if (source < 0) return;
            var at = e.GetPosition(tile);
            bool after = horizontal ? at.X >= tile.ActualWidth / 2 : at.Y >= tile.ActualHeight / 2;
            int slot = previewTiles.IndexOf(tile) + (after ? 1 : 0);
            int to = slot > source ? slot - 1 : slot;
            e.Effects = W.DragDropEffects.Move;
            if (drop) { Act(() => MovePreviewAction(drag.Key, to)); return; }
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
