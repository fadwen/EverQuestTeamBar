using System.Windows.Interop;
using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    private readonly List<(C.Border Border, SpellWatch Parent)> clickRows = [];
    private readonly Dictionary<C.Border, string?> abilityTokens = [];
    private readonly HashSet<(int Id, SpellTargetKind Target)> coolingSpells = [];
    private bool CanClickSpell(SpellWatch spell) => IsRepeatingSpell(spell) ||
        (spell.ClickKey is not null && !coolingSpells.Contains((spell.SpellId,spell.Target)));

    private void UpdateCooldowns(SpellOverlayState state)
    {
        // Child effect rows use the parent's cast key. Visibility of the timer is cosmetic.
        coolingSpells.Clear();
        foreach (var row in state.Rows)
            if (row.Action?.OnCooldown == true) coolingSpells.Add((row.Rule.SpellId,row.Rule.Target));
        if (pressedSpell is { Request.Kind: "tap" } held &&
            coolingSpells.Contains((held.Request.SpellId,held.Request.Target))) CancelSpellClick();
    }
    private MouseShield? clickShield;
    private bool clickConnected, clickBusy, clickPaused = true;
    private long clickLeaseUntil;
    private SpellClickRequest? clickContext, dockClickContext;
    private Func<SpellClickRequest, Task<SpellClickReply?>>? sendClick;
    private (C.Border Border, W.Rect Bounds, SpellClickRequest Request, long PressedAt, bool CanRepeat)? pressedSpell;
    private System.Windows.Threading.DispatcherTimer? repeatHoldTimer;
    private bool heldSpellStarted;
    private string clickMessage = "Connecting spell buttons…";
    private string? repeatingActionKey, repeatingAssistKey, repeatingAssistLeader;
    internal const int RepeatHoldMilliseconds = RepeatActionKeys.LongClickMilliseconds;
    internal Func<long> ClickGestureClock = () => Environment.TickCount64;
    private bool IsRepeatingSpell(SpellWatch spell) => currentDefinition is { } definition
        && repeatingActionKey == RepeatActionKeys.Spell(definition.Id, spell.SpellId, spell.Target);
    private bool IsRepeatingDock(string buttonId)
    {
        string key = RepeatActionKeys.Saved(buttonId);
        return key == repeatingActionKey || key == repeatingAssistKey;
    }
    private string? AssistLeaderFor(string buttonId) =>
        repeatingAssistLeader != null && RepeatActionKeys.Saved(buttonId) == repeatingAssistKey ? repeatingAssistLeader : null;
    private bool HasClickMappings => currentDefinition?.HasClickMappings == true;
    private bool ClickSurface => !editingButtons && !CanEdit && clickConnected && HasClickMappings;
    internal void SetClickContext(TargetCapture? capture)
    {
        clickObservedAt = capture?.ObservedAtUtc;
        var next = capture?.Target is { } target && MyTargetSpells.Matches(capture) ? new SpellClickRequest("tap",
            ProcessId: capture.ProcessId, Started: capture.ProcessStartedUtcTicks, TargetId: target.SpawnId,
            TargetName: target.Name, Class: capture.CharacterClass, ZoneId: capture.Zone.Id) : null;
        if (next != clickContext && pressedSpell?.Request.Kind != "stop-repeat") CancelSpellClick();
        clickContext = next;
        var dockNext = capture is null ? null : new SpellClickRequest("dock-tap", ProcessId: capture.ProcessId, Started: capture.ProcessStartedUtcTicks,
            TargetId: capture.Target?.SpawnId ?? 0, TargetName: capture.Target?.Name, Class: capture.CharacterClass, ZoneId: capture.Zone.Id);
        if (dockNext != dockClickContext && pressedSpell?.Request.Kind != "stop-repeat") CancelSpellClick();
        dockClickContext = dockNext;
    }
    internal void SetClickConnection(bool connected, bool paused, string message, Func<SpellClickRequest, Task<SpellClickReply?>> sender,
        string? repeatingActionKey = null, string? repeatingAssistKey = null, string? repeatingAssistLeader = null)
    {
        if ((!connected || paused) && clickConnected) StopRepeatFromUi();
        clickConnected = connected; clickPaused = paused; sendClick = sender;
        clickMessage = SenderFeedback(message);
        if (!connected || paused) lastRejectedClick = null;
        if (connected && !paused) SetRepeatingAction(repeatingActionKey, repeatingAssistKey, repeatingAssistLeader);
        else SetRepeatingAction(null);
        clickLeaseUntil = connected ? Environment.TickCount64 + 2000 : 0;
        if (!connected || paused) CancelSpellClick();
        UpdateInputMode(); UpdateClickHint();
    }
    private async void StopRepeatFromUi()
    {
        if (repeatingActionKey == null && repeatingAssistKey == null || currentDefinition is not { } definition || sendClick is not { } sender) return;
        var stop = new SpellClickRequest("stop-repeat", Window: new WindowInteropHelper(this).Handle.ToInt64(),
            OverlayId: definition.Id, Foreground: Native.GetForegroundWindow().ToInt64());
        // Both repeats can be on the same dock. Snapshot their identities before
        // awaiting either stop, and send no taps during disconnect or editing.
        var requests = dockRows.Where(r => IsRepeatingDock(r.Button.Id)).DistinctBy(r => r.Button.Id)
            .Select(r => stop with { GroupId = r.Group, ButtonId = r.Button.Id }).ToList();
        var spell = clickRows.FirstOrDefault(r => IsRepeatingSpell(r.Parent));
        if (spell.Border != null) requests.Add(stop with { SpellId = spell.Parent.SpellId, Target = spell.Parent.Target });
        SetRepeatingAction(null);
        foreach (var request in requests)
        {
            try { await sender(request); }
            catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
                or OperationCanceledException or ObjectDisposedException) { }
        }
    }
    private void UpdateClickHint()
    {
        var status = UpdateActionFeedback();
        if (!HasClickMappings && !editingButtons) return;
        string value = editingButtons ? buttonEditError ?? "Editing buttons" : CanEdit ? "Editing layout · casting disabled" : status;
        // Fixed one-line footer: status updates must not resize the overlay.
        hint.TextWrapping = W.TextWrapping.NoWrap; hint.TextTrimming = W.TextTrimming.CharacterEllipsis;
        hint.Text = !editingButtons && !CanEdit && sendClick != null && !clickConnected
            ? "Check Connections · " + value : value;
        hint.ToolTip = value;
    }
    private void UpdateClickShield()
    {
        if (!ClickSurface)
        {
            CancelSpellClick(); clickShield?.Dispose(); clickShield = null; return;
        }
        if (clickShield is null)
        {
            nint handle = new WindowInteropHelper(this).Handle;
            if (handle != 0) clickShield = new(handle);
        }
    }
    private W.Rect RowBounds(C.Border border) => border.TransformToAncestor(this).TransformBounds(new(0, 0, border.ActualWidth, border.ActualHeight));
    private void CancelSpellClick()
    {
        repeatHoldTimer?.Stop();
        if (pressedSpell is { } pressed) pressed.Border.Opacity = 1;
        pressedSpell = null;
    }
    private async void StartHeldSpellRepeat()
    {
        if (pressedSpell is not { CanRepeat: true } pressed || heldSpellStarted
            || ClickGestureClock() - pressed.PressedAt < RepeatHoldMilliseconds) return;
        repeatHoldTimer?.Stop();
        if (!ClickSurface || clickPaused || clickBusy || clickShield?.PostFault != false
            || Environment.TickCount64 >= clickLeaseUntil || sendClick is null
            || RowBounds(pressed.Border) != pressed.Bounds || Native.GetForegroundWindow().ToInt64() != pressed.Request.Foreground)
        { CancelSpellClick(); return; }
        heldSpellStarted = true;
        pressed.Border.Opacity = 1;
        await SendSpellGesture(pressed.Request with { Repeat = true });
    }
    private async Task SendSpellGesture(SpellClickRequest request)
    {
        clickBusy = true;
        lastRejectedClick = null;
        try
        {
            var reply = await sendClick!(request);
            clickMessage = reply == null ? "Reconnecting spell buttons…" : SenderFeedback(reply.Message);
            if (reply is { Ok: false, ReconnectRequired: false, RefreshCharactersRequired: false } && clickConnected)
                lastRejectedClick = new(request, new ActionDisplayState(Eligibility: ActionEligibility.ExecutionFailed,
                    Detail: reply.Message).Message, ClickGestureClock() + 6000);
            if (reply?.Ok == true) SetRepeatingAction(reply.RepeatingActionKey, reply.RepeatingAssistKey, reply.RepeatingAssistLeader);
            if (reply is null || reply.ReconnectRequired || reply.RefreshCharactersRequired) { clickConnected = false; CancelSpellClick(); }
            if (!clickConnected) SetRepeatingAction(null);
        }
        catch (Exception error) { StopRepeatFromUi(); clickMessage = InputConnectionProblems.Describe(error).Display(false); clickConnected = false; SetRepeatingAction(null); CancelSpellClick(); }
        finally { clickBusy = false; UpdateInputMode(); UpdateClickHint(); }
    }
    private async void RoutedSpellMouse(int message, System.Drawing.Point screen)
    {
        if (message == 0x200)
        {
            if (pressedSpell is { } pressed && !pressed.Bounds.Contains(PointFromScreen(new(screen.X, screen.Y)))) CancelSpellClick();
            return;
        }
        if (message is not (0x201 or 0x202)) return;
        try
        {
            if (!ClickSurface || clickPaused || clickBusy || clickShield?.PostFault != false
                || Environment.TickCount64 >= clickLeaseUntil) { CancelSpellClick(); return; }
            var point = PointFromScreen(new(screen.X, screen.Y));
            var row = clickRows.FirstOrDefault(r => CanClickSpell(r.Parent) && RowBounds(r.Border).Contains(point));
            var dock = dockRows.FirstOrDefault(r => (r.Button.Available || IsRepeatingDock(r.Button.Id)) && RowBounds(r.Border).Contains(point));
            C.Border? hit = dock.Border ?? row.Border;
            if (message == 0x201)
            {
                CancelSpellClick();
                if (hit is null || currentDefinition is null) return;
                // A stop gesture never depends on a readable or unchanged target.
                // Its distinct kind cannot accidentally start a stale sequence.
                bool repeating = dock.Border is not null ? IsRepeatingDock(dock.Button.Id) : IsRepeatingSpell(row.Parent);
                SpellClickRequest? context;
                if (repeating) context = new("stop-repeat");
                else if (dock.Border is not null) context = dockClickContext;
                else if (row.Parent.TimerOnly) context = dockClickContext is { } snapshot ? snapshot with { Kind = "tap" } : null;
                else context = clickContext;
                if (context is null) return;
                var request = context with { Window = new WindowInteropHelper(this).Handle.ToInt64(), OverlayId = currentDefinition.Id,
                    Foreground = Native.GetForegroundWindow().ToInt64() };
                request = dock.Border is not null ? request with { GroupId = dock.Group, ButtonId = dock.Button.Id,
                        ButtonRevision = repeating ? null : dock.Button.Revision, Recipients = repeating ? null : dock.Button.Recipients }
                    : request with { SpellId = row.Parent.SpellId, Target = row.Parent.Target, Key = repeating ? null : row.Parent.ClickKey,
                        AbilitySource = repeating ? null : abilityTokens.GetValueOrDefault(row.Border) };
                bool canRepeat = !repeating && (dock.Border is null ? row.Parent.AllowRepeat : !dock.Button.SingleClick);
                pressedSpell = (hit, RowBounds(hit), request, ClickGestureClock(), canRepeat); hit.Opacity = .7;
                heldSpellStarted = false;
                if (!canRepeat) return;
                if (repeatHoldTimer is null)
                {
                    repeatHoldTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
                    repeatHoldTimer.Tick += (_, _) => StartHeldSpellRepeat();
                }
                repeatHoldTimer.Start();
                return;
            }
            bool consumed = heldSpellStarted;
            var pressed = pressedSpell; CancelSpellClick();
            if (consumed) return;
            if (pressed is null || hit != pressed.Value.Border || RowBounds(hit!) != pressed.Value.Bounds
                || Native.GetForegroundWindow().ToInt64() != pressed.Value.Request.Foreground || sendClick is null) return;
            var requestToSend = pressed.Value.Request;
            if (pressed.Value.CanRepeat && ClickGestureClock() - pressed.Value.PressedAt >= RepeatHoldMilliseconds)
                requestToSend = requestToSend with { Repeat = true };
            await SendSpellGesture(requestToSend);
        }
        catch (Exception error) { StopRepeatFromUi(); clickMessage = error.Message; clickConnected = false; SetRepeatingAction(null); CancelSpellClick(); UpdateInputMode(); UpdateClickHint(); }
    }
}
