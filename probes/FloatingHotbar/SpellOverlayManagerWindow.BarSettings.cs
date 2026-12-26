using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // A selected column can keep the preview wide without selecting an action.
    private enum ColumnView { Actions, Preview, Settings }
    private ColumnView columnView;

    private void ApplyBarSettingsExpansion()
    {
        bool actions = selected is null || columnView == ColumnView.Actions;
        SpellWorkspace.Visibility = actions ? W.Visibility.Visible : W.Visibility.Collapsed;
        ColumnSettingsHost.Visibility = actions ? W.Visibility.Collapsed : W.Visibility.Visible;
        BarSettingsPanel.Visibility = !actions && columnView == ColumnView.Settings
            ? W.Visibility.Visible : W.Visibility.Collapsed;
    }

    private void ToggleBarSettings_Click(object sender, W.RoutedEventArgs e)
    {
        e.Handled = true;
        if (selected is null || columnView == ColumnView.Actions) return;
        columnView = columnView == ColumnView.Settings ? ColumnView.Preview : ColumnView.Settings;
        ApplyBarSettingsExpansion();
    }
}
