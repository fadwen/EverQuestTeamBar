using C = System.Windows.Controls;
using I = System.Windows.Input;
using Automation = System.Windows.Automation.AutomationProperties;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private DateTimeOffset? clickObservedAt;
    private sealed record RejectedClick(SpellClickRequest Request, string Message, long Until);
    private RejectedClick? lastRejectedClick;
    private const string StopRepeatHint = "Repeating · click to stop";

    // A healthy sender says nothing about an individual spell's reuse timer.
    private static string SenderFeedback(string message) =>
        message == "Ready" || message.StartsWith("Ready · ", StringComparison.Ordinal) ? "Input connected" : message;

    private ActionReading ActionReadingStatus()
    {
        if (currentState?.TargetDisplay == SpellTargetDisplay.Status) return ActionReading.Waiting;
        if (clickObservedAt is not { } observed) return sendClick == null ? ActionReading.Live : ActionReading.Waiting;
        return ConnectionSnapshot.IsStale(observed, DateTime.UtcNow) ? ActionReading.Stale : ActionReading.Live;
    }

    // Window registration is separate from the character's sender session.
    // Inspect the last status reply without extending the native click lease.
    internal ActionDisplayState ClickRegistrationStatus
    {
        get
        {
            if (sendClick == null) return new(Sender: ActionSender.Waiting, Detail: clickMessage);
            if (!clickConnected) return new(Sender: ActionSender.Disconnected, Detail: clickMessage);
            if (clickPaused) return new(Sender: ActionSender.Paused, Detail: clickMessage);
            if (Environment.TickCount64 >= clickLeaseUntil) return new(Sender: ActionSender.Waiting);
            if (clickShield?.PostFault == true) return new(Sender: ActionSender.Failed);
            return new();
        }
    }

    private ActionDisplayState LiveInputState()
    {
        if (CanEdit || editingButtons) return new(Eligibility: ActionEligibility.Editing);
        if (sendClick == null) return new(ActionReadingStatus());
        var registration = ClickRegistrationStatus;
        return registration.Blocked ? registration : registration with { Reading = ActionReadingStatus() };
    }

    private ActionDisplayState SpellStatus(SpellWatch rule, AbilityAction? source, ActionDisplayState context)
    {
        if (!context.Blocked && sendClick != null && rule.HasAction && !rule.TimerOnly && clickContext == null)
            context = context with { Eligibility = dockClickContext?.TargetId != 0 ? ActionEligibility.TargetUnknown :
                rule.Target == SpellTargetKind.Npc ? ActionEligibility.NpcRequired :
                rule.Target == SpellTargetKind.Player ? ActionEligibility.PlayerRequired : ActionEligibility.TargetRequired };
        return ActionDisplayState.Spell(rule, source, context);
    }

    // A group can send to several characters. This column's target alone
    // cannot tell us which other recipients will pass their own guard.
    private static string RecipientHint(StandaloneButton? button) => button?.TargetRequirement switch
    {
        TargetRequirement.Detrimental => "\nEach recipient needs an NPC target excluding player pets.",
        TargetRequirement.Beneficial => "\nEach recipient needs a player or player pet target.",
        _ when button?.StopOnTargetChange == true => "\nEach recipient needs a living target.",
        _ => ""
    };

    // Feedback never authorizes a gesture. Keep the same hit surfaces and
    // native click-through behavior while status, cooldown and repeat change.
    private string UpdateActionFeedback()
    {
        var context = LiveInputState();
        if (lastRejectedClick is { } last && (ClickGestureClock() >= last.Until || last.Request.OverlayId != currentDefinition?.Id))
            lastRejectedClick = null;
        var failure = context.Blocked ? null : lastRejectedClick;
        static void Show(C.Border tile, string hover, string status)
        {
            if (!Equals(tile.ToolTip, hover)) tile.ToolTip = hover;
            if (Automation.GetItemStatus(tile) != status) Automation.SetItemStatus(tile, status);
        }
        foreach (var (border, rule) in clickRows)
        {
            if (!spellHints.TryGetValue(border, out var hint)) continue;
            bool repeating = IsRepeatingSpell(rule);
            var state = SpellStatus(rule, hint.Source, context);
            bool rejected = failure?.Request is { ButtonId: null } request && request.SpellId == rule.SpellId && request.Target == rule.Target;
            var reason = repeating ? StopRepeatHint : state.Blocked ? state.Message : rejected ? failure!.Message : "";
            bool hasCountdown = hint.HasCountdown && state.Eligibility == ActionEligibility.Eligible && state.CooldownSeconds > 0;
            bool displayOnly = state.Eligibility == ActionEligibility.DisplayOnly && sendClick == null;
            var hover = repeating || hasCountdown || displayOnly || reason.Length == 0 ? hint.Text : hint.Text + "\n" + reason;
            Show(border, hover, reason);
            border.Cursor = editingButtons ? I.Cursors.Hand : CanEdit ? I.Cursors.SizeAll :
                repeating || !state.Blocked && CanClickSpell(rule) ? I.Cursors.Hand : I.Cursors.Arrow;
        }
        if (!editingButtons)
        {
            foreach (var (border, group, entry) in dockRows)
            {
                var saved = dockButtons.FirstOrDefault(b => b.Value.Id == entry.Id)?.Value;
                var state = ActionDisplayState.Button(entry, saved, dockClients, context);
                bool repeating = IsRepeatingDock(entry.Id);
                bool rejected = failure?.Request is { } request && request.GroupId == group && request.ButtonId == entry.Id;
                var reason = AssistLeaderFor(entry.Id) is { } leader ? $"Assisting {leader} · click to stop" :
                    repeating ? StopRepeatHint : dockError ?? (state.Blocked ? state.Message : rejected ? failure!.Message : "");
                var hover = reason.Length > 0 ? reason : (entry.SingleClick ? "" : "Click once · hold to repeat\n")
                    + entry.Hint + RecipientHint(saved);
                if (saved?.Cooldown is { } timer)
                    hover += $"\n{timer.Character} · {timer.Name} · {AbilityAction.FormatCountdown(reuseSeconds?.GetValueOrDefault(timer))}";
                Show(border, hover, reason);
                border.Cursor = CanEdit ? I.Cursors.SizeAll : repeating || entry.Available && !state.Blocked ? I.Cursors.Hand : I.Cursors.Arrow;
            }
        }
        if (context.Blocked) return context.Message;
        if (failure != null) return failure.Message;
        if (clickRows.Count == 0 && dockRows.Count == 0 && currentState is { Message.Length: > 0 } empty)
            return empty.Message;
        return clickMessage;
    }
}
