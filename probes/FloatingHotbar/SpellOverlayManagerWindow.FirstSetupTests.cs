using A = System.Windows.Automation;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using W = System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static void TestFirstDock(Action<bool,string> check, string output)
    {
        // File-backed setup with the real inspectors, no game discovery, timers or live windows.
        string folder = Directory.CreateDirectory(output + ".first").FullName;
        string path = Path.Combine(folder, "docks.json"), profile = Path.Combine(folder, "team.json");
        var team = new TeamDefinition(1, [new("fellwort","Fellwort"), new("runa","Runa"), new("alder","Alder")], [], []);
        TeamEditing.Save(profile, team, []);
        var bytes = SpellOverlayStore.Save(path, new(3, []) { ActionButtons = [], Containers = [] }, null);
        var m = new SpellOverlayManagerWindow(path, userSettings: new MemoryUserSettingsStore())
        {
            ButtonProfile = () => profile, ReadDockButtons = () => StandaloneButtons.Load(profile),
            overlaysHidden = true, runtimeInitialized = true,
            DiscoverCharacters = () => new([], []),
            MinWidth = 0, MinHeight = 0, Width = 1180, Height = 760
        };
        try
        {
            void Hit(C.Button button)
            {
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));
                m.UpdateLayout();
            }
            T Find<T>(W.DependencyObject host, string name) where T:W.FrameworkElement =>
                OverlayTestControls(host).OfType<T>().Single(c => A.AutomationProperties.GetName(c) == name);
            void Pick(string name) => Hit(Find<C.Button>(m.AddContent, name));
            void Capture(string name) => GroupEditorTests.Screenshot((W.FrameworkElement)m.Content, output + "." + name + ".png");
            PersonaKeyAccordion Row(string name) => m.SetupCharacters.Children.OfType<PersonaKeyAccordion>().Single(r => r.Character == name);
            C.CheckBox Choice(string name) => Find<C.CheckBox>(Row(name), name);
            void Choose(string name, bool checkIt = true)
            {
                Choice(name).IsChecked = checkIt;
                m.UpdateLayout();
            }
            bool ShowsNameplates(params string[] names) => m.SetupNameplates.Children.Count == names.Length &&
                OverlayTestControls(m.SetupNameplates).OfType<C.TextBlock>().Select(t => t.Text).Where(names.Contains).SequenceEqual(names);
            bool SetupOnly() => m.DockStarter.IsVisible && m.FirstDockInspector.IsVisible && !m.Editor.IsVisible && !m.DockSettingsToggle.IsVisible &&
                !m.DockInspector.IsVisible && !m.PreviewHeader.IsVisible && !m.containerList.Items.OfType<SharedGroupsLink>().Any() &&
                !OverlayTestControls(m.DockStarter).OfType<C.Button>().Any(b => b.IsVisible && b.Content is "+ Add shared controls" or "+ Group");
            m.Show();
            m.Dispatcher.Invoke(W.Threading.DispatcherPriority.Loaded, new Action(() => { }));
            m.runtimeInitialized = false;
            m.detected = SpellDockTests.Clients();
            m.RefreshColumnAvailability();
            m.UpdateLayout();
            check(SetupOnly() && team.Characters.All(c => Choice(c.Name).IsChecked == false) && ShowsNameplates() &&
                !m.NextDockButton.IsEnabled && m.containers.Count == 0 && !m.dirty && File.ReadAllBytes(path).SequenceEqual(bytes),
                "The first dock starts with saved and detected characters, no settings or shared controls, and no placeholder dock.");
            Hit(m.SavedColumnsToggle);
            var escape = new W.Input.KeyEventArgs(W.Input.Keyboard.PrimaryDevice, W.PresentationSource.FromVisual(m), 0, W.Input.Key.Escape)
                { RoutedEvent = W.UIElement.KeyDownEvent };
            m.CloseColumnToolsButton.RaiseEvent(escape);
            check(escape.Handled && m.SavedColumnsToggle.IsKeyboardFocused && !m.ColumnTools.IsVisible,
                "Escape closes the empty saved-column panel and restores keyboard focus.");
            Capture("first-dock");
            Choose("Fellwort");
            check(SetupOnly() && ShowsNameplates("Fellwort") && m.NextDockButton.IsEnabled && m.definitions.Count == 0,
                "Checking a character previews their nameplate before creating a column.");
            var shaman = Row("Fellwort");
            var any = Find<C.CheckBox>(shaman, "Any class");
            check(shaman.IsExpanded && any.IsChecked == true &&
                OverlayTestControls(shaman.PersonaRows).OfType<C.CheckBox>().Count() == Identity.Classes.Length,
                "Checking a character expands a bar name and grid of all personas with Any class enabled.");
            Find<C.TextBox>(shaman, "Bar name").Text = "Support";
            var main = Find<C.CheckBox>(shaman, "Shaman");
            var alternate = Find<C.CheckBox>(shaman, "Cleric");
            main.IsChecked = true;
            alternate.IsChecked = true;
            check(any.IsChecked == false && main.IsChecked == true && alternate.IsChecked == true,
                "Multiple personas can share one bar without Any class.");
            any.IsChecked = true;
            check(main.IsChecked == false && alternate.IsChecked == false, "Any class clears individual selections.");
            main.IsChecked = true;
            alternate.IsChecked = true;
            m.UpdateLayout();
            Capture("first-column");
            Choose("Fellwort", false);
            check(ShowsNameplates() && !m.NextDockButton.IsEnabled, "Removing the last check clears the preview and disables creation.");
            Choose("Fellwort");
            check(main.IsChecked == true && alternate.IsChecked == true && Find<C.TextBox>(shaman, "Bar name").Text == "Support",
                "Unchecking and rechecking a character in the same setup retains edits.");
            shaman.IsExpanded = false;
            Choose("Runa");
            Find<C.TextBox>(Row("Runa"), "Bar name").Text = "Tank";
            Row("Runa").IsExpanded = false;
            m.detected = [.. SpellDockTests.Clients(), new(303, 3003, 33, 0, new("Alder", 2, 130)), new(404, 4004, 44, 0, new("Birch", 1, 130))];
            m.RefreshColumnAvailability();
            m.UpdateLayout();
            check(Choice("Birch").IsChecked == false && Choice("Fellwort").IsChecked == true && Choice("Runa").IsChecked == true &&
                ShowsNameplates("Fellwort", "Runa"), "Newly detected characters appear without changing the draft selection.");
            Choose("Alder");
            Find<C.TextBox>(Row("Alder"), "Bar name").Text = "Heals";
            Find<C.CheckBox>(Row("Alder"), "Cleric").IsChecked = true;
            m.UpdateLayout();
            check(SetupOnly() && ShowsNameplates("Fellwort", "Runa", "Alder") && m.definitions.Count == 0 && m.containers.Count == 0 &&
                m.FlushAutoSave() && !m.dirty, "Autosaving the setup does not create live columns.");
            var draft = SpellOverlayStore.Load(path).Library;
            check(draft.Overlays.Length == 0 && draft.Containers!.Length == 0 &&
                draft.DockSetups![""].Select(c => c.Name).SequenceEqual(["Support","Tank","Heals"]) &&
                draft.DockSetups[""][0].Personas.ToHashSet().SetEquals(["Shaman","Cleric"]) &&
                draft.DockSetups[""][1].Personas.Length == 0, "The setup on disk includes names, order, and filters.");
            m.UpdateLayout();
            Capture("first-characters");
            var reopened = new SpellOverlayManagerWindow(path, reviewOnly: true);
            try
            {
                reopened.Show();
                reopened.UpdateLayout();
                var restored = reopened.SetupCharacters.Children.OfType<PersonaKeyAccordion>().Single(r => r.Character == "Fellwort");
                restored.IsExpanded = true;
                reopened.UpdateLayout();
                check(reopened.setupSelection.SequenceEqual(["Fellwort", "Runa", "Alder"]) &&
                    reopened.SetupNameplates.Children.Count == 3 && reopened.containers.Count == 0 &&
                    Find<C.TextBox>(restored, "Bar name").Text == "Support" &&
                    Find<C.CheckBox>(restored, "Cleric").IsChecked == true &&
                    Find<C.CheckBox>(restored, "Shaman").IsChecked == true &&
                    Find<C.CheckBox>(restored, "Any class").IsChecked == false && !reopened.dirty,
                    "A fresh editor restores the three draft columns, names and multiple persona choices from disk.");
            }
            finally { reopened.Close(); }
            check(m.SetupNameplates.Children.Cast<W.FrameworkElement>()
                .Select(c => c.TranslatePoint(new W.Point(), m.SetupNameplates).Y).Distinct().Count() == 1,
                "The setup preview uses the same left-to-right row as the created dock.");
            Choose("Birch");
            check(m.SetupScroll.ScrollableWidth > 0 && ShowsNameplates("Fellwort", "Runa", "Alder", "Birch"),
                "Longer rows can scroll without wrapping the dock or shrinking the text further.");
            Choose("Birch", false);
            Hit(m.NextDockButton);
            check(m.DockInspectorBody.IsVisible && m.DockSettingsToggle.IsVisible && !m.DockStarter.IsVisible && !m.FirstDockInspector.IsVisible && m.selected is null &&
                m.containers.Count == 1 && m.definitions.Count == 3 &&
                m.containers.Single().BarIds.Select(id => m.definitions.Single(b => b.Id == id).Character)
                    .SequenceEqual(team.Characters.Select(c => c.Name)) && m.FlushAutoSave(),
                "Next opens dock settings with exactly the checked columns in preview order.");
            var live = SpellOverlayStore.Load(path).Library;
            check(live.DockSetups == null && live.Overlays[0].Name == "Support" && live.Overlays[0].MatchesPersona("Cleric") &&
                live.Overlays[0].MatchesPersona("Shaman") && !live.Overlays[0].MatchesPersona("Bard") &&
                live.Overlays[1].MatchesPersona("Bard") && live.Overlays[2].PersonaClass == "Cleric" &&
                !OverlayTestControls(m.containerBody).OfType<C.Button>().Any(b => b.Content as string == "+ Group"),
                "Next consumes the saved setup, applies the filters and leaves shared controls on their own page.");
            Capture("first-settings");
            var first = m.definitions.Single(b => b.Character == "Fellwort");
            m.SelectPreviewColumn(first.Id, ColumnView.Actions);
            m.SetCatalog(new(new Dictionary<int, string> { [147] = "Venom cloud" }, "test", null));
            m.editorAbilities = new([new(147, "Venom cloud", 1, "Alt+1", "Gem 1", 10)]);
            m.UpdateLayout();
            Hit(Find<C.Button>(m.ActionRows, "Add action for " + first.CharacterPersona));
            Pick("Create new");
            m.addPicker!.Search.Text = "Venom";
            m.UpdateLayout();
            Pick("Venom cloud");
            m.AddSpell_Click(m, new());
            m.UpdateLayout();
            check(m.previewTiles.Count == 1 && m.selected?.Spells.Single().SpellId == 147 && m.CurrentRuleIndex == 0,
                "The first spell is selected and rendered directly in the dock.");
            var healer = m.definitions.Single(b => b.Character == "Alder");
            Hit(Find<C.Button>(m.ActionRows, "Add action for " + healer.CharacterPersona));
            check(m.addColumnId == healer.Id, "The in-column picker switches to the clicked character.");
            Pick("Create new");
            // Fill the normal sequence editor inside its dialog. Inject fixture data, never keyboard input.
            Exception? dialogError = null;
            m.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                var editor = m.OwnedWindows.OfType<OverlayButtonEditor>().SingleOrDefault();
                if (editor == null) return;
                try
                {
                    editor.UpdateLayout();
                    Find<C.TextBox>(editor,"Button name").Text = "Support";
                    var sequence = OverlayTestControls(editor).OfType<ButtonSequenceEditor>().Single();
                    sequence.LoadButton(team, "new-button", [new(new(CharacterId:"alder"),"Alt+2"), new(new(CharacterId:"alder"),"3")]);
                    Hit(Find<C.Button>(editor, "Add to bar"));
                }
                catch (Exception error) { dialogError = error; }
                finally { if (editor.IsVisible) editor.Close(); }
            }));
            Pick("Key sequence");
            if (dialogError != null) throw new InvalidOperationException("Creating a sequence in the first dock failed.", dialogError);
            check(m.attached?.Source.Value is { Label: "Support", AllowRepeat: false } && m.previewTiles.Count == 1 && m.floating.Count == 0,
                "A new sequence starts with long press off and is selected inline without opening the library or reactivating hidden overlays.");
            Hit(m.DockCrumb);
            check(m.DockInspector.IsVisible && !m.AttachedInspector.IsVisible && m.SelectedContainer?.BarIds.Length == 3 &&
                m.FlushAutoSave() && SpellOverlayStore.Load(path).Library.Containers!.Single().BarIds.Length == 3,
                "A single click returns from the new sequence to the persisted three-character dock.");
            Capture("first-complete");
            m.containerBody.Children.OfType<C.TextBox>().Single().Text = new string('W', 60);
            m.SelectPreviewColumn(first.Id);
            m.OverlayName.Text = new string('W', 60);
            m.SelectPreviewColumn(m.selected!.Id, ColumnView.Actions);
            m.SelectRule(0);
            m.RefreshActionRows();
            m.Content = null;
            var scaledHost = new C.Border { Child = m.OverlayReviewRoot };
            m.Content = new C.Viewbox { Child = scaledHost, StretchDirection = C.StretchDirection.DownOnly };
            foreach (var factor in new[] { 1.0, 1.25, 1.5, 2.0 })
            {
                // The configuration window is 960 x 680 including its chrome, tabs and connection strip.
                m.OverlayReviewRoot.Width = 930;
                m.OverlayReviewRoot.Height = 490;
                m.OverlayReviewRoot.LayoutTransform = new M.ScaleTransform(factor, factor);

                m.UpdateLayout();
                bool Fits(W.FrameworkElement element) => element.IsVisible && element.ActualWidth > 0 &&
                    element.TranslatePoint(new W.Point(element.ActualWidth,0),m.OverlayReviewRoot).X <= 931;
                check(Fits(m.DockCrumb) && Fits(m.SaveButton) && !m.BarSettingsToggle.IsVisible && Fits(m.SpellWorkspace) &&
                    Fits(Find<C.Button>(m.ActionRows, "Add action for " + first.CharacterPersona)) &&
                    Fits(m.PreviewZoom) && Fits(m.AddPreviewColumn) && m.ActionScroll.ScrollableWidth == 0 && m.AbilityPanel.ConfigureScroll.ScrollableHeight > 0 &&
                    m.ColumnCrumb.ActualWidth > 16 && m.PreviewSelection.ActualWidth > 16,
                    $"Long names leave the toolbar accessible and the inspector scrollable at {factor:P0} layout scale.");
                Hit(m.PreviewZoom);
                check(m.ActionScroll.ScrollableWidth > 0, "Actual size allows panning on a small display.");
                Hit(m.PreviewZoom);
                check(Math.Abs(scaledHost.ActualWidth - 930 * factor) < 2 && Math.Abs(scaledHost.ActualHeight - 490 * factor) < 2,
                    "The small-window fixture is measured at the requested scale.");
                GroupEditorTests.Screenshot(scaledHost, output + $".layout-{(int)(factor * 100)}.png", clipToBounds: true);
            }
            Hit(m.DockCrumb);
            check(m.FlushAutoSave(), "Save the existing dock before starting another.");
            var beforeNew = File.ReadAllBytes(path);
            Hit(m.NewDockButton);
            m.AddDockGroup();
            check(SetupOnly() && m.SelectedDock is null && m.CancelDockButton.IsVisible && ShowsNameplates() &&
                !m.NextDockButton.IsEnabled && m.containers.Count == 1 && !m.dirty,
                "New dock starts a fresh, cancelable character selection without exposing shared controls.");
            m.SetupName.Text = "Cedar";
            Hit(m.AddSetupName);
            check(Choice("Cedar").IsChecked == true && ShowsNameplates("Cedar") && m.NextDockButton.IsEnabled,
                "An offline character can be added to the preview by name.");
            m.SetupName.Text = " cedar ";
            Hit(m.AddSetupName);
            check(ShowsNameplates("Cedar"), "Adding the same name again does not duplicate a column.");
            check(m.FlushAutoSave(), "Save the pending second dock.");
            m.OpenContainerSettings(m.containers.Single());
            m.UpdateLayout();
            check(m.NewDockButton.Content as string == "Resume new dock", "An incomplete dock offers a resume path.");
            Hit(m.NewDockButton);
            check(Choice("Cedar").IsChecked == true && ShowsNameplates("Cedar"), "Resuming restores the saved offline character.");
            Hit(m.CancelDockButton);
            check(m.DockInspector.IsVisible && m.containers.Count == 1 && m.definitions.Count == 3 && m.FlushAutoSave() &&
                File.ReadAllBytes(path).SequenceEqual(beforeNew), "Cancel restores the saved dock without committing the draft.");
            check(!m.containerList.Items.OfType<SharedGroupsLink>().Any(), "Empty edges have no sidebar rows.");
            Hit(Find<C.Button>(m.ActionRows, "Add shared controls on the top"));
            check(m.AddInspector.IsVisible && m.SelectedDock == null, "A free edge opens the action picker directly.");
            Pick("Use existing");
            m.TestSavedButtonDialog(() => Pick("Support"));
            check(m.PreviewCanvas.IsVisible && m.AddPreviewColumn.IsVisible && m.SelectedDock?.ButtonIds.Length == 1 &&
                m.containerList.SelectedItem is SharedGroupsLink { Name: "Top Dock" },
                "The first linked action adds and selects Top Dock alongside the character columns.");
            var dock = m.SelectedContainer!;
            var group = m.SelectedDock!.Id;
            foreach (string id in dock.BarIds) m.RemoveContainerBar(id);
            m.UpdateLayout();
            check(SetupOnly() && m.RemoveEmptyDock.IsVisible && m.UseSavedColumn.IsVisible &&
                m.SelectedContainer!.DockGroups!.Single().Id == group,
                "Removing the last column hides shared controls and preserves the existing group.");
            Hit(m.UseSavedColumn);
            check(m.ColumnTools.IsVisible && OverlayTestControls(m.PickerBody).OfType<C.RadioButton>()
                .Single(b => b.Content as string == "Existing column").IsChecked == true,
                "Use a saved column opens the existing columns list.");
            Hit(Find<C.Button>(m.PickerBody, "Add to this dock"));
            Hit(m.DockCrumb);
            check(m.DockInspector.IsVisible && m.SelectedContainer!.BarIds.Length == 1 &&
                m.SelectedContainer.DockGroups!.Single().Id == group && m.containerList.Items.OfType<SharedGroupsLink>().Any(),
                "Adding a saved column restores the existing shared controls.");
            Hit(m.NewDockButton);
            Choose("Birch");
            m.SetupName.Text = "Cedar";
            Hit(m.AddSetupName);
            Hit(m.NextDockButton);
            check(m.containers.Count == 2 && m.SelectedContainer!.Id != dock.Id && m.SelectedContainer.BarIds.Length == 2 &&
                m.definitions.Single(d => d.Character == "Cedar").VisibleClasses is [] &&
                m.FlushAutoSave() && SpellOverlayStore.Load(path).Library.Containers!.Length == 2,
                "An additional dock keeps the original and accepts an offline character with any class.");
        }
        finally { m.exiting = true; m.Close(); }
    }
}
