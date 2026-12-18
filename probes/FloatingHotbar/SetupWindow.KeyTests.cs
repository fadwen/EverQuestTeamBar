using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;
namespace TeamBar;

public partial class SetupWindow
{
    private void KeyPickerSelfTest(Action<bool, string> check)
    {
        static IEnumerable<W.DependencyObject> Children(W.DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < M.VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Children(M.VisualTreeHelper.GetChild(root, i))) yield return child;
        }
        Sequences.ShowButtonKeys(); Settle();
        var row = Sequences.rows[0]; string original = row.Chord;
        var view = Children(Sequences.RuleList).OfType<InlineSequenceRow>().First(c => c.Actions.Contains(row));
        view.Edit(row); Settle();
        var picker = view.Record;
        void Record(string chord)
        {
            picker.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, picker));
            check(KeyRecorder.Current?.Button == picker, "Sequence key starts recording.");
            KeyRecorder.Complete(chord); Settle();
            check(row.Chord == chord && Children(view.Steps).OfType<C.TextBlock>().Any(t => t.Text == chord) && selected!.Rules[0].Key == chord,
                "Recording updates the displayed and saved sequence key for " + chord);
        }
        foreach (string key in KeyboardShortcuts.KeysByScan.Values) Record(key);
        foreach (int modifiers in Enumerable.Range(0, 8)) Record(SpellOverlayKey.Format("6", modifiers));
        Record(original);
        var originalRules = selected!.Rules.ToArray();
        Sequences.AddRow(row.Target, "Alt+7"); CaptureRules(); MarkChanged();
        check(SaveControl.IsEnabled, "Multiple keypresses for one recipient must be saveable.");
        var added = Sequences.rows.Last(); Sequences.MoveRule(added, 0);
        check(selected.Rules[0].Key == "Alt+7", "Reordering a keypress lost its modifier or position.");
        LoadButton(); Settle();
        check(Sequences.rows[0].Chord == "Alt+7" && Children(Sequences.RuleList).OfType<InlineSequenceRow>().Any(v => v.Actions.Length > 1), "Reloading the editor lost a modifier chord.");
        selected.Rules = originalRules; LoadButton();
    }
}
