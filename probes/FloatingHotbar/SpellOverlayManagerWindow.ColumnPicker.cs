using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
using I = System.Windows.Input;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private sealed record ColumnOption(SpellOverlayDefinition Bar)
    {
        public string Label => string.IsNullOrWhiteSpace(Bar.Name) ? Bar.CharacterPersona : Bar.EditorName + " · " + Bar.CharacterPersona;
    }

    private Action? RefreshPickerSample;
    private void ManageColumn_Down(object sender, I.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not M.Visual source) return;
        for (W.DependencyObject? item = source; item != null && item != OverlayList; item = M.VisualTreeHelper.GetParent(item))
        {
            if (item is C.Button) return;
            if (item is not C.ListBoxItem { Content: SpellOverlayDefinition bar }) continue;
            e.Handled = true;
            SelectPreviewColumn(bar.Id);
            return;
        }
    }

    private void ManageColumn_KeyDown(object sender, I.KeyEventArgs e)
    {
        if (e.Key is I.Key.Enter or I.Key.Space && OverlayList.SelectedItem is SpellOverlayDefinition bar
            && e.OriginalSource is C.ListBoxItem or C.ListBox)
        {
            e.Handled = true;
            SelectPreviewColumn(bar.Id);
        }
    }
    private void ColumnTools_KeyDown(object sender, I.KeyEventArgs e)
    {
        if (e.Key != I.Key.Escape || e.Handled) return;
        e.Handled = true;
        CloseColumnTools_Click(sender, e);
    }

    private void CloseColumnTools_Click(object sender, W.RoutedEventArgs e)
    {
        bool manage = OverlayList.Visibility == W.Visibility.Visible;
        CloseColumnTools();
        (manage ? SavedColumnsToggle : DockStarter.IsVisible ? StartColumn : AddPreviewColumn).Focus();
    }
    private void CloseColumnTools()
    {
        if (ColumnTools.Visibility != W.Visibility.Visible) return;
        RefreshPickerSample = null;
        ShowStarterSample(null);
        ColumnTools.Visibility = W.Visibility.Collapsed;
        PickerBody.Children.Clear();
        if (OverlayList.Visibility == W.Visibility.Visible && !Equals(OverlayList.SelectedItem, selected))
        {
            bool previous = loading;
            loading = true;
            try { OverlayList.SelectedItem = selected; }
            finally { loading = previous; }
        }
        Editor.IsEnabled = selected is not null;
        DockInspector.IsEnabled = true;
    }

    private void OpenColumnTools(bool manage)
    {
        if (!LeaveAttached()) return;
        CloseAddPicker();
        CloseColumnTools();
        if (!manage && SelectedContainer is null) return;
        CancelSpellRecording();
        ChooseSpellKey.IsOpen = false;
        Editor.IsEnabled = DockInspector.IsEnabled = false;
        ToolsHeading.Text = manage ? "Manage saved columns" : "Add column";
        OverlayList.Visibility = LibraryHint.Visibility = manage ? W.Visibility.Visible : W.Visibility.Collapsed;
        ColumnPicker.Visibility = manage ? W.Visibility.Collapsed : W.Visibility.Visible;
        ColumnTools.Visibility = W.Visibility.Visible;
        if (manage)
        {
            LibraryHint.Text = definitions.Count == 0 ? "No saved columns. Use + Add column in a dock to create one." :
                "Choose a column to edit. Deleting it here also removes it from its dock.";
            if (definitions.Count == 0) CloseColumnToolsButton.Focus();
            else OverlayList.Focus();
            return;
        }

        var row = new C.Primitives.UniformGrid { Columns = 2, Margin = new(0,0,0,14) };
        var forms = new C.StackPanel();
        C.RadioButton Tab(string caption, bool existing)
        {
            var tab = new C.RadioButton { Content = caption, Style = (W.Style)FindResource("CasterSegment"), Padding = new(4),
                FontSize = 12, HorizontalContentAlignment = W.HorizontalAlignment.Center };
            tab.Checked += (_, _) =>
            {
                forms.Children.Clear();
                RefreshPickerSample = null;
                ShowStarterSample(null);
                if (existing) OfferExistingColumn(forms);
                else OfferNewColumn(forms);
                ColumnPicker.ScrollToTop();
            };
            row.Children.Add(tab);
            return tab;
        }
        var create = Tab("New character column", false);
        var saved = Tab("Existing column", true);
        PickerBody.Children.Add(row);
        PickerBody.Children.Add(forms);
        var initial = definitions.Any(b => !containers.Any(c => c.BarIds.Contains(b.Id))) ? saved : create;
        initial.IsChecked = true;
        initial.Focus();
        ColumnPicker.ScrollToTop();
    }

    private C.TextBlock ColumnHint(string text)
    {
        var hint = new C.TextBlock { Text = text, Margin = new(0,6,0,10), TextWrapping = W.TextWrapping.Wrap };
        hint.SetResourceReference(W.FrameworkElement.StyleProperty,"Hint");
        return hint;
    }

    private C.Border PickerPreview(C.StackPanel form)
    {
        if (DockStarter.IsVisible) return new C.Border();
        form.Children.Add(new C.TextBlock { Text = "Column preview", Margin = new(0,14,0,6), FontWeight = W.FontWeights.SemiBold });
        var host = new C.Border { Padding = new(6), CornerRadius = new(7), Margin = new(0,0,0,10), MaxHeight = 238 };
        host.SetResourceReference(C.Border.BackgroundProperty, "Field");
        form.Children.Add(host);
        return host;
    }
    private C.Viewbox PickerSample(SpellOverlayDefinition bar, SpellBarContainer dock) =>
        new() { Stretch = M.Stretch.Uniform, StretchDirection = C.StretchDirection.DownOnly,
            Child = PreviewColumn(bar, dock, 0, sample: true), IsHitTestVisible = false };

    private void DrawPickerPreview(C.Border host, SpellOverlayDefinition? bar)
    {
        if (DockStarter.IsVisible) ShowStarterSample(bar);
        else host.Child = bar is null || SelectedContainer is not { } dock ? ColumnHint("Choose a character to preview the column.") :
            PickerSample(bar, dock);
    }

    private void OfferExistingColumn(C.StackPanel form)
    {
        if (SelectedContainer is not { } dock) return;
        var choices = definitions.OrderBy(bar => containers.Any(c => c.BarIds.Contains(bar.Id))).ThenBy(bar => bar.EditorName).ToArray();
        if (choices.Length == 0)
        {
            form.Children.Add(ColumnHint("No saved columns yet. Choose New character column to get started."));
            return;
        }
        var list = new C.ComboBox { MinHeight = 36, DisplayMemberPath = nameof(ColumnOption.Label),
            ItemsSource = choices.Select(bar => new ColumnOption(bar)).ToArray() };
        W.Automation.AutomationProperties.SetName(list, "Existing column");
        form.Children.Add(list);
        var location = ColumnHint("");
        form.Children.Add(location);
        var preview = PickerPreview(form);
        var commands = new C.StackPanel();
        form.Children.Add(commands);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is not ColumnOption { Bar: var bar } option) return;
            list.ToolTip = option.Label;
            var source = containers.FirstOrDefault(c => c.BarIds.Contains(bar.Id));
            location.Text = source is null ? "Saved column · Available to add" : source.Id == dock.Id
                ? "Already in this dock. Duplicate it for another placement." :
                $"Currently in {source.Name}. Moving removes it from that dock." + (source.BarIds.Length == 1 ? " That dock would be empty." : "");
            RefreshPickerSample = () => DrawPickerPreview(preview, bar);
            RefreshPickerSample();
            commands.Children.Clear();
            if (source?.Id != dock.Id)
                commands.Children.Add(ContainerButton(source is null ? "Add to this dock" : "Move from " + source.Name,
                    () => PlaceColumn(dock, bar, source, create: false)));
            commands.Children.Add(ContainerButton("Duplicate column", () =>
            {
                if (!definitions.Contains(bar)) throw new InvalidOperationException("Reopen Add column to refresh this selection.");
                var copy = DockColumnCopies.Duplicate(bar, SetupWindow.CopyLabel(bar.Name, definitions.Select(b => b.Name), 60));
                PlaceColumn(dock, copy, null, create: true);
            }));
            commands.Children.Add(ColumnHint("A duplicate has its own character, width and action order. Edits to linked actions still apply to both columns."));
        };
        list.SelectedIndex = 0;
    }

    private void OfferNewColumn(C.StackPanel form)
    {
        if (SelectedContainer is not { } dock) return;
        var names = ColumnCharacterNames();
        var character = new C.ComboBox { MinHeight = 34, ItemsSource = names.Append("Other character…").ToArray() };
        W.Automation.AutomationProperties.SetName(character, "New column character");
        var custom = new C.TextBox { MaxLength = 30, Margin = new(0,6,0,0) };
        W.Automation.AutomationProperties.SetName(custom, "Character name");
        var columnName = new C.TextBox { MaxLength = 60 };
        W.Automation.AutomationProperties.SetName(columnName, "New column name (optional)");
        var personas = new C.StackPanel();
        void Label(string text) => form.Children.Add(new C.TextBlock { Text = text, Margin = new(0,8,0,5) });
        Label("Character");
        form.Children.Add(character);
        form.Children.Add(custom);
        Label("Show for personas");
        form.Children.Add(personas);
        Label("Column name (optional)");
        form.Children.Add(columnName);
        var preview = PickerPreview(form);
        var draft = new SpellOverlayDefinition(Guid.NewGuid().ToString("N"), "", "", [], PersonaClass: Identity.Classes[0])
        { UseDockNameplates = true, DockGroups = [], VisibleClasses = [] };
        var add = ContainerButton("Add to this dock", () => PlaceColumn(dock, draft, null, create: true));
        form.Children.Add(add);
        void Update()
        {
            string name = custom.Visibility == W.Visibility.Visible ? custom.Text.Trim() : character.SelectedItem as string ?? "";
            draft = draft with { Character = name, Name = columnName.Text.Trim() };
            add.IsEnabled = name.Length > 0 && !name.Any(char.IsControl);
            DrawPickerPreview(preview, add.IsEnabled ? draft : null);
        }
        RefreshPickerSample = Update;
        custom.TextChanged += (_, _) => Update();
        columnName.TextChanged += (_, _) => Update();
        character.SelectionChanged += (_, _) =>
        {
            custom.Visibility = character.SelectedIndex == names.Length ? W.Visibility.Visible : W.Visibility.Collapsed;
            draft = draft with { Character = custom.Visibility == W.Visibility.Visible ? custom.Text.Trim() : character.SelectedItem as string ?? "" };
            string? active = detected.FirstOrDefault(c => c.Character.Name.Equals(draft.Character, StringComparison.OrdinalIgnoreCase))?.Character.Class;
            string? previous = definitions.FirstOrDefault(b => b.Character.Equals(draft.Character, StringComparison.OrdinalIgnoreCase))?.PersonaClass;
            draft = draft with { PersonaClass = active ?? previous ?? Identity.Classes[0], VisibleClasses = active is null && previous is null ? [] : null };
            RenderPersonas(personas, draft, classes => { draft = WithPersonas(draft, classes); Update(); });
            Update();
        };
        var first = detected.Select(c => c.Character.Name).Concat(names)
            .FirstOrDefault(name => !definitions.Any(b => b.Character == name && dock.BarIds.Contains(b.Id)))
            ?? detected.FirstOrDefault()?.Character.Name;
        character.SelectedIndex = first is null ? 0 : Array.IndexOf(names, first);
    }
}
