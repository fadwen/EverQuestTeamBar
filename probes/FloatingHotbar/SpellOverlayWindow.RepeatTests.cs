using W = System.Windows;
using M = System.Windows.Media;
using C = System.Windows.Controls;

namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    internal static void RunRepeatFeedback(string output)
    {
        using var permissions = GameDataAccess.FixtureScope(true);
        var checks = new List<string>(); Exception? failure = null;
        var app = new W.Application(); var window = new W.Window { Width = 100, Height = 100, ShowInTaskbar = false };
        window.Loaded += async (_, _) =>
        {
            try
            {
                void Check(bool ok,string why) { if (!ok) throw new InvalidOperationException(why); checks.Add(why); }
                await TestRepeatFeedback(Check, output + ".held.png");
                await TestRepeatFeedback((ok, why) => Check(ok, "Inline mixed view: " + why), output + ".inline-held.png", inline: true);
                await TestIconOnlyInteraction((ok, why) => Check(ok, "Icon only: " + why));
                RenderIconOnlyPreview(output + ".icons.png", Check);
            }
            catch (Exception error) { failure = error; }
            finally { window.Close(); app.Shutdown(); }
        };
        app.Run(window);
        if (failure is not null) throw new InvalidOperationException("Repeat feedback fixture failed", failure);
        CollectorFormat.WriteNew(output, new { passed = true, checks, gameplayInput = false });
    }
    internal static async Task TestRepeatFeedback(Action<bool, string> check, string? screenshot = null, bool inline = false)
    {
        var (original, capture, catalog) = SpellOverlayTests.GroupFixture();
        var definition = original with { Character = "Fellwort", PersonaClass = "Shaman", Locked = true, X = 0, Y = 0,
            DockGroups = SpellDockTests.Groups(), Spells = original.Spells.Select(s => s with { ClickKey = "Alt+1" }).ToArray() };
        if (inline) definition = definition with { DockGroups = definition.DockGroups!.Select(g=>g with { Side = SpellDockSide.Inline }).ToArray(),
            Spells = definition.Spells.Select((s,i)=>s with { View = i==0 ? OverlayButtonView.Compact : OverlayButtonView.SpellList }).ToArray() };
        capture = capture with { CharacterName = definition.Character, CharacterClass = "Shaman",
            Buffs = capture.Buffs! with { CharacterName = definition.Character, CharacterClass = "Shaman" } };
        var display = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        var requests = new List<SpellClickRequest>();
        string? replyKey = null, replyAssist = null;
        long now = 10000; display.ClickGestureClock = () => now;
        try
        {
            var area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            display.SetDockButtons(SpellDockTests.Buttons().Select((b,i)=>b with { Value = b.Value with { GroupAction = i==1 ? GroupCommand.Assist.Trigger : null, Rules = i==1 ? [] : b.Value.Rules, View = inline && i==1 ? OverlayButtonView.SpellList : OverlayButtonView.Compact } }).ToArray(), SpellDockTests.Clients());
            display.Render(definition, SpellOverlayRules.Evaluate(definition, capture, catalog: catalog));
            display.Place(definition, new GameFrame("repeat-feedback", "Fixture", new(area.Left, area.Top, 1800, 1200)));
            display.UpdateLayout();
            async Task Settle() => await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
            await Settle();
            Task<SpellClickReply?> Send(SpellClickRequest request)
            {
                requests.Add(request);
                return Task.FromResult<SpellClickReply?>(new(true, "Fixture", false, RepeatingActionKey: replyKey, RepeatingAssistKey: replyAssist,
                    RepeatingAssistLeader: replyAssist == null ? null : "Runa"));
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
            string saved = RepeatActionKeys.Saved("invis");
            display.SetClickContext(capture);
            display.SetClickConnection(true, false, "Repeating", Send, saved);
            var active = display.dockRows.Single(r => r.Button.Id == "invis").Border;
            var other = display.dockRows.Single(r => r.Button.Id == "assist").Border;
            var accent = (M.Color)M.ColorConverter.ConvertFromString(display.theme.Accent);
            check(requests.Count == 0 && active.BorderThickness.Left == 2 && ((M.SolidColorBrush)active.BorderBrush).Color == accent
                && other.BorderThickness.Left == 1 && W.Automation.AutomationProperties.GetItemStatus(active) == "Repeating · click to stop",
                "Trusted repeat status highlights only its matching saved button without sending an action.");
            display.SetClickConnection(true, false, "Repeating elsewhere", Send, RepeatActionKeys.Saved("other-button"));
            check(display.dockRows.All(r => r.Border.BorderThickness.Left == 1) && requests.Count == 0,
                "An unrelated repeating action key neither highlights nor starts these dock buttons.");
            display.SetClickConnection(true, false, "Repeating", Send, saved);
            display.SetClickContext(null);
            await Click(active, 0);
            check(requests.Count == 1 && requests[0].Kind == "stop-repeat" && requests[0].ButtonId == "invis"
                && requests[0].GroupId == "support" && requests[0].OverlayId == definition.Id && requests[0].Window != 0,
                "A repeating dock button sends an explicit stop request even when target data is unavailable.");
            check(active.BorderThickness.Left == 1 && display.repeatingActionKey is null && requests[0].Key is null && !requests[0].Repeat,
                "A confirmed stop clears repeat feedback and cannot carry a new repeat or spell key.");
            display.RoutedSpellMouse(0x202, Point(active));
            check(requests.Count == 1, "A released stop gesture is never replayed or converted into a start request.");
            display.SetClickContext(capture);
            await Click(active, RepeatHoldMilliseconds - 1);
            check(requests.Count == 2 && requests[^1].Kind == "dock-tap" && !requests[^1].Repeat,
                "A normal dock click below the hold threshold requests one sequence.");
            replyKey = saved;
            display.RoutedSpellMouse(0x201, Point(active)); now += RepeatHoldMilliseconds;
            display.StartHeldSpellRepeat(); await Settle();
            check(requests.Count == 3 && active.BorderThickness.Left == 2 && active.Opacity == 1,
                "Holding a saved button starts repeat and shows its confirmed indicator before release.");
            if (screenshot is not null)
            {
                var encoder = new M.Imaging.PngBitmapEncoder();
                var content = (W.FrameworkElement)display.Content;
                var bitmap = new M.Imaging.RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth),
                    (int)Math.Ceiling(content.ActualHeight), 96, 96, M.PixelFormats.Pbgra32);
                bitmap.Render(content); encoder.Frames.Add(M.Imaging.BitmapFrame.Create(bitmap));
                using var stream = new FileStream(screenshot, FileMode.CreateNew); encoder.Save(stream);
            }
            display.RoutedSpellMouse(0x202, Point(active)); await Settle();
            check(requests.Count == 3 && requests[^1].Kind == "dock-tap" && requests[^1].Repeat && active.BorderThickness.Left == 2,
                "Releasing a hold that already started does not send another request or stop the repeat.");
            replyKey = null; await Click(active, RepeatHoldMilliseconds);
            check(requests.Count == 4 && requests[^1].Kind == "stop-repeat" && !requests[^1].Repeat,
                "Clicking a repeating saved button stops it even when the stop gesture is held.");

            var spellRow = display.clickRows.First();
            string spellKey = RepeatActionKeys.Spell(definition.Id, spellRow.Parent.SpellId, spellRow.Parent.Target);
            await Click(spellRow.Border, 0);
            check(requests.Count == 5 && requests[^1].Kind == "tap" && !requests[^1].Repeat,
                "A normal watched-spell click retains one-shot casting.");
            replyKey = spellKey;
            display.RoutedSpellMouse(0x201, Point(spellRow.Border)); now += RepeatHoldMilliseconds;
            display.StartHeldSpellRepeat(); await Settle();
            check(requests.Count == 6 && spellRow.Border.BorderThickness.Left == 2,
                "Watched spell rows also show repeat before releasing the held click.");
            display.RoutedSpellMouse(0x202, Point(spellRow.Border)); await Settle();
            check(requests.Count == 6 && requests[^1].Kind == "tap" && requests[^1].Repeat
                && display.clickRows.Where(r => r.Parent == spellRow.Parent).All(r => r.Border.BorderThickness.Left == 2)
                && active.BorderThickness.Left == 1,
                "A watched-spell hold requests repeat and highlights its parent and triggered-effect rows only.");
            display.SetClickContext(null); replyKey = null; await Click(spellRow.Border, 0);
            check(requests.Count == 7 && requests[^1].Kind == "stop-repeat" && requests[^1].SpellId == spellRow.Parent.SpellId
                && requests[^1].Target == spellRow.Parent.Target && requests[^1].ButtonId is null && requests[^1].Key is null && !requests[^1].Repeat,
                "A watched-spell repeat can stop without a target snapshot using its explicit spell identity.");
            display.SetClickConnection(false, true, "Disconnected", Send, saved);
            check(display.repeatingActionKey is null && !display.ClickSurface,
                "Disconnected status clears stale repeat feedback and disables requests.");
            display.SetClickConnection(true, false, "Ready", Send);
            check(display.repeatingActionKey is null && requests.Count == 7,
                "Reconnecting the overlay never restarts a stopped repeat.");
            display.SetClickConnection(true, false, "Repeating", Send, spellKey);
            display.SetClickConnection(false, true, "Disconnected", Send);
            await Settle();
            check(requests.Count == 8 && requests[^1].Kind == "stop-repeat" && requests[^1].SpellId == spellRow.Parent.SpellId
                && requests[^1].TargetId == 0 && requests[^1].Key is null && !requests[^1].Repeat && display.repeatingActionKey is null,
                "Losing the sender requests a stop for an owned watched repeat without relying on target data.");
            display.SetClickConnection(true, false, "Ready", Send);
            check(requests.Count == 8 && display.repeatingActionKey is null,
                "Reconnection after cleanup never replays a repeat request.");
            display.SetClickConnection(true, false, "Repeating", Send, saved);
            display.editingButtons = true; display.UpdateInputMode(); await Settle();
            check(requests.Count == 9 && requests[^1].Kind == "stop-repeat" && requests[^1].ButtonId == "invis"
                && requests[^1].ButtonRevision is null && requests[^1].Recipients is null && requests[^1].Key is null
                && display.repeatingActionKey is null && !display.ClickSurface,
                "Entering button editing requests a stop-only cleanup for its active saved button.");
            display.editingButtons = false; display.UpdateInputMode();
            display.SetClickConnection(true, false, "Repeating elsewhere", Send, RepeatActionKeys.Saved("other-button"));
            display.SetClickConnection(false, true, "Disconnected", Send); await Settle();
            check(requests.Count == 9, "Cleanup never sends a stop for an action absent from this overlay.");
            display.SetClickContext(capture);
            display.SetClickConnection(true, false, "Repeating", Send, saved); replyKey = saved;
            await Click(other, 0);
            check(requests.Count == 10 && requests[^1].ButtonId == "assist" && !requests[^1].Repeat
                && active.BorderThickness.Left == 2 && other.BorderThickness.Left == 1,
                "Another dock button remains clickable without losing the repeating button's indicator.");
            display.SetClickConnection(true, false, "Ready", Send); replyKey = null;
            display.RoutedSpellMouse(0x201, Point(active));
            display.RoutedSpellMouse(0x200, new(-30000, -30000)); now += RepeatHoldMilliseconds;
            display.StartHeldSpellRepeat(); display.RoutedSpellMouse(0x202, Point(active)); await Settle();
            check(requests.Count == 10 && display.repeatingActionKey is null,
                "Dragging outside a held button cancels activation and cannot replay on release.");
            string assistKey = RepeatActionKeys.Saved("assist");
            display.SetClickConnection(true, false, "Repeating", Send, saved);
            await Settle();
            var idleFace = other.Child;
            var idleBounds = display.RowBounds(other);
            replyKey = saved; replyAssist = assistKey;
            await Click(other, RepeatHoldMilliseconds);
            check(requests.Count == 11 && requests[^1].Repeat && requests[^1].ButtonId == "assist" &&
                active.BorderThickness.Left == 2 && other.BorderThickness.Left == 2,
                "A held Assist action displays its own repeat alongside a regular dock button.");
            check(other.Child is AssistLeaderFace { Label.Text: "Assist Runa" } && display.RowBounds(other) == idleBounds &&
                Equals(other.ToolTip, "Assisting Runa · click to stop") && Equals(active.ToolTip, StopRepeatHint),
                "The Assist button shows its actual leader without moving the click target or relabeling the other repeat.");
            display.SetClickConnection(true, false, "Repeating", Send, saved, assistKey, "Fellwort");
            await Settle();
            check(other.Child is AssistLeaderFace { Label.Text: "Assist Fellwort" } && display.RowBounds(other) == idleBounds &&
                W.Automation.AutomationProperties.GetItemStatus(other) == "Assisting Fellwort · click to stop" && requests.Count == 11,
                "A status refresh can change just the Assist leader without sending another request.");
            replyAssist = null;
            await Click(other, 0);
            check(requests.Count == 12 && requests[^1].Kind == "stop-repeat" && requests[^1].ButtonId == "assist" &&
                active.BorderThickness.Left == 2 && other.BorderThickness.Left == 1 && other.Child == idleFace && idleFace.IsVisible,
                "Stopping Assist restores the original face and keeps the other repeat visible.");
            display.SetClickConnection(true, false, "Repeating", Send, saved, assistKey, "Runa");
            display.SetClickConnection(false, true, "Disconnected", Send); await Settle();
            check(requests.Count == 14 && requests.TakeLast(2).All(r => r.Kind == "stop-repeat") &&
                requests.TakeLast(2).Select(r => r.ButtonId).Order().SequenceEqual(["assist", "invis"]) &&
                active.BorderThickness.Left == 1 && other.BorderThickness.Left == 1 && other.Child == idleFace && display.repeatingAssistLeader == null,
                "Closing a dock stops both owned repeats independently and clears the leader.");
            check(FloatingPainter.ActionHint(FloatingPainter.Samples[0], repeating: true).Contains("Repeating · click to stop")
                && !FloatingPainter.ActionHint(FloatingPainter.Samples[0]).Contains("Repeating"),
                "Floating button tooltips describe the active toggle only when the host marks it repeating.");

            // A settings-only change must refresh the existing hit targets, including child effects.
            replyKey = null;
            var single = definition with { Spells = definition.Spells.Select(s => s with { AllowRepeat = false }).ToArray() };
            display.Render(single, SpellOverlayRules.Evaluate(single, capture, catalog: catalog));
            display.SetClickConnection(true, false, BuildEdition.ReadyHint, Send);
            display.UpdateLayout();
            var once = display.clickRows.Last(r => r.Parent.SpellId == spellRow.Parent.SpellId);
            var point = Point(once.Border);
            display.RoutedSpellMouse(0x201, point); now += RepeatHoldMilliseconds;
            display.StartHeldSpellRepeat(); await Settle();
            check(requests.Count == 14 && display.repeatHoldTimer?.IsEnabled != true && !once.Parent.AllowRepeat,
                "A hold with repeat disabled never starts the timer or sends an early gesture.");
            display.RoutedSpellMouse(0x202, point); await Settle();
            check(requests.Count == 15 && requests[^1] is { Kind: "tap", Repeat: false } &&
                requests[^1].SpellId == spellRow.Parent.SpellId,
                "Releasing a held single-click spell sends exactly one tap for the parent spell.");

            display.SetDockButtons(display.dockButtons.Select(b => b with { Value = b.Value with { AllowRepeat = false } }).ToArray(),
                SpellDockTests.Clients());
            display.Render(single, SpellOverlayRules.Evaluate(single, capture, catalog: catalog));
            display.UpdateLayout();
            foreach (var id in new[] { "invis", "assist" })
            {
                var button = display.dockRows.Single(r => r.Button.Id == id);
                int before = requests.Count;
                point = Point(button.Border);
                display.RoutedSpellMouse(0x201, point); now += RepeatHoldMilliseconds;
                display.StartHeldSpellRepeat(); await Settle();
                check(button.Button.SingleClick && requests.Count == before && display.repeatHoldTimer?.IsEnabled != true,
                    $"A disabled long press on {id} cannot start a repeat before release.");
                display.RoutedSpellMouse(0x202, point); await Settle();
                check(requests.Count == before + 1 && requests[^1] is { Kind: "dock-tap", Repeat: false } && requests[^1].ButtonId == id,
                    $"Holding {id} with long-press repeat disabled sends one action on release.");
            }
        }
        finally { display.Close(); }
    }
}
