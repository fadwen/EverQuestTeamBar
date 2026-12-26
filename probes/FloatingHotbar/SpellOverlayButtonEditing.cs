namespace TeamBar;

internal enum OverlayButtonAction { Link, Create, EditSynced, Remove, Copy, Detach }

internal sealed record OverlayButtonChange(OverlayButtonAction Action, SpellDockSide Side, string? GroupId = null,
    SavedButton? Source = null, StandaloneButton? Draft = null, int Column = 0,
    string? PlacementId = null, bool NewColumn = false, int? Row = null, OverlayButtonView? View = null, bool SharedDock = false)
{
    internal bool UpdatesSource => Action == OverlayButtonAction.EditSynced || (Action == OverlayButtonAction.Link && Draft != null);
}

internal static class SpellOverlayButtonEditing
{
    internal static (SpellOverlayLibrary Library, byte[]? Bytes, string ButtonId, SavedButton? Updated) Save(string profile, string overlayPath,
        SpellOverlayLibrary library, byte[]? expectedOverlayBytes, string overlayId, OverlayButtonChange change)
    {
        // Shared controls belong to the dock even when its last column was removed.
        SpellBarContainer? dock = null;
        SpellOverlayDefinition? overlay = null;
        if (change.SharedDock)
        {
            dock = library.Containers?.SingleOrDefault(c => c.Id == overlayId)
                ?? throw new InvalidDataException("This dock no longer exists.");
            if (change.Side == SpellDockSide.Inline)
                throw new InvalidDataException("Choose an edge for a shared button.");
        }
        else
        {
            if (!library.Overlays.Any(o => o.Id == overlayId)) throw new InvalidDataException("This column no longer exists.");
            overlay = SpellContainers.Editable(library, overlayId);
        }
        bool needsPlacement = change.Action is OverlayButtonAction.EditSynced or OverlayButtonAction.Remove or OverlayButtonAction.Detach;
        bool createsButton = change.Action is OverlayButtonAction.Create or OverlayButtonAction.Copy or OverlayButtonAction.Detach;
        if (!Enum.IsDefined(change.Action) || !Enum.IsDefined(change.Side))
            throw new InvalidDataException("Choose a button action and an edge.");
        if (change.Action is not (OverlayButtonAction.Create or OverlayButtonAction.Remove) && change.Source is null)
            throw new InvalidDataException("Choose a saved button.");
        if (change.Action is OverlayButtonAction.Create or OverlayButtonAction.EditSynced && change.Draft is null)
            throw new InvalidDataException("Configure the button shortcuts.");
        var sourceId = change.Source?.Value.Id ?? change.PlacementId;
        if (needsPlacement && change.PlacementId is { } placement && sourceId != placement)
            throw new InvalidDataException("The selected button changed. Open it again.");
        if (change.View is { } view && (change.Side != SpellDockSide.Inline || !Enum.IsDefined(view)))
            throw new InvalidDataException("Choose a size for a button in a character column.");
        string buttonId = createsButton ? "button-" + Guid.NewGuid().ToString("N")
            : sourceId ?? throw new InvalidDataException("Choose the button to change.");
        var group = FindGroup(dock?.DockGroups ?? overlay?.DockGroups ?? [], change, needsPlacement);
        // A live edge picker uses the occupied columns. Inline and shared
        // group editors also expose empty columns. Detaching never repacks.
        if (change.Side != SpellDockSide.Inline && !change.SharedDock && change.Action != OverlayButtonAction.Detach)
            group = group.CompactColumns();
        if (change.NewColumn && (needsPlacement || change.GroupId is null || change.Column != group.Columns))
            throw new InvalidDataException("The column layout has changed. Reopen the picker to add a column.");
        if (change.NewColumn && group.Columns >= ButtonColumns.MaxColumns)
            throw new InvalidDataException($"A group supports up to {ButtonColumns.MaxColumns} columns.");
        if (change.Row.HasValue && needsPlacement)
            throw new InvalidDataException("Choose a button slot when adding a button.");
        if (needsPlacement && (sourceId is null || !group.ButtonIds.Contains(sourceId)))
            throw new InvalidDataException("This button is no longer in the selected group. Reopen the editor.");
        StandaloneButton? edited = change.Action switch
        {
            OverlayButtonAction.Create => change.Draft! with { Id = buttonId, Floating = false },
            _ when change.UpdatesSource => Edit(change.Source!.Value, change.Draft!),
            OverlayButtonAction.Copy or OverlayButtonAction.Detach => Independent(change, buttonId),
            _ => null
        };
        if (edited is not null) StandaloneButtons.Validate(edited);
        var next = UpdateLayout(library, overlay, dock, group, change, buttonId);
        SpellOverlayStore.Validate(next);

        return SpellOverlayStore.WithEditLock<(SpellOverlayLibrary, byte[]?, string, SavedButton?)>(overlayPath, expectedOverlayBytes, () =>
        {
            string destination = StandaloneButtons.PathFor(profile, buttonId);
            if (change.UpdatesSource)
            {
                byte[] revision = StandaloneButtons.Save(destination, edited!, change.Source!.Bytes);
                // Keep the exact revision we wrote. Reading it back after unlocking
                // could adopt another editor's change as the next autosave baseline.
                var updated = new SavedButton(destination, edited!, revision);
                if (ReferenceEquals(next, library)) return (library, expectedOverlayBytes, buttonId, updated);
                try { return (next, SpellOverlayStore.WriteLocked(overlayPath, next), buttonId, updated); }
                catch
                {
                    // The placement belongs to the column, not the shared button.
                    // Only roll back our own revision if the column write fails.
                    StandaloneButtons.Save(destination, change.Source.Value, revision);
                    throw;
                }
            }
            // Keep the displayed source revision stable through both writes.
            // A missing button can still be removed from its group.
            using var sourceGuard = change.Action is OverlayButtonAction.Link or OverlayButtonAction.Copy or OverlayButtonAction.Detach
                ? LockSource(profile, change.Source!) : null;
            if (!createsButton)
                return (next, SpellOverlayStore.WriteLocked(overlayPath, next), buttonId, null);
            byte[] created = StandaloneButtons.Save(destination, edited!, null);
            try { return (next, SpellOverlayStore.WriteLocked(overlayPath, next), buttonId, null); }
            catch
            {
                // Roll back the new definition if the layout could not be saved.
                StandaloneButtons.Remove(destination, created);
                throw;
            }
        });
    }

