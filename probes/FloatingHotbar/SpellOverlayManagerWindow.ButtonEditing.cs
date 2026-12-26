using W = System.Windows;

namespace TeamBar;

public partial class SpellOverlayManagerWindow
{
    internal Func<string> ButtonProfile = TeamBarApplication.DefaultProfile;

    private SpellOverlayWindow CreateFloatingOverlay(FloatingTheme theme) =>
        new(theme, SaveFloatingLayout, OpenFloatingContainerSettings) { ReorderActions = ReorderInlineActions, OpenButtonEditor = OpenFloatingButtonEditor, OpenSpellSettings = OpenPencilAbility,
            ContainerEditingChanged = ContainerEditingChanged, EditingGroup = PencilWindows,
            DragContainerBar = StartContainerBarDrag, RemoveContainerBar = RemoveFloatingContainerBar,
            BeginColumnWidth=BeginFloatingColumnWidth,MoveColumnWidth=MoveFloatingColumnWidth,EndColumnWidth=EndFloatingColumnWidth,
            ColumnLayoutChanged=RefreshColumnGesture, ReadDesktopAreas=()=>ReadDesktopAreas(), FocusCharacter=FocusCharacterWindow };

    private SpellOverlayWindow[] PencilWindows(SpellOverlayWindow? owner)
    {
        // The pencil and lock are shared by all character windows in one dock.
        var members = owner?.ButtonEditorOverlayId is { } id
            ? containers.FirstOrDefault(c => c.BarIds.Contains(id))?.BarIds ?? [id] : null;
        return floating.Where(pair => members == null || members.Contains(pair.Key))
            .Select(pair => pair.Value).ToArray();
    }

    private bool FlushPencilEdits(SpellOverlayWindow? owner = null) =>
        PencilWindows(owner).All(window => window.FlushButtonEditor());

    private void ReorderInlineActions(string id,string source,string destination)
    {
        if(!FlushAutoSave() || closed || review || !floating.TryGetValue(id,out var owner) || !owner.ContainerEditing) return;
        var bar=EditableBar(owner,id);
        int position=Array.FindIndex(ActionDocks.Items(bar),item=>item.Key==destination);
        var moved=ActionDocks.Move(bar,source,position);
        var next=savedLibrary with { Overlays=savedLibrary.Overlays.Select(b=>b.Id==id ? b with { ActionOrder=moved.ActionOrder } : b).ToArray() };
        var before = savedLibrary;
        PersistLibrary(next, savedBytes);
        RecordActionUndo(before, savedLibrary);
        RestoreSavedDraft(); ReconcileSaved();
    }

    private void OpenFloatingButtonEditor(SpellOverlayWindow owner, W.FrameworkElement anchor, SpellDockSide side,
        string? groupId, string? buttonId, int column, bool newColumn, int? row)
    {
        if (owner.ButtonEditorOverlayId is not { } overlayId) return;
        OpenActionPicker(owner,anchor,overlayId,side,groupId,buttonId,column,newColumn,row);
    }
    // The first shared placement creates the group in the same save as its button.
    private bool IsSharedDestination(string id, SpellDockSide side) =>
        selected is null && selectedEdge == side && dockContainerId == id &&
        SelectedContainer is { BarIds.Length: > 0 } dock && dock.Id == id;

