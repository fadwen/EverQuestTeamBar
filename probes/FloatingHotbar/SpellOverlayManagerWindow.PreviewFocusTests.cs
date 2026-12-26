using W = System.Windows;
using A = System.Windows.Automation;
using P = System.Windows.Automation.Peers;
using C = System.Windows.Controls;
using I = System.Windows.Input;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static void TestPreviewFocus(Action<bool, string> check, string output)
    {
        string path = output + ".focus.json";
        var first = new SpellWatch(111, "First") { ActionId = "first" };
        var second = new SpellWatch(112, "Second") { ActionId = "second" };
        var runa = new SpellOverlayDefinition("runa", "Tank", "Runa", [first, second], PersonaClass: "Shadowknight",
            DockGroups: [new("quick", "Quick", SpellDockSide.Inline, ["invis", "assist"])]);
        var fellwort = new SpellOverlayDefinition("fell", "Support", "Fellwort", [first, second], PersonaClass: "Shaman");
        var dock = new SpellBarContainer("team", "Team", [runa.Id, fellwort.Id]) { DockGroups = SpellDockTests.Groups() };
        var bytes = SpellOverlayStore.Save(path, new(3, [runa, fellwort]) { ActionButtons = [first, second], Containers = [dock] }, null);
        var manager = ColumnTestManager(path);
        try
        {
            manager.savedDockButtons = SpellDockTests.Buttons();
            manager.RefreshActionRows();
            manager.Show();
            manager.UpdateLayout();
            string plate = ColumnControl(fellwort.Id), action = ActionControl(fellwort.Id, "a:first");
            W.FrameworkElement Find(string id) => manager.previewControls[id];
            void Press(W.FrameworkElement element, I.Key key, W.RoutedEvent routed) =>
                element.RaiseEvent(new I.KeyEventArgs(I.Keyboard.PrimaryDevice, W.PresentationSource.FromVisual(manager), 0, key)
                    { RoutedEvent = routed });
            void Undo()
            {
                manager.UndoColumn.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
                manager.UpdateLayout();
            }
            var peer = P.UIElementAutomationPeer.CreatePeerForElement(Find(action));
            check(peer?.GetPattern(P.PatternInterface.Invoke) is A.Provider.IInvokeProvider &&
                peer.GetName().Contains("Fellwort") && peer.GetHelpText().Contains("Delete") &&
                Find(action) != Find(ActionControl(runa.Id, "a:first")),
                "Linked actions expose distinct, named buttons with Invoke and keyboard help.");
            Find(action).Focus();
            Press(Find(action), I.Key.Enter, W.UIElement.KeyDownEvent);
            manager.UpdateLayout();
            check(manager.selected?.Id == fellwort.Id && Find(action).IsKeyboardFocused &&
                A.AutomationProperties.GetItemStatus(Find(action)) == "Selected",
                "Keyboard activation selects the correct placement and restores its focus through a rebuild.");
            void Arrow(string source, I.Key key, string destination, W.FrameworkElement? control = null)
            {
                var tile = control ?? Find(source);
                var args = new I.KeyEventArgs(I.Keyboard.PrimaryDevice, W.PresentationSource.FromVisual(manager), 0, key)
                    { RoutedEvent = W.UIElement.PreviewKeyDownEvent };
                tile.RaiseEvent(args);
                manager.UpdateLayout();
                var next = Find(destination);
                check(args.Handled && next.IsKeyboardFocused && next.FocusVisualStyle == null &&
                    A.AutomationProperties.GetItemStatus(next) == "Selected" && manager.ActionInspector?.IsVisible == true &&
                    (manager.DockLink.ActionTarget == next || next is C.Button button && button.Content == manager.DockLink.ActionTarget),
                    $"Arrow {key} moves focus, selection and the editor link from {source} to {destination}. " +
                    $"Focused: {manager.previewControls.FirstOrDefault(t => t.Value.IsKeyboardFocused).Key}, " +
                    $"editing: {manager.attached?.Source.Value.Id ?? manager.previewSelection?.Key}.");
            }
            string left = ActionControl(runa.Id, "a:first"), lower = ActionControl(runa.Id, "a:second");
            string invis = ActionControl(runa.Id, ActionDocks.ButtonKey("quick", "invis"));
            string assist = ActionControl(runa.Id, ActionDocks.ButtonKey("quick", "assist"));
            Arrow(action, I.Key.Left, left);
            Arrow(left, I.Key.Up, left);
            Arrow(left, I.Key.Down, lower);
            check(manager.selected?.Id == runa.Id && manager.CurrentRuleIndex == 1 && manager.selectedRule?.Rule.Name == "Second",
                "Arrow selection changes the edited spell in the intended character column.");
            // From the full-width row the center compact tile is directly below.
            Arrow(lower, I.Key.Down, assist);
            Arrow(assist, I.Key.Left, invis);
            Arrow(invis, I.Key.Right, assist);
            check(manager.attached?.Source.Value.Id == "assist" && manager.attached.Fields.LabelField.Text == "Assist",
                "Moving across compact actions opens the neighboring saved button.");
            var timing = (ActionRepeatFields)manager.attached!.Fields.Repeat!;
            timing.AllowRepeat.Focus();
            timing.AllowRepeat.IsChecked = false;
            check(manager.attached.Pending && manager.PreviewPane.IsEnabled, "Changing a checkbox leaves arrow navigation available.");
            Arrow(assist, I.Key.Left, invis, timing.AllowRepeat);
            Arrow(invis, I.Key.Up, lower);
            Arrow(lower, I.Key.Up, left);
            Arrow(left, I.Key.Right, action);
            check(manager.attached == null && manager.selected?.Id == fellwort.Id && manager.CurrentRuleIndex == 0 && !manager.dirty,
                "Returning to the linked spell restores its inspector without changing or reordering the dock.");
            manager.MovePreviewAction("a:first", 1);
            var moved = Find(action);
            check(moved.IsKeyboardFocused && manager.previewTiles[1] == moved, "Moving a linked spell keeps its own tile focused.");
            Press(moved, I.Key.Delete, W.UIElement.KeyDownEvent);
            manager.UpdateLayout();
            check(!manager.previewControls.ContainsKey(action) && manager.UndoColumn.IsKeyboardFocused &&
                manager.previewControls.ContainsKey(ActionControl(runa.Id, "a:first")),
                "Delete removes only the focused placement and puts Undo within immediate reach.");
            Undo();
            check(manager.previewTiles[1] == Find(action) && Find(action).IsKeyboardFocused,
                "Undo restores the action at its latest position and returns focus to it.");
            Press(moved, I.Key.Delete, W.UIElement.KeyDownEvent);
            check(manager.lastActionUndo == null && manager.previewControls.ContainsKey(action),
                "A stale tile cannot remove actions after a rebuild.");
            check(!manager.previewControls.ContainsKey("remove:" + fellwort.Id),
                "There is no removal button after the nameplate in the preview's Tab order.");
            Find(plate).Focus();
            Press(Find(plate), I.Key.Delete, W.UIElement.PreviewKeyDownEvent);
            check(!manager.columnTiles.ContainsKey(fellwort.Id) && manager.UndoColumn.IsKeyboardFocused,
                "Delete on the nameplate detaches only that column and focuses Undo.");
            Undo();
            check(Find(plate).IsKeyboardFocused && manager.SelectedContainer!.BarIds.SequenceEqual(dock.BarIds),
                "Undo returns the column to its previous position and focus to its header.");

            string shared = "shared:team:emergency:heal";
            Find(shared).Focus();
            Arrow(shared, I.Key.Down, "shared:team:emergency:cure");
            check(manager.attached is { SharedDock: true, Source.Value.Id: "cure" },
                "Moving within an edge group opens the neighboring shared action.");
            manager.attached!.Fields.LabelField.Text = "Group cure";
            Arrow("shared:team:emergency:cure", I.Key.Up, shared);
            Press(Find(shared), I.Key.Delete, W.UIElement.PreviewKeyDownEvent);
            check(!manager.previewControls.ContainsKey(shared) && manager.UndoColumn.IsKeyboardFocused,
                "Shared buttons support the same local removal without deleting saved actions.");
            Undo();
            check(Find(shared).IsKeyboardFocused && File.ReadAllBytes(path).SequenceEqual(bytes),
                "Undo restores focus inside the shared group without writing review data.");
            manager.savedDockButtons = manager.savedDockButtons.Where(b => b.Value.Id != "heal").ToArray();
            manager.RefreshDockButtonViews();
            manager.UpdateLayout();
            check(A.AutomationProperties.GetName(Find(shared)) == "Missing button on Right Dock",
                "A missing action keeps its position and identifies the owning edge.");
            Find(shared).Focus();
            Press(Find(shared), I.Key.Delete, W.UIElement.PreviewKeyDownEvent);
            check(!manager.previewControls.ContainsKey(shared) && manager.UndoColumn.IsKeyboardFocused,
                "A missing button can be removed directly without a group settings panel.");
            Undo();
            check(!manager.previewControls.ContainsKey(shared) && manager.lastActionUndo != null,
                "Undo cannot reintroduce a missing saved button.");
            manager.savedDockButtons = SpellDockTests.Buttons();
            Undo();
            check(Find(shared).IsKeyboardFocused, "Undo works again when the library returns.");
        }
        finally { manager.Close(); }
    }
}
