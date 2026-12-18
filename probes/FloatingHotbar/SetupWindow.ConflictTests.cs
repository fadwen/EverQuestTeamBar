using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace TeamBar;

internal static class MappingConflictEditorTests
{
    internal static void Run(string directory)
    {
        using var access = GameDataAccess.FixtureScope(false);
        Directory.CreateDirectory(directory);
        string profile = Path.Combine(directory, "team.json");
        var team = new TeamDefinition(1, [new("maple", "Maple"), new("cedar", "Cedar"), new("willow", "Willow")],
            [new("maple-shaman", "maple", "Shaman"), new("cedar-cleric", "cedar", "Cleric"),
             new("maple-berserker", "maple", "Berserker"), new("maple-ranger", "maple", "Ranger"),
             new("willow-bard", "willow", "Bard"), new("willow-shaman", "willow", "Shaman")], []);
        TeamEditing.Save(profile, team, []);
        var conflict = new StandaloneButton(1, "conflicted", "Needs a recipient choice", team.Characters, team.Personas,
            [new(new(PersonaId: "maple-shaman"), "1"), new(new(CharacterId: "maple", Class: "Shaman"), "2")], []);
        var normal = conflict with { Id = "normal", Label = "Working sequence", Rules = [new(new(CharacterId: "cedar"), "1"), new(new(CharacterId: "cedar"), "2")] };
        var multi = conflict with { Id = "multi", Label = "Spam 1 2", Rules = [
            new(new(CharacterId: "cedar"), "1"), new(new(CharacterId: "cedar"), "2"),
            new(new(PersonaId: "maple-berserker"), "1"), new(new(PersonaId: "maple-berserker"), "2"),
            new(new(PersonaId: "willow-bard"), "1")] };
        var defaults = conflict with { Id = "defaults", Label = "Combat keys", Rules = [
            new(new(CharacterId: "maple"), "1") { PauseAfterMilliseconds = 1250 }, new(new(CharacterId: "maple"), "2"),
            new(new(PersonaId: "maple-berserker"), "3"), new(new(PersonaId: "maple-berserker"), "4"),
            new(new(Class: "Shaman"), "6")] };
        foreach (var button in new[] { conflict, normal, multi, defaults }) StandaloneButtons.Save(StandaloneButtons.PathFor(profile, button.Id), button, null);
        DetectedClient[] clients = [new(11, 1, 111, 0, new("Maple", 10, 130), true), new(22, 2, 222, 1000, new("Cedar", 2, 130), true)];
        var setup = new SetupWindow(profile, "no-input-fixture", () => new(clients, []), userSettings: new MemoryUserSettingsStore());
        try { setup.MappingConflictSelfTest(directory); }
        finally { setup.CloseUsabilityFixture(); }
    }
}

