using System.Windows.Automation;
using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

// The host supplies the keys, recorder and storage. A null persona means the
// character default. The checkbox represents a saved key or an active recording.
public partial class PersonaKeyAccordion : C.UserControl
{
    internal string Character { get; }
    private readonly List<KeyChoice> pickers = [];
    internal bool ChoosingKey => pickers.Any(p => p.IsOpen);
    internal bool IsExpanded
    {
        get => Expand.IsChecked == true;
        set => Expand.IsChecked = value && Expand.IsEnabled;
    }

    internal PersonaKeyAccordion(string character, int available, int assigned, bool hasDefault)
    {
        InitializeComponent();
        CharacterName.Text = Character = character;
        AutomationProperties.SetName(Expand, $"{character} personas");
        Expand.IsEnabled = available > 0;
        string noun = hasDefault ? "override" : "persona";
        Summary.Text = assigned switch { 0 => "", 1 => $"1 {noun}", _ => $"{assigned} {noun}s" };
        Heading.ColumnDefinitions[0].Width = W.GridLength.Auto;
        Heading.ColumnDefinitions[0].MaxWidth = 185;
        Heading.ColumnDefinitions[1].Width = new W.GridLength(1, W.GridUnitType.Star);
        Expand.VerticalAlignment = W.VerticalAlignment.Top;
        DefaultEditor.HorizontalAlignment = W.HorizontalAlignment.Right;
    }

    internal PersonaKeyAccordion(string character, IEnumerable<string> personas,
        Func<string?, string?> assignedKey, Action<string?, C.Button, Action> record,
        Action<string?, string> choose, Action<string?> clear, string fallback)
    {
        InitializeComponent();
        CharacterName.Text = Character = character;
        AutomationProperties.SetName(Expand, $"{character} personas");
        var classes = personas.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)
            .Select(name => (Name: name, Key: assignedKey(name))).ToArray();
        Expand.IsEnabled = classes.Length > 0;
        int count = classes.Count(p => p.Key is not null);
        Summary.Text = count switch { 0 => "", 1 => "1 persona key", _ => $"{count} persona keys" };
        string? any = assignedKey(null);
        DefaultEditor.Content = Editor(null, any, fallback);
        foreach (var persona in classes)
        {
            var row = new C.Border { BorderThickness = new(0, 1, 0, 0), Padding = new(34, 5, 12, 5),
                Child = Editor(persona.Name, persona.Key, any is null ? fallback : $"Uses {any}") };
            row.SetResourceReference(C.Border.BorderBrushProperty, "PanelLine");
            PersonaRows.Children.Add(row);
        }

        C.StackPanel Editor(string? persona, string? chord, string inherited)
        {
            string label = persona ?? "Any class";
            var row = new C.DockPanel { MinHeight = 32 };
            var check = new C.CheckBox { Content = label, IsChecked = chord is not null,
                VerticalAlignment = W.VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
            check.SetResourceReference(StyleProperty, "FloatingToggle");
            AutomationProperties.SetName(check, $"{character} · {label}");
            var key = new C.Button { Content = chord, MinWidth = 145, MinHeight = 30, Padding = new(10, 4, 10, 4),
                ToolTip = "Click to record a different key. Uncheck to remove this key." };
            key.SetResourceReference(C.Control.ForegroundProperty, "KeyText");
            key.SetResourceReference(C.Control.BackgroundProperty, "KeySurface");
            key.SetResourceReference(C.Control.BorderBrushProperty, "KeyBorder");
            AutomationProperties.SetName(key, $"Record {character} · {label}");
            var hint = new C.TextBlock { Text = inherited, MinWidth = 145, TextAlignment = W.TextAlignment.Center,
                VerticalAlignment = W.VerticalAlignment.Center, FontSize = 12 };
            hint.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
            var value = new C.Grid();
            value.Children.Add(hint);
            value.Children.Add(key);
            C.DockPanel.SetDock(value, C.Dock.Right);
            row.Children.Add(value);
            row.Children.Add(check);

            void Show(bool selected)
            {
                check.IsChecked = selected;
                key.Visibility = selected ? W.Visibility.Visible : W.Visibility.Collapsed;
                hint.Visibility = selected ? W.Visibility.Collapsed : W.Visibility.Visible;
            }
            void Record()
            {
                Show(true);
                record(persona, key, () => Show(chord is not null));
            }
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true) Record();
                else if (chord is not null) clear(persona);
                else Show(false);
            };
            key.Click += (_, _) => Record();
            Show(chord is not null);
            var picker = new KeyChoice { Current = () => chord, Label = $"{character} · {label}", HorizontalAlignment = W.HorizontalAlignment.Right };
            picker.Chosen += value => choose(persona, value);
            pickers.Add(picker);
            return new C.StackPanel { Children = { row, picker } };
        }
    }
}
