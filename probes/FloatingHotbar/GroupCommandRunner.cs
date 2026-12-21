namespace TeamBar;

internal static class GroupCommandRunner
{
    private sealed record Recipient(DetectedClient Client, string? Override, int Slot = 0, uint SpawnId = 0,
        GroupHotbutton? Detected = null, ObservedTarget? Previous = null, string? Toggle = null);
    private sealed record Step(Recipient Recipient, RoutedTap? Tap, bool Selecting, string? Problem, bool Matched = false);

    // Only compare identities after verifying the zone. A name alone cannot
    // distinguish two nearby NPCs, and a corpse can retain its old spawn ID.
    private static bool SameTarget(ObservedTarget? current, ObservedTarget? expected) =>
        current is not null && expected is not null && current.SpawnId == expected.SpawnId &&
        current.RawType == expected.RawType && current.Name == expected.Name;

    internal static bool ReadFailure(Exception error) => error is InvalidDataException or IOException
        or UnauthorizedAccessException or InvalidOperationException or ArgumentException
        or System.ComponentModel.Win32Exception or OverflowException;

    internal static async Task<string> Run(GroupCommand command, DetectedClient sender, DetectedClient[] roster, ShortcutBinding[] bindings,
        Func<DetectedClient, GroupSnapshot> capture, Func<DetectedClient, int, string> partyKey,
        Func<RoutedTap[], long, Task<bool>> send, Func<bool> active, CancellationToken token, Func<DetectedClient, string?>? lastTargetKey = null,
        bool repeatAssist = false, bool waitForAssist = false)
    {
        var issues = new List<string>();
        var pending = new List<Recipient>();
        var restore = new List<Recipient>();
        var assisting = new List<Recipient>();
        if (command != GroupCommand.Follow) lastTargetKey = null;
        repeatAssist &= command == GroupCommand.Assist;
        foreach (var client in roster.Where(c => c.ProcessId != sender.ProcessId))
        {
            string? key = command.Key(bindings, client.Character);
            if (client.UserAssigned || client.ClientChannel != "Live")
                issues.Add(client.Character.Name + " needs a verified Live session.");
            else pending.Add(new(client, key));
        }

        int sent = 0, matched = 0;
        long deadline = 0;
        GroupSnapshot? original = null;
        while (pending.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            if (!active()) { issues.Add("Leader or settings changed."); break; }
            long observed = Environment.TickCount64;
            var reading = await Task.Run(() =>
            {
                var leader = capture(sender);
                if (original is not null && (original.Self != leader.Self || original.Zone != leader.Zone))
                    throw new InvalidDataException("Leader changed or zoned.");
                // Keep the same goal through the party-key / Assist handshake.
                // A later cycle starts fresh if the leader switches targets.
                var goal = repeatAssist ? leader.Target : null;
                bool wait = repeatAssist && (goal is not { SpawnId: > 0, RawType: 0 or 1, Level: > 0 } ||
                    string.IsNullOrWhiteSpace(goal.Name) || original is not null && !SameTarget(goal, original.Target));
                return (Leader: leader, Steps: wait ? null :
                    pending.Select(f => Prepare(command, f, leader, capture, partyKey, lastTargetKey, goal)).ToArray());
            }, token);
            if (!active()) { issues.Add("Leader or settings changed."); break; }
            if (reading.Steps is null)
            {
                issues.Add(original is null ? "Waiting for the leader to target a player or NPC." :
                    "Leader's target changed. Waiting for the next cycle.");
                break;
            }
            original ??= reading.Leader;

            pending.Clear();
            foreach (var step in reading.Steps)
            {
                if (step.Matched) matched++;
                else if (step.Problem is not null)
                    issues.Add(step.Recipient.Client.Character.Name + " · " + step.Problem);
                else if (step.Selecting || step.Tap is null)
                    pending.Add(step.Recipient);
            }

            var batch = reading.Steps.Where(s => s.Tap is not null).ToArray();
            if (batch.Length > 0)
            {
                if (!await send(batch.Select(s => s.Tap!).ToArray(), observed))
                { issues.Add("Sender busy, focus changed or delivery unconfirmed."); break; }
                sent += batch.Count(s => !s.Selecting);
                if (command == GroupCommand.Assist && waitForAssist)
                    assisting.AddRange(batch.Where(s => !s.Selecting).Select(s => s.Recipient));
                restore.AddRange(batch.Where(s => !s.Selecting && s.Recipient.Previous is not null).Select(s => s.Recipient));
            }
            if (pending.Count == 0) break;
            // Wait from the native release acknowledgement. Poll a slow client
            // without ever replaying its targeting key or a delivered command.
            if (deadline == 0)
            {
                deadline = Environment.TickCount64 + 850;
                await Task.Delay(100, token);
            }
            else if (Environment.TickCount64 >= deadline)
            {
                issues.Add("Target unconfirmed for " + string.Join(", ", pending.Select(f => f.Client.Character.Name)) + ".");
                break;
            }
            else await Task.Delay(50, token);
        }
        if (restore.Count > 0 && lastTargetKey is not null && original is not null && active())
            await RestoreTargets(restore, sender, original, capture, lastTargetKey, send, active, issues, token);

        if (assisting.Count > 0 && original is not null)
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

        if (matched > 0) issues.Add($"{matched} already on target.");
        if (roster.Length < 2) issues.Add("Connect another group member in Action Buttons.");
        return $"{command.Name} {sender.Character.Name} · {sent} of {roster.Length - 1} hotkeys sent. " + string.Join(" ", issues);
    }

