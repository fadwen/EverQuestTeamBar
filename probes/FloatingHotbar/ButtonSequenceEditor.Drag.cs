using W = System.Windows;
using I = System.Windows.Input;
namespace TeamBar;

public partial class ButtonSequenceEditor
{
    private sealed record RuleDrag(ButtonSequenceEditor Owner, string ButtonId, RuleRow Row);
    private RuleDrag? pendingRuleDrag;
    private W.Point ruleDragStart;
    private void RuleGrip_MouseDown(object sender, I.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not W.FrameworkElement { DataContext: RuleRow row }) return;
        pendingRuleDrag = new(this, buttonId, row); ruleDragStart = e.GetPosition(RuleList);
    }
    private void Rule_MouseUp(object sender, I.MouseButtonEventArgs e) => pendingRuleDrag = null;
    private void Rule_MouseMove(object sender, I.MouseEventArgs e)
    {
        if (e.LeftButton != I.MouseButtonState.Pressed) { pendingRuleDrag = null; return; }
        if (pendingRuleDrag is not { } drag) return;
        var point = e.GetPosition(RuleList);
        if (Math.Abs(point.X - ruleDragStart.X) < W.SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(point.Y - ruleDragStart.Y) < W.SystemParameters.MinimumVerticalDragDistance) return;
        pendingRuleDrag = null;
        if (I.Mouse.Captured is System.Windows.Controls.Button button) button.ReleaseMouseCapture();
        W.DragDrop.DoDragDrop(RuleList, new W.DataObject(typeof(RuleDrag), drag), W.DragDropEffects.Move);
    }
    private RuleDrag? ValidRuleDrag(W.DragEventArgs e) => e.Data.GetData(typeof(RuleDrag)) is RuleDrag drag
        && drag.Owner == this && drag.ButtonId == buttonId && rows.Contains(drag.Row)
        && e.OriginalSource is W.FrameworkElement { DataContext: RuleRow target }
        && target.Target == drag.Row.Target ? drag : null;
    private void Rule_DragOver(object sender, W.DragEventArgs e)
    { e.Effects = ValidRuleDrag(e) is null ? W.DragDropEffects.None : W.DragDropEffects.Move; e.Handled = true; }
    private void Rule_Drop(object sender, W.DragEventArgs e)
    {
        e.Handled = true;
        if (ValidRuleDrag(e) is not { } drag || e.OriginalSource is not W.FrameworkElement { DataContext: RuleRow target }) return;
        MoveRule(drag.Row, rows.IndexOf(target) + (rows.IndexOf(drag.Row) < rows.IndexOf(target) ? 1 : 0));
    }
    internal void MoveRule(RuleRow row, int insertionIndex)
    {
        int from = rows.IndexOf(row); if (from < 0) return;
        int to = Math.Clamp(insertionIndex - (insertionIndex > from ? 1 : 0), 0, rows.Count - 1);
        if (from == to) return;
        rows.Move(from, to); FinishSequenceChange();
    }
}
