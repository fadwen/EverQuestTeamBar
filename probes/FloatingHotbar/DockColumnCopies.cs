namespace TeamBar;

internal static class DockColumnCopies
{
    // Copy the saved column. The projected runtime column also contains its dock's shared controls.
    internal static SpellOverlayDefinition Duplicate(SpellOverlayDefinition original, string name)
    {
        if (name.Length > 60) throw new InvalidDataException("Use up to 60 characters for the column name.");

        // Groups are local to this column. Action IDs and saved button IDs remain linked.
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        SpellDockGroup CopyGroup(SpellDockGroup group)
        {
            string id = Guid.NewGuid().ToString("N");
            if (group.Side == SpellDockSide.Inline)
                foreach (string button in group.ButtonIds)
                    keys.Add(ActionDocks.ButtonKey(group.Id, button), ActionDocks.ButtonKey(id, button));
            return group with
            {
                Id = id, ButtonIds = [.. group.ButtonIds],
                Placements = group.Placements?.ToArray(), ColumnNames = group.ColumnNames?.ToArray()
            };
        }

        var groups = original.DockGroups?.Select(CopyGroup).ToArray();
        return original with
        {
            Id = Guid.NewGuid().ToString("N"), Name = name, ColumnGroup = null, ColumnOrder = 0,
            Screens = original.Screens?.ToArray(), VisibleClasses = original.VisibleClasses?.ToArray(),
            Spells = original.Spells.Select(w => w with
            {
                Alternatives = w.Alternatives?.ToArray(), HiddenEffects = w.HiddenEffects?.ToArray(),
                PersonaClasses = w.PersonaClasses?.ToArray()
            }).ToArray(),
            DockGroups = groups,
            ActionOrder = original.ActionOrder?.Select(key => keys.GetValueOrDefault(key, key)).ToArray()
        };
    }
}
