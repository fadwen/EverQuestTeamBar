using W = System.Windows;

namespace TeamBar;

public partial class SetupWindow
{
    private void LoadButtonEffect()
    {
        var draft = selected;
        if (draft is null || draft.Document?.Preset != null)
        {
            ButtonEffect.Visibility = W.Visibility.Collapsed;
            return;
        }
        ButtonEffect.Visibility = W.Visibility.Visible;
        ButtonEffect.Load(draft.Document?.TrackedEffect, () => SpellNameCatalog.ReadForClient(
            clients.Select(c => c.Client).FirstOrDefault(c => c.ClientChannel == "Live")).Names, effect =>
        {
            if (loading || draft != selected) return;
            draft.Document = (draft.Document ?? DocumentFor(draft)) with { TrackedEffect = effect };
            MarkChanged();
        });
    }
}
