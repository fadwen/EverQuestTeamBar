using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void AddTestColumn()
    {
        if (definitions.Count >= SpellOverlayStore.MaxOverlays) throw new InvalidOperationException($"Use up to {SpellOverlayStore.MaxOverlays} columns.");
        var client = detected.FirstOrDefault(c => c.Character.Name == selected?.Character) ?? detected.FirstOrDefault();
        string? persona = client?.Character.Class ?? selected?.PersonaClass;
        var definition = new SpellOverlayDefinition(Guid.NewGuid().ToString("N"), persona is null ? "Target spells" : persona + " Bar",
            client?.Character.Name ?? selected?.Character ?? "", [], PersonaClass: persona);
        columnView = ColumnView.Settings;
        definitions.Add(definition); OverlayList.SelectedItem = definition; Dirty();
    }
    private void TestColumnWorkflow(Action<bool, string> check, string output)
    {
        void Hit(C.Button button)
        {
            button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));
            UpdateLayout();
        }
        C.Button Command(string label) => OverlayTestControls(PickerBody).OfType<C.Button>().Single(b => b.Content as string == label);
        void Set(C.CheckBox option, bool on)
        {
            option.IsChecked = on;
            option.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
            UpdateLayout();
        }
        C.CheckBox Persona(string name) => OverlayTestControls(ColumnPersonas).OfType<C.CheckBox>()
            .Single(b => b.Content as string == name);
        void Existing(string id)
        {
            Hit(AddPreviewColumn);
            OverlayTestControls(PickerBody).OfType<C.RadioButton>().Single(b => b.Content as string == "Existing column").IsChecked = true;
            UpdateLayout();
            var choices = OverlayTestControls(PickerBody).OfType<C.ComboBox>().Single();
            var option = choices.Items.OfType<ColumnOption>().Single(item => item.Bar.Id == id);
            choices.SelectedItem = option;
            UpdateLayout();
            check(OverlayTestControls(choices).OfType<C.TextBlock>().Any(t => t.Text == option.Label),
                "The selected column name is visible in the closed picker.");
        }
        var original = SelectedContainer!;
        var shaman = definitions.Single(b => b.Id == "bar2");
        var keys = ActionDocks.Items(shaman).Select(item => item.Key).ToArray();
        var count = definitions.Count;
        var target = original.BarIds;
        check(ColumnTools.IsVisible && AddPreviewColumn.IsVisible && ColumnPicker.IsVisible
            && ActionRows.IsVisible && columnTiles.Count == target.Length && Command("Add to this dock").IsEnabled,
            "The right-edge picker previews a new character without modifying the dock.");
        CloseColumnTools();
        check(definitions.Count == count && original == SelectedContainer, "Cancel leaves no new column or placement.");
        Hit(AddPreviewColumn);
        Hit(Command("Add to this dock"));
        var added = selected!;
        check(added.UseDockNameplates && SelectedContainer!.BarIds.Last() == added.Id && BarSettingsPanel.IsVisible
            && definitions.Count == count + 1 && !ColumnTools.IsVisible, "New columns inherit dock defaults and open in the column inspector.");
        Set(UseDockNameplates, false);
        columnTargetNameplateInput.IsChecked = false;
        check(!selected!.UseDockNameplates && !selected.ShowTargetNameplate, "A local nameplate override is independent of the dock.");
        Set(UseDockNameplates, true);
        Hit(DockCrumb);
        Set(OverlayTestControls(containerBody).OfType<C.CheckBox>().Single(b => b.Content as string == "Show target nameplate"), false);
        check(!SpellContainers.Active(DraftLibrary()).Single(b => b.Id == added.Id).ShowTargetNameplate
            && SpellContainers.Active(DraftLibrary()).Single(b => b.Id == shaman.Id).ShowTargetNameplate,
            "Preview and runtime project dock defaults without overwriting existing column appearance.");
        RemoveContainerBar(added.Id);
        SelectPreviewColumn(shaman.Id);
        UpdateLayout();
        OverlayTestControls(ColumnPersonas).OfType<C.Expander>().Single().IsExpanded = true;
        UpdateLayout();
        Set(Persona("Bard"), true);
        check(selected!.MatchesPersona("Bard") && selected.MatchesPersona("Shaman") && !selected.MatchesPersona("Cleric"),
            "Two personas can use one column without enabling every class.");
        Set(Persona("Any class"), true);
        check(Identity.Classes.All(selected!.MatchesPersona) && !selected.MatchesPersona(null), "Any class still requires a known persona.");
        Set(Persona("Shaman"), true);
        Set(Persona("Bard"), true);
        OverlayTestControls(ColumnPersonas).OfType<C.Expander>().Single().IsExpanded = false;
        CommitColumnWidth(shaman.Id, 422);
        Hit(MoveColumnRight);
        check(SelectedContainer!.BarIds[1] == shaman.Id && selected?.Width == 422, "Column move and width commands retain their selection.");
        var ids = SelectedContainer.BarIds;
        Hit(OverlayTestControls(PlacedTools).OfType<C.Button>().Single(b => Equals(b.Content, "Remove from this dock")));
        check(UndoPanel.IsVisible && !SelectedContainer!.BarIds.Contains(shaman.Id) && definitions.Any(b => b.Id == shaman.Id),
            "Removal from column settings offers Undo and keeps the saved column.");
        GroupEditorTests.Screenshot((W.FrameworkElement)Content, output + ".removed.png");
        Hit(UndoColumn);
        check(!UndoPanel.IsVisible && SelectedContainer!.BarIds.SequenceEqual(ids)
            && ActionDocks.Items(definitions.Single(b => b.Id == shaman.Id)).Select(a => a.Key).SequenceEqual(keys),
            "Undo returns the exact original placement, order and action IDs.");
        CreateContainer();
        string second = SelectedContainer!.Id;
        Existing(shaman.Id);
        check(Command("Move from " + original.Name).IsVisible && Command("Duplicate column").IsVisible
            && !SelectedContainer.BarIds.Any(), "An already placed selection offers explicit move or linked duplication.");
        GroupEditorTests.Screenshot((W.FrameworkElement)Content, output + ".existing.png");
        Hit(Command("Move from " + original.Name));
        check(selected?.Id == shaman.Id && SelectedContainer!.BarIds.Single() == shaman.Id
            && definitions.Count == count + 1, "Move retains the saved column identity.");
        OpenContainerSettings(containers.Single(c => c.Id == original.Id));
        Existing(shaman.Id);
        bool asked = false;
        ConfirmColumnMove = (_, _) => { asked = true; return false; };
        Hit(Command("Move from " + containers.Single(c => c.Id == second).Name));
        check(asked && containers.Single(c => c.Id == second).BarIds.Single() == shaman.Id && ColumnTools.IsVisible,
            "Cancelling the last-column move leaves both docks intact.");
        Hit(Command("Duplicate column"));
        var copy = selected!;
        check(copy.Id != shaman.Id && copy.Spells.Select(w => w.ActionId).SequenceEqual(shaman.Spells.Select(w => w.ActionId))
            && containers.Single(c => c.Id == second).BarIds.Single() == shaman.Id,
            "The duplicate picker retains links and never steals the source placement.");
        Hit(DockCrumb);
        containerList.SelectedItem = containerList.Items.OfType<SharedGroupsLink>().Single(row => row.Side == SpellDockSide.Bottom);
        check(SelectedDock?.Id == "support" && dockSideChoice == null && !DockInspector.IsVisible,
            "The bottom edge is selected without a control to relocate its group.");
        var snapshot = DraftLibrary();
        string file = output + ".columns-reopened.json";
        SpellOverlayStore.Save(file, snapshot, null);
        var restored = SpellOverlayStore.Load(file).Library;
        var restoredDock = restored.Containers!.Single(c => c.Id == original.Id);
        check(restoredDock.BarIds.SequenceEqual(SelectedContainer!.BarIds) && restoredDock.DockGroups![0].Side == SpellDockSide.Bottom
            && restored.Overlays.Single(b => b.Id == copy.Id) is { Width: 422, VisibleClasses.Length: 2 } loaded
            && loaded.MatchesPersona("Bard") && loaded.MatchesPersona("Shaman") && !loaded.MatchesPersona("Warrior"),
            "A fresh read preserves column order, widths, persona choices, and the side of shared controls.");
        Existing(added.Id);
        Hit(Command("Add to this dock"));
        check(selected?.Id == added.Id && !UndoPanel.IsVisible, "Re-adding an unplaced column reuses it without creating another copy.");
    }
}
