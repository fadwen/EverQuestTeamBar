using W=System.Windows;
using C=System.Windows.Controls;
namespace TeamBar;

public partial class SetupWindow
{
    private void ActionLibrary_Click(object sender,W.RoutedEventArgs e)
    {
        try
        {
            if(!FeatureEnabled(MemoryFeature.SpellBarData)) { OpenMemorySettings(); return; }
            if(review) { SpellOverlaysTab.IsChecked=true; return; }
            FlushAutoSave();
            var manager=spellEditor ?? SpellOverlayManagerWindow.EnsureCurrent();
            manager.BrowseActions(this);
        }
        catch(Exception error) { Status(error.Message,true); }
    }
    internal void NewSequenceAction()
    {
        ShowStandaloneLibrary();
        AddButton_Click(this,new());
    }
}
public partial class SpellOverlayManagerWindow
{
    private string AbilityUsage(SpellWatch action)
    {
        var locations=definitions.Where(b=>b.Spells.Any(w=>w.ActionId==action.ActionId)).Select(b=>b.CharacterPersona).ToArray();
        return locations.Length==0 ? "Unplaced" : string.Join(", ",locations);
    }
    internal void BrowseActions(SetupWindow owner)
    {
        try
        {
            PrepareActionLibrary();
            if(closed || !FlushAutoSave()) { owner.ShowSpellSettings(this);return; }
            var theme=FloatingThemes.ForApplication(preferences.Load()).Selected;
            Action? next=null;
            void Open(SpellWatch? action)
            {
                owner.ShowSpellSettings(this);
                var placed=action is null ? null : definitions.FirstOrDefault(b=>b.Spells.Any(w=>w.ActionId==action.ActionId));
                if(placed is not null)
                {
                    OpenColumnSpellSettings(placed.Id,action!.SpellId,action.Target); RefreshActionRows(); return;
                }
                ShowBarEditor();
                if(action is null) { ShowAdd_Click(this,new()); return; }
                ChooseDestination(owner,action);
            }
            var picker=OverlayButtonEditor.CreatePicker(theme,ReadDockButtons(),[],b=>next=()=>owner.ShowStandaloneLibrary(b.Value.Id),
                ()=>next=owner.NewSequenceAction,"Action library",abilities:savedLibrary.ActionButtons??[],
                linkAbility:w=>next=()=>Open(w),newAbility:()=>next=()=>Open(null),usage:AbilityUsage);
            picker.Owner=owner;picker.WindowStartupLocation=W.WindowStartupLocation.CenterOwner;
            picker.ShowDialog();
            next?.Invoke();
        }
        catch(Exception error)
        {
            W.MessageBox.Show(owner,error.Message,"Action library",W.MessageBoxButton.OK,W.MessageBoxImage.Warning);
        }
    }
    private void ChooseDestination(W.Window owner,SpellWatch action)
    {
        var choices=new C.StackPanel { Margin=new(16) };
        var dialog=new W.Window { Title="Place "+action.DisplayName,Owner=owner,Width=420,SizeToContent=W.SizeToContent.Height,
            MaxHeight=W.SystemParameters.WorkArea.Height*.8,WindowStartupLocation=W.WindowStartupLocation.CenterOwner,
            ShowInTaskbar=false,Content=new C.ScrollViewer { Content=choices,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto } };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.SetResourceReference(C.Control.BackgroundProperty,"Surface");
        dialog.SetResourceReference(C.Control.ForegroundProperty,"Text");
        choices.Children.Add(new C.TextBlock { Text="Choose a character column",Margin=new(0,0,0,12) });
        foreach(var bar in definitions)
            choices.Children.Add(ContainerButton(bar.EditorName+" · "+bar.CharacterPersona,()=>{ dialog.Close(); LinkAbility(bar.Id,action); }));
        choices.Children.Add(ContainerButton("Delete unused action…",()=>
        {
            if(!ConfirmOverlayDeletion(dialog,new("Delete unused action?",action.DisplayName,"This removes the saved spell or AA from the action library."))) return;
            if(!FlushAutoSave() || definitions.Any(b=>b.Spells.Any(w=>w.ActionId==action.ActionId))) return;
            var next=savedLibrary with { ActionButtons=savedLibrary.ActionButtons!.Where(w=>w.ActionId!=action.ActionId).ToArray() };
            savedBytes=SpellOverlayStore.Save(path,next,savedBytes);savedLibrary=next;dialog.Close();
        }));
        dialog.ShowDialog();
    }
}