    private void OpenActionPicker(SpellOverlayWindow? owner, W.FrameworkElement? anchor, string overlayId, SpellDockSide side,
        string? groupId,string? buttonId,int column,bool newColumn,int? row)
    {
        bool shared = owner is null && IsSharedDestination(overlayId, side);
        SpellOverlayDefinition? Bar() => shared ? null : review ? definitions.Single(d => d.Id == overlayId) : EditableBar(owner, overlayId);
        var bar = Bar();
        var profile = ButtonProfile();
        var team = review ? new TeamDefinition(1, [], [], []) : TeamEditing.Load(profile);
        var buttons = review ? savedDockButtons : ReadDockButtons();
        var theme = FloatingThemes.ForApplication(preferences.Load()).Selected;
        SpellDockGroup? TargetGroup()
        {
            var groups = (shared ? SelectedContainer?.DockGroups : Bar()?.DockGroups) ?? [];
            if (groupId is not null)
                return groups.SingleOrDefault(g => g.Id == groupId && g.Side == side)
                    ?? throw new InvalidDataException("That button group moved. Open it again.");
            if (groups.Any(g => g.Side == side && g.ButtonIds.Length > 0))
                throw new InvalidDataException("This side now has buttons. Choose a row or column in its group.");
            return groups.FirstOrDefault(g => g.Side == side);
        }
        var group = TargetGroup();

        (string ButtonId, SavedButton? Updated) Save(OverlayButtonAction action, SavedButton? source = null, StandaloneButton? draft = null, OverlayButtonView? view = null)
        {
            if (buttonId is null)
            {
                var current = TargetGroup();
                if (!SameColumnLayout(current, group))
                    throw new InvalidDataException("This group's layout changed. Choose the row or column again.");
            }
            return SaveOverlayButton(owner, overlayId, profile, new(action, side, group?.Id, source, draft,
                Column: column, PlacementId: buttonId, NewColumn: newColumn, Row: row, View: view, SharedDock: shared));
        }
        W.Window? modal=null;
        void Show(W.Window panel)
        {
            if (owner is not null) { owner.ShowButtonEditor(panel, anchor!, side); return; }
            var previous=modal;
            panel.Owner = previous ?? (W.Window?)settingsOwner ?? this;
            modal=panel;
            panel.WindowStartupLocation = W.WindowStartupLocation.CenterOwner;
            try { panel.ShowDialog(); } finally { modal=previous; }
        }
        Func<IReadOnlyDictionary<int,string>>? effects = side == SpellDockSide.Inline && bar != null ? () => ActionEffectNames(bar) : null;
        void ShowEditor(SavedButton? source, GroupCommand? preset = null)
        {
            var draft = PrepareButton(team, buttons, bar, source);
            if (preset is not null)
                draft = draft with { Label = preset.ButtonLabel, Icon = preset.ButtonIcon, Rules = [], GroupAction = preset.Trigger };
            string[] locations = source == null ? [] : ActionReferences.Button(savedLibrary, team, source.Value);
            OverlayButtonView? view = side == SpellDockSide.Inline && source != null
                ? group!.Layout.First(p => p.ButtonId == buttonId).View ?? source.Value.View : null;
            OverlayButtonView? changedView = null;
            string? created = null;
            void SaveDraft(StandaloneButton edited)
            {
                if (source == null) created = Save(OverlayButtonAction.Create, draft: edited).ButtonId;
                else source = Save(OverlayButtonAction.EditSynced, source, edited, changedView).Updated!;
            }
            Show(OverlayButtonEditor.CreateEditor(theme, draft, source is null, locations.Length,
                SaveDraft,
                remove: source is null ? null : () => Save(OverlayButtonAction.Remove, source),
                effects: effects,
                view: view, setView: value => changedView = value,
                advanced: source == null ? null : record => ShortcutOptions(profile, () => source, record),
                places: locations, detach: source == null ? null : () => Save(OverlayButtonAction.Detach, source), review: review));
            if (owner is null && source is null && created is not null)
                Act(() => SelectPlacedButton(overlayId, shared, group?.Id, created, side));
        }

        if (buttonId is null)
        {
            bool inline = side == SpellDockSide.Inline && bar != null;
            var title = inline ? bar!.CharacterPersona : SpellDockGroup.EdgeLabel(side, group?.Name);
            if (!inline && group != null) title += " · Column " + (column + 1);
            if (row is { } selectedRow) title += $", row {selectedRow + 1}";
            string[] included = inline
                ? (bar!.DockGroups ?? []).Where(g => g.Side == SpellDockSide.Inline).SelectMany(g => g.ButtonIds).ToArray()
                : group?.ButtonIds ?? [];
            void ConfigureButton(SavedButton button, bool alreadyHere)
            {
                string? placed = null;
                Show(OverlayButtonEditor.ConfigurePlacement(theme, PrepareButton(team, buttons, bar, button),
                    ActionReferences.Button(savedLibrary, team, button.Value), alreadyHere, effects, inline ? button.Value.View : null,
                    (copy, edited, size) => placed = Save(copy ? OverlayButtonAction.Copy : OverlayButtonAction.Link, button, edited, size).ButtonId, review));
                if (owner == null && placed != null)
                    Act(() => SelectPlacedButton(overlayId, shared, group?.Id, placed, side));
            }
            ShowAddPicker(owner == null ? null : Show, title, inline ? bar : null, team, buttons, included,
                ConfigureButton, preset => ShowEditor(null, preset));
            return;
        }
        if (group?.ButtonIds.Contains(buttonId) != true) throw new InvalidDataException("This placement has changed. Open it again.");
        var source = buttons.FirstOrDefault(b => b.Value.Id == buttonId);
        if (source is null)
            Show(OverlayButtonEditor.CreateMissing(theme, () => Save(OverlayButtonAction.Remove)));
        else ShowEditor(source);
    }

