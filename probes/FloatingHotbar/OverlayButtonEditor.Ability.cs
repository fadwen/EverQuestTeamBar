using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

internal partial class OverlayButtonEditor
{
    internal ShortcutRecorder? AbilityRecorder { get; private set; }

    internal static OverlayButtonEditor EditAbility(FloatingTheme theme, AbilitySettingsPanel settings,
        Action save, Action remove, Action detach)
    {
        var popup = new OverlayButtonEditor(theme, "Edit action", 490, shortcutEditor: true);
        settings.MaxHeight = popup.BodyScroll.MaxHeight;
        popup.Body.Children.Add(settings);
        settings.Recorder = () => popup.AbilityRecorder ??= new ShortcutRecorder(popup);
        settings.ReportProblem = popup.Error;
        settings.Remove = () => popup.Commit(remove);
        settings.Detach = () =>
        {
            if (!popup.FlushButtonEdit()) return;
            try { detach(); }
            catch (Exception error) { popup.Error(error.Message); }
        };
        var footer = new C.DockPanel { LastChildFill = false, Margin = new(0, 10, 0, 0) };
        var done = popup.AddDoneButton(footer);
        var changed = popup.EnableAutoSave(() =>
        {
            if (settings.InvalidRepeat)
                throw new InvalidDataException("Correct the repeat interval before switching buttons.");
            save();
        }, footer, done, settings.RemovePreviewAction);
        settings.RepeatEdited = changed;
        settings.Changed += (_, _) => changed();
        return popup;
    }
}
