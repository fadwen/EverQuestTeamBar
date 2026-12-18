using System.Runtime.InteropServices;
using System.Text.Json;
using TeamBar;

internal sealed partial class FloatingWorkspace
{
    private SpellOverlayInputPipe? spellInputPipe;
    private bool spellMouseSupported;
    private bool pendingSpellTap;
    private long spellRegistrationSequence;
    private readonly Dictionary<long, (int Process, string Overlay)> spellWindows = [];
    private readonly Dictionary<long, TaskCompletionSource<bool>> spellRegistrations = [];
    internal Func<SpellOverlayLibrary> ReadSpellLibrary = SavedInputSettings.ReadOverlays;
    internal Func<int, long?, TargetCapture> ReadSpellTarget = (pid, started) => TargetDecoder.Capture(pid, started, MemoryFeature.SpellBarData);
    internal Func<SavedButton[]> ReadDockButtons = SpellDockRules.LoadButtons;
    internal string SpellPipeName = SpellOverlayInputPipe.Name;
    private void StartSpellInputServer()
    {
        if (spellInputPipe is not null) return;
        string controllerName = Path.GetFileName(live.Controller);
        if (SpellPipeName == SpellOverlayInputPipe.Name
            && !controllerName.Equals("TeamController.exe", StringComparison.OrdinalIgnoreCase)
            && !controllerName.Equals("TeamControllerHost.dll", StringComparison.OrdinalIgnoreCase)) return;
        spellInputPipe = new((request, pid) =>
        {
            var completion = new TaskCompletionSource<SpellClickReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            try { BeginInvoke(async () =>
            {
                try { completion.TrySetResult(await HandleSpellRequest(request, pid)); }
                catch (Exception error) { completion.TrySetResult(new(false, error.Message)); }
            }); }
            catch (InvalidOperationException) { completion.TrySetResult(new(false, "The floating bar closed.")); }
            return completion.Task;
        }, SpellPipeName, () => { try { BeginInvoke(() => Close()); } catch (InvalidOperationException) { } });
    }
    private async Task<SpellClickReply> HandleSpellRequest(SpellClickRequest request, int requester)
    {
        if (IsDisposed || Disposing || !connected) return new(false, "Connect the floating bar first.");
        if (request.Kind is ("register" or "tap" or "dock-tap") && !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return new(false, GameDataAccess.DisabledReason(MemoryFeature.SpellBarData));
        if (!spellMouseSupported) return new(false, "Restart the game clients, then apply the updated Team Bar to enable spell buttons.");
        if (request.Kind == "status")
        {
            if ((request.Window != 0 || request.OverlayId is not null) && !HasSpellRegistration(request, requester))
                return MissingSpellRegistration;
            return SpellStatus();
        }
        if (request.Kind == "close-spell-host")
            return surfaces.Count == 0 && request.ProcessId == Environment.ProcessId
                ? new(true, "Spell input host closing", false)
                : new(false, "This input host is shared or belongs to another session.");
        if (request.Kind is "register" or "unregister")
        {
            GetWindowThreadProcessId((nint)request.Window, out uint owner);
            if (owner != requester) return new(false, "The spell window changed.");
            foreach (long stale in spellWindows.Where(p => !IsWindow((nint)p.Key)).Select(p => p.Key).ToArray()) spellWindows.Remove(stale);
            if (request.Kind == "register")
            {
                var definition = ReadSpellLibrary().Overlays.SingleOrDefault(d => d.Id == request.OverlayId);
                if (definition is null || !definition.Enabled || !definition.HasClickMappings) return new(false, "Save a spell key or docked button before connecting.");
                if (!live.Identities!.Any(c => c.Character.Name.Equals(definition.Character, StringComparison.OrdinalIgnoreCase)))
                    return new(false, $"Include {definition.Character} when applying your floating bar.");
                if (spellWindows.Count >= 8 && !spellWindows.ContainsKey(request.Window)) return new(false, "Use up to eight clickable overlays.");
                spellWindows[request.Window] = (requester, definition.Id);
            }
            else if (spellWindows.TryGetValue(request.Window, out var prior)
                && prior.Process == requester && prior.Overlay == request.OverlayId)
            {
                spellWindows.Remove(request.Window);
                if (repeatSourceWindow == request.Window) CancelPendingInput("Repeating spell bar disconnected", "source_disconnected");
            }
            long id = ++spellRegistrationSequence;
            var ack = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); spellRegistrations.Add(id, ack);
            try
            {
                backend!.Send("overlays " + id + " " + string.Join(" ", spellWindows.Select(p => $"{p.Value.Process} {p.Key}")));
                await ack.Task.WaitAsync(TimeSpan.FromSeconds(2));
                Write("spell_overlay_registration", new { request.Kind, request.Window, request.OverlayId, requester, count = spellWindows.Count });
                return SpellStatus();
            }
            finally { spellRegistrations.Remove(id); }
        }
        if (request.Kind is not ("tap" or "dock-tap" or "stop-repeat")) return new(false, "Unknown spell button action.");
        if (EqUiInputPause.Active && request.Kind != "stop-repeat")
            return new(false, "Loading saved EQ UI · click again when finished");
        if (!HasSpellRegistration(request, requester))
        {
            Write("spell_overlay_registration_missing", new { request.Window, request.OverlayId, requester });
            return MissingSpellRegistration;
        }
        GetWindowThreadProcessId((nint)request.Window, out uint windowOwner);
        if (windowOwner != requester || request.Kind != "stop-repeat" && !IsWindowVisible((nint)request.Window)) return new(false, "The spell overlay is hidden or changed.");
        string actionKey = request.ButtonId is not null ? RepeatActionKeys.Saved(request.ButtonId)
            : RepeatActionKeys.Spell(request.OverlayId ?? "", request.SpellId, request.Target);
        // Registered current-user overlay cleanup may only stop, even after
        // losing focus or target data. It can never authorize new input.
        if (request.Kind == "stop-repeat") return new(true, StopRepeating(actionKey) ? "Repeat stopped" : "Repeat already stopped", false,
            RepeatingActionKey: repeatingActionKey);
        if (request.Foreground == 0 || Native.GetForegroundWindow().ToInt64() != request.Foreground || request.Foreground == request.Window)
            return new(false, "Click cancelled · focus changed.");
        if (StopRepeating(actionKey)) return new(true, "Repeat stopped", false, RepeatingActionKey: null);
        if (cancelInFlight || !CanStartSequence(request.Repeat)) return new(false, "Previous request still finishing · click again", false, RepeatingActionKey: repeatingActionKey);
        if (!CheckIdentities()) return SpellStatus();
        var library = ReadSpellLibrary();
        var sourceDefinition = library.Overlays.SingleOrDefault(d => d.Id == request.OverlayId);
        string sourceRevision = JsonSerializer.Serialize(sourceDefinition, Program.Json);
        bool SourceUnchanged()
        {
            if (!HasSpellRegistration(request, requester) || !IsWindowVisible((nint)request.Window)) return false;
            if (JsonSerializer.Serialize(ReadSpellLibrary().Overlays.SingleOrDefault(d => d.Id == request.OverlayId), Program.Json) != sourceRevision) return false;
            if (request.Kind != "dock-tap") return true;
            var button = ReadDockButtons().SingleOrDefault(b => b.Value.Id == request.ButtonId);
            return button is not null && SpellDockRules.Revision(button) == request.ButtonRevision;
        }
        TargetCapture? clickedTarget = null;
        TargetCapture ReadClickedTarget(int pid, long? started)
        {
            var capture = ReadSpellTarget(pid, started);
            if (request.Kind == "tap") clickedTarget = capture;
            return capture;
        }
        Func<SpellSendCheck>? verifyAbility = null;
        AbilityAction? ReadAbility(DetectedClient client, SpellWatch rule)
        {
            verifyAbility = () => SpellOverlayClickRules.CheckSend(rule, SpellOverlayClickRules.ReadAction(client, rule), request);
            return SpellOverlayClickRules.ReadAction(client, rule);
        }
        RoutedTap[] taps;
        try
        {
            taps = request.Kind == "dock-tap" ? SpellDockRules.Resolve(library, ReadDockButtons(), request, live.Identities!, ReadClickedTarget)
                : [SpellOverlayClickRules.Resolve(library, request, live.Identities!, ReadClickedTarget, ReadAbility)];
        }
        catch (InputRosterChangedException error)
        {
            // This gesture is rejected before creating a sequence. Only a new
            // click after discovery and reconnection may send input.
            Write("spell_input_roster_rejected", new { request.OverlayId, request.GroupId, request.ButtonId, error.Message,
                inputSent = false, inputReplayed = false });
            AppInputSession.Current?.RequestRosterRefresh();
            return new(false, error.Message, RefreshCharactersRequired: true);
        }
        if (Native.GetForegroundWindow().ToInt64() != request.Foreground) return new(false, "Click cancelled · focus changed.");
        if (taps.FirstOrDefault()?.GroupAction is { } trigger)
        {
            bool dispatched = DispatchGroupButton(trigger, (nint)request.Foreground, SourceUnchanged);
            return new(dispatched, dispatched ? "Group action requested" : "Select a connected EQ window.", false, RepeatingActionKey: repeatingActionKey);
        }
        // A watched row is tied to the clicked target even if it must wait for
        // another key's release. Saved buttons retain their configured guards.
        taps = Routing.ForForeground(taps, current, request.Foreground);
        if (taps.Length == 0) return new(false, "Select a connected EQ window with another character connected.", false);
        if (request.Kind == "tap" && (request.Repeat || busy))
        {
            if (clickedTarget is { Target: null } baseline)
            {
                // Timer-only actions may start with no target. Preserve that
                // baseline without weakening the normal living-target guard.
                var verifyKey = verifyAbility;
                verifyAbility = () =>
                {
                    var currentTarget = ReadSpellTarget(baseline.ProcessId, baseline.ProcessStartedUtcTicks);
                    return currentTarget.Target is null && currentTarget.Zone.Id == baseline.Zone.Id
                        && currentTarget.CharacterName == baseline.CharacterName && currentTarget.CharacterClass == baseline.CharacterClass
                        && currentTarget.ProcessId == baseline.ProcessId && currentTarget.ProcessStartedUtcTicks == baseline.ProcessStartedUtcTicks
                        ? verifyKey?.Invoke() ?? SpellSendCheck.Allowed : SpellSendCheck.Changed;
                };
            }
            else taps = taps.Select(t => t with { StopOnTargetChange = true }).ToArray();
        }
        busy = true;
        try { BeginTapSequence(taps, spellChannel: request.Kind != "dock-tap", actionKey: actionKey, repeat: request.Repeat,
            sourceWindow: request.Window, sourceValid: SourceUnchanged, initialTarget: clickedTarget, beforeSend: verifyAbility); }
        catch { busy = pendingSpellTap = false; FailSession("Spell click delivery failed · reconnect input controls"); throw; }
        Write("spell_click_requested", new { id = sequence, request.OverlayId, request.SpellId, request.GroupId, request.ButtonId, targets = taps.Select(t => new { t.Label, t.Key }) });
        return new(true, (request.Repeat ? "Repeating · click to stop · " : "Requested ")
            + string.Join(" · ", taps.Select(t => t.Key + " on " + t.Label)), false, RepeatingActionKey: repeatingActionKey);
    }
    private static SpellClickReply MissingSpellRegistration => new(false, "Reconnecting spell buttons · click again when ready", ReconnectRequired: true);
    private bool HasSpellRegistration(SpellClickRequest request, int requester)
    {
        if (!spellWindows.TryGetValue(request.Window, out var registered)
            || registered.Process != requester || registered.Overlay != request.OverlayId || !IsWindow((nint)request.Window)) return false;
        GetWindowThreadProcessId((nint)request.Window, out uint owner);
        return owner == requester;
    }
    private SpellClickReply SpellStatus() => identityBlocked
        ? new(false, identityMismatchWaiting ? "Character identity changed · refreshing characters; click again when ready" : identityProblem,
            RefreshCharactersRequired: identityMismatchWaiting)
        : identityUnavailable ? new(false, IdentityWaitingMessage)
        : cancelInFlight ? new(false, "Input updating · wait for a new click")
        : new(true, repeatingActionKey is not null ? "Repeating · click the button to stop" : "Ready · click once; long click to repeat", false,
            RepeatingActionKey: repeatingActionKey);
    private void ReceiveSpellRegistration(JsonElement data)
    {
        if (data.TryGetProperty("id", out var id) && spellRegistrations.TryGetValue(id.GetInt64(), out var ack))
        {
            if (data.TryGetProperty("ok", out var ok) && !ok.GetBoolean()) ack.TrySetException(new IOException("Overlay registration changed · reconnect spell buttons"));
            else ack.TrySetResult(true);
        }
    }
    private void StopSpellInputServer()
    {
        spellInputPipe?.Dispose(); spellInputPipe = null;
        foreach (var ack in spellRegistrations.Values) ack.TrySetException(new IOException("Floating controls closed."));
        spellWindows.Clear();
    }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
}
