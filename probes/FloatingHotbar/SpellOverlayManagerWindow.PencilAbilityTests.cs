using W = System.Windows;
using C = System.Windows.Controls;
using I = System.Windows.Input;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private async Task TestPencilAbilitySettings(string id, Func<Task> draw, Action<bool, string> check, string? previewPath)
    {
        var original = savedLibrary;
        var column = original.Overlays.Single(b => b.Id == id);
        var other = original.Overlays.Single(b => b.Id != id);
        var spell = column.Spells[0];
        // The same numeric ID can belong to three distinct actions. Link just
        // the spell to the inactive persona so the test can check local size.
        var aa = ActionDocks.Identify(new(spell.SpellId, "Fixture AA", SpellTargetKind.AlternateAbility));
        var item = ActionDocks.Identify(new(spell.SpellId, "Fixture item", SpellTargetKind.Item));
        var fixture = ActionDocks.Compose(original, original with
        {
            Overlays = [column with { Spells = [.. column.Spells, aa, item], ActionOrder = null },
                other with { Spells = [spell], ActionOrder = null }]
        });
        async Task UseLibrary(SpellOverlayLibrary library)
        {
            PersistLibrary(library, savedBytes);
            RestoreSavedDraft();
            ReconcileSaved();
            await draw();
        }
        await UseLibrary(fixture);
        var bar = floating[id];
        bar.ToggleButtonEditing();
        await draw();
        (OverlayButtonEditor Editor, AbilitySettingsPanel Panel) Current(SpellWatch expected)
        {
            var editor = bar.OwnedWindows.OfType<OverlayButtonEditor>().Single(w => w.IsVisible);
            editor.UpdateLayout();
            var panel = OverlayTestControls(editor).OfType<AbilitySettingsPanel>().Single();
            check(!IsVisible && panel.IsVisible && panel.SelectedSpellName.Text == expected.Name &&
                bar.PencilMarksAbility(expected), $"The pencil highlights {expected.Name} and opens its settings without showing configuration.");
            check(bar.PencilGoldIsVisible(), $"The column paints a gold rim on {expected.Name} and connects it to the matching editor.");
            return (editor, panel);
        }
        bar.ClickPencilAbility(spell);
        var (popup, settings) = Current(spell);
        if (previewPath != null)
        {
            SpellOverlayWindow.SavePreview(popup, previewPath);
            SpellOverlayWindow.SavePreview((W.FrameworkElement)bar.Content, Path.ChangeExtension(previewPath, "source.png"));
        }
        settings.RecordSpellKey.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, settings.RecordSpellKey));
        check(popup.AbilityRecorder?.Current?.Button == settings.RecordSpellKey,
            "The floating spell shortcut recorder belongs to the pencil popup.");
        popup.AbilityRecorder!.Complete("Alt+6");
        settings.PreviewView.SelectedIndex = (int)OverlayButtonView.Compact;
        settings.ShowActionCooldown.IsChecked = false;
        settings.ShowActionCooldown.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent, settings.ShowActionCooldown));
        settings.SpellAlias.Text = "Pencil spell";
        check(!SpellOverlayWindow.PencilArrow(settings.SpellAlias, I.Key.Left) && popup.IsVisible,
            "Editing the spell alias retains caret navigation.");
        settings.SpellRepeatMinimum.Text = "0";
        check(SpellOverlayWindow.PencilArrow(popup.EditorDragHandle, I.Key.Down) && popup.IsVisible &&
            settings.InvalidRepeat && settings.SpellRepeatMinimum.Text == "0" && bar.PencilMarksAbility(spell),
            "An invalid spell repeat interval blocks arrow navigation and preserves the draft.");
        settings.SpellRepeatMinimum.Text = "1";
        var frame = bar.PencilBounds;
        check(SpellOverlayWindow.PencilArrow(popup.EditorDragHandle, I.Key.Down) && !popup.IsVisible,
            "Down saves the spell and skips its triggered effect rows.");
        await draw();
        Current(column.Spells[1]);
        check(bar.PencilBounds == frame, "Arrow selection preserves the spell settings frame through autosave and a live redraw.");
        var saved = SpellOverlayStore.Load(path).Library;
        var linked = saved.Overlays.SelectMany(b => b.Spells).Where(w => w.ActionId == spell.ActionId).ToArray();
        check(linked.Length == 2 && linked.All(w => w is { Alias: "Pencil spell", ClickKey: "Alt+6", ShowCooldown: false }) &&
            saved.Overlays.Single(b => b.Id == id).Spells[0].View == OverlayButtonView.Compact &&
            saved.Overlays.Single(b => b.Id == other.Id).Spells[0].View == spell.View,
            "The pencil saves shared spell behavior across linked columns and changes only the edited placement's size.");

        bar.ClickPencilAbility(aa);
        Current(aa).Panel.SpellAlias.Text = "Pencil AA";
        check(bar.PencilBounds == frame, "Clicking an AA from a spell keeps the settings frame in place.");
        bar.ClickPencilAbility(item);
        var (itemEditor, itemPanel) = Current(item);
        check(bar.PencilBounds == frame, "Clicking an item keeps the same frame while saving the AA.");
        itemPanel.SpellAlias.Text = "Pencil item";
        itemEditor.Close();
        await draw();
        var watches = SpellOverlayStore.Load(path).Library.Overlays.Single(b => b.Id == id).Spells;
        check(!IsVisible && !itemEditor.IsVisible && watches.Single(w => w.ActionId == aa.ActionId).Alias == "Pencil AA" &&
            watches.Single(w => w.ActionId == item.ActionId).Alias == "Pencil item" &&
            watches.Single(w => w.ActionId == spell.ActionId).Alias == "Pencil spell",
            "Switching and closing save the distinct AA, item and spell with matching numeric IDs.");
        bar.ToggleButtonEditing();
        await UseLibrary(original);
    }
}

