using W = System.Windows;

namespace TeamBar;

internal sealed partial class SpellOverlayWindow
{
    // Reuse the catalog and identity-checked observations from this window's
    // normal read. The settings screen may be looking at a different client.
    internal SpellNames? PencilCatalog;
    internal Action? RefreshPencilAbility;
}

public partial class SpellOverlayManagerWindow
{
    private void OpenPencilAbility(SpellOverlayWindow owner, W.FrameworkElement anchor, SpellWatch placed)
    {
        if (owner.ButtonEditorOverlayId is not { } id) return;
        if (!FlushAutoSave()) throw new InvalidOperationException("Resolve the unsaved dock changes first.");
        var column = EditableBar(owner, id);
        var basis = column.Spells.SingleOrDefault(w => PlacementKey(w) == PlacementKey(placed))
            ?? throw new InvalidOperationException("That action moved. Select it again.");
        var draft = basis;
        var panel = new AbilitySettingsPanel();
        var names = owner.PencilCatalog;
        var catalog = names == null ? null : CatalogFor(names);
        var locations = ActionReferences.Spell(savedLibrary, basis);
        var connection = ConnectionForColumn(column);
        AbilitySnapshot Abilities() => connection.Abilities ?? new([], "Checking this character’s abilities");
        SpellSearchChoice Choice(int number, string name, int? icon)
        {
            icon ??= names?.Records?.GetValueOrDefault(number)?.Icon;
            return new(number, name, icon, spellIcons.Get(icon));
        }
        void Diagnose()
        {
            var dock = savedLibrary.Containers?.FirstOrDefault(d => d.BarIds.Contains(id));
            var status = InspectSpell(column, dock, draft, connection, catalog);
            panel.SpellDiagnosis.Show(!status.Blocked && !draft.ShowCooldown ? null : status.Message,
                status.Blocked && status.Eligibility != ActionEligibility.DisplayOnly);
        }
        void Load(bool preserveRepeat = false)
        {
            int? icon = draft.IconId ?? (IsSpell(draft.Target) ? names?.Records?.GetValueOrDefault(draft.SpellId)?.Icon : null);
            panel.Load(column, draft, spellIcons.Get(icon, draft.Target),
                locations, catalog, Abilities(), a => Choice(a.SpellId, a.Name, a.IconId), preserveRepeat);
            Diagnose();
        }
        void Observe()
        {
            connection = ConnectionForColumn(column);
            if (names != owner.PencilCatalog)
            {
                names = owner.PencilCatalog;
                catalog = names == null ? null : CatalogFor(names);
                Load(preserveRepeat: true);
            }
            else
            {
                if (!panel.SlowTimerChoice.IsDropDownOpen) panel.ShowAbilityHint(Abilities());
                Diagnose();
            }
        }
        void Save()
        {
            if (draft == basis) return;
            SavePencilAbility(owner, id, basis, draft);
            owner.RetargetAbilityEditor(basis, draft);
            basis = draft;
        }
        void Detach()
        {
            var independent = ActionDocks.Identify(basis with { ActionId = null });
            SavePencilAbility(owner, id, basis, independent);
            owner.RetargetAbilityEditor(basis, independent);
            basis = draft = independent;
            locations = ActionReferences.Spell(savedLibrary, basis);
            Load();
        }

        panel.FindAlternatives = query => FindAlternativeSpells(names?.Names, query, Choice);
        panel.PreviewView.SelectedIndex = (int)draft.View;
        panel.PreviewView.SelectionChanged += (_, _) =>
        {
            if (panel.PreviewView.SelectedIndex >= 0)
                panel.Changed?.Invoke(draft with { View = (OverlayButtonView)panel.PreviewView.SelectedIndex }, false);
        };
        panel.Changed = (rule, preserveRepeat) =>
        {
            draft = rule;
            Load(preserveRepeat || panel.InvalidRepeat && rule.AllowRepeat && (rule.HasAction || rule.ManualKeyPending));
        };
        Load();
        var popup = OverlayButtonEditor.EditAbility(FloatingThemes.ForApplication(preferences.Load()).Selected,
            panel, Save, () => SavePencilAbility(owner, id, basis, null), Detach);
        popup.Closed += (_, _) => owner.RefreshPencilAbility -= Observe;
        owner.ShowButtonEditor(popup, anchor, SpellDockSide.Inline);
        if (popup.IsVisible) owner.RefreshPencilAbility += Observe;
    }

    private void SavePencilAbility(SpellOverlayWindow owner, string id, SpellWatch basis, SpellWatch? updated)
    {
        if (!FlushAutoSave()) throw new InvalidOperationException("Resolve the unsaved dock changes first.");
        // Validate the active owner, but never write the projected window's
        // geometry, other characters' controls or live inferred shortcuts.
        _ = EditableBar(owner, id);
        var before = savedLibrary;
        var bar = before.Overlays.Single(b => b.Id == id);
        int index = Array.FindIndex(bar.Spells, w => PlacementKey(w) == PlacementKey(basis));
        if (index < 0 || bar.Spells[index] != basis)
            throw new InvalidOperationException("This action changed elsewhere. Discard the pending edit and reopen the button.");
        var spells = bar.Spells.ToList();
        if (updated == null) spells.RemoveAt(index);
        else spells[index] = updated;
        var order = bar.ActionOrder;
        if (updated != null && updated.ActionId != basis.ActionId)
            order = order?.Select(k => k == "a:" + basis.ActionId ? "a:" + updated.ActionId : k).ToArray();
        var changed = bar with { Spells = spells.ToArray(), ActionOrder = order };
        var next = ActionDocks.Compose(before, before with
        {
            Overlays = before.Overlays.Select(b => b.Id == id ? changed : ActionDocks.Sync(b, changed)).ToArray()
        });
        PersistLibrary(next, savedBytes);
        if (updated == null) RecordActionUndo(before, next);
        savedRefreshPending = true;
        FlushAutoSave();
    }
}
