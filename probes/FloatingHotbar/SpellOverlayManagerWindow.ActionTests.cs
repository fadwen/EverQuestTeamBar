using C=System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal static void TestActionEditor(Action<bool,string> check,string path)
    {
        var manager=new SpellOverlayManagerWindow(path,reviewOnly:true);
        try
        {
            manager.OverlayList.SelectedIndex = 0;
            manager.savedDockButtons=SpellDockTests.Buttons();
            manager.RefreshActionRows();
            check(manager.previewTiles.Count == 4 && C.Grid.GetColumn(manager.previewTiles[1]) == 1 &&
                C.Grid.GetColumnSpan(manager.previewTiles[2]) == 3, "The preview packs compact actions together and list spells across a full row.");
            var before = manager.selected!;
            manager.PreviewPlayer.IsChecked = true;
            check(manager.previewTiles.Count == 2 && manager.previewTiles.All(t => t.Tag is DockAction { Ability: null })
                && ReferenceEquals(manager.selected, before), "Player preview keeps inline sequences and hides NPC spells without editing the column.");
            manager.PreviewNpc.IsChecked = true;
            check(manager.previewTiles.Count == 4 && ReferenceEquals(manager.selected, before), "Preview target switches leave the saved order alone.");
            manager.previewInlineKey = ((DockAction)manager.previewTiles[0].Tag).Key;
            manager.RefreshActionRows();
            manager.PreviewView.SelectedIndex = (int)OverlayButtonView.SpellList;
            check(ActionDocks.Items(manager.selected!)[0].View(null)==OverlayButtonView.SpellList,
                "Changing a sequence's local view updates its own placement.");
            var watch=manager.selected!.Spells[1];
            manager.LinkAbility("second",watch);
            check(manager.selected?.Id=="second" && manager.CurrentRuleIndex==1,"A library action links into the selected character column.");
            manager.SpellAlias.Text="Shared alias";
            manager.PreviewView.SelectedIndex=(int)OverlayButtonView.Compact;
            check(manager.ShowCompactName.Visibility == System.Windows.Visibility.Visible && manager.ShowCompactName.IsChecked == true,
                "Compact placements show names by default.");
            manager.ShowCompactName.IsChecked = false;
            manager.ShowCompactName_Click(manager, new());
            var compactDraft = manager.DraftLibrary();
            SpellOverlayStore.Validate(compactDraft);
            check(compactDraft.Overlays[0].Spells[1].ShowCompactName && !compactDraft.Overlays[1].Spells[1].ShowCompactName,
                "A linked compact label can be hidden in a single column.");
            manager.PreviewView.SelectedIndex=(int)OverlayButtonView.IconOnly;
            check(manager.ShowCompactName.Visibility == System.Windows.Visibility.Collapsed,
                "The compact label option is hidden for icon-only spells.");
            var draft=manager.DraftLibrary();
            SpellOverlayStore.Validate(draft);
            check(draft.Overlays.All(b=>b.Spells[1].Alias=="Shared alias") &&
                draft.Overlays[0].Spells[1].View==OverlayButtonView.SpellList && draft.Overlays[1].Spells[1].View==OverlayButtonView.IconOnly,
                "Editing one linked placement updates both aliases and keeps the other view.");
            manager.ShowActionCooldown.IsChecked=false;
            manager.ShowActionCooldown_Click(manager,new());
            check(manager.DraftLibrary().Overlays.All(b=>!b.Spells[1].ShowCooldown),"Cooldown display preference is shared across linked copies.");
            manager.RemoveSpell_Click(manager,new());
            check(manager.DraftLibrary().Overlays[1].Spells.Length==1 && manager.DraftLibrary().ActionButtons!.Length==3,
                "Removing an action from one column preserves the library and original placement.");
        }
        finally { manager.Close(); }
    }
}
