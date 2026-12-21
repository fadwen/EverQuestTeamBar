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
        var runa = new SpellOverlayDefinition("runa", "Tank", "Runa", [first, second], PersonaClass: "Shadowknight");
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
            check(((C.Button)Find(plate)).TabIndex < ((C.Button)Find("remove:" + fellwort.Id)).TabIndex,
                "The nameplate precedes its remove button in the header's local Tab order.");
            Find(plate).Focus();
            Press(Find(plate), I.Key.Delete, W.UIElement.PreviewKeyDownEvent);
            check(!manager.columnTiles.ContainsKey(fellwort.Id) && manager.UndoColumn.IsKeyboardFocused,
                "Delete on the nameplate detaches only that column and focuses Undo.");
            Undo();
            check(Find(plate).IsKeyboardFocused && manager.SelectedContainer!.BarIds.SequenceEqual(dock.BarIds),
                "Undo returns the column to its previous position and focus to its header.");

            string shared = "shared:team:emergency:heal";
            Find(shared).Focus();
            Press(Find(shared), I.Key.Delete, W.UIElement.PreviewKeyDownEvent);
            check(!manager.previewControls.ContainsKey(shared) && manager.UndoColumn.IsKeyboardFocused,
                "Shared buttons support the same local removal without deleting saved actions.");
            Undo();
            check(Find(shared).IsKeyboardFocused && File.ReadAllBytes(path).SequenceEqual(bytes),
                "Undo restores focus inside the shared group without writing review data.");
        }
        finally { manager.Close(); }
    }
}
