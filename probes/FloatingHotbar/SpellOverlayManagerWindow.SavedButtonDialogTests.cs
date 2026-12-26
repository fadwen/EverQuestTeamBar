using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private static void TestConfiguredButtonPopup(Action<bool, string> check, string output)
    {
        var folder = Directory.CreateDirectory(output + ".configured-popup").FullName;
        string profile = Path.Combine(folder, "team.json"), path = Path.Combine(folder, "docks.json");
        var saved = SpellDockTests.Buttons().Single(b => b.Value.Id == "heal").Value;
        TeamEditing.Save(profile, new(1, [.. saved.Characters, new("cedar", "Cedar")], saved.Personas, []), []);
        string source = StandaloneButtons.PathFor(profile, saved.Id);
        var original = StandaloneButtons.Save(source, saved, null);
        var bar = new SpellOverlayDefinition("column", "Support", "Fellwort", [], PersonaClass: "Shaman");
        SpellOverlayStore.Save(path, new(3, [bar]) { Containers = [new("party", "Party", [bar.Id])] }, null);
        var m = new SpellOverlayManagerWindow(path, userSettings: new MemoryUserSettingsStore())
        {
            ButtonProfile = () => profile, ReadDockButtons = () => StandaloneButtons.Load(profile),
            overlaysHidden = true, runtimeInitialized = true, DiscoverCharacters = () => new([], [])
        };
        try
        {
            m.Show();
            m.Dispatcher.Invoke(W.Threading.DispatcherPriority.Loaded, new Action(() => { }));
            m.runtimeInitialized = false;
            m.SelectPreviewColumn(bar.Id, ColumnView.Actions);
            void Click(W.DependencyObject host, string name)
            {
                m.UpdateLayout();
                var button = OverlayTestControls(host).OfType<C.Button>().Single(b => b.IsVisible &&
                    b.IsEnabled && W.Automation.AutomationProperties.GetName(b) == name);
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));
            }
            void Open(string submit, Action<OverlayButtonEditor> inspect)
            {
                Click(m.ActionRows, "Add action for " + bar.CharacterPersona);
                Click(m.AddContent, "Use existing");
                m.addPicker!.Search.Text = "heal";
                m.TestSavedButtonDialog(() => Click(m.AddContent, saved.Label), submit, inspect);
            }
            ButtonPlacement[] Placements() => SpellOverlayStore.Load(path).Library.Overlays.Single()
                .DockGroups!.Single(g => g.Side == SpellDockSide.Inline).Layout;
            Open("Add linked action", popup =>
            {
                var editor = popup.Body.Children.OfType<SequenceActionEditor>().Single();
                editor.SizeChoice!.SelectedIndex = (int)OverlayButtonView.IconOnly;
                check(editor.LabelField.Text == saved.Label && !editor.DefinitionChanged,
                    "The popup starts with the saved button and changing its size edits only the placement.");
            });
            check(Placements().Single() is { ButtonId: "heal", View: OverlayButtonView.IconOnly } &&
                original.SequenceEqual(File.ReadAllBytes(source)) && m.addPicker == null,
                "Adding a link with only a size change leaves the original file and roster untouched.");
            Open("Make independent copy", popup =>
            {
                var link = OverlayTestControls(popup.Footer).OfType<C.Button>()
                    .Single(b => W.Automation.AutomationProperties.GetName(b) == "Add linked action");
                check(!link.IsEnabled, "A button already in the column can only be copied.");
                var editor = popup.Body.Children.OfType<SequenceActionEditor>().Single();
                editor.LabelField.Text = "Emergency heal";
                editor.SizeChoice!.SelectedIndex = (int)OverlayButtonView.SpellList;
            });
            var copy = StandaloneButtons.Load(profile).Single(b => b.Value.Id != saved.Id).Value;
            check(copy.Label == "Emergency heal" && !copy.Floating && original.SequenceEqual(File.ReadAllBytes(source)) &&
                Placements().Single(p => p.ButtonId == copy.Id).View == OverlayButtonView.SpellList &&
                Placements().Single(p => p.ButtonId == saved.Id).View == OverlayButtonView.IconOnly,
                "An edited copy gets its own name, size and ID without changing the existing button.");

            var fields = m.attached!.Fields;
            SavedButton ReadCopy() => StandaloneButtons.Load(profile).Single(b => b.Value.Id == copy.Id);
            fields.LabelField.Focus();
            fields.LabelField.Text = "Quick rescue";
            fields.LabelField.CaretIndex = 5;
            fields.SizeChoice!.SelectedIndex = (int)OverlayButtonView.Compact;
            check(m.autoSaveTimer.IsEnabled && m.PreviewPane.IsEnabled && ReadCopy().Value.Label == copy.Label,
                "Editing starts the dock autosave delay without writing each keystroke or blocking navigation.");
            var frame = new W.Threading.DispatcherFrame();
            var timeout = new W.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timeout.Tick += (_, _) => frame.Continue = false;
            m.autoSaveTimer.Tick += (_, _) => frame.Continue = false;
            timeout.Start();
            try { W.Threading.Dispatcher.PushFrame(frame); }
            finally { timeout.Stop(); }
            check(m.attached is { Pending: false } && m.attached.Fields == fields && fields.LabelField.IsKeyboardFocused &&
                fields.LabelField.CaretIndex == 5 && ReadCopy().Value.Label == "Quick rescue" &&
                Placements().Single(p => p.ButtonId == copy.Id).View == OverlayButtonView.Compact &&
                m.SaveFeedback.Text == "Saved", "Autosave preserves the open editor and caret and writes both files. " + m.AttachedError.Text);

            var sequence = (ButtonSequenceEditor)fields.Behavior!;
            sequence.rows[0].Chord = "6";
            fields.SizeChoice.SelectedIndex = (int)OverlayButtonView.SpellList;
            check(m.FlushAutoSave() && ReadCopy().Value.Rules[0].Key == "6" &&
                Placements().Single(p => p.ButtonId == copy.Id).View == OverlayButtonView.SpellList &&
                m.attached?.Source.Bytes.SequenceEqual(ReadCopy().Bytes) == true && original.SequenceEqual(File.ReadAllBytes(source)),
                "A second edit uses the correct button revision and can restore the original placement size.");

            var repeat = (ActionRepeatFields)fields.Repeat!;
            repeat.Maximum.Text = "7";
            check(m.FlushAutoSave(), "Save a new repeat range.");
            var last = ReadCopy();
            repeat.Minimum.Text = "0";
            m.OpenContainerSettings(m.SelectedContainer!);
            check(m.attached?.Fields == fields && !m.PreviewPane.IsEnabled && m.AttachedDiscard.IsVisible &&
                last.Bytes.SequenceEqual(ReadCopy().Bytes), "An invalid edit stays open and preserves the most recent save.");
            repeat.AllowRepeat.IsChecked = false;
            check(repeat.Maximum.Text == "7", "Disabling an incomplete repeat restores the most recently saved interval.");
            fields.LabelField.Text = "New rescue";
            m.OpenContainerSettings(m.SelectedContainer!);
            check(m.attached == null && m.PreviewPane.IsEnabled && !m.autoSaveTimer.IsEnabled && ReadCopy().Value.Label == "New rescue",
                "Switching directly to dock settings saves corrections before the timer fires.");

            m.SelectPlacedButton(bar.Id, false, null, copy.Id, SpellDockSide.Inline);
            last = ReadCopy();
            StandaloneButtons.Save(last.Path, last.Value with { Label = "Other editor" }, last.Bytes);
            m.attached!.Fields.LabelField.Text = "Stale edit";
            check(!m.FlushAutoSave() && m.attached.Pending && m.AttachedDiscard.IsVisible && ReadCopy().Value.Label == "Other editor",
                "A stale autosave never overwrites another editor's newer changes.");
            m.DiscardAttached_Click(m, new());
            check(m.attached == null && m.PreviewPane.IsEnabled && m.SaveFeedback.Text == "" && ReadCopy().Value.Label == "Other editor",
                "Discard unsaved leaves the other editor's revision intact and releases navigation.");
        }
        finally { m.exiting = true; m.Close(); }
    }

    // Drive the real modal editor on its own dispatcher loop. Always close a
    // failed dialog so an assertion cannot strand the fixture in ShowDialog.
    private void TestSavedButtonDialog(Action open, string submit = "Add linked action",
        Action<OverlayButtonEditor>? inspect = null, bool expectFailure = false)
    {
        var owner = (W.Window?)settingsOwner ?? this;
        Exception? failure = null;
        bool opened = false;
        var work = Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            var dialog = owner.OwnedWindows.OfType<OverlayButtonEditor>().FirstOrDefault(w => w.IsVisible);
            if (dialog == null) return;
            opened = true;
            try
            {
                dialog.UpdateLayout();
                inspect?.Invoke(dialog);
                var button = OverlayTestControls(dialog.Footer).OfType<C.Button>()
                    .Single(b => W.Automation.AutomationProperties.GetName(b) == submit);
                if (!button.IsVisible || !button.IsEnabled)
                    throw new InvalidOperationException($"Unavailable button {submit}.");
                button.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, button));
                if (expectFailure ? !dialog.IsVisible || string.IsNullOrEmpty(dialog.ErrorMessage.Text) : dialog.IsVisible)
                    throw new InvalidOperationException($"Unexpected result for {submit}. {dialog.ErrorMessage.Text}");
            }
            catch (Exception error) { failure = error; }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }));
        try { open(); }
        finally { work.Abort(); }
        if (!opened) throw new InvalidOperationException("Selecting the saved button did not open its configuration.");
        if (failure != null) throw new InvalidOperationException("Saved button configuration failed.", failure);
        UpdateLayout();
    }
}
