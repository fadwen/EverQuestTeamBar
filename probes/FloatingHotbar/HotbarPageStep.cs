namespace TeamBar;

// Profiles store a destination, never an inferred EQ binding.
internal sealed record HotbarPageStep(int Bar, int Page)
{
    internal string Key => $"Hotbar {Bar} page {Page}";
    internal static bool Valid(int bar, int page) => bar is >= 1 and <= 11 && page is >= 1 and <= 10;

    internal static HotbarPageStep? Parse(string key)
    {
        if (key is null || !key.StartsWith("Hotbar ", StringComparison.Ordinal) || key.Contains(" button ", StringComparison.Ordinal)) return null;
        if (key.Split(' ') is ["Hotbar", var first, "page", var second] &&
            int.TryParse(first, out int bar) && int.TryParse(second, out int page) && Valid(bar, page))
        {
            var step = new HotbarPageStep(bar, page);
            if (step.Key == key) return step;
        }
        throw new InvalidDataException("Select hotbar 1–11 and page 1–10.");
    }
}

internal sealed record HotbarButtonStep(int Bar, int Button)
{
    internal string Key => $"Hotbar {Bar} button {Button}";
    internal static HotbarButtonStep? Parse(string key)
    {
        if (key is null || !key.StartsWith("Hotbar ", StringComparison.Ordinal) || !key.Contains(" button ", StringComparison.Ordinal)) return null;
        if (key.Split(' ') is ["Hotbar", var first, "button", var second] &&
            int.TryParse(first, out int bar) && int.TryParse(second, out int button) &&
            bar is >= 1 and <= 11 && button is >= 1 and <= 12)
        {
            var step = new HotbarButtonStep(bar, button);
            if (step.Key == key) return step;
        }
        throw new InvalidDataException("Select hotbar 1–11 and button 1–12.");
    }
}

// A page key is only a request. Confirm the live selection after release, and
// check it again before subsequent keys, including after an explicit pause.
internal static class HotbarSequence
{
    internal sealed record PageAttempt(int FromPage, string Key, bool Retry, long Deadline = 0);
    internal sealed record Decision(RoutedTap? Tap = null, bool? PageConfirmed = null, string? Problem = null,
        PageAttempt? Attempt = null, RoutedTap[]? PreparedRoute = null, string? RestoreWait = null);

    // Capture once per recipient and cycle, before the first key. A shared shortcut
    // may move several bars, so waiting until each switch would lose their origins.
    private static RoutedTap[]? AddReturns(RoutedTap[] steps, HotbarPages pages, (string Name, int Code)[] keys,
        out string? problem)
    {
        problem = null;
        var returns = new List<RoutedTap>();
        foreach (var bar in steps.Where(t => t.PageStep != null).GroupBy(t => t.PageStep!.Bar).Reverse())
        {
            if (pages.Selected(bar.Key) is not int original)
            {
                problem = $"Cannot verify hotbar {bar.Key}.";
                return null;
            }
            if (bar.All(t => t.PageStep!.Page == original)) continue;
            string? key = GroupHotbutton.DirectPageKey(keys, bar.Key, original);
            if (key == null)
            {
                problem = GroupHotbutton.MissingPageKey(bar.Key, original);
                return null;
            }
            var page = new HotbarPageStep(bar.Key, original);
            var owner = steps[0];
            returns.Add(new(owner.ProcessId, owner.PersonaId, owner.Label, page.Key, 0)
                { PageStep = page, ReturnPageKey = key });
        }
        return returns.Count == 0 ? null : [.. steps, .. returns];
    }

