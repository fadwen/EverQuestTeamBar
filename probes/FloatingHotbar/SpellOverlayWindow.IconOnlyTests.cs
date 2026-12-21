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
            check(ReferenceEquals(applied, window.rows[(1, 100, false)].Border),
                "A change in icon status preserves the hit target during a press.");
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
        TestLiveActionFeedback(check);
    }

    private static void RenderIconOnlyPreview(string path, Action<bool,string> check)
    {
        var (original, _) = SpellOverlayTests.Fixture();
        int[] icons = [56, 104, 131, 138, 42, 117, 33];
        var spells = icons.Select((id, i) => new SpellWatch(200 + i, $"Effect {i + 1}", IconId: id, ClickKey: $"Alt+{i+1}")
            { View = OverlayButtonView.IconOnly }).ToArray();
        var definition = original with { Character = "Fellwort", PersonaClass = "Shaman", Width = 338, Spells = spells };
        string[] states = ["Missing", "Active", "Caster unknown", "Missing", "Active", "Active", "Missing"];
        var rows = spells.Select((s,i) => new WatchedSpellRow(i+1, s, states[i], states[i]=="Active" ? 94000 : null, s.IconId)).ToArray();
        var display = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        try
        {
            display.Render(definition, new SpellOverlayState("a forest spider", "", rows)
                { CharacterClass = "Shaman", CharacterHealthPercent = 96, CharacterEndurancePercent = 86,
                    CharacterManaPercent = 77, TargetHealthPercent = 68 });
            var content = (W.FrameworkElement)display.Content;
            content.Measure(new(display.Width, double.PositiveInfinity));
            content.Arrange(new W.Rect(0,0,display.Width,content.DesiredSize.Height));
            content.UpdateLayout();
            check(display.clickRows.Select(r => r.Border.TranslatePoint(new(), content).Y).Distinct().Count() == 1 &&
                display.clickRows.All(r => r.Border.ActualWidth > 0), "Seven icon-only spells fit on one wide row.");
            SavePreview(content, path);
        }
        finally { display.Close(); }
    }

    private static void SavePreview(W.FrameworkElement content, string path)
    {
        var bitmap = new M.Imaging.RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth),
            (int)Math.Ceiling(content.ActualHeight), 96, 96, M.PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new M.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(M.Imaging.BitmapFrame.Create(bitmap));
        using var stream = new FileStream(path, FileMode.CreateNew);
        encoder.Save(stream);
    }

    private static void TestIconOnlyGroups(Action<bool, string> check)
    {
        // The container suite also runs on clean Windows machines without an EQ installation.
        // Exercise the real group resolver using the two required effects in the fixture.
        LocalSpellRecord[] spells =
        [
            new(70420, "Fixture group", 0, 5, 42, 0, 1, true,
                [new(0, 470, 100, 901, 100, 0), new(1, 470, 100, 902, 100, 0)]),
            new(67167, "Caustic Blood Rk. III", 10, 5, 42, 901, 10, true, []),
            new(67174, "Nectar of Obscurity Rk. II", 10, 5, 42, 902, 5, true, []),
            new(72115, "Breath of Pustim", 10, 5, 41, 0, 1, true, [])
        ];
        var names = new SpellNames(spells.ToDictionary(s => s.Id, s => s.Name), "icon-only-fixture", null,
            spells.ToDictionary(s => s.Id));
        var (original, capture, catalog) = SpellOverlayTests.GroupFixture(names);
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
            var before = spell.Border.RenderSize;
            replyKey = RepeatActionKeys.Spell(definition.Id, spell.Parent.SpellId, spell.Parent.Target);
            display.RoutedSpellMouse(0x201, Point(spell.Border)); now += RepeatHoldMilliseconds;
            display.StartHeldSpellRepeat(); await Settle();
            var accent = (M.Color)M.ColorConverter.ConvertFromString(display.theme.Accent);
            check(requests.Count == 2 && requests[^1].Repeat && spell.Border.BorderThickness.Left == IconOnlyFrame + 1
                && ((M.SolidColorBrush)spell.Border.BorderBrush).Color == accent,
                "Holding an icon-only spell starts repeat and shows an accent frame thicker than its status frame.");
            display.UpdateLayout();
            check(spell.Border.RenderSize == before, "Repeat preserves the outer icon size and wrap positions.");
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
