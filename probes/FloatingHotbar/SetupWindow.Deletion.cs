using W = System.Windows;
using C = System.Windows.Controls;
namespace TeamBar;

public partial class SetupWindow
{
    internal Func<W.Window, DeleteRequest, bool> ConfirmDeletion = DeleteConfirmation.Ask;
    private void DeleteLibraryItem_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        e.Handled = true;
        if (sender is not C.Button { DataContext: { } item } || item is not (ButtonDraft or ButtonGroup)) return;
        string id = LibraryId(item);
        if (item is ButtonDraft saved && !review)
        {
            referenceCache = null;
            CheckDockPlacements(saved);
        }
        var places = item is ButtonDraft ? ActionReferences.GroupButton(CurrentTeam(), id) : [];
        var request = item is ButtonDraft button
            ? new DeleteRequest("Delete button?", button.ManagementName, DeleteButtonMessage(button, places))
            : new DeleteRequest("Delete button group?", ((ButtonGroup)item).ManagementName, "This removes the group. Its saved buttons remain in your library and in any other groups.");
        if (!ConfirmDeletion(this, request)) return;
        // Use the clicked entry's identity, not whichever row was selected.
        object? current = item is ButtonDraft ? standaloneDrafts.FirstOrDefault(b => b.Id == id) : groupDrafts.FirstOrDefault(g => g.Id == id);
        if (!ReferenceEquals(current, item)) return;
        if (current is ButtonDraft && !places.SequenceEqual(ActionReferences.GroupButton(CurrentTeam(), id)))
            throw new IOException("The button’s groups changed. Review its placements before deleting it.");
        ButtonList.SelectedItem = current;
        RemoveSelectedLibraryItem();
    });

    private static string DeleteButtonMessage(ButtonDraft button, string[] groups)
    {
        string message = "This deletes the saved button and any shortcuts to it.";
        if (button.Floating) message += " Its floating button will disappear.";
        if (groups.Length == 0) return message;
        string others = groups.Length > 2 ? $" and {groups.Length - 2} more" : "";
        return message + "\n\nIt will also be removed from " + string.Join(", ", groups.Take(2)) + others + ".";
    }

    private byte[]? CheckDockPlacements(ButtonDraft button)
    {
        if (ReferenceEditor is { } manager)
        {
            if (!manager.FlushAutoSave())
                throw new IOException("Finish saving your Action Docks before deleting this button.");
            RequireUnused(manager.ActionReferenceLibrary);
        }
        if (actionReferencePath is null) return null;
        var snapshot = SpellOverlayStore.Load(actionReferencePath);
        RequireUnused(snapshot.Library);
        return snapshot.Bytes;

        void RequireUnused(SpellOverlayLibrary library)
        {
            var locations = ActionReferences.DockButton(library, button.Id);
            if (locations.Length == 0) return;
            ButtonList.SelectedItem = button;
            ShowButtonReferences(library);
            string others = locations.Length > 1 ? $" and {locations.Length - 1} more" : "";
            throw new InvalidOperationException($"Remove this button in Action Docks before deleting it. It’s used in {locations[0]}{others}.");
        }
    }

    private void ArchiveButtonDefinition(ButtonDraft button)
    {
        if (button.SavedBytes is null) return;
        // Recheck after the dialog and keep the dock revision stable until
        // the button has been archived. A draft or another editor may now use it.
        byte[]? revision = CheckDockPlacements(button);
        if (actionReferencePath is null) Archive();
        else SpellOverlayStore.WithEditLock(actionReferencePath, revision, Archive);
        ReferenceEditor?.ForgetActionUndo(button.Id);

        bool Archive()
        {
            string path = StandaloneButtons.PathFor(profilePath, button.Id);
            StandaloneButtons.CheckUnchanged(path, button.SavedBytes);
            CheckFileUnchanged();
            if (changed) Save(includeClients: false);
            var original = CurrentTeam();
            if (original.Groups is not { } groups || !groups.Any(g => g.Buttons.Any(p => p.ButtonId == button.Id)))
            {
                StandaloneButtons.Remove(path, button.SavedBytes);
                return true;
            }
            var updated = groups.Select(g => g.Buttons.Any(p => p.ButtonId == button.Id)
                ? g with { Buttons = ButtonColumns.Remove(g.Buttons, button.Id, keepRows: g.Columns > 1) } : g).ToArray();
            var next = original with { Groups = updated };
            var nextBytes = TeamEditing.SaveChecked(profilePath, next, [], savedBytes);
            try { StandaloneButtons.Remove(path, button.SavedBytes); }
            catch
            {
                savedBytes = TeamEditing.SaveChecked(profilePath, original, [], nextBytes);
                throw;
            }
            team = next;
            savedBytes = nextBytes;
            for (int i = 0; i < updated.Length; i++)
                if (updated[i] != groups[i]) groupDrafts[i] = updated[i];
            return true;
        }
    }
}