public partial class SetupWindow
{
    internal void MappingConflictSelfTest(string directory)
    {
        SynchronizationContext.SetSynchronizationContext(new W.Threading.DispatcherSynchronizationContext(Dispatcher));
        Show(); Settle();
        long until = Environment.TickCount64 + 5000;
        while (refreshing && Environment.TickCount64 < until) { Settle(); Thread.Sleep(5); }
        ShowStandaloneLibrary("conflicted"); Settle();
        var conflicted = selected!;
        var persisted = File.ReadAllBytes(StandaloneButtons.PathFor(profilePath, conflicted.Id));
        StandaloneTests.Check(clients.Count == 2 && conflicted.HasConflict && Sequences.rows.All(row => row.HasConflict)
            && ButtonConflictMessage.IsVisible && ButtonConflictMessage.Text.Contains("selected characters"),
            "A saved tied-selector conflict must open normally and explain the disabled button and affected Sequences.rows.");
        StandaloneTests.Check(SaveControl.IsEnabled && CanConnectHotkeys && !conflicted.Dirty
            && !standaloneDrafts.Single(draft => draft.Id == "normal").HasConflict,
            "A conflict must keep editing, save, and connect available without flagging an unrelated ordered sequence.");
        var errorColor = ((M.SolidColorBrush)FindResource("Error")).Color;
        var name = SettingsDescendants(ButtonList).OfType<C.TextBlock>().Single(text => text.Name == "LibraryButtonName" && text.DataContext == conflicted);
        var borders = SettingsDescendants(Sequences.RuleList).OfType<C.Border>().Where(border => border.Name == "MappingRule").ToArray();
        StandaloneTests.Check(((M.SolidColorBrush)name.Foreground).Color == errorColor && borders.Length == 2
            && borders.All(border => border.BorderThickness == new W.Thickness(2) && ((M.SolidColorBrush)border.BorderBrush).Color == errorColor),
            "The rendered library name and both conflicting mapping borders must use the red error color.");
        RenderSettings(Path.Combine(directory, "conflict-dark.png"));
        clients.Single(client => client.Name == "Maple").Included = false; Settle();
        StandaloneTests.Check(conflicted.HasConflict && ButtonConflictMessage.Text.Contains("saved persona") && CanConnectHotkeys
            && !conflicted.Dirty && persisted.SequenceEqual(File.ReadAllBytes(StandaloneButtons.PathFor(profilePath, conflicted.Id))),
            "An inactive conflict remains visible without disabling other clients, rewriting mappings, or marking diagnostic refreshes dirty.");
        var legacy = SettingsDescendants(Sequences.CharacterKeyRows).OfType<InlineSequenceRow>().Single(v => v.Actions.Contains(Sequences.rows[1]));
        legacy.Edit(Sequences.rows[1]); Settle();
        Click(legacy.MoveTo);
        legacy.Options.SelectedItem = Sequences.rows[0].Target;
        Click(legacy.Confirm);
        StandaloneTests.Check(!conflicted.HasConflict && Sequences.rows.All(row => !row.HasConflict) && !ButtonConflictMessage.IsVisible
            && SaveControl.IsEnabled && FlushAutoSave(), "Using the same recipient for both keys must clear the conflict and save the ordered sequence.");
        var saved = StandaloneButtons.Load(profilePath).Single(button => button.Value.Id == conflicted.Id).Value;
        StandaloneTests.Check(saved.Rules.Select(rule => rule.Key).SequenceEqual(["1", "2"])
            && saved.Rules.Select(rule => rule.Target).Distinct().Count() == 1, "Fixing the recipient must preserve both ordered keypresses.");

        ShowStandaloneLibrary("multi"); Settle();
        InlineSequenceRow Find(string id) => SettingsDescendants(Sequences.CharacterKeyRows).OfType<InlineSequenceRow>()
            .Single(v => (v.Recipient.Target.PersonaId ?? v.Recipient.Target.CharacterId) == id);
        void Click(C.Button b)
        {
            StandaloneTests.Check(b.IsEnabled && b.IsVisible, "Expected a visible, enabled sequence control " + b.Content);
            b.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, b)); Settle();
        }
        var original = selected!.Rules.ToArray();
        StandaloneTests.Check(Find("cedar").Actions.Length == 2 && Find("maple-berserker").Actions.Length == 2
            && Find("willow-bard").Actions.Length == 1 && !selected.Dirty,
            "All five saved keys are shown under their own character and persona without rewriting the button.");
        RenderSettings(Path.Combine(directory, "inline-sequences.png"));
        void Enable(InlineSequenceRow view)
        {
            view.EnabledKey.IsChecked = true;
            view.EnabledKey.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, view.EnabledKey));
            Settle();
            StandaloneTests.Check(view.Add.IsVisible && !IsRecordingKeyboardShortcut && view.Actions.Length == 0,
                "Selecting an empty recipient must show + without recording.");
        }
        Enable(Find("maple"));
        Enable(Find("maple-ranger"));
        StandaloneTests.Check(!selected.Dirty && selected.Rules.SequenceEqual(original),
            "Selecting several recipients does not modify the saved sequence.");
        RenderSettings(Path.Combine(directory, "inline-first-key.png"));
        Click(Find("maple-ranger").Add); Click(Find("maple-ranger").NewKey);
        KeyRecorder.Complete("Alt+5"); Settle();
        StandaloneTests.Check(Find("maple").Add.IsVisible && Find("maple").EnabledKey.IsChecked == true &&
            Find("maple-ranger").Actions.Single().Chord == "Alt+5", "Adding the first key preserves other checked Sequences.rows.");
        Click(Find("maple-ranger").Add); Click(Find("maple-ranger").NewKey); KeyRecorder.Complete("2"); Settle();
        var recipient = Find("maple-ranger");
        Click(SettingsDescendants(recipient.Steps).OfType<C.Button>().First(b => b.DataContext == recipient.Actions[0]));
        recipient.Pause.Text = "1.25"; Settle();
        Click(recipient.Later);
        StandaloneTests.Check(Find("maple-berserker").Actions[0].Chord == "1" &&
            Find("maple-ranger").Actions[1].Chord == "Alt+5" && Find("maple-ranger").Actions[1].PauseAfterMilliseconds == 1250,
            "Reordering moves the pause and leaves the other persona untouched.");
        for (int i = 0; i < 2; i++)
        {
            recipient = Find("maple-ranger");
            recipient.Edit(recipient.Actions[0]); Settle(); Click(recipient.Remove);
        }
        StandaloneTests.Check(!Find("maple-ranger").Add.IsVisible && FlushAutoSave()
            && StandaloneButtons.Load(profilePath).Single(s => s.Value.Id == "multi").Value.Rules.SequenceEqual(original),
            "Removing the new keys clears their row and saves only the five original actions.");
        ShowStandaloneLibrary("normal"); Settle(); ShowStandaloneLibrary("multi"); Settle();
        StandaloneTests.Check(!Find("maple").Add.IsVisible, "Pending selections stay local to the current button edit.");

        ShowStandaloneLibrary("defaults"); Settle();
        PersonaKeyAccordion Maple() => Sequences.CharacterKeyRows.Children.OfType<PersonaKeyAccordion>().Single(g => g.Character == "Maple");
        string[] Keys(string persona) => Routing.Resolve(CurrentTeam() with { Buttons = [selected!.Build()] },
            selected!.Id, [new(persona, 11, 1)]).Select(tap => tap.Key).ToArray();
        string[] Preview(string persona) => Find(persona).Steps.Children.OfType<C.Border>()
            .Where(b => !b.IsHitTestVisible).SelectMany(b => SettingsDescendants(b).OfType<C.TextBlock>())
            .Where(t => t.Text.Length != 0).Select(t => t.Text).ToArray();
        void Clear(string id)
        {
            var box = Find(id).EnabledKey;
            box.IsChecked = false;
            box.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, box)); Settle();
        }
        StandaloneTests.Check(Maple().Summary.Text == "1 override" && Find("maple-berserker").SequenceStatus.Text == "Override"
            && Keys("maple-berserker").SequenceEqual(["3", "4"]) && Preview("maple-berserker").Length == 0,
            "An override replaces the complete character sequence in the editor and sender.");
        var ranger = Find("maple-ranger");
        var muted = ((M.SolidColorBrush)FindResource("Muted")).Color;
        StandaloneTests.Check(!selected!.Dirty && ranger.Actions.Length == 0 && !ranger.Steps.AllowDrop
            && ranger.SequenceStatus.Text == "Uses default" && Preview("maple-ranger").SequenceEqual(["1", " · 1.25 s", "2"])
            && ranger.Steps.Children.OfType<C.Border>().SelectMany(b => SettingsDescendants(b).OfType<C.TextBlock>())
                .All(t => ((M.SolidColorBrush)t.Foreground).Color == muted)
            && Keys("maple-shaman").SequenceEqual(["1", "2"]) && Preview("maple-shaman").SequenceEqual(Preview("maple-ranger")),
            "Inherited keys and pauses are read-only, muted and prefer the character default over a class default.");
        Maple().BringIntoView(); Settle();
        RenderSettings(Path.Combine(directory, "persona-defaults.png"));
        Enable(ranger);
        StandaloneTests.Check(!selected.Dirty && Preview("maple-ranger").Length == 3 && Maple().Summary.Text == "1 override",
            "A checked empty row keeps its live default preview until the first recording.");
        var any = Find("maple");
        any.Edit(any.Actions[0]); Settle();
        any.Pause.Text = "2.5"; Settle();
        Click(any.Record); KeyRecorder.Complete("Alt+1"); Settle();
        StandaloneTests.Check(Preview("maple-ranger").SequenceEqual(["Alt+1", " · 2.5 s", "2"])
            && Keys("maple-berserker").SequenceEqual(["3", "4"]), "Default edits update inherited chips without changing overrides.");
        Click(ranger.Add); Click(ranger.NewKey); KeyRecorder.Complete("Ctrl+5"); Settle();
        StandaloneTests.Check(Keys("maple-ranger").SequenceEqual(["Ctrl+5"]) && Maple().Summary.Text == "2 overrides"
            && FlushAutoSave() && StandaloneButtons.Load(profilePath).Single(d => d.Value.Id == "defaults").Value.Rules.Length == 6,
            "Only explicit keys are saved and counted as overrides.");
        Clear("maple-ranger");
        StandaloneTests.Check(Preview("maple-ranger").SequenceEqual(["Alt+1", " · 2.5 s", "2"])
            && Keys("maple-ranger").SequenceEqual(["Alt+1", "2"]), "Unchecking an override restores the current default.");
        Clear("maple");
        StandaloneTests.Check(Maple().Summary.Text == "1 persona" && Find("maple-ranger").SequenceStatus.Text == "Off"
            && Keys("maple-ranger").Length == 0 && Keys("maple-berserker").SequenceEqual(["3", "4"])
            && Find("maple-shaman").SequenceStatus.Text == "Uses legacy keys" && Preview("maple-shaman").SequenceEqual(["6"])
            && Keys("maple-shaman").SequenceEqual(["6"]) && FlushAutoSave(),
            "Saved class keys remain active when there is no character or persona sequence.");
        var oldKeys = SettingsDescendants(Sequences.CharacterKeyRows).OfType<InlineSequenceRow>()
            .Single(v => v.Recipient.Target is { CharacterId: null, PersonaId: null });
        StandaloneTests.Check(!oldKeys.Add.IsVisible && !oldKeys.EnabledKey.IsVisible && oldKeys.Actions.Single().Chord == "6",
            "An existing class-wide key stays accessible without offering a class selector or add button.");
        var berserker = Find("maple-berserker");
        berserker.Edit(berserker.Actions[0]); Settle(); Click(berserker.MoveTo);
        var destinations = berserker.Options.Items.Cast<RecipientChoice>().ToArray();
        StandaloneTests.Check(destinations.Count(c => c.Target.Audience == TeamAudience.AllCharacters) == 1 &&
            destinations.All(c => c.Target.Audience != null || c.Target.CharacterId != null || c.Target.PersonaId != null),
            "Move key offers All characters once and never offers a legacy class-wide destination.");
        oldKeys.Edit(oldKeys.Actions.Single()); Settle(); Click(oldKeys.MoveTo);
        oldKeys.Options.SelectedItem = Find("maple-shaman").Recipient;
        Click(oldKeys.Confirm);
        StandaloneTests.Check(Find("maple-shaman").Actions.Single().Chord == "6" && FlushAutoSave() &&
            StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == "defaults").Value.Rules
                .All(r => r.Target.PersonaId != null || r.Target.CharacterId != null),
            "A legacy key can be reassigned to a persona without leaving a class-wide mapping.");
        var shared = (InlineSequenceRow)Sequences.AllEditor.Content;
        Enable(shared); Click(shared.Add); Click(shared.NewKey); KeyRecorder.Complete("End"); Settle();
        StandaloneTests.Check(FlushAutoSave() && Keys("maple-ranger").SequenceEqual(["End"])
            && Preview("maple-ranger").SequenceEqual(["End"]) && Keys("maple-shaman").SequenceEqual(["6"])
            && Keys("maple-berserker").SequenceEqual(["3", "4"]) && !selected.Dirty,
            "Hot Keys saves All characters and previews inherited steps without replacing individual sequences.");
        Sequences.SkipActive.IsChecked = true;
        Sequences.SkipActive.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent, Sequences.SkipActive));
        Settle();
        StandaloneTests.Check(FlushAutoSave() && StandaloneButtons.Load(profilePath).Single(b => b.Value.Id == "defaults")
            .Value.Rules.Single(r => r.Target.Audience != null).Target.Audience == TeamAudience.AllOtherCharacters,
            "Hot Keys saves the active-window exclusion with the shared sequence.");
        Sequences.AllEditor.BringIntoView(); Settle();
        RenderSettings(Path.Combine(directory, "all-characters.png"));
    }
}
