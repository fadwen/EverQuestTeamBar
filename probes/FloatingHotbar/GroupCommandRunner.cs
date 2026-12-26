namespace TeamBar;

internal static class GroupCommandRunner
{
    private const int ConfirmationMs = 850;
    private const int InputWaitMs = 1000;
    private const int PageAttempts = 2;
    internal const int FocusWaitMs = 400;
    private enum Stage { Command, Page, Target }
    internal delegate AbilityCommandGuard.Result CheckChat(int index, long now);
    // Index advances only on acknowledgement. Each character owns its own chat edit and prefix.
    private sealed record Typing(RoutedTap[] Keys, CheckChat Check, int Index = 0);
    private sealed record Recipient(DetectedClient Client, string? Override, int Slot = 0, uint SpawnId = 0,
        GroupHotbutton? Detected = null, ObservedTarget? Previous = null, string? Toggle = null,
        Stage WaitingFor = Stage.Command, long Deadline = 0, int PageSends = 0, string? PageWait = null,
        long InputDeadline = 0, Typing? Text = null);
    private sealed record Step(Recipient Recipient, RoutedTap? Tap = null, string? Problem = null, bool Matched = false,
        LookupLog? Lookup = null);
    internal sealed record LookupLog(int ProcessId, string Command, int? Bar, int? Button, int? SavedPage,
        int? ActivePage, string? Problem, bool TypesCommand = false);
    internal sealed record PageRestoreLog(int ProcessId, int Bar, int FromPage, int ToPage, int Attempts,
        string Outcome, string? LastWait);

    // Only compare identities after verifying the zone. A name alone cannot
    // distinguish two nearby NPCs, and a corpse can retain its old spawn ID.
    internal static bool SameTarget(ObservedTarget? current, ObservedTarget? expected) =>
        current is not null && expected is not null && current.SpawnId == expected.SpawnId &&
        current.RawType == expected.RawType && current.Name == expected.Name;

    private static bool ValidGoal(ObservedTarget? target) =>
        target is { SpawnId: > 0, RawType: 0 or 1, Level: > 0 } && !string.IsNullOrWhiteSpace(target.Name);

    // Windows may briefly have no foreground client during a switch. Callers
    // must use a fresh read after focus settles.
    internal static async Task<bool> FocusSettled(Func<bool> active, long giveUp, CancellationToken token)
    {
        while (!active())
        {
            if (Environment.TickCount64 >= giveUp) return false;
            await Task.Delay(40, token);
        }
        return true;
    }

    internal static bool ReadFailure(Exception error) => error is InvalidDataException or IOException
        or UnauthorizedAccessException or InvalidOperationException or ArgumentException
        or System.ComponentModel.Win32Exception or OverflowException;

