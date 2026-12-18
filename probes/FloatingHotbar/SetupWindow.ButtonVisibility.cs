using C = System.Windows.Controls;
using W = System.Windows;
namespace TeamBar;

public partial class SetupWindow
{
    private string buttonVisibilityKey = "";
    private void LoadButtonVisibility()
    {
        var options = team.Characters.Select(c => new TargetSelector(CharacterId: c.Id))
            .Concat(team.Personas.Where(p => p.Class is not null).Select(p => new TargetSelector(PersonaId: p.Id)))
            .Concat(Identity.Classes.Select(c => new TargetSelector(Class: c)))
            .Concat(selected?.ShowFor ?? []).DistinctBy(TeamEditing.SelectorKey).ToArray();
        string key = (selected?.Id ?? "") + ":" + string.Join("|", options.Select(o => TeamEditing.SelectorKey(o) + ":" + TeamEditing.SelectorLabel(team,o)))
            + ":" + string.Join("|", (selected?.ShowFor ?? []).Select(TeamEditing.SelectorKey));
        if (key == buttonVisibilityKey) return;
        buttonVisibilityKey = key; ButtonVisibilityChoices.Children.Clear();
        if (selected is not { } draft) return;
        foreach (var option in options)
        {
            var control = new C.CheckBox { Content = TeamEditing.SelectorLabel(team, option),
                IsChecked = draft.ShowFor.Contains(option), Margin = new(0,3,0,3) };
            control.SetResourceReference(StyleProperty, "FloatingToggle");
            W.Automation.AutomationProperties.SetName(control, "Auto-show for " + control.Content);
            void Changed()
            {
                if (selected != draft) return;
                draft.ShowFor = control.IsChecked == true ? draft.ShowFor.Append(option).Distinct().ToArray() : draft.ShowFor.Where(o=>o!=option).ToArray();
                draft.PersonaSpecific = draft.ShowFor.Length > 0;
                MarkChanged();
            }
            control.Checked += (_,_) => Changed(); control.Unchecked += (_,_) => Changed();
            ButtonVisibilityChoices.Children.Add(control);
        }
    }
}