    private StandaloneButton PrepareButton(TeamDefinition team, SavedButton[] buttons, SpellOverlayDefinition? bar, SavedButton? source)
    {
        var recipientTeam = team;
        foreach (var saved in buttons)
            recipientTeam = TeamEditing.IncludeButtonRecipients(recipientTeam, saved.Value);
        recipientTeam = TeamEditing.MergeDetected(recipientTeam, detected);
        var defaultTarget = recipientTeam.Characters.FirstOrDefault(c => c.Name.Equals(bar?.Character, StringComparison.OrdinalIgnoreCase));
        return source is null
            ? new StandaloneButton(1, "new-button", "", recipientTeam.Characters, recipientTeam.Personas,
                defaultTarget is null ? [] : [new(new(CharacterId: defaultTarget.Id), "")], [], Floating: false)
                { AllowRepeat = false }
            : source.Value with { Characters = recipientTeam.Characters, Personas = recipientTeam.Personas };
    }

    private IReadOnlyDictionary<int,string> ActionEffectNames(SpellOverlayDefinition bar)
    {
        if(selected?.Id==bar.Id && spellNames.Count>0) return spellNames;
        var client=detected.FirstOrDefault(c=>c.Character.Name.Equals(bar.Character,StringComparison.OrdinalIgnoreCase));
        try { return ReadSpellNames(client).Names; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException)
        { return new Dictionary<int,string>(); }
    }

    private static bool SameColumnLayout(SpellDockGroup? current, SpellDockGroup? original) =>
        ReferenceEquals(current, original) || (current is not null && original is not null && current.HasSameColumnLayout(original));

    private static bool SameDockGroups(SpellDockGroup[]? draft, SpellDockGroup[]? saved)
    {
        if (ReferenceEquals(draft, saved)) return true;
        draft ??= [];
        saved ??= [];
        return draft.Length == saved.Length && draft.Zip(saved).All(pair =>
            ReferenceEquals(pair.First, pair.Second) || (pair.First.Name == pair.Second.Name
                && pair.First.Scale == pair.Second.Scale && pair.First.ButtonIds.SequenceEqual(pair.Second.ButtonIds)
                && pair.First.HasSameColumnLayout(pair.Second)));
    }

    private SpellOverlayDefinition EditableBar(SpellOverlayWindow? owner, string overlayId)
    {
        if (owner is null && !closed && !review && selected?.Id==overlayId && GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
            return SpellContainers.Editable(savedLibrary,overlayId);
        if (closed || review || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData) || owner is null || !owner.IsVisible || owner.ButtonEditorOverlayId != overlayId
            || !floating.TryGetValue(overlayId, out var active) || !ReferenceEquals(owner, active))
            throw new InvalidOperationException("Reopen the button editor on the active spell bar.");
        return SpellContainers.Editable(savedLibrary,overlayId);
    }