    internal static async Task<string> Run(GroupCommand command, DetectedClient sender, DetectedClient[] roster, ShortcutBinding[] bindings,
        Func<DetectedClient, GroupSnapshot> capture, Func<DetectedClient, int, string> partyKey,
        Func<RoutedTap[], long, Task<bool>> send, Func<bool> active, CancellationToken token, Func<DetectedClient, string?>? lastTargetKey = null,
        bool repeatAssist = false, Func<int, bool>? waitForAssist = null, Func<DetectedClient, GroupHotbutton.SavedBindings>? readButtons = null,
        Func<bool>? pageRestoreActive = null, Func<RoutedTap[], long, Task<bool>?>? sendPageRestore = null,
        Func<DetectedClient, bool>? pageInputReady = null, Action<GroupSnapshot, DetectedClient[]>? confirmedAssist = null,
        Func<DetectedClient, RoutedTap, string?>? pageInputBlock = null, Action<PageRestoreLog>? pageLog = null,
        Func<DetectedClient, RoutedTap, string?>? inputBlock = null, Action<LookupLog>? lookupLog = null,
        Action<int>? deliverySummary = null, Func<DetectedClient, TypeTextStep, CheckChat>? chatGuard = null)
    {
        readButtons ??= GroupHotbutton.ReadForGroup;
        var issues = new List<string>();
        var pending = new List<Recipient>();
        var restore = new List<Recipient>();
        var switched = new List<Recipient>();
        var assisting = new List<Recipient>();
        var aligned = new List<Recipient>();
        if (command != GroupCommand.Follow) lastTargetKey = null;
        repeatAssist &= command == GroupCommand.Assist;
        if (!repeatAssist) confirmedAssist = null;
        foreach (var client in roster.Where(c => c.ProcessId != sender.ProcessId))
        {
            string? key = command.Key(bindings, client.Character);
            if (client.UserAssigned || client.ClientChannel != "Live")
                issues.Add(client.Character.Name + " needs a verified Live session.");
            else pending.Add(new(client, key));
        }

        int sent = 0, typed = 0;
        GroupSnapshot? original = null;
        bool leaderReadFailed = false;
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            if (!active()) { confirmedAssist = null; issues.Add("Leader or settings changed."); break; }
            long observed = Environment.TickCount64;
            var reading = await Task.Run<(GroupSnapshot? Leader, (Recipient Prior, Step Step)[]? Steps)>(() =>
            {
                GroupSnapshot leader;
                try { leader = capture(sender); }
                catch (Exception error) when (switched.Count > 0 && ReadFailure(error))
                {
                    // A transient leader read must not strand acknowledged
                    // switches. Only page cleanup may resume, after a fresh read.
                    return (null, null);
                }
                if (original is not null && (original.Self != leader.Self || original.Zone != leader.Zone))
                    throw new InvalidDataException("Leader changed or zoned.");
                // Keep the same goal through the party-key / Assist handshake.
                // A later cycle starts fresh if the leader switches targets.
                var goal = repeatAssist ? leader.Target : null;
                bool wait = repeatAssist && (!ValidGoal(goal) || original is not null && !SameTarget(goal, original.Target));
                return (Leader: leader, Steps: wait ? null :
                    pending.Select(r => (Prior: r, Step: Prepare(command, r, leader, capture, partyKey,
                        lastTargetKey, goal, readButtons, chatGuard))).ToArray());
            }, token);
            token.ThrowIfCancellationRequested();
            if (reading.Leader == null)
            {
                leaderReadFailed = true;
                confirmedAssist = null;
                restore.Clear();
                assisting.Clear();
                issues.Add("Leader reading unavailable. Remaining actions skipped.");
                break;
            }
            if (!active()) { confirmedAssist = null; issues.Add("Leader or settings changed."); break; }
            if (reading.Steps is null)
            {
                confirmedAssist = null;
                issues.Add(original is null ? "Waiting for the leader to target a player or NPC." :
                    "Leader's target changed. Waiting for the next cycle.");
                break;
            }
            original ??= reading.Leader;

            pending.Clear();
            var batch = new List<Step>();
            foreach (var (prior, step) in reading.Steps)
            {
                if (step.Lookup != null && (step.Problem != null || !repeatAssist && prior.Detected == null && prior.InputDeadline == 0))
                    lookupLog?.Invoke(step.Lookup);
                if (step.Matched) aligned.Add(step.Recipient);
                else if (step.Problem is not null)
                    issues.Add(step.Recipient.Client.Character.Name + " · " + step.Problem);
                else if (step.Tap is null)
                    pending.Add(step.Recipient);
                else if (BlockedInput(step, inputBlock) is { } reason)
                {
                    // The live input roster belongs to the dispatch thread. Recheck
                    // this recipient from its last acknowledged state, never from a
                    // proposed page or group selection that hasn't been sent.
                    long now = Environment.TickCount64;
                    if (prior.InputDeadline == 0) pending.Add(prior with { InputDeadline = now + InputWaitMs });
                    else if (now < prior.InputDeadline) pending.Add(prior);
                    else issues.Add($"{prior.Client.Character.Name} · {command.Name} skipped · {reason}.");
                }
                // The sender acknowledges a whole batch. Isolate each outbound
                // page key so a rejection cannot hide a successful peer's switch
                // or authorize cleanup for a page that never moved. Re-read any
                // deferred recipient from its last acknowledged state.
                else if (batch.Count > 0 && (step.Recipient.WaitingFor == Stage.Page ||
                    batch[0].Recipient.WaitingFor == Stage.Page))
                    pending.Add(prior);
                else batch.Add(step);
            }

            if (batch.Count > 0)
            {
                if (!await send(batch.Select(s => s.Tap!).ToArray(), observed))
                {
                    issues.Add("Sender busy, focus changed or delivery unconfirmed.");
                    foreach (var step in batch.Where(s => s.Recipient.WaitingFor == Stage.Page))
                        issues.Add($"{step.Recipient.Client.Character.Name} · Hotbar page selection unconfirmed.");
                    break;
                }
                foreach (var step in batch)
                {
                    var receiver = step.Recipient;
                    if (receiver.WaitingFor != Stage.Command)
                    {
                        if (receiver.WaitingFor == Stage.Page && receiver.PageSends == 1) switched.Add(receiver);
                        pending.Add(receiver with { Deadline = Environment.TickCount64 + ConfirmationMs, InputDeadline = 0 });
                        continue;
                    }
                    if (receiver.Text is { } typing)
                    {
                        if (step.Tap!.TextIndex < typing.Keys.Length)
                        {
                            pending.Add(receiver with { Text = typing with { Index = step.Tap.TextIndex }, InputDeadline = 0 });
                            continue;
                        }
                        typed++;
                    }
                    sent++;
                    // Only a repeat on this receiver needs protection while EQ
                    // switches away from the leader. Other members need no delay.
                    if (command == GroupCommand.Assist && (confirmedAssist != null || waitForAssist?.Invoke(receiver.Client.ProcessId) == true))
                        assisting.Add(receiver);
                    if (receiver.Previous is not null) restore.Add(receiver);
                }
            }
            if (pending.Count == 0) break;
            // Each page and target key gets its own confirmation window from
            // release. A slow receiver cannot cause another key to be replayed.
            await Task.Delay(pending.Any(r => r.Text is { Index: > 0 }) ? 12 :
                batch.Any(s => s.Recipient.WaitingFor != Stage.Command) ? 100 : 50, token);
        }
        if (switched.Count > 0 && original is not null)
            await RestorePages(switched, original, capture, readButtons, sendPageRestore ?? send,
                pageRestoreActive ?? active, pageInputReady, pageInputBlock, pageLog, issues, token,
                leaderReadFailed ? sender : null);
        if (restore.Count > 0 && lastTargetKey is not null && original is not null && active())
            await RestoreTargets(restore, sender, original, capture, lastTargetKey, send, active, inputBlock, issues, token);

