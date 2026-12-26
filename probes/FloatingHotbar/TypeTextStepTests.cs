using System.Text.Json;
using TeamBar;

internal static class TypeTextStepTests
{
    internal const string Example = "/useitem Really Long Item Name";
    internal static void Run(TeamDefinition legacy, ClientBinding[] clients, Action<bool, string> check, Action<Action, string> reject)
    {
        var target = legacy.Buttons[0].Rules[0].Target;
        TeamDefinition With(string key) => legacy with { Buttons = [new("type", "Type", [new(target, key) { PauseAfterMilliseconds = 700 }, new(target, "F1")])] };
        var literal = new TypeTextStep("  /useitem A+B  ", false);
        check(TypeTextStep.Parse(literal.Key) == literal && TypeTextStep.Parse("Shift+Q") == null,
            "Text preserves leading and trailing spaces and literal plus signs without changing existing actions.");
        foreach (string invalid in new[] { "", "line\nbreak", "embedded\ttab", "é", new string('x', TypeTextStep.MaxLength + 1) })
            reject(() => Routing.Validate(With("Type text: " + invalid), clients), "Invalid text cannot become a partial sequence.");
        RoutedTap[] Route(string value, bool submit)
        {
            var team = With(new TypeTextStep(value, submit).Key);
            var saved = JsonSerializer.Deserialize<TeamDefinition>(JsonSerializer.Serialize(team, Program.Json), Program.Json)!;
            Routing.Validate(saved, clients);
            return Routing.Resolve(saved, "type", clients);
        }

        var typed = Route(Example, false);
        check(typed.Length == 2 && typed[0].TextStep == new TypeTextStep(Example, false) &&
            !JsonSerializer.Serialize(typed).Contains(Example), "A long text step consumes one rule and keeps the input out of routing logs.");
        var expanded = TapSequence.Recipients(typed).Single();
        check(expanded.Length == Example.Length + 1 && expanded[0].Scan == 0x35 &&
            expanded[8].Scan == 0x39 && expanded[9] is { Scan: 0x13, Modifiers: 1 } &&
            expanded[12].Scan == 0x26 && expanded[13].Scan == 0x26 && expanded[^1].Key == "F1" &&
            expanded.All(t => t.Scan != 0x1c), "Literal slash, spaces, uppercase, repeated letters and a following recorded key are preserved without Enter.");
        var chords = TapSequence.Recipients(Route("aA +!?'\"[]{}\\|", true)).Single();
        check(chords.Select(t => t.Key).SequenceEqual(["A", "Shift+A", "Space", "Shift+=", "Shift+1", "Shift+/", "'",
            "Shift+'", "[", "]", "Shift+[", "Shift+]", "\\", "Shift+\\", "Enter", "F1"]),
            "Shifted punctuation and mixed case use physical chords with one optional Enter.");
        var normal = chords[^1] with { ProcessId = 22 };
        var capital = chords[1] with { ProcessId = 11 };
        check(Backend.FormatTaps(1, [capital, normal]) == "text-chord 1 11 30 1 1 22 59 0 0" &&
            Backend.FormatTaps(2, [chords[^2] with { ProcessId = 11 }], spell: true) == "text-chord 2 11 28 0 1",
            "Fast text timing applies only to typed recipients, including the final Enter on the ability channel.");
        check(Backend.FormatTaps(3, [normal]) == "tap 3 22 59" &&
            Backend.FormatTaps(4, [normal with { Modifiers = 2 }]) == "chord 4 22 59 2" &&
            Backend.FormatTaps(5, [normal], spell: true) == "spell-chord 5 22 59 0",
            "Ordinary keys and spells retain their original delivery and hold times.");
        string printable = new(Enumerable.Range(32, 95).Select(i => (char)i).ToArray());
        var ascii = TapSequence.Recipients(Route(printable, false)).Single()[..^1];
        check(ascii.Length == 95 && ascii.All(t => t.Scan > 0 && t.Modifiers is 0 or 1) &&
            ascii.Select(t => (t.Scan, t.Modifiers)).Distinct().Count() == 95, "Every supported printable character has a distinct physical stroke.");
        check(TapSequence.Create(Route(new string('z', TypeTextStep.MaxLength), true)).Count == TypeTextStep.MaxLength + 2,
            "The sequence limit counts configured steps, not letters.");

        var steps = Route("AZ", true);
        var plan = new ScheduledTapSequence(steps);
        check(plan.TakeReady(0).Single().Key == "Shift+A" && plan.InFlight, "Only one letter per recipient is in flight.");
        plan.Acknowledge(50);
        plan.AssignTurns([], drainingGroup: true);
        check(plan.HasReservations && plan.Due(50).Single().Key == "Shift+Z",
            "A queued group command must wait until typing completes.");
        plan.TakeReady(50);
        plan.Acknowledge(80);
        check(plan.TakeReady(80).Single().Key == "Enter", "The final Enter follows the last release immediately.");
        plan.Acknowledge(110);
        check(!plan.HasReservations && !plan.Due(809).Any() && plan.Due(810).Single().Key == "F1",
            "Only the final stroke starts the configured pause.");
        var cycle = new RepeatInterval(1000, 1000);
        var repeat = new ScheduledTapSequence([steps[0] with { RepeatInterval = cycle },
            steps[1] with { ProcessId = 22, RepeatInterval = cycle }], _ => 1000);
        repeat.TakeReady(0); repeat.Acknowledge(10);
        repeat.WaitForInput(11, 10);
        check(repeat.ReservedRecipients.SequenceEqual([11]) && repeat.Due(80).Single().Key == "Shift+Z",
            "A held key defers the next letter without truncating a multi-recipient repeat.");
        repeat.TakeReady(80); repeat.Acknowledge(90);
        repeat.Stop(11, 100);
        check(!repeat.Due(100).Any(t => t.Key == "Enter"), "Cancelling mid-text never submits a partial line.");
    }
}

internal sealed partial class FloatingWorkspace
{
    internal void TypeTextSelfTest()
    {
        Start(); EditionWait(() => Ready);
        var rule = live.Team.Buttons[0].Rules[0];
        RoutedTap[] Route(string text, bool submit)
        {
            var team = live.Team with { Buttons = [new("typing", "Typing",
                [rule with { Key = new TypeTextStep(text, submit).Key }])] };
            Routing.Validate(team, live.Clients);
            return Routing.Resolve(team, "typing", live.Clients);
        }
        var delivered = new List<string>();
        CheckButtonInput = (_, tap) => { delivered.Add(tap.Key); return null; };
        busy = true;
        BeginTapSequence(Route(TypeTextStepTests.Example, false));
        EditionWait(() => !busy);
        StandaloneTests.Check(!Failed && sequence == TypeTextStepTests.Example.Length && delivered.Count == sequence &&
            delivered[0] == "/" && delivered[^1] == "E" && !delivered.Contains("Enter"),
            "The fixture sender releases every letter of the command without an implicit Enter.");
        delivered.Clear();
        busy = true;
        BeginTapSequence(Route("a+B", true));
        EditionWait(() => !busy);
        StandaloneTests.Check(!Failed && delivered.SequenceEqual(["A", "Shift+=", "Shift+B", "Enter"]),
            "A text step can explicitly finish with one Enter.");
        Write("type_text_test_pass", new { gameInput = false });
        Close();
    }
}
