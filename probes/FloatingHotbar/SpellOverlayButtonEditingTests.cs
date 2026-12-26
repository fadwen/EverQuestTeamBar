using System.Text.Json;

namespace TeamBar;

internal static class SpellOverlayButtonEditingTests
{
    internal static void Run(Action<bool, string> check, string output)
    {
        string root = Path.GetFullPath(output) + ".overlay-edits";
        if (Directory.Exists(root)) throw new IOException("Button editor tests require a new fixture directory.");
        Directory.CreateDirectory(root);
        string profile = Path.Combine(root, "team.json"), overlayPath = Path.Combine(root, "overlays.json");
        var team = new TeamDefinition(1, [new("cedar", "Cedar")], [new("cedar-brd", "cedar", "Bard")], []);
        TeamEditing.Save(profile, team, []);
        var original = new StandaloneButton(1, "follow", "Follow", team.Characters, team.Personas,
            [new(new(CharacterId: "cedar"), "2")], [new(PersonaId: "cedar-brd")], "cedar")
        {
            Extra = new() { ["futureSetting"] = JsonSerializer.SerializeToElement("retained") }
        };
        string originalPath = StandaloneButtons.PathFor(profile, original.Id);
        StandaloneButtons.Save(originalPath, original, null);
        SavedButton Read(string id) => StandaloneButtons.Load(profile).Single(s => s.Value.Id == id);
        var leftGroup = new SpellDockGroup("left", "Actions", SpellDockSide.Left, [], Scale: 1.25, Columns: 2)
            { ColumnNames = ["Utility", "Combat"] };
        var first = new SpellOverlayDefinition("one", "First", "Cedar", [], PersonaClass: "Bard", DockGroups: [leftGroup]);
        var other = first with { Id = "two", Name = "Second", DockGroups = null };
        var library = new SpellOverlayLibrary(2, [first, other]);
        byte[]? bytes = SpellOverlayStore.Save(overlayPath, library, null);
        string Change(string overlay, OverlayButtonChange change)
        {
            var result = SpellOverlayButtonEditing.Save(profile, overlayPath, library, bytes, overlay, change);
            library = result.Library; bytes = result.Bytes;
            return result.ButtonId;
        }
        void Reject<T>(Action action, string reason) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, reason); return; }
            check(false, reason);
        }
        var source = Read(original.Id);
        Change(first.Id, new(OverlayButtonAction.Link, SpellDockSide.Left, leftGroup.Id, source));
        Change(other.Id, new(OverlayButtonAction.Link, SpellDockSide.Bottom, Source: source));
        var otherGroup = library.Overlays[1].DockGroups!.Single();
        check(library.Version == 3 && library.Overlays[0].DockGroups![0] is { Columns: 1 } firstGroup
            && firstGroup.Layout.Single() == new ButtonPlacement(original.Id, 0)
            && otherGroup.ButtonIds.Single() == original.Id && StandaloneButtons.Load(profile).Length == 1,
            "A saved button can be linked on two bars, keeping its ID, column, and single definition.");
        Reject<InvalidDataException>(() => Change(first.Id, new(OverlayButtonAction.Link, SpellDockSide.Left, leftGroup.Id, source)),
            "Adding a duplicate saved placement leaves its existing position intact.");

        var renamed = source.Value with
        {
            Label = "", Icon = "swords", Rules = [new(new(CharacterId: "cedar"), "Ctrl+Shift+Alt+Y")],
            Extra = null, ShowFor = [], FollowCharacterId = null, Floating = false
        };
        var beforeSharedEdit = bytes!;
        Change(first.Id, new(OverlayButtonAction.EditSynced, SpellDockSide.Left, leftGroup.Id, source, renamed));
        var shared = Read(original.Id);
        check(beforeSharedEdit.SequenceEqual(File.ReadAllBytes(overlayPath)) && shared.Value.Label == ""
            && PickerButtonInfo.From(shared.Value, true).Name == "Attack · Ctrl+Shift+Alt+Y"
            && shared.Value.Icon == "swords" && shared.Value.Rules.Single().Key == "Ctrl+Shift+Alt+Y"
            && shared.Value.Floating && shared.Value.FollowCharacterId == "cedar" && shared.Value.ShowFor.Single().PersonaId == "cedar-brd"
            && shared.Value.Extra!["futureSetting"].GetString() == "retained",
            "Clearing a synced button name keeps its icon, shortcuts and both placements. The library describes its icon and shortcut.");
        Reject<IOException>(() => Change(other.Id, new(OverlayButtonAction.EditSynced, SpellDockSide.Bottom, otherGroup.Id,
            source, renamed)), "A second placement cannot overwrite a newer edit using a stale revision.");
        Reject<IOException>(() => Change(other.Id, new(OverlayButtonAction.Link, SpellDockSide.Right, Source: source)),
            "The picker rejects a saved button that changed after it opened.");

        // Older profiles can contain separate button IDs with the same label and icon.
        var legacy = shared.Value with { Id = "button-legacy", Floating = false };
        StandaloneButtons.Save(StandaloneButtons.PathFor(profile, legacy.Id), legacy, null);
        Change(first.Id, new(OverlayButtonAction.Link, SpellDockSide.Left, leftGroup.Id, Read(legacy.Id)));
        Change(first.Id, new(OverlayButtonAction.EditSynced, SpellDockSide.Left, leftGroup.Id, Read(legacy.Id),
            legacy with { Rules = [new(new(CharacterId: "cedar"), "F2")] }));
        check(Read(legacy.Id).Value.Rules.Single().Key == "F2" && File.ReadAllBytes(originalPath).SequenceEqual(shared.Bytes),
            "A pre-existing same-name button keeps its own ID and mappings when edited.");
        Change(first.Id, new(OverlayButtonAction.Remove, SpellDockSide.Left, leftGroup.Id, shared));
        var placed = SpellOverlayStore.Load(overlayPath).Library;
        var placedGroup = placed.Overlays[0].DockGroups!.Single();
        check(StandaloneButtons.Load(profile).Length == 2 && placedGroup.Layout.Single() == new ButtonPlacement(legacy.Id, 0)
            && placedGroup.Scale == leftGroup.Scale && placedGroup.ColumnNames!.SequenceEqual(["Utility"])
            && placed.Overlays[1].DockGroups!.Single().ButtonIds.Single() == original.Id,
            "Removing a placement preserves the shared definition, its other placement and its group's settings.");
        StandaloneButtons.Remove(originalPath, shared.Bytes);
        Change(other.Id, new(OverlayButtonAction.Remove, SpellDockSide.Bottom, otherGroup.Id, PlacementId: original.Id));
        check(library.Overlays[1].DockGroups!.Single().ButtonIds.Length == 0,
            "A placement with a missing saved definition can still be removed.");

        var create = new OverlayButtonChange(OverlayButtonAction.Create, SpellDockSide.Top, Draft: original with { Label = "", Icon = "follow" });
        Reject<IOException>(() => SpellOverlayButtonEditing.Save(profile, overlayPath, library, beforeSharedEdit, first.Id, create),
            "Outdated overlay revisions are rejected before allocating a button.");
        using (File.Open(overlayPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool replacementDenied = false;
            try { Change(first.Id, create); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { replacementDenied = true; }
            check(replacementDenied, "A layout replacement failure aborts the combined add operation.");
        }
        check(StandaloneButtons.Load(profile).Length == 1 && File.ReadAllBytes(overlayPath).SequenceEqual(bytes!),
            "A failed layout write leaves both the active slot count and the existing saved bar unchanged.");
        string created = Change(first.Id, create);
        var added = Read(created);
        check(added.Value.Label == "" && added.Value.Icon == "follow" && !added.Value.Floating && library.Overlays[0].DockGroups!.Single(g => g.Side == SpellDockSide.Top).ButtonIds.Single() == created,
            "Creating an unnamed button on an empty edge saves the icon and mappings and creates its first placement.");
        string linked = Change(other.Id, new(OverlayButtonAction.Link, SpellDockSide.Right, Source: added));
        check(linked == created && library.Overlays[1].DockGroups!.Single(g => g.Side == SpellDockSide.Right).ButtonIds.Single() == linked
            && StandaloneButtons.Load(profile).Length == 2, "A newly created button can be reused without allocating another definition.");
        for (int i = StandaloneButtons.Load(profile).Length; i < 20; i++)
        {
            var filler = original with { Id = "fixture-" + i };
            StandaloneButtons.Save(StandaloneButtons.PathFor(profile, filler.Id), filler, null);
        }
        Change(other.Id, new(OverlayButtonAction.Link, SpellDockSide.Top, Source: added));
        string next = Change(other.Id, create);
        check(StandaloneButtons.Load(profile).Length == 21 && Read(next).Value.Id != created,
            "Creating a button beyond twenty saves a separate definition without an account.");
        TestColumnPlacements(check, profile, Path.Combine(root, "columns.json"), added, [legacy.Id, next, "legacy-action"]);
        Change(first.Id, new(OverlayButtonAction.Link, SpellDockSide.Inline, Source: added));
        Change(other.Id, new(OverlayButtonAction.Link, SpellDockSide.Inline, Source: added));
        var inlineId = library.Overlays[0].DockGroups!.Single(g => g.Side == SpellDockSide.Inline).Id;
        var update = new OverlayButtonChange(OverlayButtonAction.EditSynced, SpellDockSide.Inline, inlineId,
            added, added.Value with { Label = "Rescue", RepeatInterval = new(2000, 3500),
                TrackedEffect = new(111, "Rescue effect"), Cooldown = new("Cedar", SpellTargetKind.Cooldown, 112, "Fixture spell") }, View: OverlayButtonView.SpellList);
        using (var held = new FileStream(overlayPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool denied = false;
            try { Change(first.Id, update); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { denied = true; }
            check(denied && Read(created).Bytes.SequenceEqual(added.Bytes) && File.ReadAllBytes(overlayPath).SequenceEqual(bytes!),
                "A failed placement update rolls back the shared action revision.");
        }
        Change(first.Id, update);
        var resized = SpellOverlayStore.Load(overlayPath).Library;
        var saved = Read(created).Value;
        check(saved.Label == "Rescue" && saved.TrackedEffect?.SpellId == 111 && saved.Cooldown == update.Draft!.Cooldown &&
            saved.RepeatInterval == new RepeatInterval(2000, 3500) &&
            saved.View == added.Value.View && ActionDocks.Items(resized.Overlays[0]).Single().View(saved) == OverlayButtonView.SpellList &&
            ActionDocks.Items(resized.Overlays[1]).Single().View(saved) == added.Value.View,
            "After reopening, linked sequence edits are shared and size changes stay on the edited placement.");
        string sharedPath = Path.Combine(root, "empty-dock.json");
        var side = new SpellDockGroup("side", "Support", SpellDockSide.Left, [created]);
        var emptyDock = new SpellBarContainer("empty", "Empty", []) { DockGroups = [side] };
        var noColumns = new SpellOverlayLibrary(3, []) { Containers = [emptyDock] };
        var sharedBytes = SpellOverlayStore.Save(sharedPath, noColumns, null);
        var changed = SpellOverlayButtonEditing.Save(profile, sharedPath, noColumns, sharedBytes, emptyDock.Id,
            new(OverlayButtonAction.EditSynced, side.Side, side.Id, Read(created), saved with { Label = "Updated" }, SharedDock: true));
        check(Read(created).Value.Label == "Updated" && changed.Bytes!.SequenceEqual(sharedBytes),
            "A shared button belongs to its dock without depending on a first character column.");
        var removed = SpellOverlayButtonEditing.Save(profile, sharedPath, noColumns, sharedBytes, emptyDock.Id,
            new(OverlayButtonAction.Remove, side.Side, side.Id, Read(created), SharedDock: true));
        check(removed.Library.Containers!.Single().DockGroups!.Single().ButtonIds.Length == 0 &&
            Read(created).Value.Label == "Updated", "Removing a shared placement keeps the action available to other docks.");
        TestIndependentButtons(check, profile, Path.Combine(root, "independent.json"), original);
        TestConfiguredPlacements(check, profile, Path.Combine(root, "configured.json"), original);
    }

    private static void TestConfiguredPlacements(Action<bool, string> check, string profile, string path, StandaloneButton example)
    {
        var saved = example with { Id = "configured", Label = "Shield" };
        StandaloneButtons.Save(StandaloneButtons.PathFor(profile, saved.Id), saved, null);
        SavedButton Read(string id) => StandaloneButtons.Load(profile).Single(b => b.Value.Id == id);
        var source = Read(saved.Id);
        var column = new SpellOverlayDefinition("healer", "Healer", "Cedar", [], PersonaClass: "Bard");
        var edge = new SpellDockGroup("left", "Utility", SpellDockSide.Left, [saved.Id]);
        var dock = new SpellBarContainer("party", "Party", [column.Id]) { DockGroups = [edge] };
        var library = new SpellOverlayLibrary(3, [column]) { Containers = [dock] };
        byte[]? bytes = SpellOverlayStore.Save(path, library, null);
        string Add(OverlayButtonChange change)
        {
            var result = SpellOverlayButtonEditing.Save(profile, path, library, bytes, column.Id, change);
            (library, bytes) = SpellOverlayStore.Load(path);
            return result.ButtonId;
        }
        var draft = saved with { Label = "Ward", Rules = [new(new(CharacterId: "cedar"), "Alt+7")],
            FollowCharacterId = null, Floating = false, ShowFor = [], Extra = null };
        var link = new OverlayButtonChange(OverlayButtonAction.Link, SpellDockSide.Inline, Source: source,
            Draft: draft, View: OverlayButtonView.IconOnly);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool denied = false;
            try { Add(link); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { denied = true; }
            check(denied && Read(saved.Id).Bytes.SequenceEqual(source.Bytes) && File.ReadAllBytes(path).SequenceEqual(bytes!),
                "A failed placement rolls back edits to the linked button and keeps the original dock.");
        }
        var copyId = Add(link with { Action = OverlayButtonAction.Copy });
        var copy = Read(copyId).Value;
        check(copy.Id != saved.Id && copy.Label == draft.Label && copy.Rules.Single().Key == "Alt+7" && !copy.Floating &&
            Read(saved.Id).Bytes.SequenceEqual(source.Bytes),
            "The saved button popup applies its current edits to a copy without rewriting the original.");
        var linkedId = Add(link with { Draft = draft with { Label = "Linked ward" } });
        var linked = Read(saved.Id);
        check(linkedId == saved.Id && linked.Value is { Label: "Linked ward", Floating: true, FollowCharacterId: "cedar" } &&
            linked.Value.Rules.Single().Key == "Alt+7" && linked.Value.ShowFor.Single().PersonaId == "cedar-brd" &&
            linked.Value.Extra!["futureSetting"].GetString() == "retained" && linked.Value.View == saved.View &&
            library.Overlays.Single().DockGroups!.Single().Layout.All(p => p.View == OverlayButtonView.IconOnly) &&
            library.Containers!.Single().DockGroups!.Single().ButtonIds.Single() == linkedId &&
            Read(copyId).Value.Label == draft.Label,
            "Linking with edits keeps existing placements and standalone settings, with the chosen size local to the new placement.");
        bool stale = false;
        try { Add(link with { Action = OverlayButtonAction.Copy }); }
        catch (IOException) { stale = true; }
        check(stale && linked.Bytes.SequenceEqual(Read(saved.Id).Bytes) && File.ReadAllBytes(path).SequenceEqual(bytes!),
            "An outdated popup cannot copy edits from a stale source.");
    }

    private static void TestIndependentButtons(Action<bool, string> check, string profile, string path, StandaloneButton original)
    {
        var sequence = original with
        {
            Id = "sequence", Label = "Ward", Icon = "swords", View = OverlayButtonView.SpellList,
            Rules = [new(new(CharacterId: "cedar"), "Alt+1") { PauseAfterMilliseconds = 3000 },
                new(new(CharacterId: "cedar"), "Alt+2"), new(new(PersonaId: "cedar-brd"), "Alt+3")],
            TargetRequirement = TargetRequirement.Beneficial, StopOnTargetChange = true,
            RepeatInterval = new(1200, 2500), TrackedEffect = new(112, "Ward")
        };
        StandaloneButtons.Save(StandaloneButtons.PathFor(profile, sequence.Id), sequence, null);
        SavedButton Read(string id) => StandaloneButtons.Load(profile).Single(b => b.Value.Id == id);
        var source = Read(sequence.Id);
        var slot = new ButtonPlacement(sequence.Id, 1, 2) { View = OverlayButtonView.IconOnly };
        var group = new SpellDockGroup("keys", "Keys", SpellDockSide.Inline, [sequence.Id], Columns: 2,
            Placements: [slot]) { ColumnNames = ["Empty", "Main"] };
        var shared = new SpellDockGroup("shared", "Team", SpellDockSide.Right, [], Columns: 2)
            { ColumnNames = ["Other", "Support"] };
        var spell = new SpellWatch(114, "Shield") { ActionId = "shield" };
        var bar = new SpellOverlayDefinition("support", "Support", "Cedar", [spell], PersonaClass: "Bard", DockGroups: [group])
            { ActionOrder = [ActionDocks.ButtonKey(group.Id, sequence.Id), "a:shield"] };
        var dock = new SpellBarContainer("party", "Party", [bar.Id]) { DockGroups = [shared] };
        var library = new SpellOverlayLibrary(3, [bar]) { Containers = [dock], ActionButtons = [spell] };
        byte[]? bytes = SpellOverlayStore.Save(path, library, null);
        string Apply(OverlayButtonChange change)
        {
            var result = SpellOverlayButtonEditing.Save(profile, path, library, bytes, change.SharedDock ? dock.Id : bar.Id, change);
            (library, bytes) = SpellOverlayStore.Load(path);
            return result.ButtonId;
        }
        SpellDockGroup Outer() => library.Containers!.Single().DockGroups!.Single(g => g.Id == shared.Id);
        var link = new OverlayButtonChange(OverlayButtonAction.Link, shared.Side, shared.Id, source, Column: 1, Row: 0, SharedDock: true);
        Apply(link);
        check(Outer().Layout.Single() == new ButtonPlacement(sequence.Id, 1, 0) && Outer().Columns == 2,
            "A shared link can fill a named empty column without compacting it first.");
        var copy = link with { Action = OverlayButtonAction.Copy, Row = 1 };
        string copyId = Apply(copy);
        var copied = Read(copyId);
        check(copyId != sequence.Id && Outer().Layout.Last() == new ButtonPlacement(copyId, 1, 1) &&
            JsonSerializer.Serialize(copied.Value, Program.Json) ==
            JsonSerializer.Serialize(source.Value with { Id = copyId, Floating = false }, Program.Json),
            "Copying an already placed sequence gives it a unique ID and retains its defaults, override, pauses, guards, repeat, tracking and icon.");
        var detach = new OverlayButtonChange(OverlayButtonAction.Detach, group.Side, group.Id, source, PlacementId: sequence.Id);
        int count = StandaloneButtons.Load(profile).Length;
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool denied = false;
            try { Apply(detach); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { denied = true; }
            check(denied && Read(sequence.Id).Bytes.SequenceEqual(source.Bytes) &&
                StandaloneButtons.Load(profile).Length == count && File.ReadAllBytes(path).SequenceEqual(bytes!),
                "When detaching cannot write the layout, the source and placement stay intact and the new definition is rolled back.");
        }
        string independent = Apply(detach with { Draft = source.Value with { Label = "New ward" } });
        var updated = library.Overlays.Single();
        var keys = updated.DockGroups!.Single();
        check(independent != sequence.Id && independent != copyId &&
            keys.Layout.Single() == (slot with { ButtonId = independent }) && keys.ColumnNames!.SequenceEqual(group.ColumnNames!) &&
            updated.ActionOrder!.SequenceEqual([ActionDocks.ButtonKey(group.Id, independent), "a:shield"]) &&
            ActionDocks.Items(updated).First().Placement?.ButtonId == independent &&
            Outer().ButtonIds.SequenceEqual([sequence.Id, copyId]) &&
            Read(independent).Value is { Label: "New ward", Floating: false } && Read(sequence.Id).Bytes.SequenceEqual(source.Bytes),
            "Make independent here saves any draft edits only to the new identity, in the same sparse slot and mixed order, preserving its local view.");
        string newId = Apply(new(OverlayButtonAction.Create, SpellDockSide.Bottom, Draft: original with
            { Label = "Follow me", GroupAction = GroupCommand.Follow.Trigger, Rules = [] }, SharedDock: true));
        var bottom = library.Containers!.Single().DockGroups!.Single(g => g.Side == SpellDockSide.Bottom);
        var replacement = Apply(new(OverlayButtonAction.Detach, bottom.Side, bottom.Id, Read(newId), SharedDock: true));
        check(newId != replacement && Read(replacement).Value.Preset == GroupCommand.Follow && Read(newId).Value.Preset == GroupCommand.Follow &&
            library.Containers!.Single().DockGroups!.Single(g => g.Id == bottom.Id).ButtonIds.Single() == replacement,
            "A new shared group can create and detach a Follow button without converting the preset into a sequence.");
        string assistId = Apply(new(OverlayButtonAction.Create, SpellDockSide.Top, Draft: original with
            { Label = "Assist me", GroupAction = GroupCommand.Assist.Trigger, Rules = [] }, SharedDock: true));
        var top = library.Containers!.Single().DockGroups!.Single(g => g.Side == SpellDockSide.Top);
        var assist = Read(assistId);
        var update = assist.Value with { RepeatAssistLeader = "Cedar", RepeatAssistCharacters = ["Cedar"], RepeatInterval = new(1000, 3500) };
        Apply(new(OverlayButtonAction.EditSynced, top.Side, top.Id, assist, update, SharedDock: true));
        var updatedAssist = Read(assistId);
        var assistCopy = Apply(new(OverlayButtonAction.Copy, top.Side, top.Id, updatedAssist, SharedDock: true));
        var detached = Apply(new(OverlayButtonAction.Detach, top.Side, top.Id, updatedAssist,
            update with { RepeatAssistLeader = null, RepeatAssistCharacters = [] }, SharedDock: true));
        check(updatedAssist.Value.RepeatAssistLeader == "Cedar" && updatedAssist.Value.RepeatInterval == update.RepeatInterval &&
            Read(assistCopy).Value is { RepeatAssistLeader: "Cedar", RepeatAssistCharacters: ["Cedar"] } &&
            Read(detached).Value is { RepeatAssistLeader: null, RepeatAssistCharacters: [] } &&
            Read(assistId).Value is { RepeatAssistLeader: "Cedar", RepeatAssistCharacters: ["Cedar"] },
            "A synced Assist edit, independent copy and detach preserve each saved repeat leader and roster.");
        var newer = source.Value with { Label = "Changed elsewhere" };
        StandaloneButtons.Save(source.Path, newer, source.Bytes);
        count = StandaloneButtons.Load(profile).Length;
        foreach (var stale in new[] { copy with { Row = 2 }, link with { Action = OverlayButtonAction.Detach, Row = null } })
        {
            bool denied = false;
            try { Apply(stale); }
            catch (IOException) { denied = true; }
            check(denied && Read(sequence.Id).Value.Label == newer.Label && StandaloneButtons.Load(profile).Length == count &&
                bytes!.SequenceEqual(File.ReadAllBytes(path)), $"{stale.Action} rejects a stale source before allocating a replacement definition.");
        }
    }

    private static void TestColumnPlacements(Action<bool, string> check, string profile, string path, SavedButton source, string[] legacyIds)
    {
        var group = new SpellDockGroup("actions", "Actions", SpellDockSide.Top, legacyIds, Columns: 2)
            { ColumnNames = ["Travel", "Combat"] };
        var sparse = new SpellDockGroup("sparse", "Sparse", SpellDockSide.Left, legacyIds, Scale: 1.2, Columns: 6,
            Placements: [new(legacyIds[0], 4), new(legacyIds[1], 1), new(legacyIds[2], 3)])
            { ColumnNames = ["Unused 1", "Travel", "Unused 3", "Combat", "Support", "Unused 6"] };
        var dense = new SpellDockGroup("dense", "Dense", SpellDockSide.Bottom,
            ["left-top", "right-top", "left-middle", source.Value.Id, "left-bottom", "right-bottom"], Columns: 2);
        var bar = new SpellOverlayDefinition("bar", "Fixture bar", "Cedar", [], PersonaClass: "Bard", DockGroups: [group, sparse, dense]);
        var library = new SpellOverlayLibrary(3, [bar]);
        byte[]? bytes = SpellOverlayStore.Save(path, library, null);
        string Add(OverlayButtonChange change)
        {
            var result = SpellOverlayButtonEditing.Save(profile, path, library, bytes, bar.Id, change);
            library = result.Library; bytes = result.Bytes;
            return result.ButtonId;
        }
        var link = new OverlayButtonChange(OverlayButtonAction.Link, group.Side, group.Id, source, Column: 2, NewColumn: true);
        var create = new OverlayButtonChange(OverlayButtonAction.Create, group.Side, group.Id, Draft: source.Value);
        string linked = Add(link);
        SpellDockGroup ReadGroup(string id) => SpellOverlayStore.Load(path).Library.Overlays.Single().DockGroups!.Single(g => g.Id == id);
        var grown = ReadGroup(group.Id);
        check(grown.Columns == 3 && grown.ColumnNames!.SequenceEqual(["Travel", "Combat", "Column 3"])
            && grown.Layout.SequenceEqual([.. group.Layout, new ButtonPlacement(linked, 2)]),
            "Adding a column and its first linked button preserves names and the order of legacy placements.");
        int count = StandaloneButtons.Load(profile).Length;
        try { Add(create with { Column = 2, NewColumn = true }); throw new Exception("An old add-column request was accepted twice."); }
        catch (InvalidDataException) { }
        check(File.ReadAllBytes(path).SequenceEqual(bytes!) && StandaloneButtons.Load(profile).Length == count,
            "Retrying an outdated add-column request allocates neither a column nor a saved button.");

        string inExisting = Add(create with { Column = 1 });
        string inNew = Add(create with { Column = 3, NewColumn = true });
        grown = ReadGroup(group.Id);
        check(grown.Columns == 4 && grown.Layout.SequenceEqual([.. group.Layout, new(linked, 2), new(inExisting, 1),
                new(inNew, 3)]) && inExisting != inNew && inNew != linked,
            "Creating a button in an existing row or new column gives it a distinct ID in the requested location.");
        for (int column = grown.Columns; column < ButtonColumns.MaxColumns; column++)
            Add(create with { Column = column, NewColumn = true });
        count = StandaloneButtons.Load(profile).Length;
        try { Add(create with { Column = ButtonColumns.MaxColumns, NewColumn = true }); throw new Exception("The column limit was exceeded."); }
        catch (InvalidDataException) { }
        check(File.ReadAllBytes(path).SequenceEqual(bytes!) && StandaloneButtons.Load(profile).Length == count,
            "A full group rejects another column before writing the layout or the new saved button.");
        try { Add(create with { Column = 0, Row = 1 }); throw new Exception("An occupied cell was offered as a vacant row."); }
        catch (InvalidDataException) { }
        check(File.ReadAllBytes(path).SequenceEqual(bytes!) && StandaloneButtons.Load(profile).Length == count,
            "Opening a stale picker for an occupied row cannot displace its button or allocate an unused definition.");
        Add(new(OverlayButtonAction.Link, sparse.Side, sparse.Id, source, Column: 3, NewColumn: true));
        var compact = ReadGroup(sparse.Id);
        check(compact.Columns == 4 && compact.ColumnNames!.SequenceEqual(["Travel", "Combat", "Support", "Column 4"])
            && compact.Layout.SequenceEqual([new(legacyIds[0], 2), new(legacyIds[1], 0), new(legacyIds[2], 1), new(source.Value.Id, 3)]),
            "Adding a column to an older sparse dock places it immediately after occupied columns and retains their names.");
        Add(new(OverlayButtonAction.Remove, sparse.Side, sparse.Id, PlacementId: legacyIds[2]));
        compact = ReadGroup(sparse.Id);
        check(compact.Columns == 3 && compact.Scale == sparse.Scale && compact.ColumnNames!.Take(2).SequenceEqual(["Travel", "Support"])
            && compact.PositionedLayout.ToHashSet().SetEquals([new(legacyIds[0], 1, 0), new(legacyIds[1], 0, 0), new(source.Value.Id, 2, 0)])
            && StandaloneButtons.Load(profile).Length == count && ReadGroup(group.Id).Columns == ButtonColumns.MaxColumns,
            "Removing the last button from a middle column closes the gap on disk and keeps the other group and saved buttons intact.");
        Add(new(OverlayButtonAction.Remove, dense.Side, dense.Id, source));
        var withGap = ReadGroup(dense.Id);
        check(withGap.PositionedLayout.ToHashSet().SetEquals(dense.PositionedLayout.Where(p => p.ButtonId != source.Value.Id)) &&
            withGap.PositionedLayout.Contains(new ButtonPlacement("right-bottom", 1, 2)),
            "Removing the middle button of a full two-column dock keeps its third row aligned across both columns.");
        Add(new(OverlayButtonAction.Link, dense.Side, dense.Id, source, Column: 1, Row: 1));
        check(ReadGroup(dense.Id).PositionedLayout.ToHashSet().SetEquals(dense.PositionedLayout),
            "The same saved button can fill the vacated middle cell and restore every original coordinate.");
    }
}