internal sealed partial class SpellOverlayWindow
{
    internal System.Drawing.Rectangle PencilBounds => CurrentEditorPlacement()?.Bounds ??
        throw new InvalidOperationException("Cannot measure the open pencil editor.");

    internal bool PencilGoldIsVisible()
    {
        if (buttonEditor is not OverlayButtonEditor editor) throw new InvalidOperationException("No pencil editor is open.");
        UpdateLayout();
        editor.UpdateLayout();
        if (sourceOutline is not { Parent: C.Grid, IsHitTestVisible: false } mark || editorAnchor == null ||
            !OverlayButtonEditorTests.ShowsFavoriteGold(mark) || !OverlayButtonEditorTests.ShowsFavoriteGold(editor.EditorOutline))
            throw new InvalidOperationException("The pencil source or the editor is missing its gold outline.");
        var anchor = ButtonScreenBounds(editorAnchor);
        if (ButtonScreenBounds(mark) != anchor)
            throw new InvalidOperationException($"The pencil rim {ButtonScreenBounds(mark)} does not match the button {anchor}.");
        if (sourceConnector is not { Handle: var hwnd } || hwnd == 0 || (GetWindowLongPtrW(hwnd, -16).ToInt64() & 0x10000000) == 0)
            throw new InvalidOperationException($"No connector between the button {anchor} and the editor {ButtonScreenBounds(editor.EditorOutline)}.");

        // Sample the composited column, not the marker in isolation. An outline
        // underneath an opaque tile would still have the correct brush and bounds.
        var root = (W.FrameworkElement)Content;
        var bounds = mark.TransformToAncestor(root).TransformBounds(new W.Rect(mark.RenderSize));
        var image = SpellOverlayManagerWindow.Bitmap(root);
        int x0 = (int)Math.Round(bounds.Left), y0 = (int)Math.Round(bounds.Top);
        int width = (int)Math.Round(bounds.Right) - x0, height = (int)Math.Round(bounds.Bottom) - y0;
        if (width < 10 || height < 10 || x0 < 0 || y0 < 0 || x0 + width > image.PixelWidth || y0 + height > image.PixelHeight)
            throw new InvalidOperationException($"Pencil rim {bounds} outside the column {root.RenderSize}.");
        var pixels = new byte[width * height * 4];
        image.CopyPixels(new W.Int32Rect(x0, y0, width, height), pixels, width * 4, 0);
        bool Gold(int x, int y)
        {
            int i = 4 * (y * width + x);
            return pixels[i + 2] > 210 && pixels[i + 1] > 165 && pixels[i + 1] - pixels[i] > 45;
        }
        bool Edge(int top) => Enumerable.Range(width / 4, width / 2)
            .Count(x => Enumerable.Range(top, 4).Any(y => Gold(x, y))) >= width / 4;
        return Edge(0) && Edge(height - 4);
    }

    internal void ClickPencilAbility(SpellWatch watch)
    {
        var face = rows.Single(r => !r.Key.Item3 && r.Value.Border.Tag is SpellWatch w && w.ActionId == watch.ActionId).Value.Border;
        face.RaiseEvent(new I.MouseButtonEventArgs(I.Mouse.PrimaryDevice, 0, I.MouseButton.Left)
            { RoutedEvent = W.UIElement.MouseLeftButtonUpEvent });
    }

    internal bool PencilMarksAbility(SpellWatch watch) => editorAnchor is C.Border { Tag: SpellWatch current } face &&
        current.ActionId == watch.ActionId && sourceOutline != null && sourceOutline.Parent == face.Parent &&
        C.Grid.GetRow(sourceOutline) == C.Grid.GetRow(face) && C.Grid.GetColumn(sourceOutline) == C.Grid.GetColumn(face);
}
