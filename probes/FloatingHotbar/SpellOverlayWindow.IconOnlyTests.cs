using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;
using M = System.Windows.Media;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private static bool Colored(M.Brush brush, string color) =>
        brush is M.SolidColorBrush solid && solid.Color == (M.Color)M.ColorConverter.ConvertFromString(color);

    internal static void TestIconOnlySpellButtons(Action<bool, string> check)
    {
        var (original, capture) = SpellOverlayTests.Fixture();
        SpellOverlayDefinition With(params OverlayButtonView[] views) => original with
        {
            Spells = original.Spells.Select((s, i) => s with { View = views[i], ClickKey = i == 1 ? "Alt+1" : null }).ToArray()
        };
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            var definition = With(OverlayButtonView.IconOnly, OverlayButtonView.IconOnly, OverlayButtonView.IconOnly, OverlayButtonView.SpellList);
            window.Render(definition, SpellOverlayRules.Evaluate(definition, capture));
            var packed = (C.Grid)window.body.Children[0];
            var run = packed.Children.OfType<C.WrapPanel>().Single();
            var cells = run.Children.OfType<C.Border>().ToArray();
            var list = packed.Children.OfType<C.Border>().Single();
            check(cells.Length == 3 && C.Grid.GetRow(run) == 0 && C.Grid.GetColumnSpan(run) == 3
                && C.Grid.GetRow(list) == 1 && C.Grid.GetColumnSpan(list) == 3,
                "Consecutive icon-only spells share one wrapping row, and a spell-list row follows on the next row.");
            var iconRows = window.rows.Where(p => !p.Key.Item3 && definition.Spells[p.Key.Item1 - 1].View == OverlayButtonView.IconOnly).ToArray();
            check(iconRows.Length == 3 && iconRows.All(p => p.Value.Time.Visibility == W.Visibility.Collapsed
                && ((C.Grid)p.Value.Border.Child).Children.OfType<C.StackPanel>().Single().Visibility == W.Visibility.Collapsed
                && p.Value.Icon.Visibility == W.Visibility.Visible),
                "Icon-only spells show the icon without a name, status text or timer.");
            var applied = window.rows[(1, 100, false)].Border; var missing = window.rows[(2, 101, false)].Border;
            check(Colored(applied.BorderBrush, AppliedBorder) && Colored(applied.Background, AppliedBackground)
                && Colored(missing.BorderBrush, MissingBorder) && Colored(missing.Background, MissingBackground),
                "An icon-only spell is green while it is on the target and red while it is missing.");
            check(applied.BorderThickness.Left == IconOnlyFrame && missing.BorderThickness.Left == IconOnlyFrame && list.BorderThickness.Left == 1,
                "Icon-only status frames keep their thicker frame after the render's repeat refresh; other rows stay at 1px.");
            check(missing.ToolTip?.ToString() == "Sample resistance debuff  [Alt + 1]\nMissing" && applied.ToolTip?.ToString() == "Sample slow\n1:34"
                && W.Automation.AutomationProperties.GetName(missing) == "Sample resistance debuff  [Alt + 1]",
                "Icon-only hover text keeps the name and shortcut and adds the status or time left on a second line.");

            var faded = capture with { Buffs = capture.Buffs! with { Effects = capture.Buffs.Effects.Where(e => e.SpellId != 100).ToArray() } };
            window.Render(definition, SpellOverlayRules.Evaluate(definition, faded));
            applied = window.rows[(1, 100, false)].Border;
            check(Colored(applied.BorderBrush, MissingBorder) && Colored(applied.Background, MissingBackground),
                "An icon-only spell turns red when its effect leaves the target.");

            var mixed = With(OverlayButtonView.Compact, OverlayButtonView.IconOnly, OverlayButtonView.IconOnly, OverlayButtonView.SpellList);
            window.Render(mixed, SpellOverlayRules.Evaluate(mixed, capture));
            packed = (C.Grid)window.body.Children[0];
            run = packed.Children.OfType<C.WrapPanel>().Single();
            var borders = packed.Children.OfType<C.Border>().ToArray();
            check(borders.Length == 2 && C.Grid.GetRow(borders[0]) == 0 && C.Grid.GetColumnSpan(borders[0]) == 1
                && C.Grid.GetRow(run) == 1 && run.Children.Count == 2 && C.Grid.GetRow(borders[1]) == 2,
                "A compact spell keeps its own row before an icon-only run, and later rows stay below it.");
        }
        finally { window.Close(); }
        TestIconOnlyGroups(check);
    }

    // A grouped (triggered) spell is green only when every required part is on the target,
    // including parts hidden by Show missing, and its frame follows each poll.
    private static void TestIconOnlyGroups(Action<bool, string> check)
    {
        var (original, capture, catalog) = SpellOverlayTests.GroupFixture();
        var definition = original with { Spells = original.Spells.Select(s => s with { View = OverlayButtonView.IconOnly }).ToArray() };
        var hidden = definition with { Spells = [definition.Spells[0] with { ShowMissing = false }, definition.Spells[1]] };
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            C.Border Group() => window.rows[(1, 70420, false)].Border;
            window.Render(hidden, SpellOverlayRules.Evaluate(hidden, capture, catalog: catalog));
            var group = Group();
            check(Colored(group.BorderBrush, window.theme.ButtonBorder) && Colored(group.Background, window.theme.Button)
                && group.ToolTip?.ToString()?.EndsWith("\n1 of 2 active", StringComparison.Ordinal) == true,
                "With Show missing off, a group with one hidden missing part keeps the plain frame and says how many parts are active.");

            window.Render(definition, SpellOverlayRules.Evaluate(definition, capture, catalog: catalog));
            check(Colored(Group().BorderBrush, MissingBorder), "With Show missing on, a group with a missing part is red.");

            var both = capture with { Buffs = capture.Buffs! with { Effects =
                [.. capture.Buffs.Effects, new(2, 67167, "Caustic Blood Rk. III", capture.CharacterName, 55000, 42)] } };
            window.Render(definition, SpellOverlayRules.Evaluate(definition, both, catalog: catalog));
            group = Group();
            check(Colored(group.BorderBrush, AppliedBorder) && Colored(group.Background, AppliedBackground),
                "A group is green once every part is on the target.");

            var unknown = both with { Buffs = both.Buffs! with { Effects = both.Buffs.Effects
                .Select(e => e.SpellId == 67174 ? e with { CasterName = null } : e).ToArray() } };
            window.Render(definition, SpellOverlayRules.Evaluate(definition, unknown, catalog: catalog));
            check(ReferenceEquals(group, Group()) && Colored(group.BorderBrush, window.theme.ButtonBorder)
                && Colored(group.Background, window.theme.Button) && group.ToolTip?.ToString()?.EndsWith("\nCheck caster", StringComparison.Ordinal) == true,
                "A part changing from active to caster unknown updates the frame on the next poll without rebuilding the layout.");
        }
        finally { window.Close(); }
    }

    // Clicking, holding to repeat and pencil-mode editing behave as they do for Compact,
    // including for an icon on the second line of a wrapped run.
    internal static async Task TestIconOnlyInteraction(Action<bool, string> check)
    {
        var (original, capture) = SpellOverlayTests.Fixture();
        var definition = original with { Locked = true, X = 0, Y = 0, Width = 150,
            Spells = original.Spells.Select((s, i) => s with { View = OverlayButtonView.IconOnly, ClickKey = $"Alt+{i + 1}" }).ToArray() };
        var display = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        var requests = new List<SpellClickRequest>();
        string? replyKey = null;
        long now = 10000; display.ClickGestureClock = () => now;
        try
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            display.Render(definition, SpellOverlayRules.Evaluate(definition, capture));
            display.Place(definition, new GameFrame("icon-only", "Fixture", new(area.Left, area.Top, 1800, 1200)));
            display.UpdateLayout();
            async Task Settle() => await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
            await Settle();
            Task<SpellClickReply?> Send(SpellClickRequest request)
            {
                requests.Add(request);
                return Task.FromResult<SpellClickReply?>(new(true, "Fixture", false, RepeatingActionKey: replyKey));
            }
            System.Drawing.Point Point(C.Border border)
            {
                var point = border.PointToScreen(new(border.ActualWidth / 2, border.ActualHeight / 2));
                return new((int)point.X, (int)point.Y);
            }
            async Task Click(C.Border border, int duration)
            {
                var screen = Point(border);
                display.RoutedSpellMouse(0x201, screen); now += duration; display.RoutedSpellMouse(0x202, screen); await Settle();
            }
            display.SetClickContext(capture);
            display.SetClickConnection(true, false, "Ready", Send);

            var first = display.clickRows[0].Border;
            var wrapped = display.clickRows.FirstOrDefault(r => r.Border.TranslatePoint(new(), first).Y >= first.ActualHeight);
            check(wrapped.Border is not null, "A narrow column wraps the icon-only run onto a second line.");
            await Click(wrapped.Border!, 0);
            check(requests.Count == 1 && requests[0].Kind == "tap" && requests[0].SpellId == wrapped.Parent.SpellId
                && requests[0].Key == wrapped.Parent.ClickKey && !requests[0].Repeat,
                "A click on an icon on the wrapped line casts that spell with its own key.");

            var spell = display.clickRows.Single(r => r.Parent.SpellId == 100);
            replyKey = RepeatActionKeys.Spell(definition.Id, spell.Parent.SpellId, spell.Parent.Target);
            display.RoutedSpellMouse(0x201, Point(spell.Border)); now += RepeatHoldMilliseconds;
            display.StartHeldSpellRepeat(); await Settle();
            var accent = (M.Color)M.ColorConverter.ConvertFromString(display.theme.Accent);
            check(requests.Count == 2 && requests[^1].Repeat && spell.Border.BorderThickness.Left == IconOnlyFrame + 1
                && ((M.SolidColorBrush)spell.Border.BorderBrush).Color == accent,
                "Holding an icon-only spell starts repeat and shows an accent frame thicker than its status frame.");
            display.RoutedSpellMouse(0x202, Point(spell.Border)); await Settle();
            display.Render(definition, SpellOverlayRules.Evaluate(definition, capture));
            check(spell.Border.BorderThickness.Left == IconOnlyFrame + 1,
                "The repeat frame survives the next poll.");
            replyKey = null; await Click(spell.Border, 0);
            check(requests.Count == 3 && requests[^1].Kind == "stop-repeat" && spell.Border.BorderThickness.Left == IconOnlyFrame
                && Colored(spell.Border.BorderBrush, AppliedBorder),
                "Stopping repeat restores the green status frame and its thickness.");

            int? opened = null;
            display.OpenSpellSettings = (_, spellId, _) => opened = spellId;
            display.editingButtons = true; display.UpdateInputMode();
            display.Render(definition, SpellOverlayRules.Evaluate(definition, capture));
            var edited = display.clickRows.Last();
            edited.Border.RaiseEvent(new I.MouseButtonEventArgs(I.Mouse.PrimaryDevice, 0, I.MouseButton.Left) { RoutedEvent = W.UIElement.MouseLeftButtonUpEvent });
            check(opened == edited.Parent.SpellId && requests.Count == 3,
                "In pencil mode, clicking an icon-only spell opens that spell's settings without casting.");
            display.editingButtons = false; display.UpdateInputMode();
        }
        finally { display.Close(); }
    }
}
