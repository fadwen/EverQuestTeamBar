using W = System.Windows;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private void TestColumnAvailability(Action<bool, string> check, SpellOverlayDefinition[] bars)
    {
        var originalClients = detected;
        var originalRoster = previewRoster;
        var previousSelection = selected;
        bool wasDirty = dirty;
        var bar = bars.Single(b => b.Character == "Fellwort") with { PersonaClass = "Shaman", VisibleClasses = null };
        try
        {
            detected = [];
            RefreshColumnAvailability();
            check(ColumnAvailabilityNote(bar) is { Visibility: W.Visibility.Visible, Text: "Offline or not detected" }
                && ColumnAvailabilityLabel(bar with { Enabled = false }) == "Disabled" && columnTiles.ContainsKey(bar.Id),
                "Offline and disabled columns retain editable previews with separate availability notes.");

            var client = SpellDockTests.Clients().Single(c => c.Character.Name == bar.Character);
            detected = [client];
            RefreshColumnAvailability();
            check(ColumnAvailabilityLabel(bar) is null && ColumnAvailabilityNote(bar).Visibility == W.Visibility.Collapsed
                && !RefreshColumnAvailability(), "A matching character clears the notice. An unchanged roster leaves the preview intact.");

            var capture = SpellOverlayTests.Fixture().Capture with { CharacterName = bar.Character, CharacterClass = "Berserker",
                ProcessId = client.ProcessId, ProcessStartedUtcTicks = client.StartedUtcTicks };
            var readings = new Dictionary<string, (DetectedClient? Client, TargetCapture? Capture, SpellNames? Names, string? Error)>
                { [bar.Character] = (client, capture, null, null) };
            RefreshColumnAvailability(readings);
            var multi = bar with { VisibleClasses = ["Shaman", "Berserker"] };
            check(ColumnAvailabilityLabel(bar) == "Hidden · Berserker active" && PreviewPersona(bar) == "Shaman"
                && ColumnAvailabilityLabel(multi) is null && PreviewPersona(multi) == "Berserker"
                && PreviewPersona(bar with { VisibleClasses = [] }) == "Berserker" && !RefreshColumnAvailability(readings),
                "A fresh persona switch marks hidden columns and updates eligible class badges before rediscovery.");
            readings[bar.Character] = (client, capture with { CharacterName = "Runa" }, null, null);
            RefreshColumnAvailability(readings);
            check(ColumnAvailabilityLabel(multi) == "Offline or not detected",
                "A different character in the same process cannot supply a column persona.");

            detected = [client, client with { ProcessId = client.ProcessId + 1 }];
            RefreshColumnAvailability();
            check(ColumnAvailabilityLabel(bar) == "Hidden · multiple matches" && selected == previousSelection && dirty == wasDirty,
                "Ambiguous characters remain editable without guessing an owner or changing settings.");
        }
        finally
        {
            detected = originalClients;
            previewRoster = originalRoster;
            PreviewRosterChanged?.Invoke();
        }
    }
}
