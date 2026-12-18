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
    private (C.Border Border, W.Rect Bounds, SpellClickRequest Request, long PressedAt)? pressedSpell;
    private System.Windows.Threading.DispatcherTimer? repeatHoldTimer;
    private bool heldSpellStarted;
    private string clickMessage = "Connecting spell buttons…";
    private string? repeatingActionKey;
    internal const int RepeatHoldMilliseconds = RepeatActionKeys.LongClickMilliseconds;
    internal Func<long> ClickGestureClock = () => Environment.TickCount64;
    private bool IsRepeatingSpell(SpellWatch spell) => currentDefinition is { } definition
        && repeatingActionKey == RepeatActionKeys.Spell(definition.Id, spell.SpellId, spell.Target);
    private bool IsRepeatingDock(string buttonId) => repeatingActionKey == RepeatActionKeys.Saved(buttonId);
    private bool HasClickMappings => currentDefinition?.HasClickMappings == true;
    private bool ClickSurface => !editingButtons && !CanEdit && clickConnected && HasClickMappings;
    internal void SetClickContext(TargetCapture? capture)
    {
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
        string? repeatingActionKey = null)
    {
        if ((!connected || paused) && clickConnected) StopRepeatFromUi();
        clickConnected = connected; clickPaused = paused; clickMessage = message; sendClick = sender;
        SetRepeatingAction(connected && !paused ? repeatingActionKey : null);
        clickLeaseUntil = connected ? Environment.TickCount64 + 2000 : 0;
        if (!connected || paused) CancelSpellClick();
        UpdateInputMode(); UpdateClickHint();
    }
    private async void StopRepeatFromUi()
    {
        if (repeatingActionKey is null || currentDefinition is not { } definition || sendClick is not { } sender) return;
        var dock = dockRows.FirstOrDefault(r => IsRepeatingDock(r.Button.Id));
        var spell = clickRows.FirstOrDefault(r => IsRepeatingSpell(r.Parent));
        if (dock.Border is null && spell.Border is null) return;
        var request = new SpellClickRequest("stop-repeat", Window: new WindowInteropHelper(this).Handle.ToInt64(),
            OverlayId: definition.Id, Foreground: Native.GetForegroundWindow().ToInt64());
        request = dock.Border is not null ? request with { GroupId = dock.Group, ButtonId = dock.Button.Id }
            : request with { SpellId = spell.Parent.SpellId, Target = spell.Parent.Target };
        // Cleanup can only stop an already active key. It has no input payload,
        // does not restart on reconnect, and is also fenced by the host source.
        SetRepeatingAction(null);
        try { await sender(request); }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException
            or OperationCanceledException or ObjectDisposedException) { }
    }
    private void UpdateClickHint()
    {
        if (!HasClickMappings && !editingButtons) return;
        string value = editingButtons ? buttonEditError ?? "Editing buttons" : CanEdit ? "Editing layout · casting disabled" : clickMessage;
        // Fixed one-line footer: status updates must not resize the overlay.
        hint.TextWrapping = W.TextWrapping.NoWrap; hint.TextTrimming = W.TextTrimming.CharacterEllipsis;
        hint.Text = value; hint.ToolTip = value;
        foreach (var row in clickRows) row.Border.Cursor = editingButtons ? System.Windows.Input.Cursors.Hand : CanEdit ? System.Windows.Input.Cursors.SizeAll
            : CanClickSpell(row.Parent) ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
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
        if (pressedSpell is not { } pressed || heldSpellStarted || pressed.Request.Kind == "stop-repeat"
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
        try
        {
            var reply = await sendClick!(request);
            clickMessage = reply?.Message ?? "Reconnecting spell buttons…";
            if (reply?.Ok == true) SetRepeatingAction(reply.RepeatingActionKey);
            if (reply is null || reply.ReconnectRequired || reply.RefreshCharactersRequired) { clickConnected = false; CancelSpellClick(); }
            if (!clickConnected) SetRepeatingAction(null);
        }
        catch (Exception error) { StopRepeatFromUi(); clickMessage = error.Message; clickConnected = false; SetRepeatingAction(null); CancelSpellClick(); }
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
                pressedSpell = (hit, RowBounds(hit), request, ClickGestureClock()); hit.Opacity = .7;
                heldSpellStarted = false;
                if (repeatHoldTimer is null)
                {
                    repeatHoldTimer = new() { Interval = TimeSpan.FromMilliseconds(25) };
                    repeatHoldTimer.Tick += (_, _) => StartHeldSpellRepeat();
                }
                if (!repeating && (dock.Border is null || !dock.Button.SingleClick)) repeatHoldTimer.Start();
                return;
            }
            bool consumed = heldSpellStarted;
            var pressed = pressedSpell; CancelSpellClick();
            if (consumed) return;
            if (pressed is null || hit != pressed.Value.Border || RowBounds(hit!) != pressed.Value.Bounds
                || Native.GetForegroundWindow().ToInt64() != pressed.Value.Request.Foreground || sendClick is null) return;
            var requestToSend = pressed.Value.Request;
            if (requestToSend.Kind != "stop-repeat") requestToSend = requestToSend with { Repeat = (dock.Border is null || !dock.Button.SingleClick) && ClickGestureClock() - pressed.Value.PressedAt >= RepeatHoldMilliseconds };
            await SendSpellGesture(requestToSend);
        }
        catch (Exception error) { StopRepeatFromUi(); clickMessage = error.Message; clickConnected = false; SetRepeatingAction(null); CancelSpellClick(); UpdateInputMode(); UpdateClickHint(); }
    }
}