        if (confirmedAssist != null && original != null && (assisting.Count > 0 || aligned.Count > 0))
            await ConfirmAssist(sender, original, assisting, aligned, capture, active, confirmedAssist, issues, token);
        else if (assisting.Count > 0 && original is not null)
        {
            // A native release can precede EQ switching away from the group
            // member. Give it a bounded window before letting a due repeat run.
            long until = Environment.TickCount64 + 400;
            while (assisting.Count > 0 && active())
            {
                await Task.Delay(50, token);
                if (!active()) break;
                var remaining = await Task.Run(() => assisting.Where(recipient =>
                {
                    try
                    {
                        var view = capture(recipient.Client);
                        return view.Zone == original.Zone && view.Self.SpawnId == recipient.SpawnId && view.Targets(original.Self);
                    }
                    catch (Exception error) when (ReadFailure(error)) { return true; }
                }).ToList(), token);
                assisting = remaining;
                if (Environment.TickCount64 >= until)
                {
                    if (assisting.Count > 0) issues.Add("Target change unconfirmed for " +
                        string.Join(", ", assisting.Select(r => r.Client.Character.Name)) + ".");
                    break;
                }
            }
        }

        if (aligned.Count > 0) issues.Add($"{aligned.Count} already on target.");
        if (roster.Length < 2) issues.Add("Connect another group member in Action Buttons.");
        deliverySummary?.Invoke(sent);
        string delivery = typed == 0 ? "hotkeys sent" : $"commands sent ({typed} typed)";
        return $"{command.Name} {sender.Character.Name} · {sent} of {roster.Length - 1} {delivery}. " + string.Join(" ", issues);
    }

    private static string? BlockedInput(Step step, Func<DetectedClient, RoutedTap, string?>? block)
    {
        if (block == null || step.Tap == null) return null;
        return (step.Recipient.Text is { Index: 0 } text ? BlockedText(step.Recipient.Client, text.Keys, block) : null)
            ?? block(step.Recipient.Client, step.Tap);
    }

    // Don't open chat while a required key (e.g. W in /follow) is already held.
    internal static string? BlockedText(DetectedClient client, RoutedTap[] keys, Func<DetectedClient, RoutedTap, string?> block) =>
        keys.Select(key => block(client, key)).FirstOrDefault(reason => reason != null);

    // A released Assist key does not establish which spawn EQ selected.
    // Recheck the group and exact goal together before yielding the input reservation.
    private static async Task ConfirmAssist(DetectedClient sender, GroupSnapshot original, List<Recipient> sent,
        List<Recipient> aligned, Func<DetectedClient, GroupSnapshot> capture, Func<bool> active,
        Action<GroupSnapshot, DetectedClient[]> confirmed, List<string> issues, CancellationToken token)
    {
        var checking = sent.Concat(aligned).ToArray();
        long deadline = Environment.TickCount64 + ConfirmationMs;
        while (active())
        {
            if (sent.Count > 0) await Task.Delay(50, token);
            if (!active()) return;
            long observed = Environment.TickCount64;
            var landed = new List<Recipient>();
            var waiting = new List<Recipient>();
            bool valid = await Task.Run(() =>
            {
                GroupSnapshot leader;
                try { leader = capture(sender); }
                catch (Exception e) when (ReadFailure(e)) { return false; }
                if (leader.Self != original.Self || leader.Zone != original.Zone ||
                    !ValidGoal(leader.Target) || !SameTarget(leader.Target, original.Target)) return false;
                foreach (var r in checking)
                {
                    GroupSnapshot view;
                    try { view = capture(r.Client); }
                    catch (Exception e) when (ReadFailure(e)) { continue; }
                    if (view.Zone != leader.Zone || view.Self.SpawnId != r.SpawnId || view.Self.Name != r.Client.Character.Name ||
                        view.Slot(leader.Self) != r.Slot || leader.Slot(view.Self) == 0) continue;
                    if (ValidGoal(view.Target) && SameTarget(view.Target, leader.Target)) landed.Add(r);
                    else if (sent.Contains(r) && (view.Target == null || view.Targets(leader.Self))) waiting.Add(r);
                }
                return true;
            }, token);
            token.ThrowIfCancellationRequested();
            if (!active()) return;
            if (!valid || Environment.TickCount64 - observed >= 400)
            {
                issues.Add("Could not confirm the leader’s Assist target.");
                return;
            }
            if (waiting.Count > 0 && Environment.TickCount64 < deadline)
            {
                // Recheck earlier successes too. A third target, changed group
                // or failed read removes that participant from this handoff.
                checking = landed.Concat(waiting).ToArray();
                continue;
            }
            var missed = sent.Except(landed).Select(r => r.Client.Character.Name).ToArray();
            if (missed.Length > 0) issues.Add("Target change unconfirmed for " + string.Join(", ", missed) + ".");
            // Already aligned members confirm the leader's intent, but
            // their own target changes were not caused by this Assist.
            if (landed.Count > 0) confirmed(original, landed.Intersect(sent).Select(r => r.Client).ToArray());
            return;
        }
    }

    private static Step Prepare(GroupCommand command, Recipient recipient, GroupSnapshot leader, Func<DetectedClient, GroupSnapshot> capture,
        Func<DetectedClient, int, string> partyKey, Func<DetectedClient, string?>? lastTargetKey, ObservedTarget? goal,
        Func<DetectedClient, GroupHotbutton.SavedBindings> readButtons, Func<DetectedClient, TypeTextStep, CheckChat>? chatGuard)
    {
        var client = recipient.Client;
        LookupLog? lookup = null;
        Step Skip(string message) => new(recipient, Problem: message, Lookup: lookup);
        try
        {
            if (recipient.WaitingFor == Stage.Target && Environment.TickCount64 >= recipient.Deadline)
                return Skip("Target unconfirmed.");
            var current = capture(client);
            int slot = current.Slot(leader.Self);
            if (current.Zone != leader.Zone || slot == 0 || leader.Slot(current.Self) == 0)
                return Skip("Outside the group or zone.");
            if (recipient.Slot != 0 && (slot != recipient.Slot || current.Self.SpawnId != recipient.SpawnId))
                return Skip("Group position or character changed.");

            recipient = recipient with { Slot = slot, SpawnId = current.Self.SpawnId };
            // Once the slash is sent, never re-target, switch pages or replace a
            // partial draft with a newly detected hotkey. Revalidate before Enter.
            if (recipient.Text is { Index: > 0 } writing)
            {
                if (!current.Targets(leader.Self) ||
                    writing.Index == writing.Keys.Length - 1 && readButtons(client).Find(command) != recipient.Detected)
                    return Skip(AbilityCommandGuard.Message(AbilityCommandGuard.Result.Changed));
                var check = writing.Check(writing.Index + 1, Environment.TickCount64);
                return check switch
                {
                    AbilityCommandGuard.Result.Wait => new(recipient),
                    AbilityCommandGuard.Result.Allow => new(recipient, writing.Keys[writing.Index]),
                    _ => Skip(AbilityCommandGuard.Message(check))
                };
            }
            if (goal is not null && current.Target?.SpawnId == goal.SpawnId)
                return SameTarget(current.Target, goal) ? new(recipient, Matched: true)
                    : Skip("Target readings disagree. Waiting for the next cycle.");
            bool selecting = !current.Targets(leader.Self);
            if (selecting && recipient.WaitingFor == Stage.Target) return new(recipient);
            string? hotkey = recipient.Override;
            if (hotkey is null)
            {
                var files = readButtons(client);
                var detected = files.Find(command);
                // Log only location and lookup failures, never the saved social or its commands.
                var slotFound = detected.Slot;
                bool type = detected.MissingHotkey && chatGuard != null;
                lookup = new(client.ProcessId, command.Name, slotFound?.Bar, slotFound?.Button, slotFound?.Page,
                    slotFound == null ? null : files.Pages?.Selected(slotFound.Bar), detected.Key == null && !type ? detected.Detail : null, type);
                // Only retry a direct page selection if the unchanged original
                // page and binding are still present after the deadline.
                if (recipient.Detected is { Slot: { } destination, Switch: { } change } original)
                {
                    int? activePage = files.Pages?.Selected(destination.Bar);
                    if (recipient.WaitingFor == Stage.Page && activePage == change.OriginalPage && detected == original)
                    {
                        if (Environment.TickCount64 < recipient.Deadline) return new(recipient);
                        if (recipient.PageSends >= PageAttempts) return Skip("Hotbar page unconfirmed.");
                        return new(recipient with { PageSends = recipient.PageSends + 1 }, Tap(client, change.SelectKey));
                    }
                    if (activePage != destination.Page || detected.Switch != null || !original.SameAction(detected))
                        return Skip($"The EQ {command.Name} page or binding changed.");
                }
                else if (recipient.Detected != null && recipient.Detected != detected)
                    return Skip($"The EQ {command.Name} binding changed.");
                if (detected.Key is null)
                {
                    if (!type) return Skip(detected.Detail);
                    var text = new TypeTextStep(command.Slash, true);
                    var typing = recipient.Text ?? new Typing(text.Expand(Tap(client, "/")).ToArray(), chatGuard!(client, text));
                    // Check even before F2–F6 so a busy chat cannot change the target.
                    var check = typing.Check(1, Environment.TickCount64);
                    if (check != AbilityCommandGuard.Result.Allow) return Skip(AbilityCommandGuard.Message(check));
                    recipient = recipient with { Text = typing };
                }
                recipient = recipient with { Detected = recipient.Detected ?? detected };
                if (detected.Switch is { } page)
                {
                    if (recipient.WaitingFor != Stage.Command) return Skip("Hotbar page changed.");
                    if (selecting) _ = partyKey(client, slot); // Check that selection is possible before moving pages.
                    return new(recipient with { WaitingFor = Stage.Page, PageSends = 1 }, Tap(client, page.SelectKey), Lookup: lookup);
                }
                hotkey = detected.Key;
            }
            if (selecting && lastTargetKey is not null && current.Target is { SpawnId: > 0, RawType: 0 or 1 } prior)
            {
                string? toggle = null;
                try { toggle = lastTargetKey(client); }
                catch (Exception e) when (ReadFailure(e)) { /* Optional restore must never block Follow. */ }
                recipient = recipient with { Previous = prior, Toggle = toggle == hotkey ? null : toggle };
            }
            var tap = selecting ? Tap(client, partyKey(client, slot)) : recipient.Text?.Keys[0] ?? Tap(client, hotkey!);
            if (!selecting && tap.Modifiers == 0 && tap.Scan is >= 0x3b and <= 0x40)
                return Skip($"Choose a {command.Name} key outside F1–F6.");
            return new(recipient with { WaitingFor = selecting ? Stage.Target : Stage.Command }, tap, Lookup: lookup);
        }
        catch (Exception error) when (ReadFailure(error))
        {
            return Skip(error is InvalidDataException ? error.Message : "Group data or EQ key settings unavailable.");
        }
    }

    internal static RoutedTap Tap(DetectedClient client, string chord)
    {
        var key = SpellOverlayKey.Parse(chord);
        return new(client.ProcessId, client.Character.Class, client.Character.Name, chord, key.Scan, key.Modifiers);
    }

    // Returning a hotbar to a numbered page is idempotent. Neither the social
    // nor a target toggle belongs in this retry loop. Each recipient leaves
    // the loop independently, even when the initial keys were sent together.
    private static async Task RestorePages(List<Recipient> switched, GroupSnapshot leader, Func<DetectedClient, GroupSnapshot> capture,
        Func<DetectedClient, GroupHotbutton.SavedBindings> readButtons, Func<RoutedTap[], long, Task<bool>?> send,
        Func<bool> active, Func<DetectedClient, bool>? inputReady, Func<DetectedClient, RoutedTap, string?>? inputBlock,
        Action<PageRestoreLog>? log, List<string> issues, CancellationToken token, DetectedClient? recheckLeader)
    {
        await Task.Delay(100, token);
        var pending = switched.Select(r => r with { PageSends = 0, Deadline = 0 }).ToList();
        long giveUp = Environment.TickCount64 + 4000;
        void Record(Recipient r, string outcome) => log?.Invoke(new(r.Client.ProcessId, r.Detected!.Slot!.Bar,
            r.Detected.Slot.Page, r.Detected.Switch!.OriginalPage, r.PageSends, outcome, r.PageWait));
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            long observed = Environment.TickCount64;
            if (!active())
            {
                if (!await FocusSettled(active, Math.Min(giveUp, observed + FocusWaitMs), token))
                {
                    foreach (var r in pending) Record(r, "focus or session changed");
                    issues.Add("Hotbar page restoration cancelled.");
                    return;
                }
                continue;
            }
            var checks = await Task.Run(() => pending.Select(r => CheckReturn(r, observed)).ToArray(), token);
            pending.Clear();
            var batch = new List<RoutedTap>();
            foreach (var check in checks)
            {
                var r = check.Recipient;
                if (check.Matched) { Record(r, "confirmed"); continue; }
                if (check.Problem != null)
                {
                    Record(r, check.Problem);
                    issues.Add($"{r.Client.Character.Name} · {check.Problem}");
                    continue;
                }
                if (check.Tap != null)
                {
                    // Inspect the live input roster only on the dispatch thread.
                    // A blocked recipient keeps both attempts. Others go now.
                    string? block = inputBlock?.Invoke(r.Client, check.Tap);
                    if (block != null) r = r with { PageWait = block };
                    else batch.Add(check.Tap);
                }
                pending.Add(r);
            }
            if (batch.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                if (!active()) continue;
                // Null means the final preflight deferred the batch before
                // dispatch. A missing acknowledgement still counts as a send.
                var delivery = send(batch.ToArray(), observed);
                bool acknowledged = delivery != null && await delivery;
                long deadline = Environment.TickCount64 + ConfirmationMs;
                for (int i = 0; i < pending.Count; i++)
                    if (batch.Any(t => t.ProcessId == pending[i].Client.ProcessId))
                        pending[i] = delivery == null ? pending[i] with { PageWait = "input or session changed before dispatch" }
                            : pending[i] with { Deadline = deadline, PageSends = pending[i].PageSends + 1,
                            PageWait = acknowledged ? pending[i].PageWait : "delivery not acknowledged" };
            }
            if (pending.Count > 0) await Task.Delay(70, token);
        }

        Step CheckReturn(Recipient r, long now)
        {
            var client = r.Client;
            var page = r.Detected!.Switch!;
            var slot = r.Detected.Slot!;
            Step Skip(string reason) => new(r, Problem: $"Hotbar {slot.Bar} page {page.OriginalPage} restore skipped · {reason}.");
            Step Wait(string reason) => now >= giveUp ? Skip(reason) : new(r with { PageWait = reason });
            try
            {
                var files = readButtons(client);
                int? selected = files.Pages?.Selected(slot.Bar);
                if (selected == page.OriginalPage) return new(r, Matched: true);
                if (selected == null || files.Problem != null) return Wait("page reading unavailable");
                if (selected != slot.Page) return Skip("page changed");
                if (files.PageKey(slot.Bar, page.OriginalPage) != page.RestoreKey) return Skip("page shortcut changed");
                if (now < r.Deadline) return new(r);
                if (now >= giveUp && r.PageSends == 0 && r.PageWait != null) return Skip(r.PageWait);
                if (r.PageSends >= PageAttempts || now >= giveUp)
                    return new(r, Problem: $"Hotbar page restore unconfirmed. Check hotbar {slot.Bar}, page {page.OriginalPage}.");
                if (inputReady != null && !inputReady(client)) return Wait("text input or focus unavailable");
                if (recheckLeader != null)
                {
                    var currentLeader = capture(recheckLeader);
                    if (currentLeader.Self != leader.Self || currentLeader.Zone != leader.Zone)
                        return Skip("leader or zone changed");
                }
                var current = capture(client);
                if (current.Zone != leader.Zone || current.Self.SpawnId != r.SpawnId || current.Slot(leader.Self) != r.Slot)
                    return Skip("group or zone changed");
                return new(r, Tap(client, page.RestoreKey));
            }
            catch (Exception error) when (ReadFailure(error)) { return Wait("EQ data unavailable"); }
        }
    }

    // Only recipients that needed a selection and acknowledged Follow enter this pass.
    // A second toggle would undo a successful restore. Poll for confirmation without replay.
    private static async Task RestoreTargets(List<Recipient> recipients, DetectedClient sender, GroupSnapshot leader,
        Func<DetectedClient, GroupSnapshot> capture, Func<DetectedClient, string?> lastTargetKey,
        Func<RoutedTap[], long, Task<bool>> send, Func<bool> active, Func<DetectedClient, RoutedTap, string?>? inputBlock,
        List<string> issues, CancellationToken token)
    {
        await Task.Delay(120, token);
        if (!active()) return;
        var pending = new List<Recipient>();
        var taps = new List<RoutedTap>();
        long observed = Environment.TickCount64;
        GroupSnapshot currentLeader;
        try { currentLeader = await Task.Run(() => capture(sender), token); }
        catch (Exception e) when (ReadFailure(e))
        { issues.Add("Restore skipped · Cannot verify the sender."); return; }
        if (currentLeader.Zone != leader.Zone || currentLeader.Self != leader.Self)
        { issues.Add("Restore skipped · Sender changed or zoned."); return; }
        var checks = await Task.Run(() => recipients.Select(r =>
        {
            try
            {
                var current = capture(r.Client);
                if (current.Zone != leader.Zone || current.Self.SpawnId != r.SpawnId ||
                    currentLeader.Slot(current.Self) == 0 || current.Slot(leader.Self) != r.Slot || !current.Targets(leader.Self))
                    return new Step(r, Problem: "target or group changed");
                if (r.Toggle is null || lastTargetKey(r.Client) != r.Toggle)
                    return new Step(r, Problem: "check Toggle Last Two Targets in EQ");
                if (r.Text is { } typed && typed.Check(1, Environment.TickCount64) != AbilityCommandGuard.Result.Allow)
                    return new Step(r, Problem: "EQ chat is still open");
                return new Step(r, Tap(r.Client, r.Toggle));
            }
            catch (Exception e) when (ReadFailure(e)) { return new Step(r, Problem: "EQ data unavailable"); }
        }).ToArray(), token);
        foreach (var step in checks)
        {
            var recipient = step.Recipient;
            if ((step.Problem ?? inputBlock?.Invoke(recipient.Client, step.Tap!)) is { } reason)
            {
                issues.Add($"{recipient.Client.Character.Name} · Restore skipped · {reason}.");
                continue;
            }
            taps.Add(step.Tap!);
            pending.Add(recipient);
        }
        if (taps.Count == 0) return;
        if (!active() || !await send(taps.ToArray(), observed))
        { issues.Add("Target restoration cancelled or delivery unconfirmed."); return; }
        await ConfirmTargetRestores(pending, r =>
        {
            var current = capture(r.Client);
            return current.Zone == leader.Zone && current.Self.SpawnId == r.SpawnId && SameTarget(current.Target, r.Previous);
        }, "Previous target", active, issues, token);
    }

    // Poll for the observed change. A slow response is never a reason to resend.
    private static async Task ConfirmTargetRestores(List<Recipient> pending, Func<Recipient, bool> restored,
        string description, Func<bool> active, List<string> issues, CancellationToken token)
    {
        long deadline = Environment.TickCount64 + ConfirmationMs;
        while (pending.Count > 0 && Environment.TickCount64 < deadline && active())
        {
            await Task.Delay(70, token);
            var confirmed = await Task.Run(() => pending.Where(r =>
            {
                try { return restored(r); }
                catch (Exception e) when (ReadFailure(e)) { return false; }
            }).ToArray(), token);
            foreach (var r in confirmed) pending.Remove(r);
        }
        foreach (var r in pending) issues.Add($"{r.Client.Character.Name} · {description} unconfirmed.");
    }
}
