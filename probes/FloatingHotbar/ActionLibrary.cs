using W = System.Windows;
using C = System.Windows.Controls;

namespace TeamBar;

public partial class SetupWindow
{
    private void ActionLibrary_Click(object sender, W.RoutedEventArgs e) => Act(() =>
    {
        if (!FeatureEnabled(MemoryFeature.SpellBarData)) { OpenMemorySettings(); return; }
        if (review) { SpellOverlaysTab.IsChecked = true; return; }
        if (!FlushAutoSave()) return;
        (spellEditor ?? SpellOverlayManagerWindow.EnsureCurrent()).BrowseActions(this);
    });

    internal void NewSequenceAction(GroupCommand? command)
    {
        ShowStandaloneLibrary();
        AddLibraryButton(command);
    }
}

public partial class SpellOverlayManagerWindow
{
    internal void BrowseActions(SetupWindow owner)
    {
        try
        {
            PrepareActionLibrary();
            if (closed || !LeaveAttached() || !FlushAutoSave()) { owner.ShowSpellSettings(this); return; }
            var team = TeamEditing.Load(ButtonProfile());
            var window = OverlayButtonEditor.AddActions(FloatingThemes.ForApplication(preferences.Load()).Selected, "Action library");
            window.Owner = owner;
            window.WindowStartupLocation = W.WindowStartupLocation.CenterOwner;

            // Navigation is deferred until the modal picker releases the owner.
            Action? next = null;
            void Open(Action navigate) => window.SubmitPicker(() => next = navigate);
            var choices = SavedChoices(team, ReadDockButtons(), [], null,
                (button, _) => Open(() => owner.ShowStandaloneLibrary(button.Value.Id)),
                (spell, _) => Open(() => ManageAbility(owner, spell)));
            var source = selected;
            var picker = new AddActionPicker("", choices,
                command => Open(() => owner.NewSequenceAction(command)),
                definitions.Count == 0 ? null : (displayOnly, match) => Open(() =>
                {
                    owner.ShowSpellSettings(this);
                    if (source != null) StartAbility(source.Id, displayOnly, match, false);
                    else ChooseDestination(owner, null, displayOnly);
                }),
                query => source == null ? [] : FindAbilities(source, query), window.Close, manageLibrary: true);
            picker.RefreshSources(definitions.Count == 0 ? "Add a character column to create spells and AAs."
                : source == null ? "Choose a spell or AA to select its character column." : SourceHint(source.Id));
            window.HostPicker(picker);
            window.ShowDialog();
            next?.Invoke();
        }
        catch (Exception error)
        {
            W.MessageBox.Show(owner, error.Message, "Action library", W.MessageBoxButton.OK, W.MessageBoxImage.Warning);
        }
    }

    private void ManageAbility(SetupWindow owner, SpellWatch action)
    {
        owner.ShowSpellSettings(this);
        var placed = definitions.FirstOrDefault(b => b.Spells.Any(w => w.ActionId == action.ActionId));
        if (placed != null)
        {
            OpenColumnSpellSettings(placed.Id, action.SpellId, action.Target);
            RefreshActionRows();
        }
        else ChooseDestination(owner, action);
    }

    private void ChooseDestination(W.Window owner, SpellWatch? action, bool displayOnly = false)
    {
        var choices = new C.StackPanel { Margin = new(16) };
        var dialog = new W.Window
        {
            Title = action == null ? "New spell or AA" : "Place " + action.DisplayName,
            Owner = owner, Width = 420, SizeToContent = W.SizeToContent.Height,
            MaxHeight = W.SystemParameters.WorkArea.Height * .8, WindowStartupLocation = W.WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false, Content = new C.ScrollViewer { Content = choices, VerticalScrollBarVisibility = C.ScrollBarVisibility.Auto }
        };
        dialog.Resources.MergedDictionaries.Add(Resources);
        dialog.SetResourceReference(C.Control.BackgroundProperty, "Surface");
        dialog.SetResourceReference(C.Control.ForegroundProperty, "Text");
        var failure = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap, Visibility = W.Visibility.Collapsed, Margin = new(0,8,0,4) };
        failure.SetResourceReference(C.TextBlock.ForegroundProperty, "Error");
        W.Automation.AutomationProperties.SetLiveSetting(failure, W.Automation.AutomationLiveSetting.Polite);
        void Apply(Action operation)
        {
            try { operation(); dialog.Close(); }
            catch (Exception error) when (error is InvalidOperationException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                failure.Text = error.Message;
                failure.Visibility = W.Visibility.Visible;
                failure.BringIntoView();
            }
        }
        choices.Children.Add(new C.TextBlock
        {
            Text = definitions.Count == 0 ? "Add a character column before placing this action." : "Choose a character column",
            TextWrapping = W.TextWrapping.Wrap, Margin = new(0,0,0,12)
        });
        foreach (var bar in definitions)
        {
            string name = bar.EditorName + " · " + bar.CharacterPersona;
            var button = ContainerButton(name, () => Apply(() =>
            {
                if (action == null) StartAbility(bar.Id, displayOnly, null, false);
                else LinkAbility(bar.Id, action);
            }));
            if (action != null && PlacementProblem(bar, action) is { } problem)
            {
                button.IsEnabled = false;
                name += "\n" + problem;
                W.Automation.AutomationProperties.SetHelpText(button, problem);
            }
            button.Content = new C.TextBlock { Text = name, TextWrapping = W.TextWrapping.Wrap };
            choices.Children.Add(button);
        }
        if (action != null) choices.Children.Add(ContainerButton("Delete unused action…", () =>
        {
            if (!ConfirmOverlayDeletion(dialog, new("Delete unused action?", action.DisplayName, "This removes the saved spell or AA from the action library."))) return;
            Apply(() =>
            {
                if (!FlushAutoSave()) throw new IOException("Finish saving the dock before deleting this action.");
                if (definitions.Any(b => b.Spells.Any(w => w.ActionId == action.ActionId)))
                    throw new InvalidOperationException("This action is in use. Remove its placements first.");
                var next = savedLibrary with { ActionButtons = savedLibrary.ActionButtons!.Where(w => w.ActionId != action.ActionId).ToArray() };
                savedBytes = SpellOverlayStore.Save(path, next, savedBytes);
                savedLibrary = next;
                ForgetActionUndo();
            });
        }));
        choices.Children.Add(failure);
        var cancel = ContainerButton("Cancel", dialog.Close);
        cancel.IsCancel = true;
        choices.Children.Add(cancel);
        dialog.ShowDialog();
    }
}
