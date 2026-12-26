using System.Globalization;

// Pauses belong to a recipient's action and start only after keys are released.
// Repeat starts only from an enabled long press or a repeat shortcut. Loading a
// profile or performing an ordinary click never starts a repeating session.
internal static class ActionSequenceSettings
{
    internal const int MaxPauseAfterMilliseconds = 600_000;
    internal const int MinRepeatMilliseconds = 1000;
    internal const int MaxRepeatMilliseconds = 600_000;
    internal static readonly RepeatInterval DefaultRepeatInterval = new(1000, 2000);

    internal static int ParsePauseSeconds(string text)
    {
        // Deliberately exclude thousands separators and exponents: an accidental
        // separator must not silently turn a short pause into a long one.
        if (!decimal.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite
                | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out decimal seconds)
            || seconds < 0 || seconds > MaxPauseAfterMilliseconds / 1000m
            || seconds * 1000m != decimal.Truncate(seconds * 1000m))
            throw new InvalidDataException("Enter a pause from 0 to 600 seconds, with up to three decimal places.");
        return decimal.ToInt32(seconds * 1000m);
    }

    internal static string FormatPauseSeconds(int milliseconds) => (milliseconds / 1000m).ToString("0.###", CultureInfo.CurrentCulture);

    internal static RepeatInterval ParseRepeatInterval(string minimumSeconds, string maximumSeconds)
    {
        RepeatInterval interval;
        try { interval = new(ParsePauseSeconds(minimumSeconds), ParsePauseSeconds(maximumSeconds)); }
        catch (InvalidDataException) { throw new InvalidDataException(RepeatIntervalMessage); }
        ValidateRepeatInterval(interval);
        return interval;
    }

    private const string RepeatIntervalMessage = "Enter a repeat range from 1 to 600 seconds, with the minimum no greater than the maximum and up to three decimal places.";
    internal static void ValidateRepeatInterval(RepeatInterval? interval)
    {
        if (interval is not null && (interval.MinimumMilliseconds < MinRepeatMilliseconds
            || interval.MaximumMilliseconds > MaxRepeatMilliseconds || interval.MinimumMilliseconds > interval.MaximumMilliseconds))
            throw new InvalidDataException(RepeatIntervalMessage);
    }
}
