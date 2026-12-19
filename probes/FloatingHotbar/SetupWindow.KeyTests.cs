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
        view.ChooseKey.IsOpen = true;
        check(view.ChooseKey.IsVisible && view.ChooseKey.Selection == SpellOverlayKey.Format("6", 7), "Choose a key starts from the step's current key.");
        view.ChooseKey.TestChoose("Home", ctrl: true); Settle();
        check(row.Chord == "Ctrl+Home" && selected!.Rules[0].Key == "Ctrl+Home" && !view.ChooseKey.IsOpen, "Choosing a key by name updates the saved sequence key.");
        Record(original);
        var originalRules = selected!.Rules.ToArray();
        Sequences.AddRow(row.Target, "Alt+7"); CaptureRules(); MarkChanged();
        check(SaveControl.IsEnabled, "Multiple keypresses for one recipient must be saveable.");
        var added = Sequences.rows.Last(); Sequences.MoveRule(added, 0);
        check(selected.Rules[0].Key == "Alt+7", "Reordering a keypress lost its modifier or position.");
        LoadButton(); Settle();
        check(Sequences.rows[0].Chord == "Alt+7" && Children(Sequences.RuleList).OfType<InlineSequenceRow>().Any(v => v.Actions.Length > 1), "Reloading the editor lost a modifier chord.");
        var fresh = Children(Sequences.RuleList).OfType<InlineSequenceRow>().First(v => v.Actions.Length > 0);
        int count = Sequences.rows.Count; fresh.ChooseAction(); Settle();
        fresh.NewKeyChoice.TestChoose("PageUp", shift: true); Settle();
        check(Sequences.rows.Count == count + 1 && Sequences.rows.Any(r => r.Chord == "Shift+PageUp" && r.Target == fresh.Recipient)
            && selected.Rules.Any(r => r.Key == "Shift+PageUp"), "Choosing a key by name adds a step without recording.");
        var chosen = new List<(string?, string)>();
        var accordion = new PersonaKeyAccordion("Tester", ["Warrior"], persona => persona is null ? "Alt+F" : null, (_, _, _) => { },
            (persona, chord) => chosen.Add((persona, chord)), _ => { }, "Automatic");
        var pickers = accordion.PersonaRows.Children.OfType<C.Border>().Select(b => (object)b.Child).Prepend(accordion.DefaultEditor.Content)
            .OfType<C.StackPanel>().Select(p => p.Children.OfType<KeyChoice>().Single()).ToArray();
        pickers[0].IsOpen = true;
        check(pickers.Length == 2 && pickers[0].Selection == "Alt+F", "Hot Keys offer Choose a key for the default and each persona.");
        pickers[0].TestChoose("Home"); pickers[1].TestChoose("Insert", alt: true);
        check(chosen.SequenceEqual([((string?)null, "Home"), ("Warrior", "Alt+Insert")]), "Choosing a Hot Keys key saves it for that character or persona.");
        selected.Rules = originalRules; LoadButton();
    }
}
