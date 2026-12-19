using System.Windows.Automation;
using C = System.Windows.Controls;

namespace TeamBar;

// Not every keyboard has every key EQ can bind, such as Home for recentering.
// Offer the same keys the recorder accepts, chosen by name instead of pressed.
public partial class KeyChoice : C.UserControl
{
    internal event Action<string>? Chosen;
    internal Func<string?>? Current { get; set; }

    public KeyChoice()
    {
        InitializeComponent();
        Key.ItemsSource = InputKeys.Names;
        Key.SelectionChanged += (_, _) => Use.IsEnabled = Key.SelectedItem is string;
        Use.Click += (_, _) =>
        {
            if (Selection is not { } chord) return;
            Expand.IsChecked = false;
            Chosen?.Invoke(chord);
        };
        // Always reopen on the saved key, never on a choice left without Use.
        Expand.Checked += (_, _) => Load(Current?.Invoke());
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) Expand.IsChecked = false; };
    }

    internal bool IsOpen { get => Expand.IsChecked == true; set => Expand.IsChecked = value; }
    internal string? Selection => Key.SelectedItem is string key ? SpellOverlayKey.Format(key, (Shift.IsChecked == true ? 1 : 0) | (Ctrl.IsChecked == true ? 2 : 0) | (Alt.IsChecked == true ? 4 : 0)) : null;

    // Repeated rows need distinct names on the parts that take focus.
    internal string Label
    {
        set
        {
            AutomationProperties.SetName(Expand, "Choose a key for " + value); AutomationProperties.SetName(Key, "Key for " + value);
            foreach (var box in new[] { Shift, Ctrl, Alt }) AutomationProperties.SetName(box, $"{box.Content} for {value}");
            AutomationProperties.SetName(Use, "Use key for " + value);
        }
    }

    private void Load(string? chord)
    {
        SpellOverlayKey? current = null;
        try { if (chord is not null) current = SpellOverlayKey.Parse(chord); } catch (InvalidDataException) { }
        int mask = current?.Modifiers ?? 0; Key.SelectedItem = current?.Key;
        Shift.IsChecked = (mask & 1) != 0; Ctrl.IsChecked = (mask & 2) != 0; Alt.IsChecked = (mask & 4) != 0;
    }
}
