using TeamBar;

internal static class GroupCommandTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        var leader = new DetectedClient(1, 1, 1, 0, new("Oak", 2, 130));
        var first = new DetectedClient(2, 2, 2, 0, new("Elm", 10, 130));
        var second = new DetectedClient(3, 3, 3, 0, new("Ash", 16, 130));
        var foreground = new FloatingWorkspace.SenderWindow(1, 1, 1, true);
        var child = foreground with { Active = 43 };
        DetectedClient[] connected = [first, second, leader];
        check(foreground.Resolve(connected, 1, true).Leader == leader && child.Resolve(connected, 43, true).Leader == leader &&
            child.Resolve(connected, 43, false).Leader == leader, "A verified active EQ window or its child identifies the sender regardless of roster order.");
        check(child.Resolve(connected, 1, true).Problem!.Contains("Focus changed") &&
            (child with { Owner = 2 }).Resolve(connected, 43, true).Leader == null &&
            (child with { Root = 43 }).Resolve(connected, 43, true).Problem!.Contains("dialogs"),
            "A different foreground, a different process or a separate window in the same process cannot claim the leader.");
        check((foreground with { Owner = (uint)Environment.ProcessId }).Resolve(connected, 1, true).Problem!.Contains("Team Bar") &&
            (foreground with { Owner = 0 }).Resolve(connected, 1, true).Leader == null &&
            foreground.Resolve([first,second], 1, true).Problem!.Contains("isn’t connected") &&
            (foreground with { IsGame = false }).Resolve([first,second], 1, true).Problem!.Contains("Another app"),
            "Team Bar, unavailable focus, an unenrolled EQ window and another app have distinct sender checks.");
        check(foreground.Resolve([leader,leader,first], 1, true).Leader == null &&
            foreground.Resolve([leader, first with { UserAssigned = true }], 1, true).Problem!.Contains("another") &&
            foreground.Resolve([leader with { ClientChannel = "Beta" }, first], 1, true).Leader == null &&
            foreground.Resolve([leader with { UserAssigned = true }, first], 1, true).Leader == null &&
            foreground.Resolve([leader with { UserAssigned = true }, first], 1, false).Leader != null,
            "Group commands require a unique verified Live leader and another verified client. Explicit assignments still support ordinary sequences.");
        PartyMember oak = new("Oak", 23), elm = new("Elm", 24), ash = new("Ash", 25);
        var target = new ObservedTarget(23, oak.Name, 130, 0, "Player");
        var zone = new ObservedZone(5, "forest", "Forest");
        var source = new GroupSnapshot(zone, oak, [elm, ash], null);
        var left = new GroupSnapshot(zone, elm, [ash, oak], null);
        var right = new GroupSnapshot(zone, ash, [oak, elm], null);
        ShortcutBinding[] keys = [];
        foreach (string name in new[] { "Elm", "Ash" })
            keys = KeyboardShortcuts.Change(keys, "", new(GroupCommand.Follow.KeyId(name, null), "Ctrl+Shift+T"), []);
        keys = KeyboardShortcuts.Change(keys, "", new(GroupCommand.Follow.KeyId("Elm", "Shaman"), "Alt+1"), []);
        keys = KeyboardShortcuts.Change(keys, "", new(GroupCommand.Follow.Trigger, "Alt+F"), []);
        check(keys.Length == 4, "Follow assignments can share a key independently of the global trigger.");
        var sent = new List<RoutedTap[]>();
        int reads = 0;
        GroupSnapshot Capture(DetectedClient client)
        {
            if (client == leader) { reads++; return source; }
            if (client == first) return reads >= 3 ? left with { Target = target } : left;
            return reads >= 2 ? right with { Target = target } : right;
        }
        Task<bool> Send(RoutedTap[] taps, long observed) { sent.Add(taps); return Task.FromResult(true); }
        string SlotKey(DetectedClient _, int slot) => GroupTargetReader.PartyKey([], slot);
        var result = await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first, second], keys, Capture, SlotKey, Send, () => true, default);
        check(result.Contains("2 of 2") && sent.Count == 3 &&
            sent[0] is [{ ProcessId: 2, Key: "F3" }, { ProcessId: 3, Key: "F2" }] &&
            sent[1] is [{ ProcessId: 3, Modifiers: 3 }] && sent[2] is [{ ProcessId: 2, Modifiers: 4 }],
            "Mixed party orders use independent F keys, wait for the correct spawn and send each hotbutton once.");
        sent.Clear();
        await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first, second], keys,
            c => c == leader ? source : c == first ? left with { Target = target } : right with { Zone = zone with { Id = 6 } },
            SlotKey, Send, () => true, default);
        check(sent.Count == 1 && sent[0] is [{ ProcessId: 2, Key: "Alt+1" }],
            "Already targeted leaders skip selection and other zones receive no key.");
        sent.Clear();
        await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first, second], keys,
            c => c == leader ? source : c == first ? left with { Target = target with { RawType = 1 } }
                : right with { Members = [elm] }, SlotKey, Send, () => true, default);
        check(sent.Count == 1 && sent[0] is [{ ProcessId: 2, Key: "F3" }],
            "A missing group member receives nothing and a persistent non-player target times out without Follow.");
        sent.Clear();
        await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first], keys, c => c == leader ? source :
            sent.Count == 0 ? left : left with { Members = [oak, ash], Target = target }, SlotKey, Send, () => true, default);
        check(sent.Count == 1 && sent[0][0].Key == "F3", "Group reordering cancels the unconfirmed step.");
        sent.Clear();
        await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first], keys, c => c == leader ? source : left,
            (_, slot) => GroupTargetReader.PartyKey(["[KeyMaps]", "KEYMAPPING_PARTY2_1=0"], slot), Send, () => true, default);
        check(sent.Count == 0, "An unbound party key blocks the targeting action.");

        var last = new GroupHotbutton.SavedBindings([], ["[KeyMaps]", "KEYMAPPING_TOGGLETWOTARGETS_1=44"]);
        check(last.LastTargetKey() == "Z", "Read the saved Toggle Last Two Targets binding.");
        check((last with { Character = ["[KeyMaps]", "KEYMAPPING_TOGGLETWOTARGETS_1=0", "KEYMAPPING_TOGGLETWOTARGETS_2=1610612756"] }).LastTargetKey() == "Ctrl+Shift+T",
            "A persona can clear the primary and bind an alternate toggle.");
        check((last with { Character = ["[KeyMaps]", "KEYMAPPING_HOT1_1_1=44"] }).LastTargetKey() is null &&
            (last with { Problem = "ambiguous" }).LastTargetKey() is null, "Only unique, unambiguous saved toggle keys are eligible.");
        var prior = target with { RawType = 1, SpawnId = 90, Name = "Wolf" };
        int partyChecks = 0, followChecks = 0;
        GroupSnapshot ReadDuringHold(DetectedClient client)
        {
            if (client == leader) return source;
            var taps = sent.SelectMany(batch => batch).Where(t => t.ProcessId == client.ProcessId);
            bool selected = taps.Any(t => t.Key is "F2" or "F3") && !taps.Any(t => t.Key == "Z");
            return (client == first ? left : right) with { Target = selected ? target : prior };
        }
        result = await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first, second], keys,
            ReadDuringHold, SlotKey, Send, () => true, default, _ => "Z", inputBlock: (client, tap) =>
            {
                if (client != first) return null;
                if (tap.Key == "F3" && ++partyChecks <= 2 || tap.Key == "Alt+1" && ++followChecks == 1) return "held key";
                return tap.Key == "Z" ? "toggle held" : null;
            });
        check(sent.SelectMany(b => b).ToArray() is
            [{ ProcessId: 3, Key: "F2" }, { ProcessId: 3, Key: "Ctrl+Shift+T" },
             { ProcessId: 2, Key: "F3" }, { ProcessId: 2, Key: "Alt+1" }, { ProcessId: 3, Key: "Z" }] &&
            partyChecks == 3 && followChecks == 2 && result.Contains("2 of 2") && result.Contains("Elm · Restore skipped · toggle held"),
            "Blocked selection and Follow keys wait independently. Only the unblocked previous-target toggle is sent.");
        foreach (var mode in new[] { "restore", "already", "changed", "disbanded", "missing", "rebound", "empty", "unconfirmed" })
        {
            sent.Clear();
            int calls = 0;
            GroupSnapshot Read(DetectedClient client)
            {
                if (client == leader) return mode == "disbanded" && sent.Count >= 2 ? source with { Members = [] } : source;
                return left with { Target = sent.Count switch
                {
                    0 when mode == "empty" => null,
                    0 when mode != "already" => prior,
                    2 when mode == "changed" => prior with { SpawnId = 91 },
                    3 when mode != "unconfirmed" => prior,
                    _ => target
                }};
            }
            result = await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first], keys,
                Read, SlotKey, Send, () => true, default, _ => mode == "missing" ? null : ++calls > 1 && mode == "rebound" ? "Y" : "Z");
            string[] expected = mode switch
            {
                "already" => ["Alt+1"],
                "restore" or "unconfirmed" => ["F3","Alt+1","Z"],
                _ => ["F3","Alt+1"]
            };
            check(sent.SelectMany(b => b).Select(t => t.Key).SequenceEqual(expected) &&
                result.Contains("unconfirmed") == (mode == "unconfirmed"), "Follow restoration · " + mode);
        }
        var preset = new StandaloneButton(1, "group", "Follow me", [], [], [], []) { GroupAction = GroupCommand.Follow.Trigger };
        StandaloneButtons.Validate(preset);
        var auto = preset with { GroupAction = GroupCommand.Assist.Trigger };
        StandaloneButton inviteButton = preset with { GroupAction = GroupCommand.Invite.Trigger };
        StandaloneButtons.Validate(inviteButton);
        check(auto.CanRepeat && !preset.CanRepeat && !inviteButton.CanRepeat, "Only Assist repeats. Follow and Invite always run once.");
        DetectedClient[] members = [leader, first, second];
        var fixedAssist = auto with { RepeatAssistLeader = first.Character.Name.ToUpperInvariant() };
        check(foreground.ResolveGroup(members, 1, fixedAssist, true).Leader == first &&
            foreground.ResolveGroup(members, 1, fixedAssist, false).Leader == leader &&
            foreground.ResolveGroup(members, 1, auto, true).Leader == leader,
            "Only repeated Assist can use a fixed leader. Manual Assist and existing repeats start from the active EQ window.");
        var changedPersona = first with { Character = first.Character with { ClassId = 7 } };
        check(child.ResolveGroup([leader, changedPersona], 43, fixedAssist, true).Leader == changedPersona &&
            child.ResolveGroup(members, 1, fixedAssist, true).Leader == null &&
            foreground.ResolveGroup([first, second], 1, fixedAssist, true).Leader == null,
            "A named leader works across personas and still requires a verified initiating EQ window with stable focus.");
        check(foreground.ResolveGroup([leader,second], 1, fixedAssist, true).Problem!.Contains(fixedAssist.RepeatAssistLeader) &&
            foreground.ResolveGroup([leader,first,first with { ProcessId = 4, Window = 4 }], 1, fixedAssist, true).Leader == null &&
            foreground.ResolveGroup([leader,first with { UserAssigned = true },second], 1, fixedAssist, true).Leader == null &&
            foreground.ResolveGroup([leader,first with { ClientChannel = "Beta" },second], 1, fixedAssist, true).Leader == null,
            "An offline, duplicated, unverified or Beta leader never falls back to the active character.");
        check(TeamBarApplication.AssistRecipients(members, first,
            fixedAssist with { RepeatAssistCharacters = [leader.Character.Name] }).SequenceEqual([leader, first]),
            "A fixed leader is observed even outside the recipient list, and the initiating character can receive Assist.");
        await TestPageRouting(check, members, source, left, right, target);
        await GroupTypingTests.Run(check, members, source, left, right, target, prior);
        check(TeamBarApplication.AssistRecipients(members, leader, auto).SequenceEqual(members) &&
            TeamBarApplication.AssistRecipients(members, leader, auto with { RepeatAssistCharacters = [first.Character.Name.ToUpperInvariant()] }).SequenceEqual([leader, first]) &&
            TeamBarApplication.AssistRecipients(members, leader, auto with { RepeatAssistCharacters = [] }).SequenceEqual([leader]),
            "Assist repeats default to all, keep the leader for target observation and exclude unchecked characters.");
        var savedPreset = new SavedButton("", preset, [1,2]);
        check(SpellDockRules.Describe("group", [savedPreset], [leader,first]).SingleClick &&
            !FloatingPainter.ActionHint(StandaloneButtons.Display(preset,[leader,first])).Contains("repeat") &&
            StandaloneButtons.Resolve(preset,[leader,first]).All(t=>t.GroupAction == GroupCommand.Follow.Trigger && t.Scan==0),
            "Follow describes the roster without fabricating a physical key or advertising a repeat.");
        var step = new RoutedTap(2,"elm","Elm","Target Oak",0) { TargetMember = "Oak" };
        var select = MemberTarget.Evaluate(step,left,null,0,slot=>SlotKey(first,slot));
        check(select.Select?.Key=="F3" && MemberTarget.Evaluate(step,right,null,0,slot=>SlotKey(second,slot)).Select?.Key=="F2",
            "Named group steps resolve independently for each recipient.");
        check(MemberTarget.Evaluate(step,left with { Target=target },null,0,_=>throw new Exception()).Confirmed &&
            MemberTarget.Evaluate(step,left with { Target=target with { RawType=1 } },select.Expected,100,_=>throw new Exception()).Select is null &&
            MemberTarget.Evaluate(step,left,select.Expected,1000,_=>throw new Exception()).Error is not null,
            "Existing targets skip F keys. Pending targets poll only once per read and time out without replay.");
        check(MemberTarget.Evaluate(step,left with { Members=[oak,ash] },select.Expected,100,_=>throw new Exception()).Error is not null &&
            MemberTarget.Evaluate(step,left with { Members=[oak with { SpawnId=0 }] },null,0,_=>throw new Exception()).Error is not null,
            "Changed slots and unavailable spawns stop the named step.");
        sent.Clear();

        string[] social = ["[Socials]", "Page9Button1Name=Go", "Page9Button1Line1= /FOLLOW ",
            "[HotButtons4]", "Page1Button1=E96,@-1,0000000000000000,0,Go,"];
        string[] map = ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=1610612757"];
        string[] unbound = ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=0"];
        string[] personal = [.. social, "[KeyMaps]", "KEYMAPPING_HOT4_1_1=1610612756"];
        check(GroupHotbutton.Resolve(GroupCommand.Follow, personal, unbound).Key == "Ctrl+Shift+T" &&
              GroupHotbutton.Resolve(GroupCommand.Follow, personal, map).Key == "Ctrl+Shift+T" &&
              GroupHotbutton.Resolve(GroupCommand.Follow, personal, [.. map, "KEYMAPPING_HOT7_5_1=1610612756"]).Key is null &&
              GroupHotbutton.Resolve(GroupCommand.Follow, [.. personal, "KEYMAPPING_HOT7_5_1=0"],
                  [.. map, "KEYMAPPING_HOT7_5_1=1610612756"]).Key == "Ctrl+Shift+T",
              "Persona mappings replace disabled or stale installation keys before checking multibinds.");
        check(GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, .. unbound], map).Key is null &&
              GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, .. unbound], [.. map, "KEYMAPPING_HOT4_1_2=268435491"]).Key == "Alt+H" &&
              GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, "[Other]", "KEYMAPPING_HOT4_1_1=0"], map).Key == "Ctrl+Shift+Y",
              "An explicit persona unbind clears only that key, leaving unspecified alternates intact.");
        check(GroupTargetReader.PartyKey(["[KeyMaps]", "KEYMAPPING_PARTY1_1=0"], 1,
                  ["[KeyMaps]", "KEYMAPPING_PARTY1_1=60"]) == "F2",
              "A persona’s restored F2 binding takes precedence over a disabled installation mapping.");
        check(GroupHotbutton.Resolve(GroupCommand.Follow, social, map).Key == "Ctrl+Shift+Y" &&
            GroupHotbutton.Resolve(GroupCommand.Follow, social, ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=0","KEYMAPPING_HOT4_1_2=268435491"]).Key == "Alt+H",
            "A single generic social resolves to its primary or alternate saved EQ chord.");
        foreach (var change in new[] { "Page9Button1Line1=/follow Elm", "Page9Button1Line1=/say /follow" })
            check(GroupHotbutton.Resolve(GroupCommand.Follow, [.. social[..2], .. change.Split('\n'), .. social[3..]], map).Key is null,
                "Named commands and chat mentioning /follow do not select the current leader.");
        string[] multi = ["[HotButtons11]", "Page3Button12=E17,@-1,0000000000000000,0,Travel,",
            "[Socials]", "Page2Button6Name=Move", "Page2Button6Line1=/stand", "Page2Button6Line4= /FoLlOw "];
        string[] mapped = [.. map, "KEYMAPPING_HOT11_12_2=268435491"];
        var found = GroupHotbutton.Resolve(GroupCommand.Follow, multi, mapped);
        check(found.Key == "Alt+H" && found.Detail.Contains("Hotbar 11, page 3, button 12") &&
              found.Detail.Contains("entire social"),
              "A renamed hotbutton on a different bar and page resolves a standalone /follow on line four.");
        check(GroupHotbutton.Resolve(GroupCommand.Follow, [.. multi, .. social], mapped).Key == "Ctrl+Shift+Y" &&
              GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, .. multi], mapped).Key == "Ctrl+Shift+Y" &&
              GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, .. multi], ["[KeyMaps]", mapped[2]]).Key == "Alt+H",
              "A usable plain Follow wins regardless of order. An unbound one allows the combined social.");
        check(GroupHotbutton.Resolve(GroupCommand.Follow, [.. multi, "[HotButtons]", "Page2Button5=E17,@-1,0000000000000000,0,Move,"],
                  [.. mapped, "KEYMAPPING_HOT1_5_1=1610612756"]).Key is null &&
              GroupHotbutton.Resolve(GroupCommand.Follow, [.. multi, "Page2Button6Line3=/sit"], mapped) != found,
              "Equally ranked options remain ambiguous and editing other lines invalidates an earlier selection.");
        check(GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, "Page2Button1=E700,@-1,0000000000000000,0,,"], map).Key is null &&
              GroupHotbutton.Resolve(GroupCommand.Follow, social, [.. map, "KEYMAPPING_HOT7_5_1=1610612757"]).Key is null &&
              GroupHotbutton.Resolve(GroupCommand.Follow, social, ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=60"]).Key is null &&
              GroupHotbutton.Resolve(GroupCommand.Follow, social, ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=0"]).Key is null,
              "Ambiguous pages, shared keys, party keys and unbound slots are skipped.");

        var assist = GroupCommand.Assist;
        string[] assistSocial = ["[Socials]", "Page2Button1Name=Assist target", "Page2Button1Line1= /AsSiSt ",
            "[HotButtons6]", "Page3Button7=E12,@-1,0000000000000000,0,Take target,"];
        string[] assistMap = [.. map, "KEYMAPPING_HOT6_7_2=268435491"];
        var detectedAssist = GroupHotbutton.Resolve(assist, [.. social, .. assistSocial], assistMap);
        string[] sharedSlot = [.. social, "Page2Button1=E763,@-1,0000000000000000,0,,"];
        byte[] selectedPages = new byte[11];
        selectedPages[5] = 2;
        var initial = HotbarPages.FromReadings(selectedPages, selectedPages);
        var equalsBinding = new GroupHotbutton.SavedBindings(social, ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=13"])
            { Pages = initial };
        var equalsTaps = new List<RoutedTap>();
        await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, first], [],
            c => c == leader ? source : left with { Target = target }, SlotKey,
            (taps, _) => { equalsTaps.AddRange(taps); return Task.FromResult(true); },
            () => true, default, readButtons: _ => equalsBinding);
        check(equalsTaps is [{ Key: "=", Scan: 13, Modifiers: 0, ProcessId: 2 }] &&
            GroupHotbutton.Resolve(GroupCommand.Follow, social, [.. equalsBinding.Settings, "KEYMAPPING_HOT7_4_1=13"]).Key == null,
            "The equals key activates one matched Follow social and is rejected if another hotbutton uses the same binding.");
        var nextPages = (byte[])selectedPages.Clone();
        nextPages[3] = 1;
        var pageTwo = HotbarPages.FromReadings(nextPages, nextPages);
        var changing = HotbarPages.FromReadings(selectedPages, nextPages);
        var follow = GroupCommand.Follow;
        check(GroupHotbutton.Resolve(follow, sharedSlot, map, initial) is { Key: "Ctrl+Shift+Y", Slot.Page: 1 } &&
            GroupHotbutton.Resolve(follow, sharedSlot, map, pageTwo) is { Key: null } inactive && inactive.Detail.Contains("Page 2 is active") &&
            GroupHotbutton.Resolve(follow, social, map, pageTwo).Key == null,
            "The selected page allows Follow even when an AA occupies the same slot on another page. An inactive Follow never sends.");
        check(GroupHotbutton.Resolve(follow, sharedSlot, map, changing).Key == null &&
            GroupHotbutton.Resolve(assist, [.. sharedSlot, .. assistSocial], assistMap, changing).Key == "Alt+H" &&
            GroupHotbutton.Resolve(assist, assistSocial, assistMap, HotbarPages.FromReadings([], [])).Key == null,
            "An unstable or missing page does not authorize input or interfere with other stable hotbars.");
        check(GroupHotbutton.Resolve(follow, [.. sharedSlot, "Page1Button1=E763,@-1,0000000000000000,0,,"], map, initial).Key == null &&
            GroupHotbutton.Resolve(follow, sharedSlot, [.. map, "KEYMAPPING_HOT7_5_1=1610612757"], initial).Key == null &&
            GroupHotbutton.Resolve(follow, sharedSlot, [.. map, "KEYMAPPING_HOT7_5_1=1610612757", "KEYMAPPING_HOT4_1_2=268435491"], initial).Key == "Alt+H",
            "Same-page duplicates and actual chord conflicts still fail. A unique alternate key remains eligible.");
        selectedPages[0] = 9;
        selectedPages[10] = 10;
        var limits = HotbarPages.FromReadings(selectedPages, selectedPages);
        check(limits.Selected(1) == 10 && limits.Selected(11) == null && limits.Selected(0) == null && limits.Selected(12) == null,
            "Only the ten valid pages of the eleven supported bars can be selected.");
        check(detectedAssist is { Key: "Alt+H", Slot: { Bar: 6, Page: 3, Button: 7, Label: "Take target" } }
            && GroupHotbutton.Resolve(GroupCommand.Follow, [.. social, .. assistSocial], assistMap).Key == "Ctrl+Shift+Y",
            "Assist detects its own renamed social on another page with an alternate binding independently of Follow.");
        foreach (string wrong in new[] { "/assist raid", "/assist Oak", "/assist off", "/assist on", "/assist group", "/say /assist", "/follow" })
            check(GroupHotbutton.Resolve(assist, [.. assistSocial[..2], "Page2Button1Line1=" + wrong, .. assistSocial[3..]],
                assistMap).Key == null, "Assist rejects unrelated or qualified commands including " + wrong);
        string[] combo = [.. social[..2], "Page9Button1Line1=/assist", "Page9Button1Line2=/stand", .. social[3..]];
        check(GroupHotbutton.Resolve(assist, [.. combo, .. assistSocial], assistMap) == detectedAssist &&
            GroupHotbutton.Resolve(assist, combo, assistMap) is { Key: "Ctrl+Shift+Y", Slot.Lines: 2 } &&
            GroupHotbutton.Resolve(assist, [.. assistSocial, "Page4Button7=E13,@-1,0,0,Conflict,"], assistMap).Key == null &&
            GroupHotbutton.Resolve(assist, assistSocial, [.. assistMap, "KEYMAPPING_HOT8_2_1=268435491"]).Key == null,
            "Assist prefers plain socials, reports combined ones and rejects ambiguous pages or conflicting bindings.");
        var assistKeys = KeyboardShortcuts.Change(keys, "", new(assist.Trigger, "Alt+A"), KeyboardShortcuts.PageChoices);
        assistKeys = KeyboardShortcuts.Change(assistKeys, "", new(assist.KeyId("Elm", null), "Alt+4"), []);
        assistKeys = KeyboardShortcuts.Change(assistKeys, "", new(assist.KeyId("Elm", "Shaman"), "Alt+5"), []);
        assistKeys = KeyboardShortcuts.Change(assistKeys, "", new(assist.KeyId("Ash", null), "Alt+6"), []);
        check(assist.Key(assistKeys, first.Character) == "Alt+5" && GroupCommand.Follow.Key(assistKeys, first.Character) == "Alt+1"
            && GroupCommand.IsOverride(assist.KeyId("Elm", "Shaman")) && !GroupCommand.IsOverride(assist.Trigger)
            && KeyboardShortcuts.Applies(assist.Trigger, "profile:"), "Group triggers and outgoing persona keys remain independent.");
        sent.Clear();
        result = await GroupCommandRunner.Run(assist, leader, [leader, first, second], assistKeys,
            c => c == leader ? source : c == second ? right with { Target = target }
                : sent.Count == 0 ? left : left with { Target = target }, SlotKey, Send, () => true, default);
        check(result.StartsWith("Assist Oak") && result.Contains("2 of 2") && sent.Count == 2 &&
            sent[0] is [{ ProcessId: 2, Key: "F3" }, { ProcessId: 3, Key: "Alt+6" }] &&
            sent[1] is [{ ProcessId: 2, Key: "Alt+5" }],
            "All assist sender targets only where necessary and presses each recipient’s own Assist key once.");
        sent.Clear();
        await GroupCommandRunner.Run(assist, leader, [leader, first, second], assistKeys,
            c => c == leader ? source : c == first ? left with { Members = [] } : right with { Zone = zone with { Id = 6 } },
            SlotKey, Send, () => true, default);
        check(sent.Count == 0, "Assist skips characters outside the group or zone without changing their targets.");

        var wolf = new ObservedTarget(90, "Wolf", 120, 1, "NPC");
        var hunting = source with { Target = wolf };
        bool blocked = false;
        result = await GroupCommandRunner.Run(assist, leader, members, assistKeys,
            c => c == leader ? hunting : c == second ? right with { Target = target }
                : blocked ? left with { Members = [] } : left,
            SlotKey, Send, () => true, default, inputBlock: (c, _) =>
            {
                if (c != first || blocked) return null;
                blocked = true;
                return "held key";
            });
        check(blocked && result.Contains("Outside the group") && sent.Count == 1 &&
            sent[0] is [{ ProcessId: 3, Key: "Alt+6" }],
            "A held Assist rechecks group membership before acting and never replays its successful peer.");
        sent.Clear();
        using (var bound = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
            result = await GroupCommandRunner.Run(assist, leader, members, assistKeys,
                c => c == leader ? hunting : (c == first ? left : right) with { Target = target },
                SlotKey, Send, () => true, bound.Token, repeatAssist: true,
                inputBlock: (c, _) => c == first ? "held key" : null);
        check(result.Contains("Elm · Assist skipped · held key") && result.Contains("1 of 2") &&
            sent.Count == 1 && sent[0] is [{ ProcessId: 3, Key: "Alt+6" }],
            "An ongoing conflict expires only that receiver's repeated Assist without sending a delayed action.");
        sent.Clear();
        var aligned = right with { Target = wolf with { Level = 121, IsPlayerPet = false } };
        var selected = auto with { RepeatAssistCharacters = [first.Character.Name] };
        var receivers = TeamBarApplication.AssistRecipients(members, leader, selected);
        await TestAssistConfirmation(check, members, receivers, assistKeys, hunting, left, right, target);
        long focused = first.Window;
        bool ActiveRepeat() => TeamBarApplication.GroupFocusAllowed(focused, leader, members, true);
        check(ActiveRepeat() && !TeamBarApplication.GroupFocusAllowed(focused, leader, members, false) &&
            !TeamBarApplication.GroupFocusAllowed(0, leader, members, true) &&
            !TeamBarApplication.GroupFocusAllowed(focused, leader, [leader, first with { UserAssigned = true }], true) &&
            !TeamBarApplication.GroupFocusAllowed(focused, leader, [leader, first with { ClientChannel = "Beta" }], true),
            "Only a repeat accepts focus on another verified Live client. Manual Assist and Follow remain tied to the foreground.");
        await GroupCommandRunner.Run(assist, leader, receivers, assistKeys,
            c => c == leader ? hunting : sent.Count == 0 ? left : left with { Target = target },
            SlotKey, (taps, observed) =>
            {
                focused = second.Window;
                return Send(taps, observed);
            }, ActiveRepeat, default, repeatAssist: true);
        check(sent.Count == 2 && sent[0] is [{ ProcessId: 2, Key: "F3" }] && sent[1] is [{ ProcessId: 2, Key: "Alt+5" }],
            "Switching to an excluded healer between selection and Assist keeps the original leader and recipient.");
        sent.Clear();
        var manual = new TeamBarApplication.GroupRequest(assist, first, leader, false);
        check(manual.SameManualAssist(manual with { }) &&
            !manual.SameManualAssist(manual with { Command = follow }) &&
            !manual.SameManualAssist(manual with { Leader = second }) &&
            !manual.SameManualAssist(manual with { Origin = second }) &&
            !manual.SameManualAssist(manual with { Leader = leader with { StartedUtcTicks = 90 } }) &&
            !manual.SameManualAssist(manual with { Automatic = true }) &&
            !(manual with { Automatic = true }).SameManualAssist(manual),
            "Only the same manual Assist from the same character sessions can share an in-flight request.");
        int settling = 0;
        result = await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
            c => c == leader ? hunting : left with { Target = sent.Count > 0 && ++settling == 2 ? wolf : target },
            SlotKey, Send, () => true, default, repeatAssist: true, waitForAssist: pid => pid == first.ProcessId);
        check(sent.Count == 1 && settling == 2 && !result.Contains("unconfirmed"),
            "During another repeat, Assist waits for the temporary leader selection to clear without replaying its command.");
        sent.Clear();
        int afterRelease = 0;
        result = await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
            c =>
            {
                if (c == leader) return hunting;
                if (sent.Count != 0) afterRelease++;
                return left with { Target = target };
            }, SlotKey, Send, () => true, default, waitForAssist: pid => pid == second.ProcessId);
        check(sent.Count == 1 && afterRelease == 0 && !result.Contains("unconfirmed"),
            "An unrelated character repeating does not hold manual Assist open for target confirmation.");
        sent.Clear();
        result = await GroupCommandRunner.Run(assist, leader, [leader, first, second], assistKeys,
            c => c == leader ? hunting : c == second ? aligned : left with
            { Target = sent.Count == 0 ? wolf with { SpawnId = 91 } : target },
            SlotKey, Send, () => true, default, repeatAssist: true);
        check(sent.Count == 2 && sent[0] is [{ ProcessId: 2, Key: "F3" }] && sent[1] is [{ ProcessId: 2, Key: "Alt+5" }] &&
            result.Contains("1 already on target"),
            "Repeat Assist skips a matching spawn and changes targets for a different NPC with the same name.");
        sent.Clear();
        result = await GroupCommandRunner.Run(assist, leader, [leader, first, second], [],
            c => c == leader ? hunting : c == first ? left with { Target = wolf } : aligned,
            (_, _) => throw new Exception("Already aligned"), Send, () => true, default, repeatAssist: true);
        check(sent.Count == 0 && result.Contains("2 already on target"),
            "Aligned recipients need neither an EQ binding lookup nor a target key on the next cycle.");
        await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
            c => c == leader ? hunting : left with { Target = sent.Count == 0 ? wolf : target },
            SlotKey, Send, () => true, default);
        check(sent.Count == 2 && sent[0][0].Key == "F3" && sent[1][0].Key == "Alt+5",
            "A manual Assist still runs on an already aligned recipient.");
        sent.Clear();
        foreach (var missing in new ObservedTarget?[] { null, wolf with { RawType = 2 }, wolf with { RawType = 7 },
                     wolf with { SpawnId = 0 }, wolf with { Name = "" } })
        {
            result = await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
                c => c == leader ? source with { Target = missing } : throw new Exception("No live target"),
                SlotKey, Send, () => true, default, repeatAssist: true);
            check(sent.Count == 0 && result.Contains("Waiting for the leader"),
                "Repeat Assist waits for a verified player or NPC before targeting anyone.");
        }
        foreach (var changed in new ObservedTarget?[] { null, wolf with { RawType = 2 }, wolf with { SpawnId = 91 }, wolf with { Name = "Bear" } })
        {
            sent.Clear();
            result = await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
                c => c == leader ? source with { Target = sent.Count == 0 ? wolf : changed }
                    : left with { Target = sent.Count == 0 ? null : target },
                SlotKey, Send, () => true, default, repeatAssist: true);
            check(sent.Count == 1 && sent[0][0].Key == "F3" && result.Contains("target changed"),
                "A lost, dead or changed leader target cancels the second step of repeated Assist.");
        }
        sent.Clear();
        result = await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
            c => c == leader ? hunting : left with { Target = sent.Count == 0 ? null : wolf },
            SlotKey, Send, () => true, default, repeatAssist: true);
        check(sent.Count == 1 && sent[0][0].Key == "F3" && result.Contains("1 already on target"),
            "A recipient catching up during selection needs no Assist command.");
        sent.Clear();
        await GroupCommandRunner.Run(assist, leader, [leader, first, second], assistKeys,
            c => c == leader ? source with { Target = target with { SpawnId = ash.SpawnId, Name = ash.Name } }
                : c == first ? left with { Target = target }
                : right with { Target = new(ash.SpawnId, ash.Name, 130, 2, "Corpse") },
            SlotKey, Send, () => true, default, repeatAssist: true);
        check(sent.Count == 1 && sent[0] is [{ ProcessId: 2, Key: "Alt+5" }],
            "Repeat Assist can follow a player target directly from the leader, skipping a conflicting corpse reading.");
        sent.Clear();

        string folder = Directory.CreateTempSubdirectory("group-commands-").FullName;
        try
        {
            var client = first with { ExecutablePath = Path.Combine(folder, "eqgame.exe") };
            string characterPath = Path.Combine(folder, "Elm_test_SHM.ini");
            File.WriteAllLines(characterPath, social);
            File.WriteAllLines(Path.Combine(folder, "Elm_test_CLR.ini"), []);
            string ini = Path.Combine(folder, "eqclient.ini");
            File.WriteAllLines(ini, unbound);
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source : left,
                GroupTargetReader.PartyKey, Send, () => true, default);
            check(sent.Count == 0, "Without a chat guard, an unbound persona receives no target or Follow key.");
            File.WriteAllLines(characterPath, personal);
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, GroupTargetReader.PartyKey, Send, () => true, default);
            check(sent.Count == 2 && sent[0][0].Key == "F3" && sent[1][0].Key == "Ctrl+Shift+T",
                "The next request discovers a new persona binding without reloading settings or restarting.");
            sent.Clear();
            var lookups = new List<GroupCommandRunner.LookupLog>();
            var savedAt = File.GetLastWriteTimeUtc(characterPath);
            Task<string> AttemptFollow() => GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [],
                c => c == leader ? source : left with { Target = target }, SlotKey, Send, () => true, default, lookupLog: lookups.Add);
            using (File.Open(characterPath, FileMode.Open, FileAccess.Read, FileShare.None))
                await AttemptFollow();
            check(sent.Count == 0 && lookups is [{ Problem: not null }], "A locked persona INI cannot authorize a stale key.");
            await AttemptFollow();
            check(sent.Count == 1 && sent[0][0].Key == "Ctrl+Shift+T" && File.GetLastWriteTimeUtc(characterPath) == savedAt &&
                lookups[^1] is { Bar: 4, SavedPage: 1, Button: 1, Problem: null },
                "A new Follow request re-reads the same INI after a failed lookup without rewriting or moving a button.");
            sent.Clear();
            File.WriteAllLines(characterPath, [.. personal, "KEYMAPPING_PARTY2_1=0"]);
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source : left,
                GroupTargetReader.PartyKey, Send, () => true, default);
            check(sent.Count == 0, "A disabled persona party key prevents targeting and Follow.");
            File.WriteAllLines(characterPath, social);
            File.WriteAllLines(ini, map);
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, SlotKey, Send, () => true, default);
            check(sent.Count == 2 && sent[0][0].Key == "F3" && sent[1][0].Key == "Ctrl+Shift+Y",
                "An unconfigured follower targets the leader then uses the active persona’s saved Follow key.");
            sent.Clear();
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, SlotKey, (batch, time) =>
                {
                    File.WriteAllLines(ini, ["[KeyMaps]", "KEYMAPPING_HOT4_1_1=268435491"]);
                    return Send(batch, time);
                }, () => true, default);
            check(sent.Count == 1 && sent[0][0].Key == "F3", "A binding change while targeting cancels Follow.");
            sent.Clear();
            File.WriteAllLines(Path.Combine(folder, "Elm_test_SHM.ini"), multi);
            File.WriteAllLines(ini, mapped);
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, SlotKey, Send, () => true, default);
            check(sent.Count == 2 && sent[0][0].Key == "F3" && sent[1][0].Key == "Alt+H",
                "A fresh follow request finds the moved multi-line hotbutton and presses it once.");
            sent.Clear();
            await GroupCommandRunner.Run(assist, leader, [leader, client], keys, c => c == leader ? source : left,
                SlotKey, Send, () => true, default);
            check(sent.Count == 0, "Without an Assist binding or chat guard, neither a Follow override nor a target key is sent.");
            using (File.Open(ini, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                check(true, "An absent Assist social leaves EQ's key file available for edits.");
            File.WriteAllLines(ini, assistMap);
            File.WriteAllLines(characterPath, [.. assistSocial, "[KeyMaps]", "KEYMAPPING_HOT6_7_2=1610612756"]);
            await GroupCommandRunner.Run(assist, leader, [leader, client], keys, c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, GroupTargetReader.PartyKey, Send, () => true, default);
            check(sent.Count == 2 && sent[0][0].Key == "F3" && sent[1][0].Key == "Ctrl+Shift+T",
                "Assist validates the group key and reads the persona’s effective binding on each request.");
            sent.Clear();
            await GroupCommandRunner.Run(assist, leader, [leader, client], keys, c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, SlotKey, (batch, time) =>
                {
                    File.WriteAllLines(characterPath, assistSocial);
                    return Send(batch, time);
                }, () => true, default);
            check(sent.Count == 1 && sent[0][0].Key == "F3", "An Assist binding change during targeting cancels delivery.");
            File.WriteAllLines(Path.Combine(folder, "Elm_other_SHM.ini"), social);
            check(GroupHotbutton.Find(GroupCommand.Follow, client).Key is null, "Same-name characters on different servers require an override.");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static async Task TestAssistConfirmation(Action<bool, string> check, DetectedClient[] members,
        DetectedClient[] selected, ShortcutBinding[] keys, GroupSnapshot hunting, GroupSnapshot left,
        GroupSnapshot right, ObservedTarget leaderTarget)
    {
        var leader = members[0];
        var first = members[1];
        var goal = hunting.Target!;
        var wrong = goal with { SpawnId = goal.SpawnId + 1 };
        foreach (string mode in new[] { "delayed", "partial", "excluded", "already aligned", "lost alignment",
            "manual", "follow", "failed send", "leader changed", "leader retargeted", "member changed", "zone changed",
            "wrong spawn", "corpse", "unreadable", "party target only" })
        {
            var sent = new List<RoutedTap>();
            var handoffs = new List<(GroupSnapshot Leader, DetectedClient[] Receivers)>();
            int polls = 0;
            GroupSnapshot Read(DetectedClient c)
            {
                if (c == leader)
                {
                    if (sent.Count == 0) return hunting;
                    return mode switch
                    {
                        "leader changed" => hunting with { Self = hunting.Self with { SpawnId = 79 } },
                        "leader retargeted" => hunting with { Target = wrong },
                        _ => hunting
                    };
                }
                if (c != first)
                {
                    if (mode != "partial") throw new Exception("Excluded recipient was read.");
                    return right with { Target = sent.Count == 0 ? leaderTarget : wrong };
                }
                if (mode is "already aligned" or "lost alignment")
                    return left with { Target = ++polls == 1 || mode == "already aligned" ? goal : wrong };
                if (sent.Count == 0) return left with { Target = leaderTarget };
                polls++;
                return mode switch
                {
                    "delayed" when polls == 1 => left with { Target = leaderTarget },
                    "party target only" => left with { Target = leaderTarget },
                    "member changed" => left with { Self = left.Self with { SpawnId = 80 }, Target = goal },
                    "zone changed" => left with { Zone = left.Zone with { Id = 31 }, Target = goal },
                    "wrong spawn" => left with { Target = wrong },
                    "corpse" => left with { Target = goal with { RawType = 2 } },
                    "unreadable" => throw new IOException("Unavailable target"),
                    _ => left with { Target = goal with { IsPlayerPet = false } }
                };
            }
            var roster = mode == "partial" ? members : selected;
            await GroupCommandRunner.Run(mode == "follow" ? GroupCommand.Follow : GroupCommand.Assist, leader, roster,
                keys, Read, (_, _) => throw new Exception("Already targeting the leader or goal."),
                (taps, _) => { sent.AddRange(taps); return Task.FromResult(mode != "failed send"); },
                () => true, default, repeatAssist: mode != "manual",
                confirmedAssist: (original, recipients) => handoffs.Add((original, recipients)));
            bool expected = mode switch
            {
                "delayed" or "partial" or "excluded" => handoffs.Count == 1 && handoffs[0].Leader == hunting &&
                    handoffs[0].Receivers.SequenceEqual([first]) && (mode != "delayed" || polls == 2),
                "already aligned" => polls == 2 && handoffs.Count == 1 && handoffs[0].Leader == hunting &&
                    handoffs[0].Receivers.Length == 0,
                _ => handoffs.Count == 0
            };
            int expectedSends = mode switch { "partial" => 2, "already aligned" or "lost alignment" => 0, _ => 1 };
            check(expected && sent.Count == expectedSends,
                "Only verified repeated Assist handoffs carry the original goal and newly assisted recipients · " + mode);
        }
    }

    private static async Task TestPageRouting(Action<bool, string> check, DetectedClient[] members,
        GroupSnapshot source, GroupSnapshot left, GroupSnapshot right, ObservedTarget leaderTarget)
    {
        var leader = members[0];
        var first = members[1];
        var second = members[2];
        var wolf = new ObservedTarget(90, "Wolf", 120, 1, "NPC");
        string PartyKey(DetectedClient _, int slot) => GroupTargetReader.PartyKey([], slot);
        GroupHotbutton.SavedBindings Buttons(GroupCommand command, int page, bool edit = false, bool rebind = false)
        {
            var pages = new byte[11];
            pages[0] = pages[1] = (byte)(page - 1);
            return new(["[Socials]", "Page1Button1Name=Go", $"Page1Button1Line1={command.Slash}",
                edit ? "Page1Button1Line2=/stand" : "", "[HotButtons2]", "Page1Button1=E0,@-1,0,0,Go,", "Page2Button1=E763,@-1,0,0,,"],
                ["[KeyMaps]", "KEYMAPPING_HOT2_1_1=1610612756", "KEYMAPPING_HOTPAGE2_1_1=1073741826",
                "KEYMAPPING_HOTPAGE1_1_1=1073741826", "KEYMAPPING_HOTPAGE1_2_1=1073741827",
                rebind ? "KEYMAPPING_HOTPAGE2_2_1=1073741828" : "KEYMAPPING_HOTPAGE2_2_1=1073741827"])
                { Pages = HotbarPages.FromReadings(pages, pages) };
        }

        var sent = new List<RoutedTap>();
        bool Sent(string key) => sent.Any(t => t.Key == key);
        Task<bool> Send(RoutedTap[] taps, long _) { sent.AddRange(taps); return Task.FromResult(true); }
        int polls = 0, restorePolls = 0;
        var follow = GroupCommand.Follow;
        GroupHotbutton.SavedBindings ReadFollow(DetectedClient c)
        {
            if (c != first) throw new Exception("An override must not look up a page.");
            bool selected = Sent("Shift+1") && ++polls >= 2;
            bool restored = Sent("Shift+2") && ++restorePolls >= 2;
            return Buttons(follow, selected && !restored ? 1 : 2);
        }
        var result = await GroupCommandRunner.Run(follow, leader, members, [new(follow.KeyId(second.Character.Name, null), "Alt+6")],
            c => c == leader ? source : c == second ? right with { Target = leaderTarget }
                : left with { Target = Sent("F3") && !Sent("Z") ? leaderTarget : wolf },
            PartyKey, Send, () => true, default, _ => !Sent("Shift+2") || restorePolls >= 2 ? "Z" : null, readButtons: ReadFollow);
        check(result.Contains("2 of 2") && restorePolls == 2 && sent.Single(t => t.ProcessId == second.ProcessId).Key == "Alt+6" &&
            sent.Where(t => t.ProcessId == first.ProcessId).Select(t => t.Key).SequenceEqual(["Shift+1", "F3", "Ctrl+Shift+T", "Shift+2", "Z"]),
            "Follow waits for a delayed page, restores the page and previous target, and leaves an override independent.");

        var pageTap = sent.Single(t => t.Key == "Shift+2");
        var movement = pageTap with { Key = "W", Scan = InputKeys.Scan("W"), Modifiers = 0 };
        bool Blocked(int key, bool foreground = false) =>
            TeamBarApplication.ButtonInputBlock(pageTap, foreground, [], vk => vk == key, restoringPage: true) != null;
        check(!Blocked('W') && !Blocked(0x02) && Blocked('W', true) && Blocked(0x02, true),
            "Running or holding the right mouse button in another window leaves background page returns available.");
        check(new[] { 0x10, 0x11, 0x12 }.All(key => !Blocked(key) && Blocked(key, true)) &&
            new[] { 0x5b, 0x5c, '2' }.All(key => Blocked(key)),
            "Only the receiving window owns physical modifiers. Windows keys and the mapped page key still defer a return.");
        bool SharedConflict(RoutedTap held) =>
            TeamBarApplication.ButtonInputBlock(pageTap, false, [[held]], _ => false, restoringPage: true) != null;
        check(!SharedConflict(movement) && SharedConflict(movement with { Key = "Ctrl+W", Modifiers = 2 }) &&
            SharedConflict(pageTap with { Key = "2", Modifiers = 0 }) && !SharedConflict(pageTap with { ProcessId = second.ProcessId }),
            "Pass-through blocks a page return only for a conflicting key or modifier on that receiver.");
        RoutedTap[] running = [movement with { Key = "Ctrl+Shift+W", Modifiers = 3 }];
        TeamBarApplication.ApplySharedModifierRelease([running], 2);
        check(SharedConflict(running[0]), "A second shared modifier still blocks the page key.");
        TeamBarApplication.ApplySharedModifierRelease([running], 0);
        check(!SharedConflict(running[0]), "Releasing the last modifier while still running clears the conflict.");

        // The leader keeps running throughout Follow. Elm also has a conflicting
        // key for two checks and then misses the first actual page return.
        sent.Clear();
        int elmChecks = 0, preflight = 0;
        var pageResults = new List<GroupCommandRunner.PageRestoreLog>();
        GroupHotbutton.SavedBindings ReadRunning(DetectedClient c)
        {
            int returns = sent.Count(t => t.ProcessId == c.ProcessId && t.Key == "Shift+2");
            bool selected = sent.Any(t => t.ProcessId == c.ProcessId && t.Key == "Shift+1");
            return Buttons(follow, selected && returns < (c == first ? 2 : 1) ? 1 : 2);
        }
        result = await GroupCommandRunner.Run(follow, leader, members, [],
            c => c == leader ? source : (c == first ? left : right) with { Target = leaderTarget },
            PartyKey, Send, () => true, default, readButtons: ReadRunning, pageInputBlock: (client, tap) =>
            {
                if (client == first) elmChecks++;
                RoutedTap held = elmChecks <= 2 ? pageTap : movement;
                return TeamBarApplication.ButtonInputBlock(tap, false, [[held]], vk => vk is 'W' or 0x11, restoringPage: true);
            }, pageLog: pageResults.Add, sendPageRestore: (taps, time) =>
                taps.Any(t => t.ProcessId == first.ProcessId) && ++preflight == 1 ? null : Send(taps, time));
        check(elmChecks >= 4 && !result.Contains("unconfirmed") && sent.Count(t => t.Key == "Ctrl+Shift+T") == 2 &&
            sent.Where(t => t.Key == "Shift+2").Select(t => t.ProcessId).SequenceEqual([second.ProcessId, first.ProcessId, first.ProcessId]),
            "Holding W lets Ash return immediately. Elm keeps both attempts after the conflicting input clears.");
        check(pageResults is [{ ProcessId: 3, Attempts: 1, Outcome: "confirmed", LastWait: null },
            { ProcessId: 2, Bar: 2, FromPage: 1, ToPage: 2, Attempts: 2, Outcome: "confirmed", LastWait: "input or session changed before dispatch" }]
            && preflight == 3,
            "A late input conflict does not use up a page attempt. Diagnostics count only the two dispatches.");

        sent.Clear();
        bool rejected = false;
        result = await GroupCommandRunner.Run(follow, leader, members, [],
            c => c == leader ? source : (c == first ? left : right) with { Target = leaderTarget },
            PartyKey, (taps, time) =>
            {
                if (taps.Any(t => t.ProcessId == second.ProcessId))
                {
                    rejected = true;
                    return Task.FromResult(false);
                }
                return Send(taps, time);
            }, () => true, default, readButtons: c => Buttons(follow,
                c == first ? Sent("Shift+1") && !Sent("Shift+2") ? 1 : 2 : rejected ? 1 : 2));
        check(rejected && result.Contains("selection unconfirmed") &&
            sent is [{ ProcessId: 2, Key: "Shift+1" }, { ProcessId: 2, Key: "Shift+2" }],
            "When a peer rejects its page selection, return only the acknowledged receiver. Never undo a manual page on the rejected peer.");

        foreach (string mode in new[] { "recovered", "zoned", "manual page", "cancelled" })
        {
            sent.Clear();
            using var cancel = new CancellationTokenSource();
            bool failed = false;
            GroupSnapshot ReadInterruptedLeader(DetectedClient c)
            {
                if (c != leader) return left with { Target = leaderTarget };
                if (!Sent("Shift+1")) return source;
                if (failed) return mode == "zoned" ? source with { Zone = source.Zone with { Id = 17 } } : source;
                failed = true;
                if (mode == "cancelled") cancel.Cancel();
                throw new InvalidDataException("Temporary leader read failure.");
            }
            try
            {
                result = await GroupCommandRunner.Run(follow, leader, [leader, first], [],
                    ReadInterruptedLeader, PartyKey, Send, () => true, cancel.Token, readButtons: _ =>
                        Buttons(follow, !Sent("Shift+1") || Sent("Shift+2") ? 2 : mode == "manual page" ? 3 : 1));
                check(mode != "cancelled" && result.Contains("Leader reading unavailable"),
                    "Late leader read failure stops new actions · " + mode);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            string[] wanted = mode == "recovered" ? ["Shift+1", "Shift+2"] : ["Shift+1"];
            check(failed && sent.Select(t => t.Key).SequenceEqual(wanted),
                "After losing the leader reading, restore only a verified unchanged page and never replay Follow · " + mode);
        }

        sent.Clear();
        GroupHotbutton.SavedBindings ReadMixed(DetectedClient c)
        {
            // Elm misses the first switch in each direction. Ash needs neither retry.
            int attempts = c == first ? 2 : 1;
            int Count(string key) => sent.Count(t => t.ProcessId == c.ProcessId && t.Key == key);
            return Buttons(follow, Count("Shift+1") >= attempts && Count("Shift+2") < attempts ? 1 : 2);
        }
        int pageChecks = 0;
        result = await GroupCommandRunner.Run(follow, leader, members, [],
            c => c == leader ? source : c == second ? right with { Target = leaderTarget }
                : left with { Target = Sent("F3") && !Sent("Z") ? leaderTarget : wolf },
            PartyKey, Send, () => true, default, _ => "Z", readButtons: ReadMixed,
            inputBlock: (c, tap) => c == first && tap.Key == "Shift+1" && ++pageChecks <= 2 ? "held key" : null);
        check(pageChecks == 4 && result.Contains("2 of 2") && !result.Contains("unconfirmed") &&
            sent.Where(t => t.ProcessId == first.ProcessId).Select(t => t.Key)
                .SequenceEqual(["Shift+1", "Shift+1", "F3", "Ctrl+Shift+T", "Shift+2", "Shift+2", "Z"]) &&
            sent.Where(t => t.ProcessId == second.ProcessId).Select(t => t.Key)
                .SequenceEqual(["Shift+1", "Ctrl+Shift+T", "Shift+2"]),
            "Only the recipient still on the prior page retries. Follow, targeting and the target toggle run once.");

        foreach (bool afterCommand in new[] { false, true })
        {
            sent.Clear();
            var cleanup = new List<RoutedTap>();
            bool Active() => afterCommand ? !Sent("Ctrl+Shift+T") : !Sent("Shift+1");
            bool observedReturn = false;
            GroupHotbutton.SavedBindings ReadInterrupted(DetectedClient _)
            {
                observedReturn = cleanup.Count > 0;
                return Buttons(follow, Sent("Shift+1") && !observedReturn ? 1 : 2);
            }
            result = await GroupCommandRunner.Run(follow, leader, [leader, first], [],
                c => c == leader ? source : left with { Target = Sent("F3") ? leaderTarget : wolf },
                PartyKey, Send, Active, default, _ => "Z", readButtons: ReadInterrupted,
                pageRestoreActive: () => true, sendPageRestore: (batch, _) =>
                {
                    cleanup.AddRange(batch);
                    return Task.FromResult(false); // EQ still applies the switch despite a missing receipt.
                });
            string[] expected = afterCommand ? ["Shift+1", "F3", "Ctrl+Shift+T"] : ["Shift+1"];
            check(sent.Select(t => t.Key).SequenceEqual(expected) && cleanup is [{ ProcessId: 2, Key: "Shift+2" }] &&
                observedReturn && !result.Contains("unconfirmed"),
                "After switching EQ windows only page cleanup may run. A confirmed return needs no second key · " +
                (afterCommand ? "after Follow" : "after selection"));
        }

        // The player clicks into the receiver while Follow completes. They
        // are typing for two polls, then EQ misses the first return key.
        sent.Clear();
        int busyPolls = 0;
        result = await GroupCommandRunner.Run(follow, leader, [leader, first], [],
            c => c == leader ? source : left with { Target = leaderTarget },
            PartyKey, Send, () => !Sent("Ctrl+Shift+T"), default,
            readButtons: _ => Buttons(follow, Sent("Shift+1") && sent.Count(t => t.Key == "Shift+2") < 2 ? 1 : 2),
            pageRestoreActive: () => true, sendPageRestore: (batch, time) =>
            {
                check(busyPolls >= 3, "Do not send a page key while the player is typing.");
                return Send(batch, time);
            }, pageInputReady: _ => ++busyPolls > 2);
        check(!result.Contains("unconfirmed") && sent.Select(t => t.Key).SequenceEqual(["Shift+1", "Ctrl+Shift+T", "Shift+2", "Shift+2"]),
            "Switching to the recipient and typing defers the return. Only the missed page key is retried.");

        var assist = GroupCommand.Assist;
        foreach (string mode in new[] { "normal", "unconfirmed", "edited", "goal changed", "manual page", "restore rebound",
            "restore failed", "focus lost", "manual after restore", "rebound after restore", "temporary page read failure" })
        {
            sent.Clear();
            bool missedRead = false;
            GroupHotbutton.SavedBindings Read(DetectedClient _)
            {
                if (!Sent("Shift+1") || mode == "unconfirmed") return Buttons(assist, 2);
                if (mode == "temporary page read failure" && Sent("Ctrl+Shift+T") && !missedRead)
                {
                    missedRead = true;
                    return Buttons(assist, 1) with { Pages = null };
                }
                if (Sent("Shift+2"))
                    return mode switch
                    {
                        "manual after restore" => Buttons(assist, 3),
                        "rebound after restore" => Buttons(assist, 1, rebind: true),
                        "restore failed" => Buttons(assist, 1),
                        _ => Buttons(assist, 2)
                    };
                return Buttons(assist, mode == "manual page" && Sent("Ctrl+Shift+T") ? 3 : 1,
                    mode == "edited", mode == "restore rebound" && Sent("Ctrl+Shift+T"));
            }
            result = await GroupCommandRunner.Run(assist, leader, [leader, first], [],
                c => c == leader ? source with { Target = mode == "goal changed" && sent.Count > 0 ? null : wolf }
                    : left with { Target = leaderTarget },
                PartyKey, Send, () => mode != "focus lost" || sent.Count == 0, default, repeatAssist: true, readButtons: Read);
            string[] expected = mode switch
            {
                "focus lost" => ["Shift+1"],
                "unconfirmed" => ["Shift+1", "Shift+1"],
                "restore failed" => ["Shift+1", "Ctrl+Shift+T", "Shift+2", "Shift+2"],
                "edited" or "goal changed" => ["Shift+1", "Shift+2"],
                "manual page" or "restore rebound" => ["Shift+1", "Ctrl+Shift+T"],
                _ => ["Shift+1", "Ctrl+Shift+T", "Shift+2"]
            };
            check(sent.Select(t => t.Key).SequenceEqual(expected) && result.Contains("1 of 1") == expected.Contains("Ctrl+Shift+T")
                && result.Contains("Hotbar page restore unconfirmed") == (mode == "restore failed")
                && result.Contains("Hotbar page unconfirmed") == (mode == "unconfirmed"),
                "Repeated Assist verifies the page and leader's target and restores only an unchanged page · " + mode);
        }
    }
}
