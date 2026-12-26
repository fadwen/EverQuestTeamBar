using Result = TeamBar.AbilityCommandGuard.Result;
namespace TeamBar;

internal static class AbilityCommandTests
{
    internal static void Run(Action<bool, string> check)
    {
        string[] persona = ["[HotButtons8]", "Page1Button4=U0,A624,instance,70886,,Sample",
            "[HotButtons3]", "Page1Button3=E867,@-1,0,0,,"];
        var keys = new AbilityKeys(new(persona, ["[KeyMaps]", "KEYMAPPING_HOT3_3_1=0"]));
        var aa = keys.Bind(new(747, "Sample AA", 0, null, "", 0));
        var item = keys.Bind(new(70886, "Knight's Chestguard +1", -1, null, "", 0));
        check(aa.Command == new TypeTextStep("/alt activate 747",true) &&
            item.Command == new TypeTextStep("/useitem \"Knight's Chestguard +1\"",true) &&
            new AbilityKeys(new([], [])).Bind(aa).Command == aa.Command &&
            new AbilityKeys(new([], [])).Bind(item).Command == item.Command &&
            keys.Bind(new(747, "Sample spell", 1, null, "", 0)).Command is null,
            "Unplaced or unbound AAs and click items use activation IDs and quoted names. Gems retain their shortcut rules.");
        AbilityAction Bind(params string[] lines) =>
            new AbilityKeys(new(persona, ["[KeyMaps]", ..lines])).Bind(aa);
        var bound = Bind("KEYMAPPING_HOT3_3_2=30");
        check(bound.AutomaticKey == "A" && bound.Command is null &&
            Bind("KEYMAPPING_HOT3_3_2=30","KEYMAPPING_HOT4_1_1=30").AutomaticKey is null &&
            Bind("KEYMAPPING_HOT3_3_1=invalid").AutomaticKey is null &&
            new AbilityKeys(new([], [], "File unavailable")).Bind(aa).Command is null &&
            new AbilityKeys(new(persona, []) { Pages = HotbarPages.FromReadings(new byte[11], new byte[] {0,0,1,0,0,0,0,0,0,0,0}) }).Bind(aa).Command is null,
            "A usable shortcut wins. Conflicts, unreadable files and unverified pages cannot authorize typing.");
        check((item with { AmbiguousItemName = true }).Command is null &&
            new[] { "Line\nbreak", "Name\" /say other", "Text;other", "%t", "Non-ASCII…", new string('z',200) }
                .All(name => (item with { Name = name }).Command is null),
            "Unsafe, ambiguous or non-typeable item names cannot be used for commands.");

        var (bar, current) = SpellOverlayTests.Fixture();
        var capture = current with { Target = null, Buffs = null };
        var client = new DetectedClient(capture.ProcessId,capture.ProcessStartedUtcTicks,1,0,new(capture.CharacterName,10,130));
        foreach (var source in new[] { aa, item })
        {
            var rule = new SpellWatch(source.Id,source.Name,source.Kind,Alias:"Not command text") { AutoKey = true };
            var request = new SpellClickRequest("tap",OverlayId:bar.Id,SpellId:rule.SpellId,Target:rule.Target,
                ProcessId:client.ProcessId,Started:client.StartedUtcTicks,Class:capture.CharacterClass,ZoneId:capture.Zone.Id,
                Key:source.AutomaticKey,AbilitySource:source.Identity);
            RoutedTap Resolve(SpellWatch watch, SpellClickRequest click) => SpellOverlayClickRules.Resolve(
                new(1,[bar with { Spells=[watch] }]),click,[client],(_,_)=>capture,(_,_)=>source);
            var tap = Resolve(rule, request);
            var manual = Resolve(rule with { AutoKey=false, ClickKey="A" },request with { Key="A" });
            check(tap.TextStep == source.Command && tap.Scan==0 && manual.TextStep==null && manual.Key=="A" &&
                SpellOverlayClickRules.CheckSend(rule, source with { Seconds=4 },request)==SpellSendCheck.Cooling &&
                SpellOverlayClickRules.CheckSend(rule, source with { Key="A" },request)==SpellSendCheck.Changed &&
                SpellOverlayClickRules.CheckSend(rule, source,request with { Key="/say something" })==SpellSendCheck.Changed,
                "Resolve rebuilds the command from live data. User chords, cooldowns and changed bindings retain priority.");
            var text = tap.TextStep!;
            var guard = new AbilityCommandGuard(client,text);
            EqUiChatReader.Snapshot Chat(string draft, ulong focus=11, ulong address=11) =>
                new(client,focus,false,draft.Length>0,new(address,0,0,100,20,draft)) { ChatFocused=focus==address };
            var empty = Chat("",0);
            check(guard.Observe(Chat("existing"),1,0)==Result.Busy && guard.Observe(Chat(""),1,0)==Result.Busy &&
                guard.Observe(empty with { HasDraft=true },1,0)==Result.Busy &&
                guard.Observe(empty with { OtherTextInputFocused=true },1,0)==Result.Busy &&
                guard.Observe(empty,1,0)==Result.Allow && guard.Observe(empty,2,30)==Result.Wait &&
                guard.Observe(empty,2,900)==Result.Changed,
                "An existing draft or focused edit blocks automatic typing. Slash must open chat promptly.");
            var plan = new ScheduledTapSequence([tap with { RepeatInterval=new(1000,1000) }],_=>1000);
            plan.SkipCycle(client.ProcessId,0);
            check(!plan.Due(999).Any() && plan.Due(1000).Single().TextIndex==1,
                "A cooling typed repeat skips a whole cycle without sending a partial command.");
            long now=1000;
            for(int i=1; i<=guard.EnterIndex; i++)
            {
                var step = plan.Due(now).Single();
                if (i == 2 || i == guard.EnterIndex)
                {
                    var lagging = i == 2 ? empty : Chat(text.Text[..^1]);
                    check(guard.Observe(lagging, i, now) == Result.Wait,
                        "The chat guard waits while EQ updates the slash or the last letter.");
                    plan.WaitForInput(client.ProcessId, now, awaitingChat: true);
                    long retry = now + ScheduledTapSequence.ChatRefreshMilliseconds;
                    check(retry - now == 16 && plan.HasReservations && !plan.InFlight &&
                        !plan.Due(retry - 1).Any() && ReferenceEquals(plan.Due(retry).Single(), step),
                        "One frame later the same command step is checked again without resending a letter or releasing the recipient.");
                    now = retry;
                }
                if(step.TextIndex!=i || guard.Observe(i==1 ? empty : Chat(text.Text[..(i-1)]),i,now)!=Result.Allow)
                    throw new InvalidDataException("Command prefix refused at step " + i);
                if (i==guard.EnterIndex)
                {
                    check(step.Key=="Enter" && guard.Observe(Chat(text.Text[..^1]),i,now)==Result.Wait &&
                        guard.Observe(Chat(text.Text+"X"),i,now)==Result.Changed &&
                        guard.Observe(Chat(text.Text,12,12),i,now)==Result.Changed &&
                        guard.Observe(Chat(text.Text,0),i,now)==Result.Changed &&
                        guard.Observe(Chat(text.Text),i,now+2000)==Result.Changed,
                        "Enter requires the exact entire command, original focused field and timely input.");
                }
                plan.TakeReady(now);
                plan.Acknowledge(now+=50);
            }
            check(!plan.HasReservations && plan.Due(now+1000).Single().TextIndex==1,
                "After Enter the recipient is available and the next cycle starts with a new slash.");
            plan.TakeReady(now += 1000);
            plan.Acknowledge(now += 50);
            plan.WaitForInput(client.ProcessId, now);
            check(plan.NextReadyAt == now + 70, "Physical input conflicts retain their normal wait even during a command.");
            plan.WaitForInput(client.ProcessId, now + 70, awaitingChat: true);
            plan.StopAll();
            check(!plan.Due(now + 1000).Any() && !plan.HasReservations,
                "A pending chat refresh cannot resume a cancelled command.");
        }
    }
}
