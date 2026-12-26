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
            var sample = manager.savedDockButtons[0];
            manager.savedDockButtons[0] = sample with { Value = sample.Value with
                { Icon = "swords", Cooldown = new("Fellwort", SpellTargetKind.AlternateAbility, 747, "Visage") } };
            manager.RefreshActionRows();
            check(manager.previewTiles.Count == 4 && C.Grid.GetColumn(manager.previewTiles[1]) == 1 &&
                C.Grid.GetColumnSpan(manager.previewTiles[2]) == 3, "The preview packs compact actions together and list spells across a full row.");
            var saved = manager.savedDockButtons[0].Value;
            var theme = manager.previewTheme;
            var border = new C.Border();
            SpellOverlayWindow.SpellTile? savedTile = null;
            border.Child = SpellOverlayWindow.SavedFace(border, theme, saved.Label, saved.Icon, saved.Cooldown,
                OverlayButtonView.Compact, PreviewBrush(theme.Text), (_, face) => savedTile = face);
            var spell = ((DockAction)manager.previewTiles[1].Tag).Ability!;
            var spellTile = SpellOverlayWindow.BuildSpellTile(theme, manager.selected!,
                new WatchedSpellRow(1, spell, "Preview", null, spell.IconId), spell, false, null);
            var faces = new[] { savedTile!, spellTile };
            foreach (var face in faces) face.SetTimer(134);
            var timers = faces.Select(t => t.Time).ToArray();
            check(faces.All(t => t.ReadyMark.Visibility == System.Windows.Visibility.Collapsed && t.Time.Text == "2:14") &&
                faces[0].Icon.Opacity == faces[1].Icon.Opacity &&
                timers.All(t => t.Parent is C.StackPanel panel && panel.Children[0] == t &&
                    t.FontSize == 10 && t.FontFamily.Source == "Consolas") && timers[0].Foreground.ToString() == timers[1].Foreground.ToString(),
                "Saved AA and spell cooldowns use the same timer position, color and icon dimming.");
            foreach (var face in faces) face.SetTimer(0);
            check(faces.All(t => t.ReadyMark.Visibility == System.Windows.Visibility.Visible) &&
                OverlayTestControls(manager.previewTiles[0]).OfType<C.Border>().Any(b =>
                    System.Windows.Automation.AutomationProperties.GetName(b) == "Ready" && b.Visibility == System.Windows.Visibility.Visible),
                "Expired cooldowns and the default saved-button preview show a ready mark.");
            var before = manager.selected!;
            manager.PreviewPlayer.IsChecked = true;
            check(manager.previewTiles.Count == 2 && manager.previewTiles.All(t => t.Tag is DockAction { Ability: null })
                && ReferenceEquals(manager.selected, before), "Player preview keeps inline sequences and hides NPC spells without editing the column.");
            manager.PreviewNpc.IsChecked = true;
            check(manager.previewTiles.Count == 4 && ReferenceEquals(manager.selected, before), "Preview target switches leave the saved order alone.");
            manager.previewInlineKey = ((DockAction)manager.previewTiles[0].Tag).Key;
            manager.RefreshActionRows();
            manager.AbilityPanel.PreviewView.SelectedIndex = (int)OverlayButtonView.SpellList;
            check(ActionDocks.Items(manager.selected!)[0].View(null)==OverlayButtonView.SpellList,
                "Changing a sequence's local view updates its own placement.");
            var watch=manager.selected!.Spells[1];
            manager.LinkAbility("second",watch);
            check(manager.selected?.Id=="second" && manager.CurrentRuleIndex==1,"A library action links into the selected character column.");
            manager.AbilityPanel.SpellAlias.Text="Shared alias";
            manager.AbilityPanel.PreviewView.SelectedIndex=(int)OverlayButtonView.Compact;
            check(manager.AbilityPanel.ShowCompactName.Visibility == System.Windows.Visibility.Visible && manager.AbilityPanel.ShowCompactName.IsChecked == true,
                "Compact placements show names by default.");
            manager.AbilityPanel.ShowCompactName.IsChecked = false;
            manager.AbilityPanel.ShowCompactName_Click(manager, new());
            check(manager.AbilityPanel.SpellAliasPanel.Visibility == System.Windows.Visibility.Collapsed && manager.AbilityPanel.SpellAlias.Text == "Shared alias",
                "Hiding a compact name hides the alias field without clearing the shared alias.");
            var compactDraft = manager.DraftLibrary();
            SpellOverlayStore.Validate(compactDraft);
            check(compactDraft.Overlays[0].Spells[1].ShowCompactName && !compactDraft.Overlays[1].Spells[1].ShowCompactName,
                "A linked compact label can be hidden in a single column.");
            manager.AbilityPanel.PreviewView.SelectedIndex=(int)OverlayButtonView.IconOnly;
            check(manager.AbilityPanel.ShowCompactName.Visibility == System.Windows.Visibility.Collapsed,
                "The compact label option is hidden for icon-only spells.");
            var draft=manager.DraftLibrary();
            SpellOverlayStore.Validate(draft);
            check(draft.Overlays.All(b=>b.Spells[1].Alias=="Shared alias") &&
                draft.Overlays[0].Spells[1].View==OverlayButtonView.SpellList && draft.Overlays[1].Spells[1].View==OverlayButtonView.IconOnly,
                "Editing one linked placement updates both aliases and keeps the other view.");
            manager.AbilityPanel.ShowActionCooldown.IsChecked=false;
            manager.AbilityPanel.ShowActionCooldown_Click(manager,new());
            check(manager.DraftLibrary().Overlays.All(b=>!b.Spells[1].ShowCooldown),"Cooldown display preference is shared across linked copies.");
            manager.RemoveSpell_Click(manager,new());
            check(manager.DraftLibrary().Overlays[1].Spells.Length==1 && manager.DraftLibrary().ActionButtons!.Length==3,
                "Removing an action from one column preserves the library and original placement.");
        }
        finally { manager.Close(); }
    }
}
