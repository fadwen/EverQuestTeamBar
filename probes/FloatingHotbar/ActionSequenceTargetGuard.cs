internal enum ActionTargetFailure
{
    None, ReadingDisabled, RecipientUnavailable, ReadFailed, SnapshotFuture, SnapshotStale,
    ProcessChanged, CharacterChanged, BuildChanged, NoTarget, TargetNotLiving, InvalidTarget,
    PetOwnershipUnknown, TargetTypeMismatch, TargetChanged
}

internal static class ActionSequenceTargetGuard
{
    internal static bool Required(RoutedTap action) => action.TargetRequirement != TargetRequirement.Any || action.StopOnTargetChange;

    // A kill can land mid-read, and a busy UI can age a good reading. Ride out
    // a few unusable readings, but never hide a reader that stays broken.
    internal static bool Unreadable(ActionTargetFailure failure) =>
        failure is ActionTargetFailure.ReadFailed or ActionTargetFailure.SnapshotFuture or ActionTargetFailure.SnapshotStale;
    internal static bool CanWait(RoutedTap action, ActionTargetFailure failure, int failedReads) => !action.StopOnTargetChange &&
        (failure is ActionTargetFailure.NoTarget or ActionTargetFailure.TargetNotLiving or ActionTargetFailure.InvalidTarget
            or ActionTargetFailure.PetOwnershipUnknown or ActionTargetFailure.TargetTypeMismatch
            || Unreadable(failure) && failedReads <= 10);

    internal static bool Matches(DetectedClient client, RoutedTap action, TargetCapture current, TargetCapture? original,
        DateTimeOffset now) => Failure(client, action, current, original, now) == ActionTargetFailure.None;

    // Keep the rejection reason beside the predicate so diagnostics cannot drift
    // away from the same checks that authorize the next native keypress.
    internal static ActionTargetFailure Failure(DetectedClient client, RoutedTap action, TargetCapture current,
        TargetCapture? original, DateTimeOffset now)
    {
        var age = now - current.ObservedAtUtc;
        if (age < TimeSpan.FromMilliseconds(-100)) return ActionTargetFailure.SnapshotFuture;
        if (age > TimeSpan.FromSeconds(1)) return ActionTargetFailure.SnapshotStale;
        if (current.ProcessId != client.ProcessId || current.ProcessStartedUtcTicks != client.StartedUtcTicks)
            return ActionTargetFailure.ProcessChanged;
        if (current.CharacterName != client.Character.Name || current.CharacterClass != client.Character.Class)
            return ActionTargetFailure.CharacterChanged;
        if (current.ClientChannel != client.ClientChannel
            || !client.UserAssigned && !current.BuildSha256.Equals(client.BuildSha256, StringComparison.OrdinalIgnoreCase))
            return ActionTargetFailure.BuildChanged;
        if (current.Target is not { } target) return ActionTargetFailure.NoTarget;
        if (target.RawType == 2) return ActionTargetFailure.TargetNotLiving;
        if (target.RawType is not (0 or 1) || target.SpawnId == 0) return ActionTargetFailure.InvalidTarget;
        bool allowed = action.TargetRequirement switch
        {
            TargetRequirement.Any => true,
            TargetRequirement.Beneficial => target.RawType == 0 || target.IsPlayerPet == true,
            TargetRequirement.Detrimental => target.RawType == 1 && target.IsPlayerPet == false,
            _ => false
        };
        if (!allowed) return target.RawType == 1 && target.IsPlayerPet is null
            && action.TargetRequirement is TargetRequirement.Beneficial or TargetRequirement.Detrimental
                ? ActionTargetFailure.PetOwnershipUnknown : ActionTargetFailure.TargetTypeMismatch;
        bool unchanged = !action.StopOnTargetChange || original is null ||
            current.Zone == original.Zone && original.Target is { } before &&
            target.SpawnId == before.SpawnId && target.Name == before.Name && target.RawType == before.RawType;
        return unchanged ? ActionTargetFailure.None : ActionTargetFailure.TargetChanged;
    }

    internal static string Message(ActionTargetFailure failure) => failure switch
    {
        ActionTargetFailure.ReadingDisabled => "target reading is disabled",
        ActionTargetFailure.RecipientUnavailable => "recipient is no longer connected",
        ActionTargetFailure.ReadFailed => "target reading failed",
        ActionTargetFailure.SnapshotFuture => "target reading time is invalid",
        ActionTargetFailure.SnapshotStale => "target reading is stale",
        ActionTargetFailure.ProcessChanged => "game process changed",
        ActionTargetFailure.CharacterChanged => "character or persona changed",
        ActionTargetFailure.BuildChanged => "game build or channel changed",
        ActionTargetFailure.NoTarget => "target was cleared or lost",
        ActionTargetFailure.TargetNotLiving => "target became a corpse",
        ActionTargetFailure.InvalidTarget => "target is unavailable",
        ActionTargetFailure.PetOwnershipUnknown => "pet ownership could not be verified",
        ActionTargetFailure.TargetTypeMismatch => "target is outside the selected types",
        ActionTargetFailure.TargetChanged => "target or zone changed",
        _ => "target check failed"
    };
}
