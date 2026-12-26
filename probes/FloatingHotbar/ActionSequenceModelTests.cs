using System.Globalization;
using System.Text.Json;
using TeamBar;

internal static class ActionSequenceModelTests
{
    internal static void Run(string output)
    {
        string report = Path.GetFullPath(output), folder = report + ".files";
        if (File.Exists(report) || Directory.Exists(folder)) throw new IOException("Sequence model tests require a new output path.");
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

        const string legacyJson = """
            {"version":1,"characters":[{"id":"ash","name":"Ash"}],
             "personas":[{"id":"ash-shaman","characterId":"ash","class":"Shaman"}],
             "buttons":[{"id":"legacy","label":"Legacy","rules":[{"target":{"characterId":"ash"},"key":"Alt+1"}]}]}
            """;
        var legacy = JsonSerializer.Deserialize<TeamDefinition>(legacyJson, Program.Json)!;
        ClientBinding[] oneClient = [new("ash-shaman", 11, 101)];
        Routing.Validate(legacy, oneClient);
        TypeTextStepTests.Run(legacy, oneClient, Check, Reject);
        var legacyTap = Routing.Resolve(legacy, "legacy", oneClient).Single();
        Check(legacyTap is { PauseAfterMilliseconds: 0, TargetRequirement: TargetRequirement.Any, StopOnTargetChange: false },
            "Existing profiles retain immediate, unconditional actions without enabling target cancellation.");
        string legacyRoundTrip = JsonSerializer.Serialize(legacy, Program.Json);
        Check(!legacyRoundTrip.Contains("PauseAfterMilliseconds", StringComparison.OrdinalIgnoreCase)
            && !legacyRoundTrip.Contains("TargetRequirement", StringComparison.OrdinalIgnoreCase)
            && !legacyRoundTrip.Contains("StopOnTargetChange", StringComparison.OrdinalIgnoreCase)
            && !legacyRoundTrip.Contains("RestoreHotbarPages", StringComparison.OrdinalIgnoreCase),
            "Saving an unchanged legacy profile does not add active sequence settings.");

        var button = new TeamButton("dots", "DoTs", [
            new(new(Class: "Shaman"), "Alt+9") { PauseAfterMilliseconds = 1250 },
            new(new(CharacterId: "ash"), "Alt+1") { PauseAfterMilliseconds = 5000 },
            new(new(CharacterId: "ash"), "Alt+2") { PauseAfterMilliseconds = 4000 },
            new(new(CharacterId: "ash"), "Alt+2")])
        {
            TargetRequirement = TargetRequirement.Detrimental, StopOnTargetChange = true,
            Extra = new() { ["futureSetting"] = JsonSerializer.SerializeToElement("preserved") }
        };
        var team = new TeamDefinition(1, [new("ash", "Ash"), new("elm", "Elm")],
            [new("ash-shaman", "ash", "Shaman"), new("ash-cleric", "ash", "Cleric"), new("elm-shaman", "elm", "Shaman")], [button]);
        ClientBinding[] clients = [.. oneClient, new("elm-shaman", 22, 202)];
        Routing.Validate(team, clients);
        var routed = Routing.Resolve(team, "dots", clients);
        Check(routed.Where(t => t.ProcessId == 11).Select(t => (t.Key, t.PauseAfterMilliseconds))
                .SequenceEqual(new[] { ("Alt+1", 5000), ("Alt+2", 4000), ("Alt+2", 0) })
            && routed.Single(t => t.ProcessId == 22) is { Key: "Alt+9", PauseAfterMilliseconds: 1250 },
            "Specific recipient sequences replace class defaults while retaining repeated keys and each recipient's pauses.");
        Check(routed.All(t => t.TargetRequirement == TargetRequirement.Detrimental && t.StopOnTargetChange),
            "Every routed recipient retains the button's target filter and change cancellation setting.");
        var personaOverride = team with { Buttons = [button with { Rules = [.. button.Rules,
            new(new(PersonaId: "ash-shaman"), "Ctrl+3") { PauseAfterMilliseconds = 900 }] }] };
        Check(Routing.Resolve(personaOverride, "dots", clients).Single(t => t.ProcessId == 11)
                is { Key: "Ctrl+3", PauseAfterMilliseconds: 900, StopOnTargetChange: true },
            "A persona override replaces the lower-priority sequence and its old pause settings.");
        Check(Routing.Resolve(personaOverride, "dots", [new("ash-cleric", 11, 101)])[0].PauseAfterMilliseconds == 5000,
            "Switching personas restores the character fallback's own action timing.");

        foreach (int delay in new[] { -1, 600001, int.MaxValue })
            Reject(() => Routing.Validate(team with { Buttons = [button with
            { Rules = [button.Rules[0] with { PauseAfterMilliseconds = delay }] }] }, clients),
                $"A persisted pause of {delay} milliseconds is rejected before routing.");
        Routing.Validate(team with { Buttons = [button with
            { Rules = [button.Rules[0] with { PauseAfterMilliseconds = ActionSequenceSettings.MaxPauseAfterMilliseconds }] }] }, clients);
        Check(true, "The documented maximum pause of 600 seconds is accepted.");
        Reject(() => Routing.Validate(team with { Buttons = [button with { TargetRequirement = (TargetRequirement)77 }] }, clients),
            "Unknown target filters are rejected rather than silently allowing input.");
        Reject(() => Routing.Validate(team with { Buttons = [button with { Rules = [null!] }] }, clients),
            "Null action rows are rejected as invalid profile data.");

        var priorCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            Check(ActionSequenceSettings.ParsePauseSeconds("5") == 5000
                && ActionSequenceSettings.ParsePauseSeconds("0.001") == 1
                && ActionSequenceSettings.ParsePauseSeconds(" 600.000 ") == 600000,
                "Pause text accepts seconds and exact millisecond fractions, including the supported boundaries.");
            foreach (string text in new[] { "", "NaN", "Infinity", "1e3", "1,000", "-0.001", "600.001", "0.0001" })
                Reject(() => ActionSequenceSettings.ParsePauseSeconds(text), $"Invalid pause text '{text}' cannot silently become a delay.");
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Check(ActionSequenceSettings.ParsePauseSeconds("1,125") == 1125
                && ActionSequenceSettings.FormatPauseSeconds(1125) == "1,125"
                && ActionSequenceSettings.FormatPauseSeconds(-1) == "-0,001",
                "Pause editing uses the local decimal separator and leaves invalid drafts visibly invalid.");
        }
        finally { CultureInfo.CurrentCulture = priorCulture; }

