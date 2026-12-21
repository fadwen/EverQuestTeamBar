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
        DetectedClient[] members = [leader, first, second];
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
        var aligned = right with { Target = wolf with { Level = 121, IsPlayerPet = false } };
        var selected = auto with { RepeatAssistCharacters = [first.Character.Name] };
        var receivers = TeamBarApplication.AssistRecipients(members, leader, selected);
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
        int settling = 0;
        result = await GroupCommandRunner.Run(assist, leader, [leader, first], assistKeys,
            c => c == leader ? hunting : left with { Target = sent.Count > 0 && ++settling == 2 ? wolf : target },
            SlotKey, Send, () => true, default, repeatAssist: true, waitForAssist: true);
        check(sent.Count == 1 && settling == 2 && !result.Contains("unconfirmed"),
            "During another repeat, Assist waits for the temporary leader selection to clear without replaying its command.");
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
            check(sent.Count == 0, "An initially unbound persona receives no target or Follow key.");
            File.WriteAllLines(characterPath, personal);
            await GroupCommandRunner.Run(GroupCommand.Follow, leader, [leader, client], [], c => c == leader ? source :
                sent.Count == 0 ? left : left with { Target = target }, GroupTargetReader.PartyKey, Send, () => true, default);
            check(sent.Count == 2 && sent[0][0].Key == "F3" && sent[1][0].Key == "Ctrl+Shift+T",
                "The next request discovers a new persona binding without reloading settings or restarting.");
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
            check(sent.Count == 0, "Without an Assist binding, neither a Follow override nor a target key is sent.");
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
}
