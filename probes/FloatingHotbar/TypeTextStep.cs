namespace TeamBar;

// A single rule in the saved sequence. The body is literal, including leading
// and trailing spaces. No escaping, chat prefix or implicit Enter is added.
internal sealed record TypeTextStep(string Text, bool PressEnter)
{
    internal const int MaxLength = 200;
    private const string TypePrefix = "Type text: ";
    private const string SubmitPrefix = "Type text + Enter: ";

    internal string Key
    {
        get
        {
            Validate();
            return (PressEnter ? SubmitPrefix : TypePrefix) + Text;
        }
    }

    internal string Summary => "Type “" + (Text.Length > 24 ? Text[..23] + "…" : Text) + "”" + (PressEnter ? " + Enter" : "");
    internal string Description => $"Type {Text.Length} {(Text.Length == 1 ? "character" : "characters")}" + (PressEnter ? " + Enter" : "");

    internal static TypeTextStep? Parse(string? key)
    {
        if (key is null) return null;
        bool enter = key.StartsWith(SubmitPrefix, StringComparison.Ordinal);
        if (!enter && !key.StartsWith(TypePrefix, StringComparison.Ordinal)) return null;
        var step = new TypeTextStep(key[(enter ? SubmitPrefix.Length : TypePrefix.Length)..], enter);
        step.Validate();
        return step;
    }

    private void Validate()
    {
        if (Text is not { Length: > 0 and <= MaxLength })
            throw new InvalidDataException($"Enter 1 to {MaxLength} characters.");
        if (Text.Any(c => c is < ' ' or > '~'))
            throw new InvalidDataException("Use one line of US keyboard letters, numbers, spaces and punctuation. Use the Enter checkbox to submit.");
    }

    // Team Bar sends physical key positions. The shift table matches the
    // number row and punctuation on a US keyboard, including a literal '+'.
    private const string Plain = "1234567890-=[]\\;',./`";
    private const string Shifted = "!@#$%^&*()_+{}|:\"<>?~";
    private static (string Key, int Mask) Stroke(char c)
    {
        if (c == ' ') return ("Space", 0);
        if (char.IsAsciiLetter(c)) return (char.ToUpperInvariant(c).ToString(), char.IsAsciiLetterUpper(c) ? 1 : 0);
        int i = Shifted.IndexOf(c);
        return i < 0 ? (c.ToString(), 0) : (Plain[i].ToString(), 1);
    }

    internal IEnumerable<RoutedTap> Expand(RoutedTap template)
    {
        Validate();
        int count = Text.Length + (PressEnter ? 1 : 0);
        for (int i = 0; i < count; i++)
        {
            var (key, modifiers) = i < Text.Length ? Stroke(Text[i]) : ("Enter", 0);
            yield return template with
            {
                TextStep = null, TextIndex = i + 1, Scan = InputKeys.Scan(key), Modifiers = modifiers,
                Key = SpellOverlayKey.Format(key, modifiers),
                PauseAfterMilliseconds = i + 1 == count ? template.PauseAfterMilliseconds : 0
            };
        }
    }
}
