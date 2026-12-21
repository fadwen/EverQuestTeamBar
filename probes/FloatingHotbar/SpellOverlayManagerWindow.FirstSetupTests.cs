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
            m.Show();
            m.runtimeInitialized = false;
            m.detected = [.. SpellDockTests.Clients(), new(303, 3003, 33, 0, new("Alder", 2, 130))];
            m.UpdateLayout();
            check(m.StartColumn.IsVisible && m.StartShared.IsVisible && !m.Editor.IsVisible && !m.PreviewHeader.IsVisible &&
                !m.dirty && File.ReadAllBytes(path).SequenceEqual(bytes), "An empty profile offers two direct starts without saving a placeholder dock.");
            Hit(m.SavedColumnsToggle);
            var escape = new W.Input.KeyEventArgs(W.Input.Keyboard.PrimaryDevice, W.PresentationSource.FromVisual(m), 0, W.Input.Key.Escape)
                { RoutedEvent = W.UIElement.KeyDownEvent };
            m.CloseColumnToolsButton.RaiseEvent(escape);
            check(escape.Handled && m.SavedColumnsToggle.IsKeyboardFocused && !m.ColumnTools.IsVisible,
                "Escape closes the empty saved-column panel and restores keyboard focus.");
            m.FirstDockName.Text = "My group";
            Capture("first-dock");
            foreach (var member in team.Characters)
            {
                bool first = m.definitions.Count == 0;
                Hit(first ? m.StartColumn : m.AddPreviewColumn);
                var choice = Find<C.ComboBox>(m.PickerBody, "New column character");
                choice.SelectedItem = member.Name;
                m.UpdateLayout();
                if (first)
                {
                    check(m.StarterSample.IsVisible && OverlayTestControls(m.StarterSample).OfType<C.TextBlock>().Any(t => t.Text.Contains(member.Name)) &&
                        m.SelectedContainer?.Name == "My group" && m.definitions.Count == 0, "A character previews in place before committing the first column.");
                    Capture("first-column");
                }
                Hit(Find<C.Button>(m.PickerBody, "Add to this dock"));
                check(m.selected?.Character == member.Name && m.AddPreviewAction.IsVisible && m.ColumnTools.Visibility == W.Visibility.Collapsed,
                    "Adding " + member.Name + " updates the same dock and selects the new column.");
                if (!first) continue;
                m.SetCatalog(new(new Dictionary<int, string> { [147] = "Venom cloud" }, "test", null));
                Hit(Find<C.Button>(m.ActionRows, "Add action for " + m.selected!.CharacterPersona));
                m.addPicker!.Search.Text = "Venom";
                m.UpdateLayout();
                Pick("Venom cloud");
                m.AddSpell_Click(m, new());
                m.UpdateLayout();
                check(m.previewTiles.Count == 1 && m.selected.Spells.Single().SpellId == 147 && m.CurrentRuleIndex == 0,
                    "The first spell is selected and rendered directly in the dock.");
            }
            Hit(m.AddPreviewAction);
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
            check(m.attached?.Source.Value.Label == "Support" && m.previewTiles.Count == 1 && m.floating.Count == 0,
                "A sequence is created and selected inline without opening the library or reactivating hidden overlays.");
            Hit(m.DockCrumb);
            check(m.DockInspector.IsVisible && !m.AttachedInspector.IsVisible && m.SelectedContainer?.BarIds.Length == 3 &&
                m.FlushAutoSave() && SpellOverlayStore.Load(path).Library.Containers!.Single().BarIds.Length == 3,
                "A single click returns from the new sequence to the persisted three-character dock.");
            Capture("first-complete");
            m.containerBody.Children.OfType<C.TextBox>().Single().Text = new string('W', 60);
            m.SelectPreviewColumn(m.definitions[0].Id);
            m.OverlayName.Text = new string('W', 60);
            m.SelectPreviewColumn(m.selected!.Id, settings: false);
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
                check(Fits(m.DockCrumb) && Fits(m.SaveButton) && Fits(m.BarSettingsToggle) && Fits(m.AddPreviewAction) &&
                    Fits(m.PreviewZoom) && Fits(m.AddPreviewColumn) && m.ActionScroll.ScrollableWidth == 0 && m.ConfigureScroll.ScrollableHeight > 0 &&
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
            m.CreateContainer();
            Hit(m.StartShared);
            check(m.addPicker != null && m.SelectedContainer?.BarIds.Length == 0,
                "Shared controls can be started before choosing a character.");
            Pick("Cancel");
            check(m.SelectedContainer!.DockGroups is not { Length: > 0 }, "Cancel leaves no empty shared groups.");
            Hit(m.StartShared);
            Pick("Use existing");
            Pick("Support");
            Pick("Add linked action");
            check(m.PreviewCanvas.IsVisible && m.AddPreviewColumn.IsVisible && m.SelectedDock?.ButtonIds.Length == 1,
                "Shared controls stay visible with a path to add the first character.");
        }
        finally { m.exiting = true; m.Close(); }
    }
}
