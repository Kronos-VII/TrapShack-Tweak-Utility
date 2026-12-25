using TrapShack.Core;

namespace TrapShack.DryRun;

/// <summary>The health score, the history and the app updates, on made-up data. Nothing real is read or changed.</summary>
static class HealthChecks
{
    public static void Run(Action<bool, string> check)
    {
        // ---- the score
        Found P(bool serious = false) => new(FoundLevel.Problem, "p", "", "") { Serious = serious };
        Found N() => new(FoundLevel.Note, "n", "", "");
        void Score(int want, params Found[] f) => check(Health.Score(f) == want, $"health score: wanted {want}, got {Health.Score(f)}");
        Score(100); Score(100, Found.Good("x")); Score(97, N()); Score(91, N(), N(), N(), N(), N()); Score(85, P()); Score(65, P(true)); Score(5, P(true), P(true), P(true), P(true));
        check(Health.Score(new[] { new Found(FoundLevel.Unknown, "u", "", "") }) == 100, "a check Windows didn't answer costs points");
        check(Health.Sort(new[] { Found.Good("g"), N(), P(), P(true) }).Select(f => f.Title + f.Serious).SequenceEqual(new[] { "pTrue", "pFalse", "nFalse", "gFalse" }), "the most urgent problem isn't first");

        // ---- marked as solved: only what happened later counts
        var t = DateTime.Today.AddDays(-5).AddHours(12);
        PcDiagnosis.Logged At(double days, int id, params object?[] v) => new(id, t.AddDays(days), v.ToList());
        var none = new List<PcDiagnosis.Logged>();

        // ---- the history
        var from = t.AddDays(-20);
        Past C(double d, string title) => new(t.AddDays(d), PastKind.Program, "c", title);
        Past B(double d, string key = "stop") => new(t.AddDays(d), PastKind.Problem, key, "Blue screen");
        var past = HealthHistory.Arrange(new[] { B(0), C(-1, "Near"), C(-5, "Far"), B(1), C(2, "Later") }, from);
        var first = past.Single(p => p.Before != null);
        check(first.At == t && first.Before!.Contains("Near") && !first.Before.Contains("Far") && !first.Before.Contains("Later"), "the history names the wrong changes before a problem: " + first.Before);
        check(past.Select(p => p.At).SequenceEqual(past.Select(p => p.At).OrderByDescending(a => a)), "the history isn't newest first");
        check(HealthHistory.Arrange(new[] { B(0) }, from).Single().Before!.Contains("Nothing was changed"), "a problem without a change before it doesn't say so");
        check(HealthHistory.Arrange(new[] { B(-19) }, from).Single().Before == null, "a problem from the first days claims to know how it began");
        check(HealthHistory.Arrange(new[] { B(-25), B(0) }, from).Single().Before == null, "a problem that was there before the period is called new");

        var updates = HealthHistory.Updates(new() { At(0, 4, "KB5137299", 5112, "Installed", "0x0", "x"), At(0.1, 2, "KB5137299", 5112, "Installed", "0x0", "x"), At(0, 2, "KB5135566", 5064, "Staged", "0x0", "x"), At(0, 4, "KB5135567", 5112, "Installed", "0x800f0922", "x") }, none).ToList();
        check(updates.Count == 1 && updates[0].Title.EndsWith("KB5137299"), "Windows updates in the history: " + string.Join(" / ", updates.Select(u => u.Title)));
        updates = HealthHistory.Updates(new() { At(0, 4, "KB5137299", 5112, "Installed", "0x0", "x") }, new() { At(0, 19, "2026-12 Update (KB5137299)"), At(0, 19, "9NBLGGH4NNS1-Microsoft.App"), At(0, 19, "Security Intelligence Update KB2267602") }).ToList();
        check(updates.Count == 1 && updates[0].Title.Contains("2026-12"), "one update is listed twice, or routine ones are listed");

        PcDiagnosis.Logged D(double d, string dev, string ver, string maker) => At(d, 400, dev, "x.inf", "", "", ver, maker);
        var drivers = HealthHistory.Drivers(new() { D(-3, "A", "1.0", "NVIDIA Corporation"), D(-2, "A", "1.0", "NVIDIA Corporation"), D(0, "A", "1.1", "NVIDIA Corporation"), D(0, "B", "5", "Realtek"), D(-3, "M", "1", "Microsoft"), D(0, "M", "2", "Microsoft") }, new() { ["A"] = "GeForce" }).ToList();
        check(drivers.Count == 1 && drivers[0].Title == "NVIDIA driver changed" && drivers[0].Detail == "GeForce: 1.0 to 1.1", "drivers in the history: " + string.Join(" / ", drivers.Select(u => u.Title + " " + u.Detail)));
        check(HealthHistory.Drivers(new() { D(-1, "A", "1", "Advanced Micro Devices, Inc."), D(0, "A", "2", "Advanced Micro Devices, Inc.") }, new()).Single().Title == "AMD driver changed", "AMD isn't called AMD");

        var programs = HealthHistory.Programs(new() { At(0, 1033, "Git", "1", "1033", "0", "x"), At(0, 1034, "Git", "0", "1033", "0", "x"), At(0, 1033, "Broken", "1", "1033", "1603", "x"), At(1, 1034, "Old", "1", "1033", "0", "x") }, new() { ("Git", t.Date), ("Steam", t.Date) }).ToList();
        check(programs.Count == 2 && programs[0].Detail == "Git, Steam" && programs[1].Title == "Old removed", "programs in the history: " + string.Join(" / ", programs.Select(u => u.Title + " " + u.Detail)));

        // a day's programs share one line, but only those before the problem may be linked to it (t is noon)
        string Linked(IEnumerable<Past> changes) => HealthHistory.Arrange(changes.Append(B(0)), from).Single(p => p.Kind == PastKind.Problem).Before!;
        PcDiagnosis.Logged M(double hours, string name, int id = 1033) => At(hours / 24, id, name, "1", "1033", "0", "x");
        var said = Linked(HealthHistory.Programs(new() { M(-3, "Morning"), M(6, "Evening") }, new() { ("Evening", t.Date) }));
        check(said.Contains("Morning installed") && !said.Contains("Evening"), "a program installed after the problem is linked to it: " + said);
        said = Linked(HealthHistory.Programs(new() { M(6, "Evening") }, new()));
        check(said.Contains("Nothing was changed"), "only a later program, but it is linked: " + said);
        said = Linked(HealthHistory.Programs(new() { M(-3, "Morning"), M(-2, "Noon") }, new() { ("Someday", t.Date), ("Before", t.Date.AddDays(-1)) }));
        check(said.Contains("3 programs installed or updated: Morning, Noon, Someday (same day, time unknown)") && said.Contains("Before installed or updated"), "the programs before a problem: " + said);
        said = Linked(HealthHistory.Programs(new() { M(-73, "Early"), M(-71, "Inside") }, new()));
        check(said.Contains("Inside") && !said.Contains("Early"), "the three days before a problem are counted per day, not per program: " + said);
        said = Linked(HealthHistory.Programs(new() { M(-3, "Gone", 1034), M(6, "GoneLater", 1034) }, new()));
        check(said.Contains("Gone removed") && !said.Contains("GoneLater"), "a program removed after the problem is linked to it: " + said);
        said = Linked(HealthHistory.Drivers(new() { D(-9, "A", "1", "Realtek"), D(-9, "B", "1", "Realtek"), D(-73 / 24.0, "A", "2", "Realtek"), D(-71 / 24.0, "B", "2", "Realtek") }, new()));
        check(said.Contains("Realtek driver"), "a driver changed within the three days is left out: " + said);

        var crash = Enumerable.Range(0, 3).Select(i => At(0, 1000, "game.exe")).Append(At(0, 1000, "once.exe")).ToList();
        var problems = HealthHistory.Problems(new() { At(0, 1001, "0x00000116 (0x0)") }, new() { At(0, 41, 0x116u), At(1, 41, 0u) }, none, none, none, crash).ToList();
        check(problems.Count == 3 && problems[0].Title.Contains("0x116") && problems.Any(p => p.Title == "game.exe crashed 3 times"), "problems in the history: " + string.Join(" / ", problems.Select(p => p.Title)));

        // ---- TrapShack's own notes
        var before = Journal.Read().Count;
        Journal.Add(Journal.Change, "Test", "x");
        check(Journal.Read() is { } j && j.Count == before + 1 && j[^1].Title == "Test" && HealthHistory.Own(j).Last().Kind == PastKind.TrapShack, "the history file isn't kept");

        // ---- winget's table
        const string rule = "------------------------------------------------------------------";
        string Row(string n, string i, string v, string a, string s) => n.PadRight(22) + i.PadRight(20) + v.PadRight(10) + a.PadRight(10) + s;
        var table = string.Join("\r\n", "   - \r   \\ \r" + Row("Name", "Id", "Version", "Available", "Source"), rule, Row("7-Zip 26.01 (x64)", "7zip.7zip", "26.01", "26.06", "winget"), Row("Old App", "Some.App", "< 1.5.7", "1.5.7", "winget"),
            Row("Long", "Some.Very.LongName…", "1", "2", "winget"), Row("ILSpy", "XP8C26VDWLP4T4", "11.2", "11.3", "msstore"), "4 upgrades available.", "", "The following packages have an upgrade available, but require explicit targeting for upgrade:",
            Row("Name", "Id", "Version", "Available", "Source"), rule, Row("Discord", "Discord.Discord", "1", "2", "winget"));
        var list = AppUpdates.Parse(table);
        check(list.Select(u => u.Id).SequenceEqual(new[] { "7zip.7zip", "Some.App", "XP8C26VDWLP4T4" }), "app updates: got " + string.Join(", ", list.Select(u => u.Id)));
        check(list.Count == 3 && list[0] == new AppUpdate("7zip.7zip", "7-Zip 26.01 (x64)", "26.01", "26.06", "winget") && list[1].Installed == "< 1.5.7", "an app update is read wrongly");
        list = AppUpdates.Parse(string.Join("\n", Row("名前", "ID", "バージョン", "利用可能", "ソース"), rule, "日本語アプリ  Some.App   1.0  2.0  winget", "2 アップグレードを利用できます。"));
        check(list.Count == 1 && list[0] is { Id: "Some.App", Installed: "1.0", Available: "2.0", Name: "日本語アプリ" }, "a table with wide letters isn't read");
        // Epic's new launcher starts at 0.1 again; winget calls the old one its update
        string Wide(string n, string i, string v, string a, string s) => n.PadRight(22) + i.PadRight(30) + v.PadRight(12) + a.PadRight(12) + s;
        AppUpdate? Epic(string has) => AppUpdates.Parse(string.Join("\n", Wide("Name", "Id", "Version", "Available", "Source"), rule, Wide("Epic Games Launcher", "EpicGames.EpicGamesLauncher", has, "1.3.210.0", "winget"),
            Wide("Git", "Git.Git", "2.50.0", "2.52.0", "winget"))) is var all && all.Any(u => u.Id == "Git.Git") ? all.FirstOrDefault(u => u.Id.StartsWith("Epic")) : new("", "", "the rest of the list is gone", "", "");
        check(Epic("0.131.0") == null && Epic("1.4.0") == null, "the old Epic launcher is offered as an update of the new one");
        check(Epic("1.3.193.0") is { Installed: "1.3.193.0" }, "a real update of the old Epic launcher isn't offered");
        check(AppUpdates.Parse("No installed package found matching input criteria.").Count == 0 && AppUpdates.Parse("").Count == 0, "no updates reads as some");
        check(!AppUpdates.UpdateAsync(new("--all", "x", "1", "2", "winget"), new Progress<DlProgress>(), default).Result.Ok && !AppUpdates.UpdateAsync(new("a b\" --x", "x", "1", "2", "winget"), new Progress<DlProgress>(), default).Result.Ok, "an odd app id would reach winget");
        AppUpdate U(string id, string v = "1") => new(id, id, v, "2", "winget");
        var stuck = AppUpdates.NotReplaced(new[] { U("Waits"), U("Same"), U("Gone"), U("Newer") }, new() { U("waits"), U("same"), U("newer", "1.5") }, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "WAITS" });
        check(stuck.Count == 1 && stuck[0].Id == "Same", "one app waiting for a restart hides that another wasn't updated: " + string.Join(", ", stuck.Select(u => u.Id)));
        check(AppUpdates.NeedsRestart(unchecked((int)0x8A150109)) && AppUpdates.Why(unchecked((int)0x8A150101)).Contains("Close"), "winget's codes are explained wrongly");
    }

    /// <summary>The real history and update list of this PC, only read.</summary>
    public static void Real()
    {
        var w = System.Diagnostics.Stopwatch.StartNew();
        var found = PcDiagnosis.Parts.SelectMany(p => { var s = w.ElapsedMilliseconds; var r = p.Run(default); Console.WriteLine($"  {p.Name}: {w.ElapsedMilliseconds - s} ms"); return r; }).ToList();
        Console.WriteLine($"Score {Health.Score(found)}: {Health.Word(found)} ({w.ElapsedMilliseconds} ms)");
        foreach (var f in Health.Sort(found)) Console.WriteLine($"  {f.Level} [{f.Key}] {f.Title} -> {f.Do?.Label} {f.Do?.Target}");
        foreach (var x in FullSpeed.Sticks()) Console.WriteLine("  " + x);
        foreach (var x in ScreenRefresh.Rates()) Console.WriteLine($"  screen {x.Width}x{x.Height} now {x.Now} highest {x.Highest}");
        foreach (var x in FullSpeed.Links()) Console.WriteLine("  " + x);
        foreach (var x in FullSpeed.CardWindows()) Console.WriteLine("  " + x);
        foreach (var x in FullSpeed.Slots(out _)) Console.WriteLine("  " + x);
        foreach (var x in FullSpeed.Checks()) Console.WriteLine($"  {x.Name} | {x.Reading} | {(x.Result == null ? "not judged: " + x.Why : x.Result.Count == 0 ? "fine: " + x.Good : string.Join(" / ", x.Result.Select(f => f.Title)))}");
        w.Restart();
        var past = HealthHistory.Read(out var unread);
        foreach (var p in past) Console.WriteLine($"  {p.At:d MMM HH:mm} {p.Kind,-9} {p.Title} | {p.Detail}{(p.Before == null ? "" : "\n        " + p.Before)}");
        Console.WriteLine($"History read in {w.ElapsedMilliseconds} ms; not readable: {string.Join(", ", unread)}; newest update {HealthHistory.NewestUpdate()}");
        w.Restart();
        var u = AppUpdates.ListAsync().Result;
        Console.WriteLine($"{u?.Count} app updates in {w.ElapsedMilliseconds} ms"); foreach (var x in u ?? new()) Console.WriteLine("  " + x);
    }
}
