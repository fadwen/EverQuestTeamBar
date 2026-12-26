using System.Runtime.InteropServices;
using System.Text.Json;
using TeamBar;

internal sealed partial class FloatingWorkspace
{
    private SpellOverlayInputPipe? spellInputPipe;
    private bool spellMouseSupported;
    private bool pendingSpellTap;
    private (long Until, string Message)? commandNotice;
    private long spellRegistrationSequence;
    private readonly Dictionary<long, (int Process, string Overlay)> spellWindows = [];
    private readonly Dictionary<long, TaskCompletionSource<bool>> spellRegistrations = [];
    internal Func<SpellOverlayLibrary> ReadSpellLibrary = SavedInputSettings.ReadOverlays;
    internal Func<int, long?, TargetCapture> ReadSpellTarget = (pid, started) => TargetDecoder.Capture(pid, started, MemoryFeature.SpellBarData);
    internal Func<SavedButton[]> ReadDockButtons = SpellDockRules.LoadButtons;
    internal Func<long> ReadInputForeground = () => Native.GetForegroundWindow().ToInt64();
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
                catch (Exception error)
                {
                    if (request.Kind is "tap" or "dock-tap")
                        Write("spell_click_rejected", new { request.OverlayId, request.SpellId, request.ButtonId,
                            reason = error.Message });
                    completion.TrySetResult(new(false, error.Message));
                }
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
                if (assistRepeat?.SourceWindow == request.Window) StopAssistRepeat("source_disconnected");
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
        if (request.Kind == "stop-repeat") return WithRepeats(true, StopRepeating(actionKey) ? "Repeat stopped" : "Repeat already stopped");
        if (CheckSpellFocus(request, "received") is { } focusRejected) return focusRejected;
        if (StopRepeating(actionKey)) return WithRepeats(true, "Repeat stopped");
        if (cancelInFlight || request.Kind != "dock-tap" && !CanStartSequence(request.Repeat, actionKey)) return WithRepeats(false, "Previous request still finishing · click again");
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
        bool abilityRejectionLogged = false;
        AbilityAction? ReadCheckedAbility(DetectedClient client, SpellWatch rule, string stage)
        {
            var action = SpellOverlayClickRules.ReadAction(client, rule, out string? problem);
            var check = SpellOverlayClickRules.CheckSend(rule, action, request);
            if (check != SpellSendCheck.Allowed && !abilityRejectionLogged)
            {
                abilityRejectionLogged = true;
                Write("spell_ability_rejected", new { stage, request.OverlayId, request.SpellId,
                    client.ProcessId, client.UserAssigned, client.ClientChannel, client.BuildSha256,
                    rule.AutoKey, result = check.ToString(), problem,
                    requestedKey = request.Key, requestedSource = request.AbilitySource,
                    detectedKey = action?.Key, detectedSource = action?.Identity,
                    binding = action?.Binding, seconds = action?.Seconds, inputSent = false });
            }
            return action;
        }
        AbilityAction? ReadAbility(DetectedClient client, SpellWatch rule)
        {
            verifyAbility = () => SpellOverlayClickRules.CheckSend(rule, ReadCheckedAbility(client, rule, "before_send"), request);
            return ReadCheckedAbility(client, rule, "resolve");
        }
        RoutedTap[] taps;
        var dockButtons = request.Kind == "dock-tap" ? ReadDockButtons() : [];
        try
        {
            taps = request.Kind == "dock-tap" ? SpellDockRules.Resolve(library, dockButtons, request, current, ReadClickedTarget)
                : [SpellOverlayClickRules.Resolve(library, request, current, ReadClickedTarget, ReadAbility)];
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
        if (CheckSpellFocus(request, "resolved") is { } resolvedFocusRejected) return resolvedFocusRejected;
        if (taps.FirstOrDefault()?.GroupAction is not null)
        {
            var button = dockButtons.Single(b => b.Value.Id == request.ButtonId).Value;
            var result = DispatchGroupButton(button, (nint)request.Foreground, SourceUnchanged, request.Repeat, request.Window);
            return WithRepeats(result.Ok, result.Message);
        }
        if (!CanStartSequence(request.Repeat, actionKey))
            return WithRepeats(false, "Previous request still finishing · click again");
        // A watched row is tied to the clicked target even if it must wait for
        // another key's release. Saved buttons retain their configured guards.
        if (FilterSender(ref taps, request.Foreground, "dock") is { } blocked) return new(false, blocked, false);
        commandNotice = null;
        AbilityCommandGuard? command = null;
        if (request.Kind == "tap" && taps is [{ TextStep: { PressEnter: true } text }])
        {
            // Return a useful error immediately. A queued action must still
            // repeat this check on the destination just before its first key.
            command = new(current.Single(c => c.ProcessId == request.ProcessId), text);
            var check = command.Check(1, TapClock());
            if (check != AbilityCommandGuard.Result.Allow) return WithRepeats(false, AbilityCommandGuard.Message(check));
        }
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
            sourceWindow: request.Window, sourceValid: SourceUnchanged, initialTarget: clickedTarget, beforeSend: verifyAbility,
            spellTarget: request.Kind == "tap" ? request.Target : null, command: command); }
        catch { busy = pendingSpellTap = false; FailSession("Spell click delivery failed · reconnect input controls"); throw; }
        Write("spell_click_requested", new { id = sequence, request.OverlayId, request.SpellId, request.GroupId, request.ButtonId, targets = taps.Select(t => new { t.Label, t.Key }) });
        return WithRepeats(true, (request.Repeat ? "Repeating · click to stop · " : "Requested ")
            + string.Join(" · ", taps.Select(t => t.Key + " on " + t.Label)));
    }
    private SpellClickReply? CheckSpellFocus(SpellClickRequest request, string stage)
    {
        long foreground = ReadInputForeground();
        string? reason = request.Foreground == 0 ? "no_foreground"
            : request.Foreground == request.Window ? "overlay_foreground"
            : foreground != request.Foreground ? "foreground_changed" : null;
        if (reason is null) return null;
        GetWindowThreadProcessId((nint)request.Foreground, out uint expectedProcess);
        GetWindowThreadProcessId((nint)foreground, out uint actualProcess);
        Write("spell_click_focus_rejected", new { stage, reason, request.OverlayId, request.SpellId, request.ButtonId,
            overlayWindow = request.Window, expectedWindow = request.Foreground, actualWindow = foreground,
            expectedProcess, actualProcess, hostProcess = Environment.ProcessId,
            expectedIsGame = current.Any(c => c.Window == request.Foreground),
            actualIsGame = current.Any(c => c.Window == foreground), inputSent = false });
        return new(false, reason == "overlay_foreground" ? "Click cancelled · the action dock has focus. Select EQ, then click again."
            : reason == "no_foreground" ? "Click cancelled · no active window was detected."
            : stage == "received" ? "Click cancelled · focus changed before the sender received it."
            : "Click cancelled · focus changed while checking the ability.");
    }
    private static SpellClickReply MissingSpellRegistration => new(false, "Reconnecting spell buttons · click again when ready", ReconnectRequired: true);
    private bool HasSpellRegistration(SpellClickRequest request, int requester)
    {
        if (!spellWindows.TryGetValue(request.Window, out var registered)
            || registered.Process != requester || registered.Overlay != request.OverlayId || !IsWindow((nint)request.Window)) return false;
        GetWindowThreadProcessId((nint)request.Window, out uint owner);
        return owner == requester;
    }
    private SpellClickReply WithRepeats(bool ok, string message) => new(ok, message, false,
        RepeatingActionKey: repeatingActionKey, RepeatingAssistKey: assistRepeat?.Key, RepeatingAssistLeader: AssistLeaderName);

    private SpellClickReply SpellStatus() => identityBlocked
        ? new(false, identityMismatchWaiting ? "Character identity changed · refreshing characters; click again when ready" : identityProblem,
            RefreshCharactersRequired: identityMismatchWaiting)
        : AllClientsLoading ? new(false, IdentityWaitingMessage)
        : cancelInFlight ? new(false, "Input updating · wait for a new click")
        : commandNotice is { } notice && notice.Until > TapClock() ? WithRepeats(true, notice.Message)
        : WithRepeats(true, assistRepeat != null ? AssistRepeatStatus : repeatingActionKey != null ? RepeatStatus : BuildEdition.ReadyHint);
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
