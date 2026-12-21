using C = System.Windows.Controls;
using W = System.Windows;
using I = System.Windows.Input;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    private sealed record AttachedEdit(string Profile, string OwnerId, bool SharedDock, SpellDockGroup Group, SavedButton Source,
        OverlayButtonView? View, SequenceActionEditor Fields)
    {
        internal bool Pending { get; set; }
    }
    private AttachedEdit? attached;

    private void OpenAttached(SpellDockGroup group, string id)
    {
        CloseAddPicker();
        if (!LeaveAttached() || !FlushAutoSave()) return;
        bool inline = group.Side == SpellDockSide.Inline;
        bool shared = sharedGroupsSelected && selected == null;
        string ownerId = (shared ? SelectedContainer?.Id : selected?.Id)
            ?? throw new InvalidOperationException("Select a dock or column first.");
        var profile = ButtonProfile();
        var buttons = review ? savedDockButtons : ReadDockButtons();
        var source = buttons.FirstOrDefault(b => b.Value.Id == id);
        if (source == null)
        {
            if (review || shared) throw new InvalidDataException("Saved button unavailable. Remove it from its group to clear this placement.");
            OpenActionPicker(null, null, ownerId, group.Side, group.Id, id, 0, false, null);
            return;
        }
        var bar = shared ? null : SpellContainers.Editable(savedLibrary, ownerId);
        var team = review ? source.Value.AsTeam() : TeamEditing.Load(profile);
        var draft = PrepareButton(team, buttons, bar, source);
        var placement = group.Layout.Single(p => p.ButtonId == id);
        OverlayButtonView? view = inline ? placement.View ?? source.Value.View : null;
        CancelSpellRecording();
        SetAttachedError("");
        void Record(C.Button key, Action<string> save) => SpellRecorder.Start(key, save);
        void Icon(C.Button key, string? icon, Action<string?> save)
        {
            CancelAttachedRecording();
            OverlayButtonEditor.CreateIconPicker((W.Window?)settingsOwner ?? this, previewTheme, icon, save).ShowDialog();
        }
        var places = ActionReferences.Button(savedLibrary, team, source.Value);
        var fields = new SequenceActionEditor(draft, places.Length,
            Record, CancelAttachedRecording, SetAttachedError, Icon, () => EqIconArtwork.Shared,
            inline && bar != null ? () => ActionEffectNames(bar) : null, view, settingsOwner,
            places, () => FinishAttached(remove: false, detach: true));
        if (draft.CanRepeat) fields.Advanced = ShortcutOptions(profile, source, Record);
        attached = new(profile, ownerId, shared, group, source, view, fields);
        AttachedScroll.Content = fields;
        AttachedScroll.ScrollToHome();
        AttachedRemove.Visibility = inline || sharedGroupsSelected ? W.Visibility.Visible : W.Visibility.Collapsed;
        AttachedSave.Content = "Done";
        AttachedInspector.Visibility = W.Visibility.Visible;
        I.KeyboardNavigation.SetTabNavigation(Editor, I.KeyboardNavigationMode.None);
        I.KeyboardNavigation.SetTabNavigation(DockInspector, I.KeyboardNavigationMode.None);
        fields.Changed += () =>
        {
            if (attached?.Fields != fields) return;
            // Saving a shared action replaces all of its uses. Keep an incomplete
            // edit local until it can be validated and explicitly committed.
            attached.Pending = true;
            DockNavigation.IsEnabled = DockCommands.IsEnabled = PreviewPane.IsEnabled = false;
            AttachedRemove.IsEnabled = false;
            AttachedSave.Content = "Save";
        };
        RefreshAttachedSelection();
        RefreshActionDiagnosis();
    }

    private void RefreshAttachedSelection()
    {
        if (attached is not { } edit) return;
        bool shared = edit.SharedDock && sharedGroupsSelected && dockSelection == edit.Group.Id && SelectedContainer?.Id == edit.OwnerId;
        bool selectedHere = edit.Group.Side == SpellDockSide.Inline
            ? previewSelection?.Key == ActionDocks.ButtonKey(edit.Group.Id, edit.Source.Value.Id)
            : dockSelection == edit.Group.Id;
        if (!shared && (selected?.Id != edit.OwnerId || !selectedHere))
        {
            if (!edit.Pending) CloseAttached();
            return;
        }
        PreviewSelection.Text = "›  " + edit.Source.Value.ManagementName;
        PreviewSelection.ToolTip = PreviewSelection.Text;
        PreviewSelection.SetCurrentValue(W.UIElement.VisibilityProperty, W.Visibility.Visible);
    }

    private void SetAttachedError(string message)
    {
        AttachedError.Text = message;
        AttachedError.Visibility = message.Length == 0 ? W.Visibility.Collapsed : W.Visibility.Visible;
    }

    private void CancelAttachedRecording()
    {
        var recorder = settingsOwner?.KeyRecorder ?? standaloneRecorder;
        if (recorder?.Current is { } target && AttachedScroll.IsAncestorOf(target.Button)) recorder.Stop();
    }

    private bool LeaveAttached()
    {
        if (attached?.Pending == true)
        {
            SetAttachedError("Save or cancel this edit before switching actions.");
            return false;
        }
        CloseAttached();
        return true;
    }

    private void CloseAttached()
    {
        if (attached == null) return;
        CancelAttachedRecording();
        attached = null;
        ButtonDiagnosis.Show(null);
        RefreshActionDiagnosis();
        AttachedInspector.Visibility = W.Visibility.Collapsed;
        AttachedScroll.Content = null;
        DockNavigation.IsEnabled = DockCommands.IsEnabled = PreviewPane.IsEnabled = AttachedRemove.IsEnabled = true;
        Editor.ClearValue(I.KeyboardNavigation.TabNavigationProperty);
        DockInspector.ClearValue(I.KeyboardNavigation.TabNavigationProperty);
        PreviewSelection.GetBindingExpression(W.UIElement.VisibilityProperty)?.UpdateTarget();
    }

    private void SaveAttached_Click(object sender, W.RoutedEventArgs e) => FinishAttached(remove: false);
    private void RemoveAttached_Click(object sender, W.RoutedEventArgs e) => FinishAttached(remove: true);
    private void CancelAttached_Click(object sender, W.RoutedEventArgs e) => ReturnFromAttached();

    private void FinishAttached(bool remove, bool detach = false)
    {
        if (attached is not { } edit) return;
        try
        {
            if (remove || detach || edit.Pending)
            {
                var draft = remove ? null : edit.Fields.Capture();
                if (!review)
                {
                    var action = remove ? OverlayButtonAction.Remove : detach ? OverlayButtonAction.Detach : OverlayButtonAction.EditSynced;
                    string id = SaveOverlayButton(null, edit.OwnerId, edit.Profile, new(
                        action, edit.Group.Side, edit.Group.Id, edit.Source, draft, PlacementId: edit.Source.Value.Id,
                        View: remove ? null : edit.Fields.ViewChange(edit.View), SharedDock: edit.SharedDock));
                    if (detach)
                    {
                        CloseAttached();
                        Act(() => SelectPlacedButton(edit.OwnerId, edit.SharedDock, edit.Group.Id, id));
                        return;
                    }
                }
            }
            ReturnFromAttached();
        }
        catch (Exception error) { SetAttachedError(error.Message); }
    }

    private void ReturnFromAttached()
    {
        if (attached is not { } edit) return;
        CloseAttached();
        if (edit.SharedDock) OpenSharedGroups(edit.OwnerId);
        else if (edit.Group.Side == SpellDockSide.Inline) SelectPreviewColumn(edit.OwnerId);
    }

    private C.Expander ShortcutOptions(string profile, SavedButton source, Action<C.Button,Action<string>> record)
    {
        var rows = new C.StackPanel { Margin = new(0,8,0,0) };
        var options = new C.Expander { Header = "Advanced · Keyboard shortcuts", Content = rows, Margin = new(0,14,0,0) };
        options.SetResourceReference(C.Control.ForegroundProperty, "Text");
        var prefix = KeyboardShortcuts.ProfilePrefix(profile);
        var choices = KeyboardShortcuts.ButtonChoices(prefix, source.Value.Id, source.Value.ManagementName);
        var feedback = new C.TextBlock { TextWrapping = W.TextWrapping.Wrap };
        feedback.SetResourceReference(C.TextBlock.ForegroundProperty, "Muted");
        void Refresh()
        {
            var bindings = preferences.Load().KeyboardBindings;
            rows.Children.Clear();
            foreach (var choice in choices)
                SetupWindow.AddShortcutRow(rows, choice, bindings, key => record(key, chord => Save(choice, chord)), () => Save(choice, ""));
            rows.Children.Add(feedback);
        }
        void Save(ShortcutChoice choice, string chord)
        {
            try
            {
                if (!review) StandaloneButtons.CheckUnchanged(StandaloneButtons.PathFor(profile, source.Value.Id), source.Bytes);
                var labels = KeyboardShortcuts.PageChoices.Concat(choices).ToArray();
                preferences.UpdateKeyboardBindings(existing => KeyboardShortcuts.Change(existing, prefix, new(choice.Id, chord), labels));
                if (!review)
                {
                    var setup = settingsOwner ?? TeamBarApplication.Current?.OpenSetupForProfile(profile);
                    if (setup != null) setup.ReloadActionShortcuts();
                    else TeamBarApplication.Current?.ApplyPassThroughSettings(preferences.Load());
                }
                feedback.Text = "Shortcut saved.";
                Refresh();
            }
            catch (Exception error) { feedback.Text = error.Message; }
        }
        options.Expanded += (_, _) =>
        {
            try { feedback.Text = "Keyboard shortcuts save immediately."; Refresh(); }
            catch (Exception error) { feedback.Text = error.Message; rows.Children.Clear(); rows.Children.Add(feedback); }
        };
        return options;
    }
}
