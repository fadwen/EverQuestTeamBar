using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TeamBar;

internal static class RepeatSettingsTests
{
    internal static void Run(string output)
    {
        string report = Path.GetFullPath(output), folder = report + ".files";
        if (File.Exists(report) || Directory.Exists(folder)) throw new IOException("Repeat settings tests require a new output path.");
        Directory.CreateDirectory(folder);
        var checks = new List<string>();
        void Check(bool value, string reason)
        {
            if (!value) throw new InvalidOperationException(reason);
            checks.Add(reason);
        }
        void Reject(Action action, string reason)
        {
            try { action(); }
            catch (InvalidDataException) { Check(true, reason); return; }
            Check(false, reason);
        }

        var button = new TeamButton("spam", "Spam 1 & 2",
            [new(new(CharacterId: "ash"), "1") { PauseAfterMilliseconds = 1250 }, new(new(CharacterId: "ash"), "2")]);
        var team = new TeamDefinition(1, [new("ash", "Ash"), new("elm", "Elm")],
            [new("ash-shaman", "ash", "Shaman"), new("elm-shaman", "elm", "Shaman")], [button]);
        ClientBinding[] clients = [new("ash-shaman", 11, 101), new("elm-shaman", 22, 202)];
        DetectedClient[] detected = [new(11, 101, 111, 0, new("Ash", 10, 130)), new(22, 202, 222, 0, new("Elm", 10, 130))];
        Routing.Validate(team, clients);
        Check(Routing.Resolve(team, button.Id, clients).All(t => t.RepeatInterval is null),
            "Existing buttons route without inventing a saved repeat configuration.");
        string oldJson = JsonSerializer.Serialize(team, Program.Json);
        Check(!oldJson.Contains("RepeatInterval", StringComparison.OrdinalIgnoreCase),
            "Saving an unchanged profile omits the optional repeat configuration.");
        Check(ActionSequenceSettings.DefaultRepeatInterval == new RepeatInterval(1000, 2000),
            "Buttons with no saved range use one to two seconds for deliberate long clicks.");

        var interval = new RepeatInterval(1000, 2000);
        var repeating = button with
        {
            RepeatInterval = interval, TargetRequirement = TargetRequirement.Detrimental, StopOnTargetChange = true,
            Rules = [new(new(Class: "Shaman"), "Alt+9"), .. button.Rules],
            Extra = new() { ["futureSetting"] = JsonSerializer.SerializeToElement("preserved") }
        };
        team = team with { Buttons = [repeating] };
        Routing.Validate(team, clients);
        var routed = Routing.Resolve(team, button.Id, clients);
        Check(routed.Length == 3 && routed.Where(t => t.ProcessId == 11).Select(t => t.Key).SequenceEqual(["1", "2"])
            && routed.Single(t => t.ProcessId == 22).Key == "Alt+9",
            "Repeat configuration retains recipient overrides and action order.");
        Check(routed.All(t => t.RepeatInterval == interval && t.StopOnTargetChange && t.TargetRequirement == TargetRequirement.Detrimental)
            && routed[0].PauseAfterMilliseconds == 1250,
            "Every routed action retains the range, target guards and its separate pause.");
        var json = JsonSerializer.Serialize(team, Program.Json);
        var restored = JsonSerializer.Deserialize<TeamDefinition>(json, Program.Json)!;
        Check(restored.Buttons[0].RepeatInterval == interval
            && Routing.Resolve(restored, button.Id, clients).SequenceEqual(routed)
            && restored.Buttons[0].Extra!["futureSetting"].GetString() == "preserved",
            "Team serialization preserves repeat ranges alongside guards and unknown fields.");
        var legacyAndNew = JsonSerializer.SerializeToNode(repeating)!.AsObject();
        legacyAndNew.Remove(nameof(TeamButton.AllowRepeat));
        legacyAndNew["RePeAt"] = JsonNode.Parse("{\"intervalMs\":1,\"variationMs\":0}");
        var imported = legacyAndNew.Deserialize<TeamButton>(Program.Json)!;
        var importedJson = JsonSerializer.SerializeToNode(imported, Program.Json)!.AsObject();
        Check(imported.AllowRepeat && imported.RepeatInterval == interval && !importedJson.Any(p => p.Key.Equals("repeat", StringComparison.OrdinalIgnoreCase)),
            "Legacy buttons keep long press and their saved range without reactivating retired loop fields.");
        foreach (string legacy in new[] { "null", "false", "{}", "{\"intervalMs\":1}" })
        {
            var node = JsonSerializer.SerializeToNode(button)!.AsObject(); node["repeat"] = JsonNode.Parse(legacy);
            Check(node.Deserialize<TeamButton>(Program.Json)!.RepeatInterval is null,
                $"Importing legacy repeat value {legacy} cannot restore its historical repeat speed or state.");
        }
        foreach (var invalid in new[] { new RepeatInterval(0, 2000), new(999, 2000), new(2000, 1000),
            new(1000, 600001), new(int.MinValue, int.MaxValue), new(1000, -1) })
            Reject(() => Routing.Validate(team with { Buttons = [repeating with { RepeatInterval = invalid }] }, clients),
                $"Invalid persisted repeat range {invalid.MinimumMilliseconds}–{invalid.MaximumMilliseconds} is rejected before use.");
        ActionSequenceSettings.ValidateRepeatInterval(null);
        ActionSequenceSettings.ValidateRepeatInterval(new(1000, 1000));
        ActionSequenceSettings.ValidateRepeatInterval(new(600000, 600000));
        Check(true, "An omitted range and inclusive one-second and ten-minute timing boundaries are valid.");

        var priorCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Check(ActionSequenceSettings.ParseRepeatInterval("1", "2") == interval
                && ActionSequenceSettings.ParseRepeatInterval("1.125", "2.375") == new RepeatInterval(1125, 2375),
                "The editor parses seconds and exact millisecond fractions into a repeat range.");
            foreach (var invalid in new[] { ("0.999", "2"), ("3", "2"), ("1", "600.001"), ("NaN", "2"),
                ("1", "Infinity"), ("1e0", "2"), ("1", "1,000"), ("1.0001", "2"), ("", "2") })
                Reject(() => ActionSequenceSettings.ParseRepeatInterval(invalid.Item1, invalid.Item2),
                    $"Invalid repeat text '{invalid.Item1}' to '{invalid.Item2}' cannot silently change the speed.");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Check(ActionSequenceSettings.ParseRepeatInterval("1,125", "2,375") == new RepeatInterval(1125, 2375),
                "Repeat ranges honor the editor's local decimal separator.");
        }
        finally { CultureInfo.CurrentCulture = priorCulture; }

