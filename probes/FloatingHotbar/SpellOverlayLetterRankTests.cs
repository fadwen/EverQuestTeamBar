namespace TeamBar;

internal static class SpellOverlayLetterRankTests
{
    private static SpellOverlayCatalog Catalog(IEnumerable<LocalSpellRecord> records)
    {
        var byId = records.ToDictionary(s => s.Id);
        return new(new(byId.ToDictionary(p => p.Key, p => p.Value.Name), "fixture", null, byId));
    }
    private static LocalSpellRecord Spell(int id, string name, int group, int rank, int target = 5, int duration = 3, int[]? applies = null, int[]? procs = null) =>
        new(id, name, duration, target, 56, group, rank, true, [.. (applies ?? []).Select((child, i) => new LocalSpellEffect(i + 1, 374, 100, child, 100, 0)),
            .. (procs ?? []).Select((child, i) => new LocalSpellEffect(i + 6, 323, child, 0, 100, 0))]);

    internal static void Run(Action<bool, string> check)
    {
        var (sample, capture) = SpellOverlayTests.Fixture();
        // Shaped like Obliterator's Pact: each Rk. casts its own lettered trigger, and the self buff carries rank metadata.
        LocalSpellRecord[] pact = [Spell(800, "Fixture Pact", 80, 1, duration: 0, applies: [810]), Spell(801, "Fixture Pact Rk. II", 80, 5, duration: 0, applies: [811]),
            Spell(802, "Fixture Pact Rk. III", 80, 10, duration: 0, applies: [812])];
        LocalSpellRecord[] triggers = [Spell(810, "Fixture Pact Trigger Azia", 0, 0), Spell(811, "Fixture Pact Trigger Beza", 0, 0), Spell(812, "Fixture Pact Trigger Caza", 0, 0)];
        LocalSpellRecord[] effects = [Spell(820, "Fixture Pact Effect Azia", 82, 1, 6), Spell(821, "Fixture Pact Effect Beza", 82, 5, 6), Spell(822, "Fixture Pact Effect Caza", 82, 10, 6)];
        LocalSpellRecord[] cloak = [Spell(830, "Cloak", 83, 1, 6, procs: [833]), Spell(831, "Cloak Rk. II", 83, 5, 6) with { Effects = [new(1, 340, 35, 834, 100, 0)] },
            Spell(832, "Cloak Rk. III", 83, 10, 6, procs: [835])];
        LocalSpellRecord[] gaze = [Spell(833, "Gaze Azia", 0, 0), Spell(834, "Gaze Beza", 0, 0), Spell(835, "Gaze Caza", 0, 0)];
        LocalSpellRecord[] growl = [Spell(840, "Growl Azia", 84, 12), Spell(841, "Growl Beza", 84, 13), Spell(842, "Growl Caza", 84, 14),
            Spell(843, "Howl", 85, 1, duration: 0, applies: [840]), Spell(844, "Howl Rk. II", 85, 5, duration: 0, applies: [841]),
            Spell(845, "Howl Rk. III", 85, 10, duration: 0, applies: [842])];
        LocalSpellRecord[] median = [Spell(850, "Median Azia", 0, 0), Spell(851, "Median Beza", 0, 0), Spell(852, "Median Caza", 0, 0)];
        triggers = [.. triggers.Select((s, i) => s with { Effects = [new(1, 406, median[i].Id, 0, 100, 0)] })];
        var catalog = Catalog([.. pact, .. triggers, .. effects, .. cloak, .. gaze, .. growl, .. median]);
        foreach (var family in new[] { triggers, effects, gaze, growl[..3], median })
            foreach (var spell in family)
                check(catalog.MatchingSpellIds(spell.Id).SequenceEqual(family.Select(s => s.Id)),
                    "Azia, Beza and Caza form one family in rank order when rank metadata or every naming parent confirms it: " + spell.Name);
        check(catalog.MatchingSpellIds(800).SequenceEqual([800, 801, 802]) && !catalog.SameRankFamily(800, 810) && !catalog.SameRankFamily(810, 820)
            && !catalog.SameRankFamily(810, 850), "lettered ranks never join their parent, a sibling effect, or a lettered child");
        TargetCapture Seen(int id) => capture with { Buffs = capture.Buffs! with { Effects = [new(0, id, "Untrusted observed display name", capture.CharacterName, 18000, 56)] } };
        var watch = new SpellWatch(810, "Pact trigger", ClickKey: "Alt+1");
        var row = SpellOverlayRules.Evaluate(sample with { Spells = [watch] }, Seen(812), catalog: catalog).Rows.Single();
        check(row is { State: "Active", RemainingMilliseconds: 18000 } && ReferenceEquals(row.Rule, watch),
            "a watched Azia trigger counts a Caza trigger from a higher rank on the target");

        LocalSpellRecord[][] unconfirmed =
        [
            [Spell(860, "Flames Azia", 86, 2), Spell(861, "Flames Beza", 86, 2), Spell(862, "Flames Caza", 86, 2)],
            [Spell(863, "Darkness Azia", 0, 0), Spell(864, "Darkness Beza", 0, 0)],
            [Spell(865, "Wrong Rank Azia", 0, 0), Spell(866, "Wrong Rank Beza", 0, 0),
                Spell(867, "Wrong Rk", 87, 1, duration: 0, applies: [866]), Spell(868, "Wrong Rk Rk. II", 87, 5, duration: 0, applies: [865])],
            [Spell(869, "Disagree Azia", 0, 0), Spell(870, "Disagree Beza", 0, 0), Spell(871, "Disagree Rk", 88, 1, duration: 0, applies: [869]),
                Spell(872, "Disagree Rk Rk. II", 88, 5, duration: 0, applies: [870]), Spell(873, "Disagree Rk Rk. III", 88, 10, duration: 0, procs: [870])],
            [Spell(874, "Unranked Azia", 0, 0), Spell(875, "Unranked Beza", 0, 0),
                Spell(876, "Unranked One", 89, 1, duration: 0, applies: [874]), Spell(877, "Unranked Two Rk. II", 90, 5, duration: 0, applies: [875])],
            [Spell(878, "Loop Azia", 0, 0, applies: [879]), Spell(879, "Loop Beza", 0, 0, applies: [878])],
            [Spell(880, "Scope Azia", 91, 1), Spell(881, "Scope Beza", 91, 5, 6)],
        ];
        foreach (var records in unconfirmed)
        {
            var test = Catalog([.. records, .. pact, .. triggers]);
            check(test.MatchingSpellIds(records[0].Id).SequenceEqual([records[0].Id]) && test.MatchingSpellIds(records[1].Id).SequenceEqual([records[1].Id]),
                "letters stay separate spells without matching metadata or ranked parents that all agree: " + records[0].Name);
        }
        var mixed = Catalog([Spell(890, "Mixed Ward", 92, 1), Spell(891, "Mixed Ward Rk. II", 92, 5), Spell(892, "Mixed Ward Beza", 92, 5), Spell(893, "Beza Ward", 92, 5)]);
        check(mixed.MatchingSpellIds(890).SequenceEqual([890, 891]) && mixed.MatchingSpellIds(892).SequenceEqual([892]) && mixed.MatchingSpellIds(893).SequenceEqual([893]),
            "Rk. and lettered names never mix, and a letter only counts as a final rank word");
        LocalSpellRecord[] mend = [Spell(894, "Mend Azia", 93, 1), Spell(895, "Mend Azia Rk. II", 93, 5), Spell(896, "Mend Azia Rk. III", 93, 10), Spell(897, "Mend Beza", 93, 5)];
        var mending = Catalog(mend);
        check(mending.MatchingSpellIds(894).SequenceEqual([894, 895, 896]) && mending.SameRankFamily(895, 894) && Catalog(mend).SameRankFamily(894, 895)
            && mending.MatchingSpellIds(897).SequenceEqual([897]), "a lettered name with its own Rk. ranks keeps that family whichever rank is queried first");

        var data = SpellOverlayTests.InstalledNames();
        _ = data.Records ?? throw new InvalidDataException("Installed spell metadata is required for the lettered rank fixture.");
        foreach (int[] ids in new[] { new[] { 74632, 74633, 74634 }, [74638, 74639, 74640], [71493, 71494, 71495] })
            foreach (int id in ids)
                check(new SpellOverlayCatalog(data).MatchingSpellIds(id).SequenceEqual(ids),
                    "installed Obliterator's Pact Trigger and Effect VI and Ro's Burning Gaze VI link Azia, Beza and Caza: " + id);
        foreach (int id in new[] { 49644, 49647, 38322, 49791, 49793, 49794 })
            check(new SpellOverlayCatalog(data).MatchingSpellIds(id).SequenceEqual([id]),
                "installed Flames of Power and Encroaching Darkness letters stay separate variants: " + id);
        var installed = new SpellOverlayCatalog(data);
        check(installed.MatchingSpellIds(72953).SequenceEqual([72953, 72954, 72955]) && installed.SameRankFamily(72954, 72953)
            && new SpellOverlayCatalog(data).SameRankFamily(72953, 72954), "installed Spellbreaker's Mending XI Azia keeps its Rk. II and Rk. III");
    }
}
