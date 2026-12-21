namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    // A gesture can touch a column and its dock (moving a button between
    // inline and edge groups). Retain only those two owners for one Undo.
    private sealed record ActionLayout(SpellOverlayDefinition? Column, SpellBarContainer? Dock)
    {
        internal IEnumerable<string> Buttons => (Column?.DockGroups ?? [])
            .Concat(Dock?.DockGroups ?? []).SelectMany(g => g.ButtonIds);
        internal int Count => (Column?.Spells.Length ?? 0) + Buttons.Count();
    }
    private sealed record ActionUndo(ActionLayout Before, ActionLayout After, string[] RemovedButtons, string Hint);
    private ActionUndo? lastActionUndo;

    private void ReplaceUndoable(SpellOverlayDefinition value)
    {
        var before = DraftLibrary();
        Replace(value);
        RecordActionUndo(before, DraftLibrary());
    }

    private static string PlacementKey(SpellWatch rule) => rule.ActionId ?? $"{rule.SpellId}:{rule.Target}";
    private static bool SameActionPositions(SpellOverlayDefinition first, SpellOverlayDefinition second) =>
        first.Spells.Select(PlacementKey).SequenceEqual(second.Spells.Select(PlacementKey)) &&
        ActionDocks.Items(first).Select(a => a.Key).SequenceEqual(ActionDocks.Items(second).Select(a => a.Key));

    private void RecordActionUndo(SpellOverlayLibrary before, SpellOverlayLibrary after)
    {
        var column = before.Overlays.Join(after.Overlays, b => b.Id, b => b.Id, (a, b) => (From: a, To: b))
            .FirstOrDefault(p => p.From != p.To && (!SameActionPositions(p.From, p.To) ||
                !SameDockGroups(p.From.DockGroups, p.To.DockGroups)));
        var dock = (before.Containers ?? []).Join(after.Containers ?? [], c => c.Id, c => c.Id, (a, b) => (From: a, To: b))
            .FirstOrDefault(p => p.From != p.To && !SameDockGroups(p.From.DockGroups, p.To.DockGroups));
        if (column.From == null && dock.From == null) return;
        var from = new ActionLayout(column.From, dock.From);
        var to = new ActionLayout(column.To, dock.To);
        string owner = column.From?.EditorName ?? dock.From!.Name;
        string hint = from.Count > to.Count ? $"Removed from {owner}. Saved actions kept." : $"Moved actions in {owner}.";
        lastRemoval = null;
        lastActionUndo = new(from, to, from.Buttons.Except(to.Buttons).ToArray(), hint);
        UpdateUndoPanel();
    }

    internal void ForgetActionUndo(string? deletedButtonId = null)
    {
        if (lastActionUndo == null || (deletedButtonId != null && !lastActionUndo.RemovedButtons.Contains(deletedButtonId))) return;
        lastActionUndo = null;
        UpdateUndoPanel();
    }

    private static SpellOverlayLibrary RestoreActionLayout(ActionUndo undo, SpellOverlayLibrary current)
    {
        static InvalidOperationException Changed() => new("The layout changed. Undo cannot replace newer placements.");
        var result = current;
        if (undo.Before.Column is { } old && undo.After.Column is { } expected)
        {
            var column = current.Overlays.FirstOrDefault(b => b.Id == expected.Id);
            bool restoreGroups = !SameDockGroups(old.DockGroups, expected.DockGroups);
            if (column == null || !SameActionPositions(column, expected) ||
                (restoreGroups && !SameDockGroups(column.DockGroups, expected.DockGroups))) throw Changed();

            // Surviving placements keep later local edits. A removed spell
            // inherits any later shared edits from its other placements.
            var remaining = column.Spells.ToDictionary(PlacementKey);
            SpellWatch RestoreSpell(SpellWatch placement)
            {
                if (remaining.TryGetValue(PlacementKey(placement), out var existing)) return existing;
                var linked = placement.ActionId is { } id
                    ? current.Overlays.SelectMany(b => b.Spells).FirstOrDefault(w => w.ActionId == id) : null;
                return linked == null ? placement : linked with
                { View = placement.View, ShowCompactName = placement.ShowCompactName };
            }
            var restored = column with
            {
                Spells = old.Spells.Select(RestoreSpell).ToArray(),
                DockGroups = restoreGroups ? old.DockGroups : column.DockGroups,
                ActionOrder = old.ActionOrder
            };
            result = result with { Overlays = current.Overlays.Select(b => b.Id == old.Id ? restored : b).ToArray() };
        }
        if (undo.Before.Dock is { } previous && undo.After.Dock is { } changed)
        {
            var dock = current.Containers?.FirstOrDefault(c => c.Id == changed.Id);
            if (dock == null || !SameDockGroups(dock.DockGroups, changed.DockGroups)) throw Changed();
            result = result with { Containers = current.Containers!.Select(c => c.Id == dock.Id
                ? c with { DockGroups = previous.DockGroups } : c).ToArray() };
        }
        result = ActionDocks.Compose(current, result);
        SpellOverlayStore.Validate(result);
        return result;
    }

    private void UndoAction(ActionUndo undo)
    {
        if (!LeaveAttached()) return;
        if (upgradeBlocked) throw new InvalidOperationException("Reopen Action Docks to finish upgrading your settings.");
        if (undo.RemovedButtons.Length > 0)
        {
            var buttons = review ? savedDockButtons : ReadDockButtons();
            if (undo.RemovedButtons.Except(buttons.Select(b => b.Value.Id)).Any())
                throw new InvalidOperationException("Undo needs a saved button that is no longer available.");
        }
        var restored = RestoreActionLayout(undo, DraftLibrary());
        // Publish the revised layout before replacing the active draft. A
        // failed revision check or write leaves both the draft and Undo intact.
        if (!review)
        {
            PersistLibrary(restored, savedBytes, includesDraft: true);
            savedRefreshPending = true;
            savedRefreshRetryMilliseconds = 500;
        }
        ForgetActionUndo();
        loading = true;
        try
        {
            if (undo.Before.Column is { } old)
            {
                int index = definitions.ToList().FindIndex(b => b.Id == old.Id);
                definitions[index] = restored.Overlays[index];
                if (selected?.Id == old.Id) OverlayList.SelectedItem = selected = definitions[index];
            }
            if (undo.Before.Dock is { } dock)
            {
                int index = containers.ToList().FindIndex(c => c.Id == dock.Id);
                containers[index] = restored.Containers![index];
            }
        }
        finally { loading = false; }
        if (selected == null && SelectedContainer != null) ShowContainerEditor(sharedGroupsSelected);
        else if (selected != null && selected.Id == undo.Before.Column?.Id) LoadEditor();
        else RefreshActionRows();
        if (review) Dirty();
        else FlushAutoSave();
    }
}
