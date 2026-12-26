using W = System.Windows;

namespace TeamBar;

public partial class SetupWindow
{
    private void LoadButtonEffect()
    {
        var draft = selected;
        if (draft is null || draft.Document?.Preset != null)
        {
            ButtonReuse.Visibility = ButtonEffect.Visibility = W.Visibility.Collapsed;
            return;
        }
        ButtonReuse.Visibility = ButtonEffect.Visibility = W.Visibility.Visible;
        ButtonReuse.Load(draft.Document?.Cooldown, cooldown =>
        {
            if (loading || draft != selected) return;
            draft.Document = (draft.Document ?? DocumentFor(draft)) with { Cooldown = cooldown };
            MarkChanged();
        }, review);
        ButtonEffect.Load(draft.Document?.TrackedEffect, () => SpellNameCatalog.ReadForClient(
            clients.Select(c => c.Client).FirstOrDefault(c => c.ClientChannel == "Live")).Names, effect =>
        {
            if (loading || draft != selected) return;
            draft.Document = (draft.Document ?? DocumentFor(draft)) with { TrackedEffect = effect };
            MarkChanged();
        });
    }
}
