namespace TeamBar;

internal enum ActionReading { Live, Waiting, Stale, Offline, Disabled }
internal enum ActionSender { Connected, Waiting, Disconnected, Paused, Failed }
internal enum ActionEligibility
{
    Eligible, DisplayOnly, NotConfigured, BindingUnavailable, WrongPersona, TargetRequired,
    NpcRequired, PlayerRequired, MissingAction, Editing, ExecutionFailed, Conflict, Busy,
    Hidden, CharacterMissing, RecipientOffline, AmbiguousCharacter, TargetUnknown, FriendlyRequired, EnemyRequired
}

// An explanation of observations, never an authorization to send input. The
// sender validates the actual recipient, target, binding and cooldown again.
internal sealed record ActionDisplayState(ActionReading Reading = ActionReading.Live,
    ActionSender Sender = ActionSender.Connected, ActionEligibility Eligibility = ActionEligibility.Eligible,
    int? CooldownSeconds = null, string? Detail = null, bool Sample = false)
{
    // Only a live, verified unbound action has a command. Do not format its text as a key chord.
    internal static string? CommandLabel(AbilityAction? source) => source?.Command is { } command
        ? command.Text + (command.PressEnter ? " + Enter" : "") : null;
    private bool UsesAutomaticCommand { get; init; }
    internal bool CooldownReady => Reading == ActionReading.Live && CooldownSeconds == 0;
    internal bool Blocked => Reading != ActionReading.Live || Sender != ActionSender.Connected ||
        Eligibility != ActionEligibility.Eligible || CooldownSeconds > 0;
    internal string Reason => Explain().Reason;
    internal string NextStep => Explain().Next;
    internal string Message
    {
        get
        {
            var (reason, next) = Explain();
            return (Sample ? "Sample · " : "") + (next.Length == 0 ? reason : reason + " " + next);
        }
    }

    private (string Reason, string Next) Explain()
    {
        string Help(string fallback) => string.IsNullOrWhiteSpace(Detail) ? fallback : Detail.Trim();
        switch (Eligibility)
        {
            case ActionEligibility.Hidden: return ("Hidden by settings.", "Enable the dock and column to show it.");
            case ActionEligibility.CharacterMissing: return ("No character assigned.", "Choose a character in Column settings.");
            case ActionEligibility.AmbiguousCharacter: return ("Multiple matches.", "Keep one matching character logged in.");
            case ActionEligibility.Editing: return ("Editing the layout.", "Finish editing and lock the dock to use its actions.");
            case ActionEligibility.MissingAction: return ("Saved action missing.", "Remove this placement and add a saved action.");
            case ActionEligibility.Conflict: return ("Conflicting shortcuts.", Help("Review the key sequence for this persona."));
            case ActionEligibility.NotConfigured: return ("Not configured.", "Choose a recipient and record a key in Action settings.");
            case ActionEligibility.DisplayOnly: return ("Display only.", "Record a shortcut or turn on automatic detection to send a key.");
            case ActionEligibility.ExecutionFailed: return ("Could not execute.", Help("Check the selected character and try again."));
            case ActionEligibility.WrongPersona: return ("No matching persona.", "Switch personas or edit the character and class settings.");
            case ActionEligibility.RecipientOffline: return ("No matching recipient connected.", "Log in a configured character or update the recipients.");
            case ActionEligibility.Busy: return ("Another action is running.", "Wait for it to finish.");
        }
        if (Reading != ActionReading.Live) return Reading switch
        {
            ActionReading.Disabled => ("Reading is off.", "Enable Spell Bar Data under Memory Reading."),
            ActionReading.Offline => ("Character offline or not detected.", "Log in and finish loading the character."),
            ActionReading.Stale => ("Last reading expired.", "Check that the character is still in game and refresh characters."),
            _ => ("Waiting for a reading.", Help("Finish loading into the game and check Connections."))
        };
        switch (Eligibility)
        {
            case ActionEligibility.BindingUnavailable:
                return ("Shortcut unavailable.", (string.IsNullOrWhiteSpace(Detail) ? "" : Detail.Trim().TrimEnd('.') + ". ")
                    + "Check the EQ binding or record a shortcut in Action settings.");
            case ActionEligibility.NpcRequired: return ("NPC required.", "Select a matching NPC in EQ.");
            case ActionEligibility.PlayerRequired: return ("Player required.", "Select a matching player in EQ.");
            case ActionEligibility.TargetRequired: return ("Target required.", "Select a player or NPC in EQ.");
            case ActionEligibility.FriendlyRequired: return ("Friendly target required.", "Select a player or player pet.");
            case ActionEligibility.EnemyRequired: return ("NPC required.", "Select an NPC that is not a player pet.");
            case ActionEligibility.TargetUnknown: return ("Target unverified.", "Check the target in EQ. Team Bar checks it again on use.");
        }
        if (CooldownSeconds is > 0)
            return ("On cooldown · " + AbilityAction.FormatCountdown(CooldownSeconds), "Wait for the timer to finish.");
        if (Sender != ActionSender.Connected) return Sender switch
        {
            ActionSender.Paused => ("Sending paused.", "Resume sending in Team Bar."),
            ActionSender.Waiting => ("Waiting for input.", Help("Restore the EQ window and check Connections.")),
            ActionSender.Failed => ("Sender unavailable.", Help("Open Connections to check the sender.")),
            _ => ("Sender not connected.", Help("Open Connections to check the sender."))
        };
        if (UsesAutomaticCommand)
            return (CooldownReady ? "Cooldown ready." : "Cooldown unknown.", "Team Bar types an EQ command and presses Enter when chat is clear.");
        return CooldownReady
            ? ("Cooldown ready.", "EQ still checks the target, range and resources.")
            : ("Cooldown unknown.", "Check the timer in EQ.");
    }

    internal static ActionDisplayState Spell(SpellWatch rule, AbilityAction? action, ActionDisplayState? context = null)
    {
        var state = context ?? new();
        state = state with { CooldownSeconds = state.Reading == ActionReading.Live ? action?.Seconds ?? state.CooldownSeconds : null };
        if (state.Eligibility != ActionEligibility.Eligible) return state;
        if (!rule.HasAction) return state with { Eligibility = ActionEligibility.DisplayOnly };
        if (!rule.AutoKey || state.Reading != ActionReading.Live) return state;
        if (action?.AutomaticKey == null)
            return state with { Eligibility = ActionEligibility.BindingUnavailable, Detail = action?.Binding ??
                (rule.Target switch
                {
                    SpellTargetKind.AlternateAbility => "Check the AA on your active hotbar",
                    SpellTargetKind.Item => "Check the item and its active hotbar button",
                    _ => "Check the memorized spell and gem"
                }) };
        return action.Key is null ? state with { UsesAutomaticCommand = true } : state;
    }

    internal static ActionDisplayState Button(SpellDockButton entry, StandaloneButton? saved, DetectedClient[] clients,
        ActionDisplayState? context = null)
    {
        var state = context ?? new();
        if (saved == null) return state with { Eligibility = ActionEligibility.MissingAction };
        if (entry.HasConflict) return state with { Eligibility = ActionEligibility.Conflict, Detail = entry.Hint };
        if (saved.GroupAction == null && saved.Rules.Length == 0) return state with { Eligibility = ActionEligibility.NotConfigured };
        if (state.Eligibility != ActionEligibility.Eligible || entry.Available || state.Sender != ActionSender.Connected) return state;
        if (!entry.Visible) return state with { Eligibility = ActionEligibility.WrongPersona };
        bool present = saved.Rules.Any(r =>
        {
            var id = r.Target.CharacterId ?? saved.Personas.FirstOrDefault(p => p.Id == r.Target.PersonaId)?.CharacterId;
            var name = saved.Characters.FirstOrDefault(c => c.Id == id)?.Name;
            return clients.Any(c => name == null || c.Character.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        });
        return state with { Eligibility = present ? ActionEligibility.WrongPersona : ActionEligibility.RecipientOffline };
    }
}
