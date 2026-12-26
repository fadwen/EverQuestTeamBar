namespace TeamBar;

internal enum SpellSendCheck { Allowed, Changed, Cooling }

internal static class SpellOverlayClickRules
{
    internal static RoutedTap Resolve(SpellOverlayLibrary library, SpellClickRequest request, DetectedClient[] clients,
        Func<int, long?, TargetCapture> readTarget, Func<DetectedClient, SpellWatch, AbilityAction?>? lookup = null)
    {
        var definition = library.Overlays.SingleOrDefault(d => d.Id == request.OverlayId);
        if (definition is null || !definition.Enabled || !definition.Locked) throw new InvalidDataException("Save and lock this overlay before casting.");
        var rule = definition.Spells.SingleOrDefault(s => s.SpellId == request.SpellId && s.Target == request.Target);
        if (rule is null || !rule.HasAction || request.Key is null || !rule.AutoKey && rule.ClickKey != request.Key) throw new InvalidDataException("Spell key changed. Wait for the overlay to update, then click again.");
        if (request.Repeat && !rule.AllowRepeat)
            throw new InvalidDataException("Repeat is disabled for this action. Click once to use it.");
        var matches = clients.Where(c => c.Character.Name.Equals(definition.Character, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("The configured character is not uniquely connected.");
        var client = matches[0];
        if (!definition.MatchesPersona(client.Character.Class))
            throw new InvalidDataException("This bar belongs to a different persona. Wait for the matching bar.");
        if (client.ProcessId != request.ProcessId || client.StartedUtcTicks != request.Started || client.Character.Class != request.Class)
            throw new InvalidDataException("Character or persona changed. Wait for the overlay to update, then click again.");
        if (rule.PersonaClasses is not null && !rule.PersonaClasses.Contains(client.Character.Class, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("This spell is not configured for the current persona.");
        var current = readTarget(client.ProcessId, client.StartedUtcTicks);
        if (current.ProcessId != client.ProcessId || current.ProcessStartedUtcTicks != client.StartedUtcTicks
            || current.CharacterName != client.Character.Name || current.CharacterClass != client.Character.Class
            || current.Zone.Id != request.ZoneId || (current.Target?.SpawnId ?? 0) != request.TargetId || current.Target?.Name != request.TargetName
            || !rule.TimerOnly && (current.Target is not { RawType: 0 or 1 } target ||
                rule.Target != SpellTargetKind.Either && target.RawType != (rule.Target == SpellTargetKind.Player ? 0 : 1)))
            throw new InvalidDataException("Target changed. Wait for the overlay to update, then click again.");
        if (rule.AutoKey || request.AbilitySource is not null)
        {
            var action = lookup is null ? ReadAction(client, rule) : lookup(client, rule);
            switch (CheckSend(rule, action, request))
            {
                case SpellSendCheck.Changed:
                    throw new InvalidDataException(action is null
                        ? "Click cancelled · automatic ability could not be verified. Check sender diagnostics."
                        : action.AutomaticKey is null ? "Click cancelled · no unambiguous shortcut was found for this ability. Check its EQ key binding."
                        : action.AutomaticKey != request.Key ? "Click cancelled · the detected shortcut changed. Wait for the dock to refresh."
                        : "Click cancelled · the detected ability or hotbutton location changed. Wait for the dock to refresh.");
                case SpellSendCheck.Cooling:
                    throw new InvalidDataException("Ability is on cooldown.");
            }
            if (rule.AutoKey && action?.Command is { } command)
                return new(client.ProcessId, "spell-overlay", client.Character.Name, request.Key, 0)
                    { TextStep = command, RepeatInterval = request.Repeat ? rule.RepeatInterval : null };
        }
        var chord = SpellOverlayKey.Parse(request.Key);
        return new(client.ProcessId, "spell-overlay", client.Character.Name, request.Key, chord.Scan, chord.Modifiers)
            { RepeatInterval = request.Repeat ? rule.RepeatInterval : null };
    }

    internal static SpellSendCheck CheckSend(SpellWatch rule, AbilityAction? action, SpellClickRequest request)
    {
        // A manually recorded shortcut can be a social, independent of the detected binding.
        if (rule.AutoKey && (action?.AutomaticKey is null || action.AutomaticKey != request.Key || action.Identity != request.AbilitySource ||
            action.Command is not null && (action.Kind != rule.Target || action.Id != rule.SpellId ||
                action.IsItem && !action.Name.Equals(rule.Name, StringComparison.OrdinalIgnoreCase))))
            return SpellSendCheck.Changed;
        return action?.OnCooldown == true ? SpellSendCheck.Cooling : SpellSendCheck.Allowed;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SpellNames, SpellOverlayCatalog> Catalogs = new();
    internal static AbilityAction? ReadAction(DetectedClient client, SpellWatch rule)
        => ReadAction(client, rule, out _);

    internal static AbilityAction? ReadAction(DetectedClient client, SpellWatch rule, out string? problem)
    {
        var names = SpellNameCatalog.ReadForClient(client);
        var snapshot = AbilityReader.Capture(client, names, rule.Target == SpellTargetKind.AlternateAbility, rule.Target == SpellTargetKind.Item);
        problem = snapshot.Problem;
        return Match(snapshot, names, rule);
    }

    internal static AbilityAction? Match(AbilitySnapshot snapshot, SpellNames names, SpellWatch rule)
    {
        var catalog = Catalogs.GetValue(names, source => new(source));
        lock (catalog) return snapshot.Find(rule, catalog);
    }
}
