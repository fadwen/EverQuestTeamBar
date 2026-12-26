using M = System.Windows.Media;
using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private C.Button AddColumnAction(SpellOverlayDefinition bar)
    {
        var add = PreviewAddButton("Add action for " + bar.CharacterPersona, AddActionControl(bar.Id), false, () =>
        {
            if (selected?.Id != bar.Id) SelectPreviewColumn(bar.Id, ColumnView.Actions);
            if (selected?.Id != bar.Id) return;
            var group = selected.DockGroups?.FirstOrDefault(g => g.Side == SpellDockSide.Inline);
            OpenActionPicker(null, null, selected.Id, SpellDockSide.Inline, group?.Id, null, 0, false, null);
        });
        add.Margin = new(1,3,1,1);
        add.LayoutTransform = previewAddScale;
        add.HorizontalAlignment = W.HorizontalAlignment.Left;
        return add;
    }

    private C.Button PreviewAddButton(string name, string id, bool edge, Action open)
    {
        var add = SpellOverlayWindow.CreateAddButton(previewTheme, name, edge);
        RegisterPreviewControl(add, id);
        add.Click += (_, e) =>
        {
            // A row or column control is nested inside a clickable group.
            e.Handled = true;
            if (!add.IsEnabled || !add.IsDescendantOf(ActionRows)) return;
            Act(() =>
            {
                if (LeaveAttached() && FlushAutoSave()) open();
            });
        };
        return add;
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
        return bar.Spells.Length >= 24 ? "This column already has 24 spells, AAs or items." : null;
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
        SelectPreviewColumn(updated.Id, ColumnView.Actions);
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

    internal sealed record TimerOption(string Label, SlowTracking? Value);
    private (string? Column, int Source, int Id)? newTimerOwner;
    private SpellTargetKind NewActionTarget => FixedPickerTarget ?? (AddTargetChoice.SelectedIndex == 2
        ? SpellTargetKind.Cooldown : AddTargetChoice.SelectedIndex == 1 ? SpellTargetKind.Player : SpellTargetKind.Npc);

    // New buttons and saved actions use the same choices. Owned passive ranks
    // only add a timer option, never an activation or shortcut.
    internal static TimerOption[] SlowTimerOptions(SpellWatch? rule, SpellOverlayCatalog? spellCatalog, AbilitySnapshot editorAbilities)
    {
        if (rule == null || rule.Target is SpellTargetKind.Item or SpellTargetKind.Player) return [];
        var slow = spellCatalog?.SlowEffect(rule);
        if (slow == null && rule.TrackSlow == null) return [];
        bool direct = !rule.TimerOnly && slow?.SpellId == rule.SpellId && rule.Alternatives is not { Length: > 0 };
        var options = new List<TimerOption>();
        if (!direct) options.Add(new(rule.TimerOnly ? "No target timer" : "Use spell settings", null));
        if (slow != null || rule.TrackSlow == SlowTracking.Slow)
            options.Add(new("Slow duration", direct && rule.TrackSlow != SlowTracking.Slow ? null : SlowTracking.Slow));
        if (rule.TrackSlow == SlowTracking.LanguidBite ||
            slow != null && editorAbilities.HasLanguidBite && spellCatalog?.LanguidBiteEffect() != null)
            options.Add(new("Languid Bite Bleed", SlowTracking.LanguidBite));
        return options.Count > 1 || rule.TrackSlow != null ? options.ToArray() : [];
    }
    private void UpdateNewSlowTimer()
    {
        if (!initialized || choosingAlternative || SearchResults.SelectedItem is not SpellSearchChoice candidate)
        {
            NewSlowTimerPanel.Visibility = W.Visibility.Collapsed;
            return;
        }
        var owner = (selected?.Id, SpellSourceChoice.SelectedIndex, candidate.Id);
        var prior = newTimerOwner == owner ? NewSlowTimerChoice.SelectedItem as TimerOption : null;
        newTimerOwner = owner;
        var options = SlowTimerOptions(new(candidate.Id, candidate.Name, NewActionTarget), spellCatalog, editorAbilities);
        NewSlowTimerPanel.Visibility = options.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
        NewSlowTimerChoice.ItemsSource = options;
        NewSlowTimerChoice.SelectedItem = options.FirstOrDefault(o => o.Label == prior?.Label)
            ?? options.FirstOrDefault(o => o.Label == "Slow duration") ?? options.FirstOrDefault();
    }

    private FloatingTheme previewTheme = FloatingThemes.ForAppTheme(AppearanceTheme.Dark);
    private SpellTargetKind PreviewTarget => PreviewAlways.IsChecked == true ? SpellTargetKind.Cooldown :
        PreviewPlayer.IsChecked == true ? SpellTargetKind.Player : SpellTargetKind.Npc;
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
        if (SpellSourceChoice.SelectedIndex == GemSource) AddTargetChoice.SelectedIndex = PreviewSection;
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
        if (icon is null && IsSpell(spell.Target))
        {
            if (selected?.Id == bar.Id) icon = spellSource?.Records?.GetValueOrDefault(spell.SpellId)?.Icon;
            else if (previewIcons.TryGetValue((bar.Character, spell.SpellId), out int cached)) icon = cached;
        }
        var sample = new WatchedSpellRow(priority, spell, "Preview", null, icon);
        var face = SpellOverlayWindow.BuildSpellTile<PreviewTile>(previewTheme, bar, sample, spell, false, spellIcons.Get(icon, spell.Target));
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
        var tile = new PreviewTile { MinHeight = tight ? 34 : 43, Padding = new(tight ? 3 : 5),
            Margin = tight ? new(0,0,2,2) : new(0,0,4,5), BorderThickness = new(1), CornerRadius = new(5),
            Background = PreviewBrush(previewTheme.Button), BorderBrush = PreviewBrush(previewTheme.ButtonBorder) };
        var face = SpellOverlayWindow.SavedFace(tile, previewTheme, button?.Label ?? "Missing button",
            button?.Icon, button?.Cooldown, view, PreviewBrush(previewTheme.Text), PreviewReuse, tight);
        if (button?.TrackedEffect is not null)
        {
            var panel = new C.DockPanel();
            var timer = new C.TextBlock { Text = "—", Foreground = PreviewBrush(previewTheme.Accent), FontSize = 11, HorizontalAlignment = W.HorizontalAlignment.Center };
            C.DockPanel.SetDock(timer, view == OverlayButtonView.SpellList ? C.Dock.Right : C.Dock.Bottom);
            panel.Children.Add(timer); panel.Children.Add(face); face = panel;
        }
        tile.Child = face;
        return tile;
    }
    private void PreviewView_Changed(object sender, C.SelectionChangedEventArgs e)
    {
        if (syncingPreview || loading || selected is null || AbilityPanel.PreviewView.SelectedIndex < 0 || previewSelection is not { } item) return;
        var updated = ActionDocks.SetView(selected, item, (OverlayButtonView)AbilityPanel.PreviewView.SelectedIndex);
        Replace(updated);
        if (item.Ability is null) previewInlineKey = item.Key;
        else RefreshRules(item.Index);
        LoadDockEditor();
    }


    private void RemovePreviewPlacement(SpellOverlayDefinition owner, DockAction item) =>
        RemoveFromPreview(ActionControl(owner.Id, item.Key), () =>
    {
        SelectPreviewColumn(owner.Id, ColumnView.Actions);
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
        tile.ToolTip += "\nEnter to edit · Arrows to select · Alt + arrows to reorder · Delete to remove from this column";
        W.Automation.AutomationProperties.SetHelpText(tile, tile.ToolTip.ToString());
        var normal = tile.BorderBrush;
        tile.MouseEnter += (_, _) => tile.BorderBrush = PreviewBrush(previewTheme.Accent);
        tile.MouseLeave += (_, _) => { if (!tile.IsKeyboardFocused) tile.BorderBrush = normal; };
        tile.GotKeyboardFocus += (_, _) => tile.BorderBrush = PreviewBrush(previewTheme.Accent);
        tile.LostKeyboardFocus += (_, _) => tile.BorderBrush = normal;
        void Edit() => Act(() =>
        {
            if (!tile.IsEnabled || !tile.IsDescendantOf(ActionRows) || !LeaveAttached()) return;
            SelectPreviewColumn(owner.Id, ColumnView.Actions);
            if (selected?.Id != owner.Id) return;
            previewInlineKey = item.Ability is null ? item.Key : null;
            SelectRule(item.Index, PreviewTarget == SpellTargetKind.Player ? "Player" : "NPC");
            ShowConfigure();
            RefreshActionRows();
            FocusPreview(id);
            if (item.Placement is { } placement) OpenAttached(item.Group!, placement.ButtonId);
        });
        tile.Edit = Edit;
        if (item.Ability != null || PreviewSaved(item) != null)
            RegisterPreviewAction(tile, owner, Edit);
        void MoveHere(string key, int index)
        {
            if (!tile.IsEnabled || !tile.IsDescendantOf(ActionRows) || index < 0 || index >= tiles.Count) return;
            SelectPreviewColumn(owner.Id, ColumnView.Actions);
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
