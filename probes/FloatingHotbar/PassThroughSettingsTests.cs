namespace TeamBar;

internal static class PassThroughSettingsTests
{
    internal static void Run(Action<bool,string> check)
    {
        string directory=Path.Combine(Path.GetTempPath(),"team-bar-pass-throughs-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach(IUserSettingsStore store in new IUserSettingsStore[] {new MemoryUserSettingsStore(),new LocalUserSettingsStore(Path.Combine(directory,"settings.json"))})
            {
                store.SaveSharing(new(){Enabled=true,Keys=["1"],Excluded=["Oak"]});
                store.SaveMouseSharing(new(){Excluded=["Elm"],ShowCursors=false});
                check(store.Load().Sharing.Enabled && !store.Load().MouseSharing.Enabled && !store.Load().LinkPassThroughs,
                    "Existing key and mouse settings stay independent by default.");
                store.SavePassThroughLink(true);
                check(store.Load() is {LinkPassThroughs:true,Sharing.Enabled:false,MouseSharing.Enabled:false},
                    "Linking mismatched states switches both off without starting new input.");
                store.SaveSharing(store.Load().Sharing with {Enabled=true});
                check(store.Load() is {Sharing.Enabled:true,MouseSharing.Enabled:true},"A linked key switch enables both channels.");
                store.SaveMouseSharing(store.Load().MouseSharing with {Enabled=false});
                check(store.Load() is {Sharing.Enabled:false,MouseSharing.Enabled:false},"Mouse stop disables both linked channels.");
                store.SaveMouseSharing(store.Load().MouseSharing with {Enabled=true});
                check(store.Load() is {Sharing.Enabled:true,MouseSharing.Enabled:true},"The linked mouse switch enables both channels.");
                store.SaveSharing(store.Load().Sharing with {Enabled=false});
                check(store.Load() is {Sharing.Enabled:false,MouseSharing.Enabled:false},"The linked key switch disables both channels.");
                store.SavePassThroughLink(false);
                store.SaveSharing(store.Load().Sharing with {Enabled=true});
                check(store.Load().Sharing.Enabled && !store.Load().MouseSharing.Enabled,"Unlinking restores independent switches.");
                var choices=KeyboardShortcuts.PageChoices;
                foreach(var action in new[]{KeyboardShortcuts.MouseSharing,KeyboardShortcuts.Sharing})
                    store.UpdateKeyboardBindings(b=>KeyboardShortcuts.Change(b,"fixture",new(action,"Ctrl+F8"),choices));
                var saved=store.Load();
                check(saved is {LinkPassThroughs:true,Sharing.Enabled:false,MouseSharing.Enabled:false},
                    "Assigning the same toggle chord links saved states, reconciling mismatches to off.");
                var triggers=PassThroughSettings.Triggers(saved.KeyboardBindings);
                check(triggers.Length==1 && KeySharing.Select(triggers,_=>true)?.Action==KeyboardShortcuts.Sharing,
                    "A shared chord resolves to one toggle even when the mouse binding was saved first.");
                store.SavePassThroughLink(false);
                check(store.Load().LinkPassThroughs,"Shared shortcuts cannot be unlinked into conflicting states.");
                store.UpdateKeyboardBindings(b=>KeyboardShortcuts.Change(b,"fixture",new(KeyboardShortcuts.MouseSharing,"Ctrl+F9"),choices));
                check(PassThroughSettings.Triggers(store.Load().KeyboardBindings).Length==2,"Different shortcuts remain available independently.");
                store.SavePassThroughLink(false);
                check(!store.Load().LinkPassThroughs && store.Load().Sharing.Keys.SequenceEqual(["1"]) &&
                    !store.Load().Sharing.Includes("Oak") && !store.Load().MouseSharing.Includes("Elm") && !store.Load().MouseSharing.ShowCursors,
                    "Unlinking preserves filters, character selections and receiving cursor preferences.");
                var custom=KeyboardShortcuts.Change(store.Load().KeyboardBindings,"fixture",new(KeyboardShortcuts.MouseSharing,"Ctrl+Alt+F11"),choices);
                check(custom.Any(b=>b.Action==KeyboardShortcuts.MouseSharing && b.Chord=="Ctrl+Alt+F11"),
                    "The former fixed stop chord is available as an explicitly configured toggle.");
                bool rejected=false;
                try {KeyboardShortcuts.Change(store.Load().KeyboardBindings,"fixture",new(KeyboardShortcuts.Overlays,"Ctrl+F8"),choices);}
                catch(InvalidDataException){rejected=true;}
                check(rejected,"Shared toggle support does not allow unrelated shortcut conflicts.");
            }
            var mouse=new ShortcutBinding(KeyboardShortcuts.MouseSharing,"Ctrl+F8");
            check(!new KeySharing().AllowsShortcut(mouse,ShortcutFocus.Chat) &&
                new KeySharing {AllowToggleInChat=true}.AllowsShortcut(mouse,ShortcutFocus.Chat),
                "Mouse toggles respect the common chat permission.");
        }
        finally {foreach(var file in Directory.GetFiles(directory))File.Delete(file);Directory.Delete(directory);}
    }
}