        string profile = Path.Combine(folder, "team.json");
        var singleClick = team with { Buttons = [repeating with { AllowRepeat = false }] };
        var bytes = TeamEditing.SaveChecked(profile, singleClick, clients, null);
        var loaded = TeamEditing.Load(profile);
        Check(!loaded.Buttons[0].AllowRepeat && loaded.Buttons[0].RepeatInterval == interval &&
            Routing.DisplayButton(loaded, button.Id, clients).SingleClick && Routing.Resolve(loaded, button.Id, clients).SequenceEqual(routed),
            "Turning off long press survives a profile reload without losing keyboard repeat timing or routing.");
        Reject(() => TeamEditing.SaveChecked(profile, team with { Buttons = [repeating with { RepeatInterval = new(10, 20) }] }, clients, bytes),
            "A subsecond repeat cannot overwrite a working team file.");
        Check(File.ReadAllBytes(profile).SequenceEqual(bytes), "A rejected repeat edit leaves the previous file intact.");

        var saved = new StandaloneButton(1, "saved-spam", "Spam 1 & 2", team.Characters, team.Personas, repeating.Rules, [], Floating: false)
        {
            RepeatInterval = interval, TargetRequirement = repeating.TargetRequirement, StopOnTargetChange = true,
            Extra = repeating.Extra
        };
        string savedPath = StandaloneButtons.PathFor(profile, saved.Id);
        var legacyButton = JsonSerializer.SerializeToNode(saved)!.AsObject();
        legacyButton.Remove(nameof(StandaloneButton.AllowRepeat));
        var legacySaved = legacyButton.Deserialize<StandaloneButton>(Program.Json)!;
        Check(legacySaved.CanRepeatOnHold && !StandaloneButtons.Display(legacySaved, detected).SingleClick,
            "Existing saved buttons with no long-press option keep their gesture.");
        StandaloneButtons.Save(savedPath, saved, null);
        var savedRead = StandaloneButtons.Load(profile).Single();
        Check(savedRead.Value.RepeatInterval == interval && StandaloneButtons.Resolve(savedRead.Value, detected).SequenceEqual(routed),
            "Standalone and docked saved buttons retain their repeat configuration through save and routing.");
        var draft = new ButtonDraft(repeating);
        Check(draft.Build().RepeatInterval == interval && draft.Build().StopOnTargetChange,
            "Main-editor drafts retain repeat and target cancellation settings.");
        draft.RepeatInterval = new(3000, 4500);
        draft.AllowRepeat = false;
        Check(!draft.Build().AllowRepeat && draft.Build().RepeatInterval == new RepeatInterval(3000, 4500),
            "Disabling long press retains a valid custom delay.");
        draft.AllowRepeat = true;
        draft.RepeatMinimumSeconds = "";
        draft.AllowRepeat = false;
        Check(draft.Build().RepeatInterval == interval, "An unfinished delay reverts to the saved interval when repeat is disabled.");
        Check(new ButtonDraft(button).Build().RepeatInterval is null,
            "Editing an existing button without changing its default range preserves omitted configuration.");

