using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class KeyChoice
{
    internal void TestChoose(string key, bool shift = false, bool ctrl = false, bool alt = false)
    {
        IsOpen = true; Key.SelectedItem = key; Shift.IsChecked = shift; Ctrl.IsChecked = ctrl; Alt.IsChecked = alt;
        Use.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, Use));
    }
}
