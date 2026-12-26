using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace TeamBar;

internal abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Notify([CallerMemberName] string? property = null) => PropertyChanged?.Invoke(this, new(property));
}
internal sealed class ButtonDraft(TeamButton value) : Observable
{
    public string Id { get; } = value.Id;
    private string label = value.Label;
    public string Label { get => label; set { label = value; Notify(); Notify(nameof(ManagementName)); } }
    public string ManagementName => OverlayButtonIcons.ManagementName(Label, Icon, Rules.FirstOrDefault()?.Key);
    public string? Icon => Document?.Icon;
    private OverlayButtonView unsavedView;
    public OverlayButtonView View
    {
        get => Document?.View ?? unsavedView;
        set { unsavedView = value; if (Document is not null) Document = Document with { View = value }; Notify(); }
    }
    internal void SetIcon(string? icon)
    {
        if (Document is null) throw new InvalidOperationException("Choose a saved button to edit its icon.");
        Document = Document with { Icon = icon };
        Notify(nameof(Icon)); Notify(nameof(ManagementName));
    }
    internal void RefreshIconPreview() => Notify(nameof(Icon));
    private ButtonRule[] rules = value.Rules;
    public TargetRequirement TargetRequirement { get; set; } = value.TargetRequirement;
    public bool StopOnTargetChange { get; set; } = value.StopOnTargetChange;
    public bool RestoreHotbarPages { get; set; } = value.RestoreHotbarPages;
    private bool allowRepeat = value.AllowRepeat;
    public bool AllowRepeat
    {
        get => allowRepeat;
        set
        {
            if (allowRepeat == value) return;
            // A hidden, unfinished delay must not prevent saving the button.
            if (!value && RepeatInterval is { MinimumMilliseconds: < 0 }) RestoreSavedInterval();
            allowRepeat = value;
            Notify(); Notify(nameof(Description));
        }
    }
    // Reverting unfinished text must not change whether the default interval
    // was explicitly present when editing began.
    private void RestoreSavedInterval() => SetIntervalFields(Document is null ? value.RepeatInterval : Document.RepeatInterval);
    private void SetIntervalFields(RepeatInterval? interval)
    {
        var range = interval ?? ActionSequenceSettings.DefaultRepeatInterval;
        RepeatMinimumSeconds = ActionSequenceSettings.FormatPauseSeconds(range.MinimumMilliseconds);
        RepeatMaximumSeconds = ActionSequenceSettings.FormatPauseSeconds(range.MaximumMilliseconds);
    }
    private bool repeatIntervalWasSaved = value.RepeatInterval is not null;
    public string RepeatMinimumSeconds { get; set; } = ActionSequenceSettings.FormatPauseSeconds(value.RepeatInterval?.MinimumMilliseconds ?? 1000);
    public string RepeatMaximumSeconds { get; set; } = ActionSequenceSettings.FormatPauseSeconds(value.RepeatInterval?.MaximumMilliseconds ?? 2000);
    public RepeatInterval? RepeatInterval
    {
        get
        {
            try
            {
                var interval = ActionSequenceSettings.ParseRepeatInterval(RepeatMinimumSeconds, RepeatMaximumSeconds);
                return !repeatIntervalWasSaved && interval == ActionSequenceSettings.DefaultRepeatInterval ? null : interval;
            }
            catch (InvalidDataException) { return new(-1, -1); } // Preserve unfinished text; routing validation refuses the draft.
        }
        set
        {
            repeatIntervalWasSaved = value is not null;
            SetIntervalFields(value);
        }
    }
    internal StandaloneButton? Document { get; set; }
    internal byte[]? SavedBytes { get; set; }
    internal bool Dirty { get; set; }
    internal bool PersonaSpecific { get; set; }
    internal string? FollowCharacterId { get; set; }
    internal bool Floating { get; set; } = true;
    internal TargetSelector[] ShowFor { get; set; } = [];
    private string conflictMessage = "";
    public string ConflictMessage => conflictMessage;
    public bool HasConflict => conflictMessage.Length > 0;
    internal void SetConflicts(string message)
    {
        if (conflictMessage == message) return;
        conflictMessage = message; Notify(nameof(ConflictMessage)); Notify(nameof(HasConflict));
    }

