namespace TeamBar;

internal static class SpellInstallationCatalogTests
{
    internal static void Run(string output)
    {
        var checks = new List<string>();
        void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidDataException(description);
            checks.Add(description);
        }
        Run(Check, output);
        CollectorFormat.WriteNew(output, new { passed = true, checks, processMemoryRead = false, gameInputSent = false });
    }

    internal static void Run(Action<bool, string> check, string output)
    {
        string root = Path.GetFullPath(output) + ".spell-installations-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(root);
        try
        {
            string Line(int id, string name, int group)
            {
                var fields = Enumerable.Repeat("0", LocalSpellRecord.FieldCount).ToArray();
                fields[0] = id.ToString(); fields[1] = name; fields[12] = "100"; fields[30] = "5";
                fields[36] = "1"; fields[LocalSpellRecord.IconColumn] = "45"; fields[132] = group.ToString(); fields[165] = "";
                return string.Join('^', fields);
            }
            DetectedClient Make(string folder, string character, string prefix, int secondGroup, int pid)
            {
                string directory = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
                File.WriteAllBytes(Path.Combine(directory, "eqgame.exe"), []);
                File.WriteAllText(Path.Combine(directory, "LaunchPad.ini"), "[Settings]\nid=eq\nappName=EverQuest\n");
                string spells = Path.Combine(directory, "spells_us.txt");
                File.WriteAllLines(spells, [Line(900001, prefix + " ward", 100), Line(900002, prefix + " ward Rk. II", secondGroup)]);
                File.SetLastWriteTimeUtc(spells, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                return new(pid, 1, pid, 0, new(character, 10, 130)) { ExecutablePath = Path.Combine(directory, "eqgame.exe") };
            }
            var first = Make("Custom Live one", "First", "Alpha", 100, 101);
            var second = Make("Custom Live two", "Second", "Bravo", 200, 102);
            string FirstFile(DetectedClient client) => Path.Combine(Path.GetDirectoryName(client.ExecutablePath)!, "spells_us.txt");
            var a = new FileInfo(FirstFile(first)); var b = new FileInfo(FirstFile(second));
            check(a.Length == b.Length && a.LastWriteTimeUtc == b.LastWriteTimeUtc,
                "Two independent installation fixtures deliberately share spell-file size and timestamp.");
            var firstNames = SpellNameCatalog.ReadForClient(first);
            var secondNames = SpellNameCatalog.ReadForClient(second);
            check(firstNames.Error is null && secondNames.Error is null && firstNames.Names[900001] == "Alpha ward" &&
                secondNames.Names[900001] == "Bravo ward" && !ReferenceEquals(firstNames, secondNames),
                "Spell names stay bound to their client's custom installation despite identical file stamps.");
            check(ReferenceEquals(SpellNameCatalog.ReadForClient(first), firstNames) &&
                ReferenceEquals(SpellNameCatalog.ReadForClient(second), secondNames),
                "Interleaved clients reuse their own spell catalogs instead of evicting each other's current data.");
            SpellOverlayManagerWindow.TestInstallationCatalogs(check, root, first, second, firstNames, secondNames);
            File.WriteAllText(FirstFile(first), File.ReadAllText(FirstFile(first)).Replace("Alpha", "Cedar", StringComparison.Ordinal));
            File.SetLastWriteTimeUtc(FirstFile(first), a.LastWriteTimeUtc.AddSeconds(2));
            var patched = SpellNameCatalog.ReadForClient(first);
            check(patched.Names[900001] == "Cedar ward" && !ReferenceEquals(firstNames, patched) &&
                ReferenceEquals(secondNames, SpellNameCatalog.ReadForClient(second)),
                "Patching one installation refreshes its spell catalog without changing another installation's catalog.");
            File.AppendAllText(Path.Combine(Path.GetDirectoryName(first.ExecutablePath)!, "LaunchPad.ini"), "environment=Beta\n");
            check(SpellNameCatalog.ReadForClient(first).Error is not null &&
                SpellNameCatalog.ReadForClient(second).Names[900001] == "Bravo ward",
                "A changed non-Live installation is rejected without falling back to another client's spell definitions.");
            File.Delete(FirstFile(second));
            check(SpellNameCatalog.ReadForClient(second).Error is not null,
                "A removed spell file is reported unavailable instead of returning cached definitions.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    internal static void CheckResolverCache(Action<bool, string> check, string executable, string output)
    {
        string root = Path.GetFullPath(output) + ".resolver-installations-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(root);
        try
        {
            string first = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "First Live")).FullName, "eqgame.exe");
            string second = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "Second Live")).FullName, "eqgame.exe");
            File.Copy(executable, first); File.Copy(executable, second);
            var a = TargetLayoutResolver.FileLayout(first);
            var b = TargetLayoutResolver.FileLayout(second);
            check(!ReferenceEquals(a.Image, b.Image) && a.Image.Hash == b.Image.Hash,
                "Independent installation paths resolve separate images even when the game binaries are identical.");
            check(ReferenceEquals(a, TargetLayoutResolver.FileLayout(first)) && ReferenceEquals(b, TargetLayoutResolver.FileLayout(second)),
                "Interleaved target readers preserve their own resolved layouts for session verification.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}

public partial class SpellOverlayManagerWindow
{
    internal static void TestInstallationCatalogs(Action<bool, string> check, string root, DetectedClient first, DetectedClient second,
        SpellNames firstNames, SpellNames secondNames)
    {
        var manager = new SpellOverlayManagerWindow(Path.Combine(root, "fixture-overlays.json"), reviewOnly: true);
        try
        {
            manager.detected = [first, second];
            var (definition, capture) = SpellOverlayTests.Fixture();
            var rule = new SpellWatch(900001, "Fixture ward", ExpandTriggered: false);
            definition = definition with { Character = first.Character.Name, Spells = [rule] };
            manager.selected = definition;
            check(manager.SelectedCatalogClient() == first, "The spell editor selects the installation belonging to its selected character.");
            manager.selected = definition with { Character = second.Character.Name };
            check(manager.SelectedCatalogClient() == second, "Changing the editor's character selects that character's installation.");
            TargetCapture For(DetectedClient client) => capture with
            {
                ProcessId = client.ProcessId, CharacterName = client.Character.Name,
                Buffs = capture.Buffs! with { ProcessId = client.ProcessId, CharacterName = client.Character.Name,
                    Effects = [new(0, 900002, "Fixture second rank", client.Character.Name, 10000)] }
            };
            manager.SetCatalog(secondNames);
            var a = manager.EvaluateReading(definition, For(first), null, firstNames);
            var b = manager.EvaluateReading(definition with { Character = second.Character.Name }, For(second), null, secondNames);
            check(a.Rows.Single().State == "Active" && b.Rows.Single().State == "Missing",
                "Simultaneous overlays use each character's spell grouping, independently of the editor's current catalog.");
            manager.TestCatalogRefreshRaces(check, first, second, firstNames, secondNames);
        }
        finally { manager.Close(); }
    }

    private void TestCatalogRefreshRaces(Action<bool, string> check, DetectedClient first, DetectedClient second,
        SpellNames firstNames, SpellNames secondNames)
    {
        using var access = GameDataAccess.FixtureScope(true);
        var previousContext = SynchronizationContext.Current;
        var previousReader = ReadSpellNames;
        var firstReady = new TaskCompletionSource<SpellNames>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondReady = new TaskCompletionSource<SpellNames>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshReady = new TaskCompletionSource<SpellNames>(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = new List<Task>();
        void Finish(Task task)
        {
            long deadline = Environment.TickCount64 + 10000;
            while (!task.IsCompleted)
            {
                if (Environment.TickCount64 >= deadline) throw new TimeoutException("The isolated spell catalog load did not finish.");
                var frame = new System.Windows.Threading.DispatcherFrame();
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => frame.Continue = false));
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                Thread.Sleep(1);
            }
            task.GetAwaiter().GetResult();
        }
        try
        {
            SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(Dispatcher));
            ReadSpellNames = client => (client!.ProcessId == first.ProcessId ? firstReady.Task : secondReady.Task).GetAwaiter().GetResult();
            var initial = LoadEditorCatalog(first, first.Character.Name); loads.Add(initial);
            var changed = LoadEditorCatalog(second, second.Character.Name); loads.Add(changed);
            secondReady.SetResult(secondNames); Finish(changed);
            check(ReferenceEquals(spellSource, secondNames), "Changing characters can finish loading its own catalog before an earlier load completes.");
            firstReady.SetResult(firstNames); Finish(initial);
            check(ReferenceEquals(spellSource, secondNames), "A delayed initial catalog load cannot replace the newly selected character's definitions.");

            ReadSpellNames = _ => refreshReady.Task.GetAwaiter().GetResult();
            var priorRules = watchChoices; var priorResults = SearchResults.ItemsSource;
            var refresh = LoadEditorCatalog(second, second.Character.Name); loads.Add(refresh);
            check(ReferenceEquals(spellSource, secondNames) && ReferenceEquals(watchChoices, priorRules) &&
                ReferenceEquals(SearchResults.ItemsSource, priorResults),
                "Refreshing an unchanged installation retains the catalog and editor lists while file checks run.");
            refreshReady.SetResult(secondNames); Finish(refresh);
            check(ReferenceEquals(watchChoices, priorRules) && ReferenceEquals(SearchResults.ItemsSource, priorResults),
                "An unchanged cached catalog does not rebuild editor lists after background refresh.");
        }
        finally
        {
            firstReady.TrySetResult(firstNames); secondReady.TrySetResult(secondNames); refreshReady.TrySetResult(secondNames);
            foreach (var load in loads) Finish(load);
            ReadSpellNames = previousReader;
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }
}
