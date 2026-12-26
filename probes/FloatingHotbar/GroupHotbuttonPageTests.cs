using TeamBar;

internal static class GroupHotbuttonPageTests
{
    internal static void Run(Action<bool, string> check)
    {
        string[] character =
        [
            "[Socials]", "Page2Button9Name=Follow", "Page2Button9Line1=/follow",
            "Page3Button12Name=Assist", "Page3Button12Line1=/assist",
            "[HotButtons2]", "Page1Button1=E20,@-1,0,0,Follow,", "Page1Button2=E35,@-1,0,0,Assist,",
            "Page2Button1=E763,@-1,0,0,,"
        ];
        string[] slots = ["[KeyMaps]", "KEYMAPPING_HOT2_1_1=1610612756", "KEYMAPPING_HOT2_2_1=1610612757"];
        const string select = "KEYMAPPING_HOTPAGE2_1_1=1073741826", restore = "KEYMAPPING_HOTPAGE2_2_1=1073741827";
        string[] keys = [.. slots, select, restore];
        static HotbarPages Pages(byte first, byte second)
        {
            byte[] before = new byte[11], after = new byte[11];
            before[1] = first; after[1] = second;
            return HotbarPages.FromReadings(before, after);
        }
        var pageOne = Pages(0, 0);
        var pageTwo = Pages(1, 1);
        var follow = GroupCommand.Follow;
        GroupHotbutton Inactive(string[] settings) => GroupHotbutton.Resolve(follow, character, settings, pageTwo);
        var planned = Inactive(keys);
        check(planned is { Key: "Ctrl+Shift+T", Slot: { Bar: 2, Page: 1, Button: 1 },
            Switch: { OriginalPage: 2, SelectKey: "Shift+1", RestoreKey: "Shift+2" } } &&
            GroupHotbutton.Resolve(GroupCommand.Assist, character, keys, pageTwo) is
                { Key: "Ctrl+Shift+Y", Slot.Button: 2, Switch.OriginalPage: 2 },
            "Follow and Assist use the social's hotbar page and preserve the original page and action key.");
        var active = GroupHotbutton.Resolve(follow, character, slots, pageOne);
        check(active is { Key: "Ctrl+Shift+T", Switch: null, MissingHotkey: false } && planned.SameAction(active) &&
            !planned.SameAction(GroupHotbutton.Resolve(follow, [.. character, "[Socials]", "Page2Button9Line2=/stand"], slots, pageOne)),
            "An already selected page needs no page keys. Rechecking the action tolerates the page switch but detects social edits.");
        check(GroupHotbutton.Resolve(follow, [], slots, pageOne) is { Key: null, MissingHotkey: true } &&
            GroupHotbutton.Resolve(follow, character[..3], slots, pageOne) is { Key: null, MissingHotkey: true, SocialName: "Follow" } &&
            GroupHotbutton.Resolve(GroupCommand.Assist, character, [], pageOne) is { Key: null, MissingHotkey: true } &&
            GroupHotbutton.Resolve(follow, [.. character, "[KeyMaps]", "KEYMAPPING_HOT2_1_1=0"], slots, pageOne)
                is { Key: null, MissingHotkey: true, Slot.Button: 1 },
            "Identify missing socials, unplaced socials and empty or explicitly cleared hotbutton assignments.");
        string[] twoSlots = [.. character, "Page1Button3=E20,@-1,0,0,Follow too,"];
        check(GroupHotbutton.Resolve(follow, twoSlots, [], pageOne).MissingHotkey &&
            !GroupHotbutton.Resolve(follow, twoSlots, ["[KeyMaps]", "KEYMAPPING_HOT2_3_2=invalid"], pageOne).MissingHotkey &&
            !GroupHotbutton.Resolve(follow, character, ["[KeyMaps]", "KEYMAPPING_HOT2_1_2=60"], pageOne).MissingHotkey &&
            !GroupHotbutton.Resolve(follow, character, ["[KeyMaps]", "KEYMAPPING_HOT2_1_1=0", "KEYMAPPING_HOT2_1_1=0"], pageOne).MissingHotkey &&
            !new GroupHotbutton.SavedBindings([], [], "Read failed").Find(follow).MissingHotkey,
            "Every placement must be unbound. Invalid, reserved or duplicate keys and unreadable files remain errors.");
        string[] shared = [.. keys, "KEYMAPPING_HOTPAGE1_1_1=1073741826", "KEYMAPPING_HOTPAGE1_2_1=1073741827"];
        check(Inactive(shared) == planned && GroupHotbutton.Resolve(GroupCommand.Assist, character, shared, pageTwo)
            is { Key: "Ctrl+Shift+Y", Switch: { SelectKey: "Shift+1", RestoreKey: "Shift+2" } },
            "Follow and Assist accept shared page shortcuts in both directions.");
        var missing = Inactive([.. slots, select]);
        check(Inactive([]) is { Key: null, MissingHotkey: true, Switch: null },
            "A slot without an assigned key can type the command without switching to its inactive page.");
        check(missing is { Key: null, MissingHotkey: false } && missing.Detail.Contains(GroupHotbutton.MissingPageKey(2, 2)) &&
            Inactive([.. slots, restore]).Key is null && Inactive([.. keys, select]).Key is null,
            "Require a saved assignment for each needed page and reject duplicate definitions of the same INI field.");
        check(Inactive([.. shared, "KEYMAPPING_HOT7_5_1=1610612756"]) is { Key: null, MissingHotkey: false } conflict &&
            conflict.Detail.Contains(GroupHotbutton.MissingButtonKey(2, 1)),
            "Shared page shortcuts do not authorize a shared social button key.");
        check(GroupHotbutton.Resolve(follow, character, keys, Pages(0, 1)) is { Key: null, MissingHotkey: false } &&
            GroupHotbutton.Resolve(follow, character, keys, Pages(10, 10)).Key is null &&
            GroupHotbutton.Resolve(follow, character, keys).Key is null &&
            GroupHotbutton.Resolve(follow, [.. character, "Page1Button1=E763,@-1,0,0,,"], keys, pageTwo).Key is null,
            "Page shortcuts cannot authorize an unknown, unstable or invalid page or a conflicting destination slot.");

        var personal = new GroupHotbutton.SavedBindings([.. character, "[KeyMaps]", "KEYMAPPING_HOTPAGE2_1_1=0"],
            [.. keys, "KEYMAPPING_HOTPAGE2_1_2=268435491"]) { Pages = pageTwo };
        check(personal.PageKey(2, 1) == "Alt+H" && personal.PageKey(1, 1) is null &&
            personal.Find(follow) is { Switch: { SelectKey: "Alt+H", RestoreKey: "Shift+2" } } &&
            Inactive([.. keys, "KEYMAPPING_HOT3_3_1=1073741826", "KEYMAPPING_HOTPAGE2_1_2=268435491"]).Switch?.SelectKey == "Shift+1" &&
            Inactive([.. slots, restore, "KEYMAPPING_HOTPAGE2_1_2=268435491", "KEYMAPPING_HOTPAGE3_1_1=268435491"])
                .Switch?.SelectKey == "Alt+H",
            "Prefer the saved primary even if shared. A cleared primary can use a shared alternate for the same bar.");
        var last = new GroupHotbutton.SavedBindings([], ["[KeyMaps]", "KEYMAPPING_HOTPAGE11_10_2=1073741835",
            "KEYMAPPING_HOTPAGE12_1_1=1073741826", "KEYMAPPING_HOTPAGE1_11_1=1073741827", "KEYMAPPING_HOTPAGE1_2_1=60"]);
        check(last.PageKey(11, 10) == "Shift+0" && last.PageKey(11, 1) is null &&
            last.PageKey(12, 1) is null && last.PageKey(1, 11) is null && last.PageKey(1, 2) is null,
            "Explicit bindings support eleven bars and ten pages, and reject out-of-range commands and reserved party keys.");

        string[] secondSlot = [.. keys, "KEYMAPPING_HOT2_3_1=268435491"];
        var equivalent = GroupHotbutton.Resolve(follow, [.. character, "Page2Button3=E20,@-1,0,0,Go,"], secondSlot, pageTwo);
        var combined = GroupHotbutton.Resolve(follow, [.. character, "Page2Button3=E0,@-1,0,0,Go,",
            "[Socials]", "Page1Button1Line1=/stand", "Page1Button1Line2=/follow"], secondSlot, pageTwo);
        check(equivalent is { Key: "Alt+H", Switch: null, Slot.Page: 2 } && combined.SameAction(planned) && combined.Switch != null &&
            GroupHotbutton.Resolve(follow, [.. character, "Page1Button3=E20,@-1,0,0,Go,"], secondSlot, pageTwo)
                is { Key: null, MissingHotkey: false },
            "Prefer plain socials, then the active page. Equally ranked inactive placements remain ambiguous.");
        CheckSequence(check, pageOne, Pages(2, 2));
    }