    private (string ButtonId, SavedButton? Updated) SaveOverlayButton(SpellOverlayWindow? owner, string overlayId, string profile, OverlayButtonChange change)
    {
        if (dirty && !FlushAutoSave()) throw new IOException("Finish saving dock settings before editing its buttons.");
        if (change.SharedDock)
        {
            // A free edge has no group to select until the first button is saved.
            bool validGroup = change.GroupId is null
                ? !DockContextGroups.Any(g => g.Side == change.Side)
                : SelectedDock?.Id == change.GroupId;
            if (owner != null || closed || review || !IsSharedDestination(overlayId, change.Side) ||
                !validGroup || !GameDataAccess.IsEnabled(MemoryFeature.SpellBarData))
                throw new InvalidOperationException("Reopen this button in its shared group.");
        }
        else
        {
            var bar = EditableBar(owner, overlayId);
            if (!SameDockGroups(SpellContainers.Editable(DraftLibrary(), overlayId).DockGroups, bar.DockGroups))
                throw new IOException("Finish the pending group changes in Settings, then reopen this button.");
        }
        var setup = TeamBarApplication.Current?.OpenSetupForProfile(profile);
        if (change.UpdatesSource && change.Source is { } source && setup?.HasPendingButtonEdit(source.Value.Id) == true)
            throw new InvalidOperationException("Finish the pending edits to this button in Settings before updating its shared shortcuts.");
        int index = change.SharedDock ? -1 : definitions.ToList().FindIndex(d => d.Id == overlayId);
        if (!change.SharedDock && index < 0) throw new IOException("Reopen this column to edit its buttons.");
        var before = savedLibrary;
        var result = PersistChange(() => SpellOverlayButtonEditing.Save(profile, path, savedLibrary, savedBytes, overlayId, change));
        savedBytes = result.Bytes; savedLibrary = result.Library;
        // Synced edits change only the button and optionally its inline size.
        // Rebuilding the container would close the active shared-edge editor.
        if (change.Action != OverlayButtonAction.EditSynced) RestoreContainers();
        if (change.Action == OverlayButtonAction.Remove) RecordActionUndo(before, savedLibrary);
        var latest = change.SharedDock || ReferenceEquals(before, savedLibrary) ? null : savedLibrary.Overlays.Single(d => d.Id == overlayId);
        // The edit is already on disk. Refresh the display if reconciliation fails.
        try
        {
            if (latest != null)
            {
                var editorDraft = definitions[index] with { DockGroups = latest.DockGroups, ActionOrder = latest.ActionOrder };
                loading = true;
                try
                {
                    definitions[index] = editorDraft;
                    if (selected?.Id == overlayId) { selected = editorDraft; OverlayList.SelectedItem = editorDraft; }
                }
                finally { loading = false; }
            }
            var allButtons = StandaloneButtons.Load(profile);
            var team = TeamEditing.Load(profile);
            dockReadGeneration++;
            savedDockButtons = allButtons;
            dockLibraryError = null;
            if (change.UpdatesSource || change.Action is OverlayButtonAction.Create or OverlayButtonAction.Copy or OverlayButtonAction.Detach)
            {
                setup?.ObserveSavedOverlayButton(allButtons.Single(b => b.Value.Id == result.ButtonId));
                AppInputSession.UpdateSavedConfiguration(profile, team, allButtons, preserveClearedHotkeys: true);
            }
            if (latest != null && selected?.Id == overlayId) LoadDockEditor();
            else RefreshDockButtonViews();
            if (!overlaysHidden)
            {
                RequestInputRosterRefresh();
                ReconcileSaved();
            }
        }
        catch (Exception error)
        {
            nextDiscovery = DateTime.MinValue;
            if (latest != null) applied = applied.Select(d => d.Id == overlayId ? latest : d).ToArray();
            Status("Button saved. Refreshing the display: " + error.Message, true);
        }
        return (result.ButtonId, result.Updated);
    }
}
