using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private sealed record ColumnRemoval(string DockId, string Id, int Index, string? Next);
    private ColumnRemoval? lastRemoval;
    internal Func<W.Window, DeleteRequest, bool> ConfirmColumnMove = DeleteConfirmation.Ask;

    private void CommitColumnWidth(string id, double width)
    {
        if (SelectedContainer?.BarIds.Contains(id) != true || !double.IsFinite(width)) return;
        var bar = definitions.Single(b => b.Id == id);
        int next = ResizedColumnWidth(0, width, false);
        if (bar.Width == next) return;
        CloseColumnTools();
        var changed = bar with { Width = next };
        if (selected?.Id == id) Replace(changed);
        else
        {
            loading = true;
            try { definitions[definitions.IndexOf(bar)] = changed; }
            finally { loading = false; }
            Dirty();
        }
        RefreshActionRows();
    }

    private void MoveContainerBar(string id, int offset)
    {
        if (SelectedContainer is { } dock) ReorderDockColumn(id, Array.IndexOf(dock.BarIds, id) + offset);
    }

    private void ReorderDockColumn(string id, int destinationIndex)
    {
        if (SelectedContainer is not { } dock) return;
        var ids = dock.BarIds.ToList();
        int old = ids.IndexOf(id);
        if (old < 0 || old == destinationIndex || destinationIndex < 0 || destinationIndex >= ids.Count) return;
        CloseColumnTools();
        ids.RemoveAt(old);
        ids.Insert(destinationIndex, id);
        ChangeContainer(dock with { BarIds = ids.ToArray() });
    }

    private void UpdateColumnCommands()
    {
        var dock = SelectedContainer;
        int index = dock is null || selected is null ? -1 : Array.IndexOf(dock.BarIds, selected.Id);
        PlacedTools.Visibility = UseDockNameplates.Visibility = index >= 0 ? W.Visibility.Visible : W.Visibility.Collapsed;
        MoveColumnLeft.IsEnabled = index > 0;
        MoveColumnRight.IsEnabled = index >= 0 && index + 1 < dock!.BarIds.Length;
    }

    private void MoveColumn_Click(object sender, W.RoutedEventArgs e)
    {
        if (selected is { } bar) MoveContainerBar(bar.Id, sender == MoveColumnLeft ? -1 : 1);
    }
    private void DetachColumn_Click(object sender, W.RoutedEventArgs e)
    {
        if (selected is { } bar) RemoveContainerBar(bar.Id);
    }

    private void RemoveContainerBar(string id)
    {
        if (SelectedContainer is not { } dock || !dock.BarIds.Contains(id)) return;
        RememberColumnRemoval(dock, id);
        ChangeContainer(dock with { BarIds = dock.BarIds.Where(b => b != id).ToArray() }, true);
    }
    private void RememberColumnRemoval(SpellBarContainer dock, string id)
    {
        int index = Array.IndexOf(dock.BarIds, id);
        lastActionUndo = null;
        lastRemoval = new(dock.Id, id, index, dock.BarIds.ElementAtOrDefault(index + 1));
    }
    private void UpdateUndoPanel()
    {
        if (undoPreviewFocus is { } pending && PreviewUndoRevision != null &&
            !ReferenceEquals(pending.Revision, PreviewUndoRevision)) undoPreviewFocus = null;
        if (lastActionUndo is { } action)
        {
            UndoHint.Text = action.Hint;
            UndoHint.ToolTip = UndoHint.Text;
            UndoPanel.Visibility = W.Visibility.Visible;
            return;
        }
        if (lastRemoval is { } entry && containers.FirstOrDefault(c => c.Id == entry.DockId) is { } dock
            && definitions.FirstOrDefault(b => b.Id == entry.Id) is { } removed && !containers.Any(c => c.BarIds.Contains(entry.Id)))
        {
            UndoHint.Text = $"Removed {removed.EditorName} from {dock.Name}. Saved column kept.";
            UndoHint.ToolTip = UndoHint.Text;
            UndoPanel.Visibility = W.Visibility.Visible;
            return;
        }
        lastRemoval = null;
        UndoPanel.Visibility = W.Visibility.Collapsed;
    }
    private void DismissUndo_Click(object sender, W.RoutedEventArgs e)
    {
        lastRemoval = null;
        lastActionUndo = null;
        undoPreviewFocus = null;
        UpdateUndoPanel();
    }
    private void UndoColumn_Click(object sender, W.RoutedEventArgs e)
    {
        UpdateUndoPanel();
        if (lastActionUndo is { } action)
        {
            Act(() => UndoAction(action));
            ReturnFromPreviewUndo(action);
            return;
        }
        if (lastRemoval is not { } entry) return;
        var dock = containers.Single(c => c.Id == entry.DockId);
        var ids = dock.BarIds.ToList();
        int next = entry.Next is null ? -1 : ids.IndexOf(entry.Next);
        ids.Insert(next >= 0 ? next : Math.Min(entry.Index, ids.Count), entry.Id);
        selectedContainerId = dock.Id;
        ChangeContainer(dock with { BarIds = ids.ToArray() }, true);
        ReturnFromPreviewUndo(entry);
    }

    // Use the source identified by the picker. A stale selection must never detach a different placement.
    private void PlaceColumn(SpellBarContainer destination, SpellOverlayDefinition bar, SpellBarContainer? sourceDock, bool create)
    {
        if (SelectedContainer?.Id != destination.Id || !ReferenceEquals(SelectedContainer, destination)
            || destination.BarIds.Contains(bar.Id) || !ReferenceEquals(sourceDock, containers.FirstOrDefault(c => c.BarIds.Contains(bar.Id)))
            || (create ? definitions.Any(b => b.Id == bar.Id) : !definitions.Contains(bar)))
            throw new InvalidOperationException("The column or dock has changed. Reopen Add column.");
        if (create && definitions.Count >= SpellOverlayStore.MaxOverlays)
            throw new InvalidOperationException($"Use up to {SpellOverlayStore.MaxOverlays} columns.");
        if (sourceDock is not null)
        {
            if (sourceDock.BarIds.Length == 1 && !ConfirmColumnMove((W.Window?)settingsOwner ?? this,
                new("Move the last column?", bar.EditorName, $"Moving it to {destination.Name} leaves {sourceDock.Name} empty. Choose Duplicate instead to keep both placements.", "move"))) return;
            if (SelectedContainer != destination || !containers.Contains(sourceDock) || !definitions.Contains(bar))
                throw new InvalidOperationException("The placement changed. Reopen Add column.");
            containers[containers.IndexOf(sourceDock)] = sourceDock with { BarIds = sourceDock.BarIds.Where(id => id != bar.Id).ToArray() };
        }
        if (create) definitions.Add(bar);
        ForgetActionUndo();
        CloseColumnTools();
        ChangeContainer(destination with { BarIds = [.. destination.BarIds, bar.Id] });
        SelectPreviewColumn(bar.Id);
        if (AddPreviewAction.IsVisible) AddPreviewAction.Focus();
    }
}