    private static StandaloneButton Independent(OverlayButtonChange change, string id)
    {
        var source = change.Source!.Value;
        // Placement and detach can both carry edits meant only for the copy.
        // Keyboard triggers and saved window positions stay with the old ID.
        var copy = change.Draft is { } draft ? Edit(source, draft) : source;
        return copy with { Id = id, Floating = false };
    }

    private static FileStream LockSource(string profile, SavedButton source)
    {
        string path = StandaloneButtons.PathFor(profile, source.Value.Id);
        var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            StandaloneButtons.CheckUnchanged(path, source.Bytes);
            return guard;
        }
        catch { guard.Dispose(); throw; }
    }

    // Keep visibility, standalone floating behavior, follow settings, and extension
    // data owned by the original document when changing only its visible fields.
    private static StandaloneButton Edit(StandaloneButton saved, StandaloneButton draft) => saved with
    {
        Label = draft.Label, Icon = draft.Icon, Rules = draft.Rules, TrackedEffect = draft.TrackedEffect, Cooldown = draft.Cooldown,
        TargetRequirement = draft.TargetRequirement, StopOnTargetChange = draft.StopOnTargetChange,
        RestoreHotbarPages = draft.RestoreHotbarPages,
        AllowRepeat = draft.AllowRepeat, RepeatInterval = draft.RepeatInterval, RepeatAssistCharacters = draft.RepeatAssistCharacters,
        RepeatAssistLeader = draft.RepeatAssistLeader,
        Characters = draft.Characters, Personas = draft.Personas
    };

    private static SpellDockGroup FindGroup(SpellDockGroup[] groups, OverlayButtonChange change, bool existing)
    {
        if (change.GroupId is { } id)
            return groups.FirstOrDefault(g => g.Id == id && g.Side == change.Side)
                ?? throw new InvalidDataException("The selected group moved or was removed. Reopen the editor.");
        if (existing) throw new InvalidDataException("Choose the group containing this button.");
        return groups.FirstOrDefault(g => g.Side == change.Side)
            ?? new SpellDockGroup(Guid.NewGuid().ToString("N"), change.Side + " buttons", change.Side, []);
    }

    private static SpellOverlayLibrary UpdateLayout(SpellOverlayLibrary library, SpellOverlayDefinition? overlay, SpellBarContainer? dock, SpellDockGroup group,
        OverlayButtonChange change, string buttonId)
    {
        if (change.Action == OverlayButtonAction.EditSynced)
        {
            if (change.View is not { } view) return library;
            var column = library.Overlays.Single(b => b.Id == overlay!.Id);
            var action = ActionDocks.Items(column).First(a => a.Key == ActionDocks.ButtonKey(group.Id, buttonId));
            var resized = ActionDocks.SetView(column, action, view);
            return library with { Overlays = library.Overlays.Select(b => b.Id == column.Id ? resized : b).ToArray() };
        }
        ButtonPlacement[] entries;
        if (change.Action == OverlayButtonAction.Remove)
            entries = ButtonColumns.Remove(group.Layout, buttonId, keepRows: group.Columns > 1);
        else if (change.Action == OverlayButtonAction.Detach)
            entries = group.Layout.Select(p => p.ButtonId == change.Source!.Value.Id
                ? p with { ButtonId = buttonId, View = change.View ?? p.View } : p).ToArray();
        else
        {
            if (group.ButtonIds.Contains(buttonId)) throw new InvalidDataException("This saved button is already in this group.");
            if (!change.NewColumn && (change.Column < 0 || change.Column >= group.Columns))
                throw new InvalidDataException("This column is no longer available.");
            if (change.Row is int row) group.RequireVacantRow(change.Column, row);
            entries = ButtonColumns.Insert(group.Layout, new(buttonId, change.Column, change.Row) { View = change.View }, null);
        }
        // Materialize legacy rows with their original column count before widening the group.
        var replacement = group.WithLayout(entries);
        if (change.NewColumn)
            replacement = replacement with { Columns = group.Columns + 1, ColumnNames = ButtonColumns.Names(group.ColumnNames, group.Columns + 1) };
        else if (change.Action == OverlayButtonAction.Remove)
            replacement = replacement.CompactColumns();
        SpellDockGroup[] Replace(SpellDockGroup[] groups) => groups.Any(g => g.Id == group.Id)
            ? groups.Select(g => g.Id == group.Id ? replacement : g).ToArray() : [.. groups, replacement];
        if (dock != null)
        {
            var revised = dock with { DockGroups = Replace(dock.DockGroups ?? []) };
            return library with { Containers = library.Containers!.Select(c => c.Id == dock.Id ? revised : c).ToArray() };
        }
        var original = overlay ?? throw new InvalidDataException("This column no longer exists.");
        var updated = original with { DockGroups = Replace(original.DockGroups ?? []) };
        // The manager migrates legacy per-spell personas before opening a bar.
        // A first dock edit upgrades its saved class-bar layout to the dock schema.
        var next = SpellContainers.ReplaceDocks(library, updated) with { Version = 3 };
        if (change.Side != SpellDockSide.Inline || updated.ActionOrder is null) return next;
        // Replacing an identity in a mixed spell/button order must keep its
        // exact slot. Preserve the original relative order of all other items.
        if (change.Action == OverlayButtonAction.Detach)
        {
            string oldKey = ActionDocks.ButtonKey(group.Id, change.Source!.Value.Id);
            string newKey = ActionDocks.ButtonKey(group.Id, buttonId);
            updated = updated with { ActionOrder = updated.ActionOrder.Select(key => key == oldKey ? newKey : key).ToArray() };
        }
        var order = ActionDocks.Items(updated).Select(item => item.Key).ToArray();
        return next with { Overlays = next.Overlays.Select(b => b.Id == updated.Id ? b with { ActionOrder = order } : b).ToArray() };
    }
}