    private static Step Prepare(GroupCommand command, Recipient recipient, GroupSnapshot leader, Func<DetectedClient, GroupSnapshot> capture,
        Func<DetectedClient, int, string> partyKey, Func<DetectedClient, string?>? lastTargetKey, ObservedTarget? goal)
    {
        var client = recipient.Client;
        Step Skip(string message) => new(recipient, null, false, message);
        try
        {
            var current = capture(client);
            int slot = current.Slot(leader.Self);
            if (current.Zone != leader.Zone || slot == 0 || leader.Slot(current.Self) == 0)
                return Skip("Outside the group or zone.");
            if (recipient.Slot != 0 && (slot != recipient.Slot || current.Self.SpawnId != recipient.SpawnId))
                return Skip("Group position or character changed.");

            if (goal is not null && current.Target?.SpawnId == goal.SpawnId)
                return SameTarget(current.Target, goal) ? new(recipient, null, false, null, Matched: true)
                    : Skip("Target readings disagree. Waiting for the next cycle.");
            bool selecting = !current.Targets(leader.Self);
            if (selecting && recipient.Slot != 0) return new(recipient, null, false, null);
            string? hotkey = recipient.Override;
            if (hotkey is null)
            {
                // Check before changing targets and again before pressing the hotbutton.
                var detected = GroupHotbutton.Find(command, client);
                if (detected.Key is null) return Skip(detected.Detail);
                if (recipient.Detected is not null && recipient.Detected != detected)
                    return Skip($"The EQ {command.Name} binding changed.");
                recipient = recipient with { Detected = detected };
                hotkey = detected.Key;
            }
            if (selecting && lastTargetKey is not null && current.Target is { SpawnId: > 0, RawType: 0 or 1 } prior)
            {
                string? toggle = null;
                try { toggle = lastTargetKey(client); }
                catch (Exception e) when (ReadFailure(e)) { /* Optional restore must never block Follow. */ }
                recipient = recipient with { Previous = prior, Toggle = toggle == hotkey ? null : toggle };
            }
            string chord = selecting ? partyKey(client, slot) : hotkey;
            var key = SpellOverlayKey.Parse(chord);
            if (!selecting && key.Modifiers == 0 && key.Scan is >= 0x3b and <= 0x40)
                return Skip($"Choose a {command.Name} key outside F1–F6.");
            var tap = new RoutedTap(client.ProcessId, client.Character.Class, client.Character.Name, chord, key.Scan, key.Modifiers);
            return new(recipient with { Slot = slot, SpawnId = current.Self.SpawnId }, tap, selecting, null);
        }
        catch (Exception error) when (ReadFailure(error))
        {
            return Skip(error is InvalidDataException ? error.Message : "Group data or EQ key settings unavailable.");
        }
    }

    // Only recipients that needed a selection and acknowledged Follow enter this pass.
    // A second toggle would undo a successful restore. Poll for confirmation without replay.
    private static async Task RestoreTargets(List<Recipient> recipients, DetectedClient sender, GroupSnapshot leader,
        Func<DetectedClient, GroupSnapshot> capture, Func<DetectedClient, string?> lastTargetKey,
        Func<RoutedTap[], long, Task<bool>> send, Func<bool> active, List<string> issues, CancellationToken token)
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
                    return "target or group changed";
                if (r.Toggle is null || lastTargetKey(r.Client) != r.Toggle)
                    return "check Toggle Last Two Targets in EQ";
                var key = SpellOverlayKey.Parse(r.Toggle);
                taps.Add(new(r.Client.ProcessId, r.Client.Character.Class, r.Client.Character.Name, r.Toggle, key.Scan, key.Modifiers));
                pending.Add(r);
                return null;
            }
            catch (Exception e) when (ReadFailure(e)) { return "EQ data unavailable"; }
        }).ToArray(), token);
        for (int i = 0; i < checks.Length; ++i)
            if (checks[i] is { } reason) issues.Add($"{recipients[i].Client.Character.Name} · Restore skipped · {reason}.");
        if (taps.Count == 0) return;
        if (!active() || !await send(taps.ToArray(), observed))
        { issues.Add("Target restoration cancelled or delivery unconfirmed."); return; }

        long deadline = Environment.TickCount64 + 850;
        while (pending.Count > 0 && Environment.TickCount64 < deadline && active())
        {
            await Task.Delay(70, token);
            var confirmed = await Task.Run(() => pending.Where(r =>
            {
                try
                {
                    var current = capture(r.Client);
                    return current.Zone == leader.Zone && current.Self.SpawnId == r.SpawnId && SameTarget(current.Target, r.Previous);
                }
                catch (Exception e) when (ReadFailure(e)) { return false; }
            }).ToArray(), token);
            foreach (var r in confirmed) pending.Remove(r);
        }
        foreach (var r in pending) issues.Add($"{r.Client.Character.Name} · Previous target unconfirmed.");
    }
}
