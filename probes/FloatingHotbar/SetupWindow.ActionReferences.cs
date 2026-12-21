using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    // Only the normal settings host reads the installed library. Test windows
    // supply their own isolated path, and design reviews need no file access.
    private string? actionReferencePath;
    private (DateTime Updated, long Size, SpellOverlayLibrary Library)? referenceCache;
    private SpellOverlayManagerWindow? ReferenceEditor => spellEditor ??
        (SpellOverlayManagerWindow.CurrentManager is { } manager && manager.UsesActionLibrary(actionReferencePath)
            ? manager : null);

    private SpellOverlayLibrary ButtonReferenceLibrary()
    {
        if (ReferenceEditor is { } manager) return manager.ActionReferenceLibrary;
        if (actionReferencePath is null) return new(1, []);
        var file = new FileInfo(actionReferencePath);
        if (!file.Exists) { referenceCache = null; return new(1, []); }
        if (referenceCache is { } cache && cache.Updated == file.LastWriteTimeUtc && cache.Size == file.Length)
            return cache.Library;
        var library = SpellOverlayStore.Load(actionReferencePath).Library;
        referenceCache = (file.LastWriteTimeUtc, file.Length, library);
        return library;
    }

    private void ShowButtonReferences(SpellOverlayLibrary? latest = null)
    {
        ButtonUsage.Content = null;
        if (!IsStandalone || selected?.Document is not { } button) return;
        try
        {
            var locations = ActionReferences.Button(latest ?? ButtonReferenceLibrary(), CurrentTeam(), button with { Floating = selected.Floating });
            if (locations.Length == 0) return;
            var usage = ActionUsage.Locations(locations);
            if (locations.Length > 1) usage.Header = ActionReferences.Summary(locations) + " · Edits apply to all";
            usage.IsExpanded = latest is not null || locations.Length > 1;
            ButtonUsage.Content = usage;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            ButtonUsage.Content = new C.TextBlock { Text = "Couldn’t check saved placements. " + error.Message, TextWrapping = W.TextWrapping.Wrap };
        }
    }
}

public partial class SpellOverlayManagerWindow
{
    internal bool UsesActionLibrary(string? libraryPath) => string.Equals(path, libraryPath, StringComparison.OrdinalIgnoreCase);
    internal SpellOverlayLibrary ActionReferenceLibrary => dirty ? DraftLibrary() : savedLibrary;
}