    internal static Decision Evaluate(RoutedTap[] steps, int index, PageAttempt? sent, long now,
        GroupHotbutton.SavedBindings files)
    {
        var action = steps[index];
        if (action.ReturnPageKey != null && (files.Problem != null || files.Pages?.Selected(action.PageStep!.Bar) == null))
            return new(RestoreWait: "page reading unavailable");
        if (files.Problem is { } problem) return new(Problem: problem);
        if (files.Pages is not { } pages) return new(Problem: "Cannot verify EQ hotbar pages. Check Spell Bar Data and your Live build.");
        (string Name, int Code)[]? keys = null;
        RoutedTap[]? prepared = null;
        if (index == 0 && sent == null && action.RestoreHotbarPages && steps[^1].ReturnPageKey == null)
        {
            prepared = AddReturns(steps, pages, keys = files.Keys, out var error);
            if (error != null) return new(Problem: error);
            steps = prepared ?? steps;
        }
        if (sent != null && action.PageStep is { } pending)
        {
            int? current = pages.Selected(pending.Bar);
            // Check a late success first. A different page can be a manual switch.
            if (current == pending.Page) return new(PageConfirmed: true);
            if (current == null) return new(Problem: $"Cannot verify hotbar {pending.Bar}.");
            if (current != sent.FromPage) return new(Problem: $"Hotbar {pending.Bar} changed to page {current}. Remaining steps skipped.");
            if (now < sent.Deadline) return new(PageConfirmed: false);
            if (sent.Retry) return new(Problem: $"{pending.Key} was not confirmed after retrying.");
            // Only the original page can retry. Re-check the complete remaining
            // route, including any explicit return, before issuing its key.
        }

        // Check the last confirmed page of each bar touched by this sequence.
        var expected = new Dictionary<int, int>();
        for (int i = 0; i < index; i++)
            if (steps[i].PageStep is { } previous) expected[previous.Bar] = previous.Page;
        foreach (var (bar, page) in expected)
        {
            var current = pages.Selected(bar);
            if (current == page) continue;
            // A shared key can satisfy several consecutive page steps at once.
            // Only accept the next explicit destination for this bar, and
            // never look ahead past a button press, recorded key or target.
            var next = steps.Skip(index).TakeWhile(s => s.PageStep != null)
                .Select(s => s.PageStep!).FirstOrDefault(move => move.Bar == bar);
            if (next == null || current != next.Page)
                return new(Problem: $"Hotbar {bar} is no longer on page {page}. Remaining steps skipped.");
        }
        expected.Clear(); // Simulate future switches from the actual live pages.

        // Check the rest of this route up front, including a requested return.
        // Missing page keys do not matter when no change would be needed.
        // Parse this snapshot at most once, even for long sequences.
        string? chord = null;
        PageAttempt? attempt = null;
        for (int i = index; i < steps.Length; i++)
        {
            if (steps[i].PageStep is { } move)
            {
                int? from = expected.TryGetValue(move.Bar, out int prior) ? prior : pages.Selected(move.Bar);
                if (from is null) return new(Problem: $"Cannot verify hotbar {move.Bar}.");
                if (from == move.Page) continue;
                var key = GroupHotbutton.DirectPageKey(keys ??= files.Keys, move.Bar, move.Page);
                if (key == null) return new(Problem: GroupHotbutton.MissingPageKey(move.Bar, move.Page));
                if (steps[i].ReturnPageKey is { } captured && key != captured)
                    return new(Problem: $"The EQ shortcut for {move.Key} changed. Automatic return skipped.");
                expected[move.Bar] = move.Page;
                if (i == index)
                {
                    if (sent != null && sent.Key != key)
                        return new(Problem: $"The EQ shortcut for {move.Key} changed. Remaining steps skipped.");
                    chord = key;
                    attempt = new(from.Value, key, Retry: sent != null);
                }
            }
            else if (steps[i].ButtonStep is { } slot)
            {
                if (pages.Selected(slot.Bar) is null) return new(Problem: $"Cannot verify hotbar {slot.Bar}.");
                var key = GroupHotbutton.DirectButtonKey(keys ??= files.Keys, slot.Bar, slot.Button);
                if (key == null) return new(Problem: GroupHotbutton.MissingButtonKey(slot.Bar, slot.Button));
                if (i == index) chord = key;
            }
        }
        if (chord == null) return new(PageConfirmed: action.PageStep == null ? null : true, PreparedRoute: prepared);
        var parsed = SpellOverlayKey.Parse(chord);
        return new(action with { Key = chord, Scan = parsed.Scan, Modifiers = parsed.Modifiers, PageStep = null, ButtonStep = null },
            Attempt: attempt, PreparedRoute: prepared);
    }
}
