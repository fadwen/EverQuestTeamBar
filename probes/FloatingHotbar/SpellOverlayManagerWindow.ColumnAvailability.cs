using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // A null roster means discovery hasn't completed. A null class means the name is ambiguous.
    private Dictionary<string, string?>? previewRoster;
    private event Action? PreviewRosterChanged;

    private string? ColumnAvailabilityLabel(SpellOverlayDefinition bar)
    {
        if (!bar.Enabled) return "Disabled";
        if (string.IsNullOrWhiteSpace(bar.Character)) return "Choose a character";
        if (previewRoster is null) return null;
        if (!previewRoster.TryGetValue(bar.Character, out var persona)) return "Offline or not detected";
        if (persona is null) return "Hidden · multiple matches";
        return bar.MatchesPersona(persona) ? null : $"Hidden · {persona} active";
    }

    private string? PreviewPersona(SpellOverlayDefinition bar) => PreviewPersona(bar, previewRoster);
    private static string? PreviewPersona(SpellOverlayDefinition bar, Dictionary<string, string?>? roster) =>
        roster?.GetValueOrDefault(bar.Character) is { } persona && bar.MatchesPersona(persona) ? persona :
            bar.VisibleClasses is [] ? null : bar.PersonaClass;

    private C.TextBlock ColumnAvailabilityNote(SpellOverlayDefinition bar)
    {
        var note = new C.TextBlock { Margin = new(0, 0, 0, 5) };
        note.SetResourceReference(W.FrameworkElement.StyleProperty, "Hint");
        void Update()
        {
            var label = ColumnAvailabilityLabel(bar);
            note.Text = label == null ? "" : SampleMode == DockSample.Normal ? label : "In game · " + label;
            note.ToolTip = label == null ? null : !bar.Enabled ? "Enable this column in Column settings." :
                string.IsNullOrWhiteSpace(bar.Character) ? "Select a character in Column settings." :
                previewRoster != null && previewRoster.TryGetValue(bar.Character, out var active) ?
                    active == null ? "Keep one matching character logged in." : "Switch persona or edit the column’s visible classes." :
                    "Finish loading into EQ, then refresh characters.";
            note.Visibility = label is null ? W.Visibility.Collapsed : W.Visibility.Visible;
        }
        // Only keep listeners while the preview or picker is mounted.
        note.Loaded += (_, _) => { PreviewRosterChanged += Update; Update(); };
        note.Unloaded += (_, _) => PreviewRosterChanged -= Update;
        Update();
        return note;
    }

    private bool RefreshColumnAvailability(IReadOnlyDictionary<string,
        (DetectedClient? Client, TargetCapture? Capture, SpellNames? Names, string? Error)>? readings = null)
    {
        // Use the same identities as the live overlay. A fresh capture can reflect a persona change
        // before the next discovery pass. Never keep the captures or their spell catalogs here.
        var next = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var client in detected)
        {
            var name = client.Character.Name;
            var persona = client.Character.Class;
            if (readings is not null && readings.TryGetValue(name, out var row) && row.Capture is { } capture
                && row.Client is { } source && source.ProcessId == client.ProcessId && source.StartedUtcTicks == client.StartedUtcTicks)
            {
                if (!capture.CharacterName.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
                persona = capture.CharacterClass;
            }
            if (!next.TryAdd(name, persona)) next[name] = null;
        }
        var previous = previewRoster;
        if (previous is not null && previous.Count == next.Count
            && next.All(pair => previous.TryGetValue(pair.Key, out var value) && pair.Value == value)) return false;
        previewRoster = next;
        PreviewRosterChanged?.Invoke();
        // Notes refresh in place. Only rebuild tiles when a visible badge or mana strip changes.
        return definitions.Any(bar => columnTiles.ContainsKey(bar.Id) && PreviewPersona(bar) != PreviewPersona(bar, previous));
    }
}
