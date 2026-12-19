using C = System.Windows.Controls;

namespace TeamBar;

// Not every keyboard has every key EQ can bind, such as Home for recentering.
// Offer the same keys the recorder accepts, chosen by name instead of pressed.
public partial class KeyChoice : C.UserControl
{
    internal event Action<string>? Chosen;
    internal event Action? Opening;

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
        Expand.Checked += (_, _) => Opening?.Invoke();
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) Expand.IsChecked = false; };
    }

    internal bool IsOpen { get => Expand.IsChecked == true; set => Expand.IsChecked = value; }
    internal string? Selection => Key.SelectedItem is string key ? SpellOverlayKey.Format(key, (Shift.IsChecked == true ? 1 : 0) | (Ctrl.IsChecked == true ? 2 : 0) | (Alt.IsChecked == true ? 4 : 0)) : null;

    // Start from the current key so a modifier can be added without retyping it.
    internal string? Chord
    {
        set
        {
            SpellOverlayKey? current = null;
            try { if (value is not null) current = SpellOverlayKey.Parse(value); } catch (InvalidDataException) { }
            int mask = current?.Modifiers ?? 0; Key.SelectedItem = current?.Key;
            Shift.IsChecked = (mask & 1) != 0; Ctrl.IsChecked = (mask & 2) != 0; Alt.IsChecked = (mask & 4) != 0;
        }
    }
}