    private static void CheckSequence(Action<bool, string> check, HotbarPages one, HotbarPages three)
    {
        const int pid = 21;
        const string select = "KEYMAPPING_HOTPAGE2_3_1=1073741828", restore = "KEYMAPPING_HOTPAGE2_1_1=1073741826";
        const string button = "KEYMAPPING_HOT2_12_2=1610612756";
        ClientBinding[] clients = [new("elm-clr", pid, 100)];
        RoutedTap[] Route(string middle)
        {
            var target = new TargetSelector(CharacterId: "elm");
            var team = new TeamDefinition(1, [new("elm", "Elm")], [new("elm-clr", "elm", "Cleric")],
                [new("route", "Page test", [new(target, "Hotbar 2 page 3") { PauseAfterMilliseconds = 500 },
                    new(target, middle), new(target, "Hotbar 2 page 1")])]);
            Routing.Validate(team, clients);
            return Routing.Resolve(team, "route", clients);
        }
        foreach (string label in new[] { "Hotbar 0 page 1", "Hotbar 2 page 11", "Hotbar 02 page 3",
            "Hotbar 12 button 1", "Hotbar 1 button 13", "Hotbar 2 button 01", "Hotbar 1 button 2 extra" })
        {
            bool rejected = false;
            try { Route(label); }
            catch (InvalidDataException) { rejected = true; }
            check(rejected, "Reject malformed hotbar step: " + label);
        }

        var files = new GroupHotbutton.SavedBindings([], ["[KeyMaps]", select, restore, button,
            "KEYMAPPING_HOTPAGE1_3_1=1073741828", "KEYMAPPING_HOTPAGE1_1_1=1073741826"]) { Pages = one };
        var switched = files with { Pages = three };
        var slots = Route("Hotbar 2 button 12");
        check(HotbarSequence.Evaluate(slots, 0, null, 0, files with { Settings = ["[KeyMaps]", select, button] })
                is { Tap: null, Problem: not null } &&
            HotbarSequence.Evaluate(slots, 0, null, 0, files with { Settings = ["[KeyMaps]", select, restore] })
                is { Tap: null, Problem: not null },
            "A missing return or slot binding blocks the outbound page change before the first key.");
        check(HotbarSequence.Evaluate([slots[2]], 0, null, 0, files with { Settings = [] })
                is { Tap: null, PageConfirmed: true, Problem: null },
            "An already active destination needs no shortcut and emits no key.");

        check(HotbarSequence.Evaluate(slots, 0, null, 0, files with { Settings = [.. files.Settings, "KEYMAPPING_HOT4_1_1=1610612756"] })
                is { Tap: null, Problem: { } reason } && reason == GroupHotbutton.MissingButtonKey(2, 12),
            "Shared button keys still block a numbered action before the initial page change.");
        RoutedTap OtherBar(int page)
        {
            var step = new HotbarPageStep(1, page);
            return slots[0] with { PageStep = step, Key = step.Key };
        }
        RoutedTap[] together = [slots[0], OtherBar(3), slots[1], slots[2], OtherBar(1)];
        byte[] both = [2, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var bothThree = files with { Pages = HotbarPages.FromReadings(both, both) };
        var auto = slots[..2].Select(t => t with { RestoreHotbarPages = true }).ToArray();
        var planned = HotbarSequence.Evaluate(auto, 0, null, 0, files);
        check(planned.Tap?.Key == "Shift+3" && planned.PreparedRoute is { Length: 3 } &&
            planned.PreparedRoute[2] is { PageStep: { Bar: 2, Page: 1 }, ReturnPageKey: "Shift+1", PauseAfterMilliseconds: 0 },
            "Automatic return captures the live page without persisting a fixed destination or copying the preceding pause.");
        var route = planned.PreparedRoute!;
        var waiting = new ScheduledTapSequence([auto[1], auto[1] with { ProcessId = 22 }]);
        waiting.AssignTurns([pid], false);
        check(waiting.Due(0).Single().ProcessId == 22 && waiting.HotbarChecks(0).Single().Steps[0].ProcessId == 22 &&
            waiting.TakeReady(0, new() { [22] = auto[1] with { ProcessId = 22 } }).Single().ProcessId == 22,
            "A queued receiver does not hold up the same button on an independent character.");
        waiting.Acknowledge(1);
        waiting.AssignTurns([], false);
        check(waiting.Due(2).Single().ProcessId == pid, "Only the waiting recipient joins after the page reservation ends.");
        var recovery = new ScheduledTapSequence(auto);
        recovery.PrepareRoute(pid, route);
        recovery.ObserveSelection(pid, 0, true);
        recovery.TakeReady(500, new() { [pid] = HotbarSequence.Evaluate(route, 1, null, 500, switched).Tap! });
        recovery.Acknowledge(501);
        var returning = HotbarSequence.Evaluate(route, 2, null, 601, switched);
        recovery.PreparePage(pid, returning.Attempt!);
        recovery.TakeReady(601, new() { [pid] = returning.Tap! });
        check(recovery.OnlyReturnsUndelivered() && recovery.DeferUnsent(602) && recovery.Count == 1,
            "A late held-key rejection defers only the automatic return on a finite button.");
        var rejectedReturn = recovery.HotbarChecks(1702).Single();
        var again = HotbarSequence.Evaluate(route, rejectedReturn.Index, rejectedReturn.SentPage, 1702, switched);
        check(again.Attempt?.Retry == true && again.Tap?.Key == "Shift+1",
            "Check the original page again before retrying the return after a rejection.");
        recovery.PreparePage(pid, again.Attempt!);
        recovery.TakeReady(1702, new() { [pid] = again.Tap! });
        check(recovery.DeferUndelivered(1703, new Dictionary<int, int> { [pid] = 3 }, finishManual: true) &&
            HotbarSequence.Evaluate(route, 2, recovery.HotbarChecks(2803).Single().SentPage, 2803, switched)
                is { Tap: null, Problem: not null }, "A second rejected return ends the retry without replaying the action.");
        check(HotbarSequence.Evaluate(auto, 0, null, 0, files with { Settings = ["[KeyMaps]", select, button] })
                is { Tap: null, Problem: { } message } && message == GroupHotbutton.MissingPageKey(2, 1) &&
            HotbarSequence.Evaluate(auto, 0, null, 0, switched with { Settings = ["[KeyMaps]", button] })
                is { PageConfirmed: true, PreparedRoute: null },
            "Preflight requires an EQ return key only for a bar that needs to move.");
        var alternate = files with { Settings = [.. files.Settings, "KEYMAPPING_HOTPAGE2_2_1=1073741827"],
            Pages = HotbarPages.FromReadings([0,1,0,0,0,0,0,0,0,0,0], [0,1,0,0,0,0,0,0,0,0,0]) };
        check(HotbarSequence.Evaluate(auto, 0, null, 0, alternate).PreparedRoute![2].ReturnPageKey == "Shift+2" &&
            HotbarSequence.Evaluate(route, 2, null, 0, alternate) is { Tap: null, Problem: not null } &&
            HotbarSequence.Evaluate(route, 2, null, 0, files) is { Tap: null, PageConfirmed: true },
            "Each client uses its own starting page. A manual page change is never overwritten or repeated.");
        var remapped = switched with { Settings = ["[KeyMaps]", select, button, "KEYMAPPING_HOTPAGE2_1_1=1073741829"] };
        check(HotbarSequence.Evaluate(route, 2, null, 0, remapped) is { Tap: null, Problem: not null } &&
            HotbarSequence.Evaluate(route, 2, null, 0, switched with { Pages = null }) is { Tap: null, RestoreWait: not null },
            "A changed return binding fails closed and an unavailable live page waits without sending.");
        var multi = together[..3].Select(t => t with { RestoreHotbarPages = true }).ToArray();
        var combined = HotbarSequence.Evaluate(multi, 0, null, 0, files).PreparedRoute!;
        check(combined.Length == 5 && HotbarSequence.Evaluate(combined, 3, null, 0, bothThree).Tap?.Key == "Shift+1" &&
            HotbarSequence.Evaluate(combined, 4, null, 0, files) is { Tap: null, PageConfirmed: true },
            "The first read captures both bar origins before a shared key moves them. One return can satisfy both.");
        var revisit = new[] { auto[0], auto[1], slots[2], auto[0] };
        check(HotbarSequence.Evaluate(revisit, 0, null, 0, files).PreparedRoute is { Length: 5 } &&
            HotbarSequence.Evaluate([.. auto, slots[2]], 0, null, 0, files).PreparedRoute is { } explicitReturn &&
            HotbarSequence.Evaluate(explicitReturn, 3, null, 0, files) is { Tap: null, PageConfirmed: true },
            "Revisiting a bar restores it once, and an explicit return to its starting page needs no duplicate key.");
        check(HotbarSequence.Evaluate(together, 1, null, 0, bothThree) is { Tap: null, PageConfirmed: true } &&
            HotbarSequence.Evaluate(together, 2, null, 0, bothThree).Tap?.Key == "Ctrl+Shift+T" &&
            HotbarSequence.Evaluate(together, 3, null, 0, bothThree).Tap?.Key == "Shift+1" &&
            HotbarSequence.Evaluate(together, 4, null, 0, files) is { Tap: null, PageConfirmed: true },
            "A shared key can satisfy adjacent switch steps for both bars without sending a duplicate key, including on return.");
        check(HotbarSequence.Evaluate(together, 2, null, 0, switched) is { Tap: null, Problem: not null } &&
            HotbarSequence.Evaluate(together, 4, null, 0, bothThree) is { Tap: null, Problem: not null },
            "An unexpected page still blocks an action and cannot satisfy a different switch.");
        foreach (var steps in new[] { slots, Route("Alt+1") })
        {
            var plan = new ScheduledTapSequence(steps);
            HotbarSequence.Decision Read(long now, GroupHotbutton.SavedBindings snapshot)
            {
                var step = plan.HotbarChecks(now).Single();
                return HotbarSequence.Evaluate(step.Steps, step.Index, step.SentPage, now, snapshot);
            }
            RoutedTap Take(long now, HotbarSequence.Decision result)
            {
                if (result.Attempt is { } attempt) plan.PreparePage(pid, attempt);
                return plan.TakeReady(now, result.Tap is { } tap ? new() { [pid] = tap } : null).Single();
            }

            check(Take(0, Read(0, files)) is { Key: "Shift+3", PageStep: null, Scan: 4, Modifiers: 1 },
                "A stored page step resolves to the character's saved page key.");
            plan.Acknowledge(10);
            long poll = plan.NextReadyAt;
            var pending = plan.HotbarChecks(poll).Single();
            long deadline = pending.SentPage!.Deadline;
            check(pending.Index == 0 && pending.SentPage is { FromPage: 1, Retry: false } &&
                Read(poll, files) is { Tap: null, PageConfirmed: false, Problem: null } &&
                Read(deadline, switched) is { Tap: null, PageConfirmed: true },
                "Poll without resending. Even a late confirmation must not trigger a retry.");
            var manual = new byte[11];
            manual[1] = 1;
            check(Read(deadline, files with { Pages = HotbarPages.FromReadings(manual, manual) }) is { Tap: null, Problem: not null } &&
                Read(deadline, files with { Pages = HotbarPages.FromReadings(manual, new byte[11]) }) is { Tap: null, Problem: not null } &&
                Read(deadline, files with { Settings = ["[KeyMaps]", "KEYMAPPING_HOTPAGE2_3_1=1073741829", restore, button] })
                    is { Tap: null, Problem: not null } &&
                Read(deadline, files with { Settings = ["[KeyMaps]", select, button] }) is { Tap: null, Problem: not null },
                "A manual page change, unstable page, different shortcut or missing return prevents a retry.");
            plan.ObserveSelection(pid, poll, false);
            var retry = Read(deadline, files);
            check(retry.Attempt is { Retry: true } && Take(deadline, retry).Key == "Shift+3",
                "Retry only the outbound page shortcut when the original page is still verified.");
            plan.Acknowledge(deadline + 10);
            long confirmed = plan.NextReadyAt;
            long retryDeadline = plan.HotbarChecks(confirmed).Single().SentPage!.Deadline;
            check(retryDeadline > deadline && Read(retryDeadline, files) is { Tap: null, Problem: not null } &&
                Read(confirmed, switched).PageConfirmed == true,
                "The retry needs its own confirmation. A second timeout stops without a third press.");
            plan.ObserveSelection(pid, confirmed, true);
            long due = confirmed + 500;
            check(!plan.HotbarChecks(due - 1).Any() && plan.HotbarChecks(due).Single() is { Index: 1, SentPage: null } &&
                Read(due, files) is { Tap: null, Problem: not null },
                "The pause starts on confirmation and changing the page during it blocks the next key.");
            var action = Read(due, switched);
            check(action.Problem is null && Take(due, action).Key == (steps[1].ButtonStep != null ? "Ctrl+Shift+T" : "Alt+1"),
                "Use the resolved button shortcut or the recorded key only on the confirmed page.");
            plan.Acknowledge(due + 10);
            check(Take(due + 10, Read(due + 10, switched)).Key == "Shift+1", "The explicit return step selects page one.");
            plan.Acknowledge(due + 20);
            long back = plan.HotbarChecks(plan.NextReadyAt).Single().SentPage!.Deadline;
            var resend = Read(back, switched);
            check(resend.Attempt is { FromPage: 3, Retry: true } && Take(back, resend).Key == "Shift+1",
                "A missed return retries that page only, without replaying the numbered button or recorded key.");
            plan.Acknowledge(back + 10);
            long end = plan.NextReadyAt;
            check(plan.Count == 1 && Read(end, files).PageConfirmed == true, "The return page also needs live confirmation.");
            plan.ObserveSelection(pid, end, true);
            check(plan.Count == 0 && !plan.InFlight, "The sequence completes after confirming the return page.");
        }

        var repeat = new ScheduledTapSequence(slots.Select(t => t with { RepeatInterval = new(1000, 1000) }).ToArray());
        var initial = HotbarSequence.Evaluate(slots, 0, null, 0, files);
        repeat.PreparePage(pid, initial.Attempt!);
        repeat.TakeReady(0, new() { [pid] = initial.Tap! });
        repeat.Suspend(pid, 1);
        repeat.Acknowledge(2);
        long next = repeat.NextReadyAt;
        check(repeat.RejoinAvailable(next, _ => true).Single() == pid &&
            repeat.HotbarChecks(next).Single() is { Index: 0, SentPage: null },
            "A recipient suspended during page-key delivery starts the next cycle without a stale confirmation deadline.");
    }
}