        ButtonGroups.Migrate(profile);
        var migrated = StandaloneButtons.Load(profile).Single(b => b.Value.Id != saved.Id).Value;
        Check(!migrated.CanRepeatOnHold && migrated.CanRepeat && migrated.RepeatInterval == interval && migrated.StopOnTargetChange &&
            migrated.Extra!["futureSetting"].GetString() == "preserved",
            "Migrating a team bar preserves the gesture setting, repeat range and target guards.");

        string overlayPath = Path.Combine(folder, "overlays.json");
        var definition = new SpellOverlayDefinition("fixture", "Fixture", "Ash", [], PersonaClass: "Shaman",
            DockGroups: [new("actions", "Actions", SpellDockSide.Left, [saved.Id])]);
        var library = new SpellOverlayLibrary(3, [definition]);
        var overlayBytes = SpellOverlayStore.Save(overlayPath, library, null);
        var edited = saved with { AllowRepeat = false, RepeatInterval = new(3000, 4500), Extra = null };
        SpellOverlayButtonEditing.Save(profile, overlayPath, library, overlayBytes, definition.Id,
            new(OverlayButtonAction.EditSynced, SpellDockSide.Left, "actions", savedRead, edited));
        var synced = StandaloneButtons.Load(profile).Single(b => b.Value.Id == saved.Id);
        Check(!synced.Value.CanRepeatOnHold && synced.Value.CanRepeat && StandaloneButtons.Display(synced.Value, detected).SingleClick &&
            synced.Value.RepeatInterval == new RepeatInterval(3000, 4500) && synced.Value.Extra!["futureSetting"].GetString() == "preserved",
            "Editing a shared docked button updates long press and its delay and preserves unrelated fields.");
        SpellOverlayButtonEditing.Save(profile, overlayPath, library, overlayBytes, definition.Id,
            new(OverlayButtonAction.EditSynced, SpellDockSide.Left, "actions", synced, synced.Value with { AllowRepeat = true, RepeatInterval = null }));
        Check(StandaloneButtons.Load(profile).Single(b => b.Value.Id == saved.Id).Value is { CanRepeatOnHold: true, RepeatInterval: null },
            "Re-enabling a shared long press with no custom delay restores default timing.");
        Check(File.ReadAllBytes(overlayPath).SequenceEqual(overlayBytes), "Repeat edits do not change dock placement or layout.");
        CollectorFormat.WriteNew(report, new { passed = true, checks, gameInputSent = false, processMemoryRead = false, processMemoryWritten = false });
    }
}