        string profile = Path.Combine(folder, "team.json");
        byte[] teamBytes = TeamEditing.SaveChecked(profile, team, clients, null);
        var restored = TeamEditing.Load(profile);
        Routing.Validate(restored, clients);
        Check(Routing.Resolve(restored, "dots", clients).SequenceEqual(routed)
            && restored.Buttons[0].Extra!["futureSetting"].GetString() == "preserved",
            "Team save and reload preserve action timing, target conditions, routing, and unrelated extension data.");
        Reject(() => TeamEditing.SaveChecked(profile, team with { Buttons = [button with { TargetRequirement = (TargetRequirement)77 }] }, clients, teamBytes),
            "An invalid target filter cannot overwrite a working team profile.");
        Check(File.ReadAllBytes(profile).SequenceEqual(teamBytes), "A rejected sequence edit preserves the exact previous profile bytes.");

        var saved = new StandaloneButton(1, "saved-dots", "DoTs", team.Characters, team.Personas, button.Rules, [], Floating: false)
        { TargetRequirement = button.TargetRequirement, StopOnTargetChange = true, Extra = button.Extra };
        string savedPath = StandaloneButtons.PathFor(profile, saved.Id);
        StandaloneButtons.Save(savedPath, saved, null);
        var savedRead = StandaloneButtons.Load(profile).Single();
        DetectedClient[] detected = [new(11, 101, 111, 0, new("Ash", 10, 130)), new(22, 202, 222, 0, new("Elm", 10, 130))];
        var all = new TargetSelector { Audience = TeamAudience.AllCharacters };
        var others = all with { Audience = TeamAudience.AllOtherCharacters };
        var shared = saved with { Rules = [new(all, "End")] };
        shared = JsonSerializer.Deserialize<StandaloneButton>(JsonSerializer.Serialize(shared, Program.Json), Program.Json)!;
        StandaloneButtons.Validate(shared);
        DetectedClient[] expanded = [detected[0] with { Character = new("Ash", 2, 130) }, detected[1], new(33, 303, 333, 0, new("Oak", 1, 130))];
        var sharedTaps = StandaloneButtons.Resolve(shared, expanded);
        var pages = shared with { Rules = [new(all, "End"), new(all, new HotbarPageStep(1, 3).Key),
            new(all, new HotbarButtonStep(1, 5).Key), new(new(PersonaId: "ash-cleric"), "Alt+1")] };
        Check(!JsonSerializer.Serialize(pages, Program.Json).Contains("RestoreHotbarPages", StringComparison.OrdinalIgnoreCase)
            && StandaloneButtons.Resolve(pages, expanded).All(t => !t.RestoreHotbarPages),
            "Existing page sequences keep their final page until the user opts in.");
        var returning = JsonSerializer.Deserialize<StandaloneButton>(
            JsonSerializer.Serialize(pages with { RestoreHotbarPages = true }, Program.Json), Program.Json)!;
        var returningTaps = StandaloneButtons.Resolve(returning, expanded);
        Check(returningTaps.Length == 7 && returningTaps.All(t => t.RestoreHotbarPages == (t.ProcessId != 11))
            && new ButtonDraft(returning.AsTeamButton()).Build().RestoreHotbarPages,
            "Restore follows every step of the resolved sequence, excluding the persona whose override has no page switches.");
        Check(sharedTaps.Select(t => t.ProcessId).SequenceEqual(new[] { 11, 22, 33 }) &&
            sharedTaps.All(t => t.Key == "End" && t.Scan == 0xcf) && Routing.ForForeground(sharedTaps, expanded, 111).Length == 3,
            "All characters survives saving, persona changes and new connections and includes the active character.");
        var mixed = shared with { Rules = [new(others, "End") { PauseAfterMilliseconds = 500 }, new(others, "Home"),
            .. button.Rules, new(new(PersonaId: "ash-cleric"), "F4")] };
        StandaloneButtons.Validate(mixed);
        var mixedTaps = StandaloneButtons.Resolve(mixed, expanded);
        Check(StandaloneButtons.Conflicts(mixed, expanded).Length == 0 &&
            mixedTaps.Select(t => t.Key).SequenceEqual(new[] { "F4", "Alt+9", "End", "Home" }) &&
            mixedTaps[2].PauseAfterMilliseconds == 500 &&
            StandaloneButtons.Resolve(mixed, detected).Select(t => t.Key).SequenceEqual(new[] { "Alt+1", "Alt+2", "Alt+2", "Alt+9" }),
            "Persona, character and legacy class sequences replace the entire shared sequence without conflicts.");
        Check(Routing.ForForeground(mixedTaps, expanded, 111).Select(t => t.Key).SequenceEqual(new[] { "Alt+9", "End", "Home" }) &&
            Routing.ForForeground(mixedTaps, expanded, 333).Select(t => t.Key).SequenceEqual(new[] { "F4", "Alt+9" }) &&
            Routing.ForForeground(mixedTaps, expanded, 999).Length == 0,
            "Skip active applies to overrides and all steps, and requires a recognized foreground character.");
        Reject(() => StandaloneButtons.Validate(shared with { Rules = [new(new(), "End")] }), "A blank recipient cannot broadcast.");
        Reject(() => StandaloneButtons.Validate(shared with { Rules = [new(all with { Class = "Warrior" }, "End")] }), "Mixed selectors cannot broadcast.");
        Reject(() => StandaloneButtons.Validate(shared with { Rules = [new(all, "End"), new(others, "Home")] }), "Shared steps require a consistent audience.");
        Reject(() => StandaloneButtons.Validate(shared with { Rules = [new(all with { Audience = (TeamAudience)91 }, "End")] }), "Unknown audiences fail validation.");
        Check(StandaloneButtons.Resolve(savedRead.Value, detected).SequenceEqual(routed),
            "Standalone and docked saved-button routing retain the same sequence settings as team buttons.");
        Reject(() => StandaloneButtons.Save(savedPath, saved with { Rules = [button.Rules[0] with { PauseAfterMilliseconds = -1 }] }, savedRead.Bytes),
            "Invalid pause drafts cannot overwrite saved button definitions.");
        Check(File.ReadAllBytes(savedPath).SequenceEqual(savedRead.Bytes), "Rejected standalone edits preserve the previous saved definition.");
        var draft = new ButtonDraft(button);
        Check(draft.Build().TargetRequirement == button.TargetRequirement && draft.Build().StopOnTargetChange
            && draft.Build().Rules.SequenceEqual(button.Rules),
            "Main-editor drafts preserve the source button's complete sequence configuration.");

