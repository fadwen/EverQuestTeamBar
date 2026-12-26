using System.Windows.Automation;
using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private PersonaKeyAccordion SetupCharacterRow(SpellOverlayDefinition bar, bool isChecked,
        Action<bool> toggle, Action<SpellOverlayDefinition> update, out C.CheckBox characterChoice)
    {
        var row = new PersonaKeyAccordion(bar.Character, Identity.Classes.Length, 0, false) { Tag = bar.Character };
        // Keep the checkbox separate from the disclosure button so collapsing a row never removes a column.
        row.Heading.ColumnDefinitions.Clear();
        row.Heading.ColumnDefinitions.Add(new() { Width = W.GridLength.Auto });
        row.Heading.ColumnDefinitions.Add(new() { Width = new(1, W.GridUnitType.Star) });
        row.Heading.ColumnDefinitions.Add(new() { Width = W.GridLength.Auto });
        C.Grid.SetColumn(row.Expand, 1);
        C.Grid.SetColumn(row.DefaultEditor, 2);
        row.CharacterName.TextTrimming = W.TextTrimming.CharacterEllipsis;
        row.CharacterName.ToolTip = bar.Character;
        var choice = new C.CheckBox { Tag = bar.Character, IsChecked = isChecked, MinHeight = 34, Margin = new(4,0,0,0) };
        characterChoice = choice;
        AutomationProperties.SetName(choice, bar.Character);
        row.Heading.Children.Insert(0, choice);
        var label = new C.TextBlock { Text = bar.Character, FontWeight = W.FontWeights.SemiBold,
            MaxWidth = 230, TextTrimming = W.TextTrimming.CharacterEllipsis, ToolTip = bar.Character };
        var any = new C.CheckBox { Content = "Any class" };
        AutomationProperties.SetName(any, "Any class");
        row.DefaultEditor.Content = any;

        void ShowSelection(bool selected, bool expand)
        {
            choice.Content = selected ? null : label;
            row.Expand.Visibility = row.DefaultEditor.Visibility = selected ? W.Visibility.Visible : W.Visibility.Collapsed;
            row.IsExpanded = expand;
        }
        choice.Checked += (_, _) => { ShowSelection(true, true); toggle(true); };
        choice.Unchecked += (_, _) => { ShowSelection(false, false); toggle(false); };

        var classes = new HashSet<string>(bar.VisibleClasses ?? (bar.PersonaClass is { } p ? [p] : []),
            StringComparer.OrdinalIgnoreCase);
        var boxes = new List<C.CheckBox>();
        bool syncing = false;
        void Sync()
        {
            syncing = true;
            any.IsChecked = classes.Count == 0;
            foreach (var box in boxes) box.IsChecked = classes.Contains((string)box.Content);
            row.Summary.Text = classes.Count switch { 0 => "", 1 => classes.Single(), _ => $"{classes.Count} classes" };
            syncing = false;
        }
        void ApplyClasses()
        {
            Sync();
            bar = WithPersonas(bar, Identity.Classes.Where(classes.Contains).ToArray());
            update(bar);
        }
        any.Checked += (_, _) =>
        {
            if (syncing) return;
            classes.Clear();
            ApplyClasses();
        };
        any.Unchecked += (_, _) =>
        {
            if (syncing) return;
            // Keep the filter valid until the user picks a specific class.
            row.IsExpanded = true;
            Sync();
        };

        void BuildEditor()
        {
            var editor = new C.StackPanel { Margin = new(12,2,10,10) };
            var name = new C.TextBox { Text = bar.Name, MaxLength = 60, Padding = new(8,5,8,5) };
            AutomationProperties.SetName(name, "Bar name");
            name.TextChanged += (_, _) =>
            {
                bar = bar with { Name = string.IsNullOrWhiteSpace(name.Text) ? "" : name.Text };
                update(bar);
            };
            var title = new C.Label { Content = "Bar name", Target = name, Padding = new(0,0,10,0),
                VerticalAlignment = W.VerticalAlignment.Center };
            title.SetResourceReference(C.Control.ForegroundProperty, "Text");
            var nameRow = new C.DockPanel();
            nameRow.Children.Add(title);
            nameRow.Children.Add(name);
            editor.Children.Add(nameRow);
            var hint = new C.TextBlock { Text = "Show this column for", Margin = new(0,10,0,4) };
            hint.SetResourceReference(W.FrameworkElement.StyleProperty, "Hint");
            editor.Children.Add(hint);
            var grid = new C.WrapPanel { ItemWidth = 130, ItemHeight = 28 };
            // Keep the order stable while editing, including when a character changes persona.
            var known = definitions.Where(b => b.Character.Equals(bar.Character, StringComparison.OrdinalIgnoreCase))
                .SelectMany(b => b.VisibleClasses ?? (b.PersonaClass is { } primary ? [primary] : Array.Empty<string>()))
                .Concat(detected.Where(c => c.Character.Name.Equals(bar.Character, StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.Character.Class))
                .Concat(classes).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (string persona in Identity.Classes.OrderByDescending(known.Contains)
                .ThenBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                var box = new C.CheckBox { Content = persona, IsChecked = classes.Contains(persona) };
                AutomationProperties.SetName(box, persona);
                box.Checked += (_, _) => { if (!syncing && classes.Add(persona)) ApplyClasses(); };
                box.Unchecked += (_, _) =>
                {
                    if (syncing) return;
                    if (classes.Count == 1) { Sync(); return; }
                    if (classes.Remove(persona)) ApplyClasses();
                };
                boxes.Add(box);
                grid.Children.Add(box);
            }
            editor.Children.Add(grid);
            row.PersonaRows.Children.Add(editor);
        }

        // Most roster entries are never selected. Only create their controls on first expansion.
        row.Expand.Checked += (_, _) =>
        {
            if (row.PersonaRows.Children.Count == 0) BuildEditor();
            row.Dispatcher.BeginInvoke(W.Threading.DispatcherPriority.Loaded, new Action(() =>
            {
                if (row.IsExpanded && row.IsVisible)
                    row.BringIntoView(new W.Rect(0, 0, row.ActualWidth, Math.Min(row.ActualHeight, SetupRosterScroll.ViewportHeight)));
            }));
        };
        Sync();
        ShowSelection(isChecked, expand: false);
        return row;
    }
}
