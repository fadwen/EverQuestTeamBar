namespace TeamBar;

// Keep saved state, UI switches and shortcut dispatch on the same rules.
internal static class PassThroughSettings
{
    internal static bool SameShortcut(ShortcutBinding[] bindings)
    {
        var keys = bindings.FirstOrDefault(b => b.Action == KeyboardShortcuts.Sharing);
        var mouse = bindings.FirstOrDefault(b => b.Action == KeyboardShortcuts.MouseSharing);
        return keys is not null && mouse is not null && SpellOverlayKey.Parse(keys.Chord) == SpellOverlayKey.Parse(mouse.Chord);
    }
    internal static UserSettings Normalize(UserSettings value)
    {
        bool linked = value.LinkPassThroughs || SameShortcut(value.KeyboardBindings);
        if (!linked) return value;
        // Never turn on another input channel merely by linking or loading mismatched settings.
        bool enabled = value.Sharing.Enabled && value.MouseSharing.Enabled;
        return value with { LinkPassThroughs = true, Sharing = value.Sharing with { Enabled = enabled },
            MouseSharing = value.MouseSharing with { Enabled = enabled } };
    }
    internal static UserSettings Keys(UserSettings value, KeySharing keys) => Normalize(value with
    { Sharing = keys, MouseSharing = value.LinkPassThroughs ? value.MouseSharing with { Enabled = keys.Enabled } : value.MouseSharing });
    internal static UserSettings Mouse(UserSettings value, MouseSharing mouse) => Normalize(value with
    { MouseSharing = mouse, Sharing = value.LinkPassThroughs ? value.Sharing with { Enabled = mouse.Enabled } : value.Sharing });
    internal static ShortcutBinding[] Triggers(ShortcutBinding[] bindings) => SameShortcut(bindings)
        ? bindings.Where(b => b.Action != KeyboardShortcuts.MouseSharing).ToArray() : bindings;
}
