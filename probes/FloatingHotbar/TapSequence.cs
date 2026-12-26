// One finite sequence per explicit click. Each batch has at most one tap per
// character. A caller must wait for successful release acknowledgments before
// taking the next batch, and discard the queue on cancellation or failure.
internal static class TapSequence
{
    internal static RoutedTap[][] Recipients(RoutedTap[] taps)
    {
        var recipients = taps.GroupBy(t => t.ProcessId).Select(g => g.ToArray()).ToArray();
        if (recipients.Length is < 1 or > 6 || recipients.Any(r => r.Length > 24))
            throw new InvalidOperationException("Choose one to six characters and up to 24 steps per character.");
        // Expand only after validating the number of configured steps. The
        // complete route is ready before any client receives the first key.
        for (int i = 0; i < recipients.Length; i++)
            if (recipients[i].Any(t => t.TextStep != null))
                recipients[i] = recipients[i].SelectMany(t => t.TextStep?.Expand(t) ?? [t]).ToArray();
        return recipients;
    }
    internal static Queue<RoutedTap[]> Create(RoutedTap[] taps)
    {
        var recipients = Recipients(taps);
        return new(Enumerable.Range(0, recipients.Max(r => r.Length))
            .Select(step => recipients.Where(r => r.Length > step).Select(r => r[step]).ToArray()));
    }
}