    public ButtonRule[] Rules { get => rules; set { rules = value; Notify(nameof(Description)); Notify(nameof(ManagementName)); } }
    private string ClickHint => AllowRepeat && Document?.CanRepeat != false ? " · click or hold to repeat" : " · single click";
    public string Description =>
        Document?.Preset is { } preset ? preset.Title + ClickHint
            : Rules.Length == 0 ? "Add a recipient to get started" : Document is null ? $"{Rules.Length} mapping{(Rules.Length == 1 ? "" : "s")}" + ClickHint
            : (Floating ? "Floating" : "Groups only") + (!PersonaSpecific ? " · always visible" : ShowFor.Length == 0 ? " · choose visibility" : $" · {ShowFor.Length} visibility condition{(ShowFor.Length == 1 ? "" : "s")}");
    internal void VisibilityChanged() => Notify(nameof(Description));
    public TeamButton Build() => new(Id, Label, Rules)
    {
        Extra = value.Extra, TargetRequirement = TargetRequirement, StopOnTargetChange = StopOnTargetChange,
        RestoreHotbarPages = RestoreHotbarPages, AllowRepeat = AllowRepeat, RepeatInterval = RepeatInterval
    };
}
internal sealed class ClientOption(DetectedClient client, bool included) : Observable
{
    public DetectedClient Client { get; private set; } = client;
    internal void Observe(DetectedClient value) { Client = value; Notify(nameof(Client)); Notify(nameof(Details)); Notify(nameof(CanConnect)); Notify(nameof(Included)); }
    public string Name => Client.Character.Name;
    public bool CanConnect => Client.SupportsNativeInput;
    public string Details => !CanConnect ? $"{Client.Character.Class} · Hotkeys require EverQuest Live"
        : Client.UserAssigned ? $"{Client.Character.Class} · Assigned by you" : $"{Client.Character.Class} · Level {Client.Character.Level}";
    public string Initial => Name[..1];
    private bool selected = included;
    public bool Included { get => CanConnect && selected; set { if (selected == value) return; selected = value; Notify(); } }
}
internal sealed record RecipientChoice(string Id, string Label, string Detail, TargetSelector Target);
internal sealed class RuleRow(RecipientChoice choice, string key, int pauseAfterMilliseconds = 0) : Observable
{
    private RecipientChoice target = choice;
    public RecipientChoice Target { get => target; set { if (value is null || value == target) return; target = value; Notify(); } }
    private string chord = key;
    public string Chord { get => chord; set { if (value == chord) return; chord = value; Notify(); } }
    private string pauseSeconds = ActionSequenceSettings.FormatPauseSeconds(pauseAfterMilliseconds);
    public string PauseSeconds { get => pauseSeconds; set { if (value == pauseSeconds) return; pauseSeconds = value; Notify(); Notify(nameof(PauseLabel)); } }
    public string PauseLabel => PauseAfterMilliseconds switch { 0 => "", < 0 => " · Check pause", _ => " · " + PauseSeconds + " s" };
    internal int PauseAfterMilliseconds
    {
        get
        {
            try { return ActionSequenceSettings.ParsePauseSeconds(PauseSeconds); }
            catch (InvalidDataException) { return -1; } // Keep an invalid edit visible; validation prevents saving it.
        }
    }
    private string conflictMessage = "";
    public string ConflictMessage => conflictMessage;
    public bool HasConflict => conflictMessage.Length > 0;
    internal void SetConflicts(string message)
    {
        if (conflictMessage == message) return;
        conflictMessage = message; Notify(nameof(ConflictMessage)); Notify(nameof(HasConflict));
    }
}
