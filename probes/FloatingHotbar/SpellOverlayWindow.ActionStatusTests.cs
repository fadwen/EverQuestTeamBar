using W = System.Windows;
using C = System.Windows.Controls;
using Automation = System.Windows.Automation.AutomationProperties;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    // No HWND, mouse hook, game capture or real sender is created here.
    private static void TestLiveActionFeedback(Action<bool, string> check)
    {
        var (original, capture) = SpellOverlayTests.Fixture();
        var manual = original.Spells[0] with { ClickKey = "Alt+1", View = OverlayButtonView.Compact };
        var automatic = original.Spells[1] with { Target = SpellTargetKind.AlternateAbility, AutoKey = true };
        var bar = original with
        {
            Spells = [manual, automatic, original.Spells[2]],
            DockGroups = [new("inline", "", SpellDockSide.Inline, ["invis"]), new("edge", "", SpellDockSide.Left, ["assist"])]
        };
        var buttons = SpellDockTests.Buttons();
        var clients = SpellDockTests.Clients();
        buttons[0] = buttons[0] with { Value = buttons[0].Value with { TargetRequirement = TargetRequirement.Detrimental } };
        var window = new SpellOverlayWindow(FloatingThemes.Presets[1]);
        long clock = 2000;
        window.ClickGestureClock = () => clock;
        int sent = 0;
        Task<SpellClickReply?> Reject(SpellClickRequest request)
        {
            sent++;
            return Task.FromResult<SpellClickReply?>(new(false, "Fixture focus changed.", false));
        }
        SpellTile Tile(int index) => window.rows[(index + 1, bar.Spells[index].SpellId, false)];
        C.Border Button(string id) => window.dockRows.Single(r => r.Button.Id == id).Border;
        static string Tip(C.Border border) => border.ToolTip?.ToString() ?? "";
        void Render(int? seconds, bool stale = false, AbilityAction? automaticSource = null)
        {
            window.SetClickContext(capture with { ObservedAtUtc = DateTimeOffset.UtcNow.AddSeconds(stale ? -5 : 0) });
            var state = SpellOverlayRules.Evaluate(bar, capture);
            window.Render(bar, state with { Rows = state.Rows.Select(r => r with
            {
                Action = r.Rule.AutoKey ? automaticSource ?? new AbilityAction(r.Rule.SpellId, r.Name, 0, null, "Ambiguous AA binding", null)
                    : new(r.Rule.SpellId, r.Name, 1, r.EffectiveKey, "Gem", seconds)
            }).ToArray() });
        }
        try
        {
            window.SetDockButtons(buttons, clients);
            Render(null);
            check(window.ClickRegistrationStatus.Sender == ActionSender.Waiting, "The window waits for its own registration.");
            window.SetClickConnection(true, false, "Ready", Reject);
            var compact = Tile(0);
            string normal = SpellHoverText(manual);
            check(Tip(compact.Border) == normal && compact.ReadyMark.Visibility == W.Visibility.Collapsed &&
                !window.hint.Text.Contains("Ready"), "Unknown timers keep the concise enabled hover without promising readiness.");
            check(Tip(Tile(1).Border).Contains("Ambiguous AA binding") && Tip(Tile(1).Border).Contains("record a shortcut") &&
                Tip(Tile(2).Border).Contains("Display only"), "Unavailable automatic bindings and display-only spells have distinct remedies.");
            check(Tip(Button("invis")).Contains("NPC target") && Tip(Button("assist")).Contains("hold to repeat"),
                "An attached sequence describes its recipient guard without attributing this column's target to another character.");
            Render(25);
            check(ReferenceEquals(compact, Tile(0)) && Tip(compact.Border).Contains("0:25") &&
                Automation.GetItemStatus(compact.Border).Contains("0:25") && !window.CanClickSpell(manual),
                "A live compact cooldown updates its hover and accessible status without replacing its hit area.");
            Render(0);
            check(Tip(compact.Border) == normal && compact.ReadyMark.Visibility == W.Visibility.Visible,
                "The observed timer expiry restores the original hover and ready check.");
            Render(0, stale: true);
            check(compact.ReadyMark.Visibility == W.Visibility.Collapsed && Tip(compact.Border).Contains("expired") &&
                Tip(Button("assist")).Contains("expired"), "Stale captures clear the ready mark and explain both inline and edge actions.");
            Render(null);
            window.clickLeaseUntil = 0;
            check(window.ClickRegistrationStatus.Sender == ActionSender.Waiting && window.clickLeaseUntil == 0,
                "Inspecting expired registration never renews the lease.");
            window.SetClickConnection(true, true, "Paused", Reject);
            check(Tip(compact.Border).Contains("paused") && Tip(Button("invis")).Contains("paused") &&
                window.ClickRegistrationStatus is { Sender: ActionSender.Paused, Detail: "Paused" },
                "A pause updates existing spell and sequence hints immediately.");
            window.SetClickConnection(false, true, "Restore the fixture window.", Reject);
            check(Tip(compact.Border).Contains("Restore the fixture window") && Tip(Button("assist")).Contains("Restore the fixture window") &&
                window.hint.Text.Contains("Restore the fixture window") && !window.IsHitTestVisible && sent == 0,
                "A disconnected overlay explains the sender failure in its footer and remains click-through.");
            window.SetClickConnection(true, false, "Ready", Reject);
            window.SetClickContext(capture with { Target = null, Buffs = null, ObservedAtUtc = DateTimeOffset.UtcNow });
            window.UpdateClickHint();
            check(Tip(compact.Border).Contains("NPC required") && !Tip(Tile(1).Border).Contains("NPC required"),
                "Losing a target only marks actions that require one.");
            Render(null);
            window.SendSpellGesture(new("tap", OverlayId: bar.Id, SpellId: manual.SpellId, Target: manual.Target))
                .GetAwaiter().GetResult();
            window.SetClickConnection(true, false, "Ready", Reject);
            check(sent == 1 && Tip(compact.Border).Contains("Could not execute") && Tip(compact.Border).Contains("Fixture focus changed") &&
                !Tip(Button("assist")).Contains("Fixture focus changed") && window.clickConnected,
                "A failed gesture survives the next status poll on its own action and leaves the connection intact.");
            clock += 7000;
            window.UpdateClickHint();
            check(Tip(compact.Border) == normal && sent == 1, "Failure feedback expires without replaying the gesture.");
            buttons[0] = buttons[0] with { Value = buttons[0].Value with { Rules = [new(new(PersonaId: "shaman"), "5")] } };
            window.SetDockButtons([buttons[0]], [clients[0] with { Character = new("Fellwort", 16, 130) }]);
            Render(null);
            check(Tip(Button("invis")).Contains("No matching persona") && Tip(Button("assist")).Contains("Saved action missing"),
                "Wrong persona and missing saved-button references give different explanations.");
            var command = new AbilityAction(automatic.SpellId, automatic.Name, 0, null, "Unbound AA", 0) { CanUseCommand = true };
            Render(null, automaticSource: command);
            var enabled = Tile(1);
            var effective = window.clickRows.Single(r => r.Border == enabled.Border).Parent;
            check(command.Command is { } typed && window.CanClickSpell(effective) && effective.ClickKey == command.AutomaticKey && automatic.ClickKey == null &&
                enabled.Detail.Text.Contains("/alt activate") && Tip(enabled.Border).Contains(typed.Text) &&
                Tip(enabled.Border).Contains("Enter") && !Tip(enabled.Border).Contains("unavailable") &&
                Automation.GetName(enabled.Border).Contains(typed.Text),
                "An unbound automatic AA shows the command with Enter and enables a click without storing a shortcut.");
            Render(null, automaticSource: command with { Seconds = 8 });
            check(!window.CanClickSpell(effective) && Tip(Tile(1).Border).Contains("0:08"),
                "A command fallback cannot bypass a cooldown.");
            var ring = automatic with { Name = "Ring +1", Target = SpellTargetKind.Item, View = OverlayButtonView.Compact };
            bar = bar with { Spells = [manual, ring, original.Spells[2]] };
            var item = command with { Gem = -1, Name = ring.Name };
            Render(null, automaticSource: item);
            check(item.Command is { } use && Tip(Tile(1).Border).Contains(use.Text) && Tip(Tile(1).Border).Contains("Enter"),
                "Compact item hover preserves the exact EQ command, including a literal plus in the name.");
        }
        finally { window.Close(); }
    }
}
