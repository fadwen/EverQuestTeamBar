using C = System.Windows.Controls;
using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // The empty state is presentation only. Opening Action Docks must never write a placeholder dock.
    private void ShowDockStart(SpellBarContainer? dock, bool hasColumns)
    {
        bool first = !hasColumns && dock is null;
        bool hasGroups = dock?.DockGroups?.Any(g => g.ButtonIds.Length != 0) == true;
        bool empty = !hasColumns && !hasGroups;
        FirstDockInspector.Visibility = first ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (first) Editor.Visibility = W.Visibility.Collapsed;
        DockStarter.Visibility = empty ? W.Visibility.Visible : W.Visibility.Collapsed;
        PreviewHeader.Visibility = hasColumns ? W.Visibility.Visible : W.Visibility.Collapsed;
        PreviewFooter.Visibility = PreviewCanvas.Visibility = empty ? W.Visibility.Collapsed : W.Visibility.Visible;
        AddPreviewColumn.Visibility = dock is not null && !empty ? W.Visibility.Visible : W.Visibility.Collapsed;
        if (!empty || ColumnTools.Visibility != W.Visibility.Visible) ShowStarterSample(null);
    }

    private void ShowStarterSample(SpellOverlayDefinition? draft)
    {
        StarterSample.Child = null;
        if (draft is not null && SelectedContainer is { } dock)
            StarterSample.Child = PickerSample(draft, dock);
        StarterSample.Visibility = StarterSample.Child is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        StarterTitle.Text = StarterSample.Child is null ? "Build your dock here" : "Column preview";
        StarterHint.Visibility = StarterSample.Visibility;
        StarterSteps.Visibility = StartColumn.Visibility = StarterSample.Child is null ? W.Visibility.Visible : W.Visibility.Collapsed;
        StartShared.Visibility = StartColumn.Visibility;
    }

    private void FirstDockName_Focus(object sender, W.Input.KeyboardFocusChangedEventArgs e) => FirstDockName.SelectAll();

    private void StartColumn_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (SelectedContainer is null) CreateContainer();
        OpenColumnTools(manage: false);
    });

    private void StartShared_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (!LeaveAttached()) return;
        if (SelectedContainer is null) CreateContainer();
        if (SelectedContainer is not { } dock) return;
        OpenContainerSettings(dock);
        if (SelectedDock is not null) AddSavedDockButton(0);
        else if (FlushAutoSave())
            OpenActionPicker(null, null, dock.Id, SpellDockSide.Top, null, null, 0, false, null);
    });

    private C.Button AddFirstAction(SpellOverlayDefinition bar)
    {
        var add = ContainerButton("+ Add action", () =>
        {
            if (!LeaveAttached()) return;
            SelectPreviewColumn(bar.Id, settings: false);
            if (selected?.Id == bar.Id) OpenInlinePicker();
        });
        W.Automation.AutomationProperties.SetName(add, "Add action for " + bar.CharacterPersona);
        add.Margin = new(2,8,2,4);
        return add;
    }
}