        ButtonGroups.Migrate(profile);
        var converted = StandaloneButtons.Load(profile).Single(b => b.Value.Id != saved.Id).Value;
        Check(converted.TargetRequirement == TargetRequirement.Detrimental && converted.StopOnTargetChange
            && converted.Rules.SequenceEqual(button.Rules) && converted.Extra!["futureSetting"].GetString() == "preserved",
            "Migrating a team bar into saved buttons preserves pauses, target checks, cancellation, and extension data.");
        var afterMigration = File.ReadAllBytes(profile);
        ButtonGroups.Migrate(profile);
        Check(File.ReadAllBytes(profile).SequenceEqual(afterMigration), "Repeating the library migration leaves the completed migration unchanged.");

        string overlayPath = Path.Combine(folder, "overlays.json");
        var definition = new SpellOverlayDefinition("fixture", "Fixture", "Ash", [], PersonaClass: "Shaman",
            DockGroups: [new("actions", "Actions", SpellDockSide.Left, [saved.Id])]);
        var library = new SpellOverlayLibrary(3, [definition]);
        var overlayBytes = SpellOverlayStore.Save(overlayPath, library, null);
        var edited = saved with
        {
            TargetRequirement = TargetRequirement.Beneficial, StopOnTargetChange = false,
            RestoreHotbarPages = true,
            Rules = [new(new(CharacterId: "ash"), new HotbarPageStep(2, 3).Key),
                new(new(CharacterId: "ash"), "Alt+4") { PauseAfterMilliseconds = 2250 }],
            Extra = null
        };
        SpellOverlayButtonEditing.Save(profile, overlayPath, library, overlayBytes, definition.Id,
            new(OverlayButtonAction.EditSynced, SpellDockSide.Left, "actions", savedRead, edited));
        var synced = StandaloneButtons.Load(profile).Single(b => b.Value.Id == saved.Id).Value;
        Check(synced.TargetRequirement == TargetRequirement.Beneficial && !synced.StopOnTargetChange
            && synced.RestoreHotbarPages && synced.Rules[^1].PauseAfterMilliseconds == 2250 && synced.Extra!["futureSetting"].GetString() == "preserved",
            "Editing a shared docked button updates its page return, target rules and pauses while retaining unrelated saved fields.");
        Check(File.ReadAllBytes(overlayPath).SequenceEqual(overlayBytes), "Editing shared sequence behavior does not rewrite or move its dock placement.");

        CollectorFormat.WriteNew(report, new { passed = true, checks, gameInputSent = false, processMemoryRead = false, processMemoryWritten = false });
    }
}
