using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TrapShack.Core;
using TrapShack.Tweaks;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>Runs every check and prints a plain report. The exit code is the number of failed checks.</summary>
static class Program
{
    static int _checks;
    static readonly List<string> Failures = new();
    static readonly List<string> Notes = new();

    static void Check(bool ok, string what)
    {
        _checks++;
        if (!ok) Failures.Add(what);
    }

    static void Safely(string what, Action run)
    {
        try { run(); _checks++; }
        catch (Exception ex) { _checks++; Failures.Add($"{what}: {ex.GetType().Name}: {ex.Message}"); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--details")) { Console.OutputEncoding = Encoding.UTF8; foreach (var t in Catalog.Build()) Console.WriteLine($"{t.Id}\t{t.Title}\t{t.Summary}\t{t.Detail}"); return 0; }   // every explanation, to read through
        if (args.Contains("--optional"))   // every setting that isn't recommended here, for choosing the ones Custom setup suggests
        {
            Console.OutputEncoding = Encoding.UTF8;
            foreach (var t in Catalog.Build())
                if (TrapShack.Ui.Recommended.Judge(t, SystemInfo.Current) is { Fit: Fit.Optional or Fit.Caution } v)
                    Console.WriteLine($"{TrapShack.Ui.PageDefs.KeyOf(t)}\t{t.Id}\t{(t.OneShot ? "once" : t.ChoiceGroup != null ? "choice" : "")}\t{t.Risk}\t{t.Title}\t{t.Summary}\t{v.Note}\t{t.Confirm}\t{v.Fit}");
            return 0;
        }
        if (args.Contains("--catalog"))   // every setting with exactly what it writes, for checking it against Windows' own documentation
        {
            Console.OutputEncoding = Encoding.UTF8;
            foreach (var t in Catalog.Build())
            {
                var v = TrapShack.Ui.Recommended.Judge(t, SystemInfo.Current);
                Console.WriteLine($"{TrapShack.Ui.PageDefs.KeyOf(t)}\t{t.Id}\t{v.Fit}\t{t.Title}\t{t.Summary}\t{string.Join(" | ", new TrapShack.Ui.TweakVM(t, v).ChangeLines)}");
            }
            return 0;
        }
        if (args.Contains("--ids")) { foreach (var t in Catalog.Build()) Console.WriteLine(t.Id); return 0; }   // makes tweak-ids.txt
        if (args.Contains("--words")) { Console.OutputEncoding = Encoding.UTF8; foreach (var t in Catalog.Build()) Console.WriteLine($"{t.Id}\t{t.Title}\t{t.Summary}\t{Icon(TrapShack.Ui.TweakGlyph.For(t))}\t{t.ChoiceGroup}\t{TrapShack.Ui.PageDefs.KeyOf(t)}\t{t.Group}"); static string Icon(string g) => g.Length == 1 ? ((int)g[0]).ToString("X4") : g; return 0; }   // every setting's words, to read through
        if (args.Contains("--latency")) { LatencyChecks.Real(); return 0; }   // looks at this PC's hardware, changes nothing
        if (args.Length >= 2 && args[0] == "--pictures") return Pictures.Take(args[1], args.Contains("--quick"));
        // as on a PC set to another language: other dates, decimals and letters. TS_CULTURE=tr-TR and the like
        if (Environment.GetEnvironmentVariable("TS_CULTURE") is { Length: > 0 } culture)
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = new(culture);
        AppCulture.Use();   // as the app itself does at its start
        if (args.Contains("--health")) { Log.Dir = System.IO.Directory.CreateTempSubdirectory("ts-health-").FullName; HealthChecks.Real(); return 0; }
        if (args.Contains("--diagnose")) { Log.Dir = System.IO.Directory.CreateTempSubdirectory("ts-diag-").FullName; DiagnosisChecks.Real(); return 0; }
        if (args.Contains("--gear")) return GearChecks.Real();   // the gear tests on this PC's own screens; no microphone, no sound
        if (args.Contains("--tools-here")) return ToolChecks.Real(args);   // the new tools on this PC; only reads
        if (Array.IndexOf(args, "--sign-out") is >= 0 and var so) return DeepChecks.SignOut(args[so + 1]);   // Sandbox only
        if (args.Contains("--deep-window")) return DeepChecks.Window();   // things going wrong in the real window; nothing is run or changed
        if (args.Contains("--scroll")) return ScrollChecks.Run();   // the wheel over every page, timed
        if (args.Contains("--shape")) return ShapeChecks.Run(Array.IndexOf(args, "--shape") is var sh && sh + 1 < args.Length ? args[sh + 1] : null);   // the window's round corners, measured on the screen
        if (args.Contains("--custom")) return CustomChecks.Run();   // Custom setup in the real window; nothing is applied
        if (args.Contains("--places")) return Places.Run();   // opens everything the search can find
        if (args.Contains("--clean-times")) return CleanTimes.Run();   // how long the PC Cleaner takes; only reads this PC
        if (args.Contains("--times")) return FeatureTimes.Run().GetAwaiter().GetResult();   // how long every look at this PC takes; only reads
        if (args.Contains("--same")) return SameAnswers.Run();   // asked directly and with PowerShell: the answers have to match
        if (args.Contains("--speed")) return Speed.Run();   // how long each page takes to open
        Console.OutputEncoding = Encoding.UTF8;
        if (Array.IndexOf(args, "--part") is >= 0 and var at) { var p = args[at + 1].Split('/'); _part = (int.Parse(p[0]), int.Parse(p[1])); }
        Sandbox.Start();
        try
        {
            SystemInfo.Current = Pc();
            var all = Catalog.Build();
            void Upgrades()
            {
                Section("Startup apps: Store and scheduled programs", () => UpgradeChecks.Startup(Check));
                Section("Temperature history and drives", () => UpgradeChecks.Temperatures(Check));
                Section("Drives that only answer in their health log", () => UpgradeChecks.HealthLog(Check));
                Section("DNS speed test", () => UpgradeChecks.Dns(Check));
                Section("Drivers: the PC's parts", () => UpgradeChecks.Drivers(Check));
            }
            void PutBack()
            {
                Section("Putting an old driver back", () => PutBackChecks.Drivers(Check));
                Section("Getting removed apps back", () => PutBackChecks.Apps(Check));
                Section("Undoing one batch from the history", () => PutBackChecks.History(Check));
                Section("Going back to any registry backup", () => PutBackChecks.Registry(Check));
                Section("Undoing any kind of value, and clocks that were wrong", () => PutBackChecks.AnyKind(Check));
            }
            if (args.Contains("--putback")) { PutBack(); goto done; }
            void Tools()
            {
                Section("Uninstall: the list and its commands", () => ToolChecks.List(Check));
                Section("Uninstall: waiting for the uninstaller", () => ToolChecks.Removing(Check));
                Section("Uninstall: several at once", () => ToolChecks.Several(Check));
                Section("Uninstall: ticked apps on Install apps", () => ToolChecks.Ticked(Check));
                Section("The same words everywhere", () => ToolChecks.SameWords(Check));
                Section("Uninstall: what is left behind", () => ToolChecks.LeftBehind(Check));
                Section("Drive space", () => ToolChecks.Drive(Check));
                Section("Check my Wi-Fi", () => ToolChecks.Wifi(Check));
                Section("Boot settings in any language, and System info", () => ToolChecks.BootAndSystem(Check));
                Section("Too hot warning", () => ToolChecks.Heat(Check));
                Section("Lists of apps", () => ToolChecks.Apps(Check));
                Section("Labels, counts and bars", () => ToolChecks.Details(Check));
                Section("Battery health", () => ToolChecks.Battery(Check));
                Section("Graphics card per game", () => ToolChecks.Games(Check));
            }
            void Deep()
            {
                Section("Installing, stopping and uninstalling when things go wrong", () => DeepChecks.Winget(Check));
                Section("Letters outside English", () => DeepChecks.Letters(Check));
                Section("Windows refuses to start a tool", () => DeepChecks.Refused(Check));
            }
            if (args.Contains("--deep")) { Deep(); goto done; }
            if (args.Contains("--tools")) { Tools(); goto done; }
            void Sharing()
            {
                Section("Search finds everything", () => SearchChecks.Search(Check, all));
                Section("Profiles made to be shared", () => SearchChecks.Profiles(Check, all));
            }
            if (args.Contains("--search")) { Sharing(); goto done; }
            void Hunt()
            {
                Section("Find the cause: every possible answer", () => HuntChecks.Paper(Check));
                Section("Find the cause: which settings, and which go together", () => HuntChecks.Settings(Check, all));
                Section("Find the cause: the whole search on a pretend PC", () => HuntForReal(all));
            }
            if (args.Contains("--hunt")) { Hunt(); goto done; }
            if (args.Contains("--upgrades")) { Upgrades(); goto done; }
            void New()
            {
                Upgrades();
                PutBack();
                Deep();
                Tools();
                Sharing();
                Hunt();
                Section("Something stopped working?", () => GearChecks.Troubles(Check, all));
                Section("Debloat: Safe and Advanced", () => GearChecks.Debloat(Check, all));
                Section("FPS check", () => GearChecks.Fps(Check));
                Section("Test my gear", () => GearChecks.Gear(Check));
                Section("Short lines, warnings and headings", () => LookChecks.Words(Check, all));
                Section("Labels, icons, advice and app updates", () => LookChecks.Rows(Check, all));
                Section("Sticks, backups, points, screens and recent things", () => LookChecks.Latest(Check, all));
                Section("Scrolling and the window's place", () => ScrollChecks.Sums(Check));
                Section("Backgrounds and the PC card", () => LookChecks.GroundsAndCard(Check));
            }
            if (args.Contains("--new"))   // only the newest features
            {
                New();
                var causes = TrapShack.Core.Troubles.All.SelectMany(t => t.Causes).Select(c => c.Id).ToHashSet();
                Section("Undoing and putting back every possible cause", () => ApplyAndUndo(all.Where(t => causes.Contains(t.Id)).ToList()));
                goto done;
            }
            _shared = true; New(); _shared = false;
            Section("Every setting is still in the app", () => Inventory(all));
            Section("Registry paths, names and types", () => Definitions(all));
            Section("Many settings at once, undone in any order", () => AnyOrder(all));
            Section("Apply, apply twice, undo, undo twice", () => ApplyAndUndo(all));
            Section("A failure half way puts everything back", () => RollBack(all));
            Section("Merged settings keep their undo", () => MergedSettings(all));
            Section("Undo keeps to what TrapShack changed", () => UndoKeepsToItself(all));
            Section("No administrator rights", () => NoAdmin(all));
            Section("Missing services, tasks, apps and power settings", () => Missing(all));
            Section("Undo without a saved original", () => UndoForeign(all));
            Section(".reg backups restore the exact values", () => RegBackups(all));
            Section("The undo file", UndoFile);
            Section("Undo data and profiles from earlier versions", () => EarlierNames(all));
            Section("Action rules", ActionRules);
            Section("Apply recommended", () => HomeSet(all));
            Section("Settings that depend on the Windows version or on what is there", () => WindowsVersions(all));
            Section("Hardware rules", () => Hardware(all));
            Section("Latency settings on pretend hardware", () => LatencyChecks.Run(Check, Safely, (cpu, gpu, laptop) => Pc(cpu, gpu, laptop)));
            Section("PC Cleaner: files, links and read-only", () => CleanerChecks.Files(Check));
            Section("PC Cleaner: many at once, odd names and stopping", () => CleanerChecks.Many(Check));
            Section("Delete temporary files", () => CleanerChecks.Temp(Check));
            Section("Removing several Windows apps", () => CleanerChecks.Apps(Check));
            Section("Icons", () => CleanerChecks.Icons(Check));
            Section("How Windows looks", () => WindowsLookChecks.Run(Check));
            Section("Repair results and both diagnoses", () => DiagnosisChecks.Run(Check));
            Section("Health score, history and app updates", () => HealthChecks.Run(Check));
            Section("PC Cleaner: never undoes a setting", () => CleanerChecks.Overlap(all, Check));
            Section("PC Cleaner: keeps what matters", () => CleanerChecks.Safety(Check));
            Section("Updating never loses the app", () => CleanerChecks.Update(Check));
            Section("PC Cleaner: registry backup", () => CleanerChecks.Backup(Check));
            Section("Driver rules", () => CleanerChecks.Drivers(Check));
            done:;
        }
        finally { Sandbox.Stop(); }

        Console.WriteLine();
        foreach (var n in Notes) Console.WriteLine("  note: " + n);
        foreach (var f in Failures) Console.WriteLine("  FAIL: " + f);
        Console.WriteLine();
        Console.WriteLine(Failures.Count == 0 ? $"PASSED: all {_checks} checks" : $"FAILED: {Failures.Count} of {_checks} checks");
        return Math.Min(Failures.Count, 100);
    }

    // --part 2/5 runs a fifth of the full set, so the parts can run side by side. Part 1 is the newest features, which share a key.
    static (int Mine, int Of)? _part;
    static bool _shared;
    static int _section;

    static void Section(string name, Action run)
    {
        if (_part is { } p && (_shared ? 1 : 2 + _section++ % (p.Of - 1)) != p.Mine) return;
        int checks = _checks, failed = Failures.Count;
        try { run(); }
        catch (Exception ex) { Failures.Add($"{name} stopped: {ex}"); }
        Console.WriteLine($"{(Failures.Count == failed ? "PASS" : "FAIL")}  {name}  ({_checks - checks} checks)");
    }

    // ------------------------------------------------------------------ helpers
    internal static SystemInfo Pc(string cpu = "AMD Ryzen 7 9800X3D 8-Core Processor", string gpu = "NVIDIA GeForce RTX 5080", bool laptop = false, ulong ramGb = 32, bool? ssd = true, int build = 26100, string edition = "Professional") => new()
    {
        Build = build, EditionId = edition, Cpu = cpu, CpuVendor = cpu.Contains("Intel") ? "GenuineIntel" : "AuthenticAMD",
        Gpus = new() { gpu }, IsLaptop = laptop, RamKb = ramGb * 1024 * 1024, SystemDriveIsSsd = ssd, EdgeInstalled = true, BraveInstalled = true,
    };

    /// <summary>Custom code can be run against the pretend PC only when everything it does goes through the registry helper and Shell.</summary>
    static readonly HashSet<string> RunnableCustom = new() { "custom.classic-menu", "extra.explorer-autodiscovery", "essential.hibernation", "advanced.teredo", "extra.telemetry",
        "gaming.ultimate-power", "opt.keep-system-restore-on" };

    static bool Runnable(Tweak t) => !t.OneShot && (RunnableCustom.Contains(t.Id) || !t.Actions.Any(a => a is CustomAction));

    static Tweak Copy(Tweak t, params TweakAction[] more)
    {
        var c = new Tweak { Id = t.Id, Category = t.Category, Title = t.Title, Summary = t.Summary, StoreRestore = t.StoreRestore };
        c.Actions.AddRange(t.Actions.Concat(more));
        return c;
    }

    static string Parts(Tweak t) => string.Join(" ; ", t.Actions.Where(a => a is not CustomAction && a.IsApplicable()).Select(a => a.TestState() ?? "-"));

    /// <summary>The parts whose undo must be exact (a removed Store app can't come back by itself).</summary>
    static bool Undoable(Tweak t) => !t.Actions.Any(a => a is AppxAction);

    // ------------------------------------------------------------------ the checks
    static void Inventory(List<Tweak> all)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "tweak-ids.txt");
        var expected = File.ReadAllLines(file).Where(l => l.Length > 0).ToList();
        var ids = all.Select(t => t.Id).ToHashSet();
        foreach (var id in expected) Check(ids.Contains(id), $"{id} has disappeared from the app");
        // every setting has a heading and a place on its own page, and the layout names nothing that isn't there
        foreach (var t in all.Where(t => TrapShack.Ui.PageDefs.KeyOf(t) != "debloat"))
            Check(Catalog.PlaceOf(TrapShack.Ui.PageDefs.KeyOf(t), t.Id) != null, $"{t.Id} has no place on the {TrapShack.Ui.PageDefs.KeyOf(t)} page (PageLayout.cs)");
        foreach (var (page, heading, placed) in Catalog.PageLayout)
            foreach (var id in placed)
                Check(all.Any(t => TrapShack.Ui.PageDefs.KeyOf(t) == page && (id.EndsWith('.') ? t.ChoiceGroup != null && t.Id.StartsWith(id) : t.Id == id)), $"{page} > {heading} lists {id}, which isn't on that page");
        foreach (var dup in all.GroupBy(t => t.Id).Where(g => g.Count() > 1)) Check(false, $"two settings are called {dup.Key}");
        // everyday words find something, and a short word isn't matched inside another one
        var searchable = all.Select(x => new TrapShack.Ui.TweakVM(x, Verdict.Rec())).ToList();
        foreach (var word in TrapShack.Ui.SettingSearch.EverydayWords) Check(searchable.Any(v => TrapShack.Ui.SettingSearch.Hit(v, word)), $"searching for \"{word}\" finds nothing");
        Check(!searchable.Any(v => TrapShack.Ui.SettingSearch.Hit(v, "qqzz")), "a search for nonsense finds something");
        Check(searchable.Where(v => TrapShack.Ui.SettingSearch.Hit(v, FullSpeed.RefreshSwitch)).Select(v => v.Title).SequenceEqual(new[] { FullSpeed.RefreshSwitch }), "PC Health's button to the refresh rate setting finds something else");

        foreach (var t in all)
        {
            Check(t.Title.Length > 0 && t.Summary.Length > 0, $"{t.Id} has no title or description");
            Check(t.Actions.Count > 0, $"{t.Id} does nothing");
            Check(!string.IsNullOrEmpty(PageDefs.KeyOf(t)), $"{t.Id} is on no page");
        }
        Notes.Add($"{all.Count} settings, {all.Sum(t => t.Actions.Count)} separate changes");
    }

    static void Definitions(List<Tweak> all)
    {
        foreach (var t in all)
        {
            var seen = new Dictionary<string, string>();
            foreach (var a in t.Actions)
            {
                Check(!string.IsNullOrWhiteSpace(a.Describe()), $"{t.Id}: a change has no description");
                var (path, name) = a switch
                {
                    RegistryAction r => (r.Path, r.ValueName),
                    RegistryDeleteAction d => (d.Path, d.ValueName),
                    RegistryBitAction b => (b.Path, b.ValueName),
                    RegistryKeyAction k => (k.Path, ""),
                    _ => (null as string, ""),
                };
                if (path != null)
                {
                    Check(!Regex.IsMatch(path, @"^\\|\\$|\\\\|/|^\s|\s$|\s\\|\\\s"), $"{t.Id}: badly formed registry path \"{path}\"");
                    Check(!Regex.IsMatch(path, @"^(HKEY_|HK(LM|CU|CR|U)\b)", RegexOptions.IgnoreCase), $"{t.Id}: the path repeats the hive \"{path}\"");
                    Check(!path.Contains("ControlSet00", StringComparison.OrdinalIgnoreCase), $"{t.Id}: uses a fixed control set \"{path}\"");
                    Check(name == name.Trim() && !name.Contains('\n'), $"{t.Id}: badly formed value name \"{name}\"");
                    Check(Regex.IsMatch(path, @"^(SOFTWARE|SYSTEM|Control Panel|Keyboard Layout|Environment|Console|AppEvents|CLSID|\.DEFAULT|[A-Za-z.*]+file|\.[a-z]+|AllFilesystemObjects|Directory|Drive|\*)(\\|$)", RegexOptions.IgnoreCase), $"{t.Id}: unexpected registry root \"{path}\"");
                }
                if (a is RegistryAction reg)
                {
                    Safely($"{t.Id}: {reg.ValueName} type", () =>
                    {
                        Sandbox.Reset();
                        reg.Apply();
                        var v = RegUtil.Read(reg.Hive, reg.Path, reg.ValueName);
                        var fits = reg.Kind switch
                        {
                            RegistryValueKind.DWord => v is int, RegistryValueKind.QWord => v is long, RegistryValueKind.Binary => v is byte[],
                            RegistryValueKind.MultiString => v is string[], _ => v is string,
                        };
                        Check(fits, $"{t.Id}: {reg.ValueName} is written as {v?.GetType().Name} but declared {reg.Kind}");
                        Check(reg.IsApplied(), $"{t.Id}: {reg.ValueName} isn't recognised as on straight after it is written");
                    });
                    if (seen.TryGetValue(reg.ValueKey, out var other) && other != reg.TargetText) Check(false, $"{t.Id} writes {reg.ValueName} twice with different values");
                    seen[reg.ValueKey] = reg.TargetText;
                }
                if (a is PowerCfgAction p) Check(Guid.TryParse(p.Subgroup, out _) && Guid.TryParse(p.Setting, out _), $"{t.Id}: bad power setting id");
                if (a is ServiceAction s)
                    Check(Regex.IsMatch(s.ServiceName, @"^[A-Za-z0-9_.\-]+$") && s.TargetMode is "auto" or "delayed-auto" or "demand" or "disabled", $"{t.Id}: bad service \"{s.ServiceName}\" / \"{s.TargetMode}\"");
            }
        }

        // settings that want different things from the same value: the app switches the other one off first
        var writes = all.Where(t => !t.OneShot && t.ChoiceGroup == null).SelectMany(t => t.Actions.OfType<RegistryAction>().Select(r => (t.Id, r.ValueKey, r.TargetText)))
            .GroupBy(x => x.ValueKey).Where(g => g.Select(x => x.TargetText).Distinct().Count() > 1);
        foreach (var g in writes) Notes.Add($"{string.Join(" and ", g.Select(x => x.Id).Distinct())} share {g.Key.Split('|')[^1]}: switching one on switches the other off");
    }

    /// <summary>
    /// People switch things on and off in every order there is. Whatever the order, with everything off again the PC is
    /// exactly as it was; and switching one setting off leaves the others on.
    /// </summary>
    static void HuntForReal(List<Tweak> all)
    {
        for (var seed = 1; seed <= 4; seed++)
        {
            var dice = new Random(seed);
            var from = all.Where(t => Runnable(t) && Undoable(t) && t.Evaluate(Pc(build: 26100)).Fit != Fit.Unavailable).ToArray();
            dice.Shuffle(from);
            // the power plan first, as in the app: the power settings then go into it
            from = from.OrderBy(t => t.Id == "gaming.ultimate-power" ? 0 : 1).ToArray();
            var set = new List<Tweak>(); var wants = new Dictionary<string, string>(); var groups = new HashSet<string>();
            foreach (var t in from)
            {
                if (set.Count == 100) break;
                var writes = t.Actions.Select(a => a switch { RegistryAction r => (r.ValueKey, r.TargetText), RegistryDeleteAction d => (d.ValueKey, "<removed>"), _ => ("", "") }).Where(w => w.Item1 != "").ToList();
                if (t.ChoiceGroup is { } g && !groups.Add(g) || writes.Any(w => wants.TryGetValue(w.Item1, out var v) && v != w.Item2)) continue;
                foreach (var w in writes) wants[w.Item1] = w.Item2;
                set.Add(t);
            }
            var s = seed;
            Safely($"search {seed}", () => HuntChecks.Real(Check, set, l =>
            {
                Sandbox.Prepare(Copy(l[0], l.Skip(1).SelectMany(t => t.Actions).ToArray()), s % 2 == 0);
                // these two look at values every PC has
                Sandbox.Set(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval", 1);
                Sandbox.Set(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1);
            }, s));
        }
    }

    static void AnyOrder(List<Tweak> all)
    {
        var keep = Environment.GetEnvironmentVariable("TS_OLD") == null;
        // each Windows version has its own set; what a PC doesn't have can't be switched on there
        List<Tweak> On(int build) { var pc = Pc(build: build); return all.Where(t => Runnable(t) && Undoable(t) && t.Evaluate(pc).Fit != Fit.Unavailable).ToList(); }
        List<Tweak> win11 = On(26100), win10 = On(19045);
        static IEnumerable<(string Key, string Text)> Writes(Tweak t) => t.Actions.Select(a => a switch
        {
            RegistryAction r => (r.ValueKey, r.TargetText), RegistryDeleteAction d => (d.ValueKey, "<removed>"), _ => ("", ""),
        }).Where(x => x.Item1 != "");
        var took = new SortedSet<string>();
        var first = int.TryParse(Environment.GetEnvironmentVariable("TS_ORDERS"), out var n) ? n : 1;   // TS_ORDERS=9 tries the next 8
        for (var seed = first; seed < first + 8; seed++)
        {
            var dice = new Random(seed);
            Tweak[] Mixed(IEnumerable<Tweak> from) { var a = from.ToArray(); dice.Shuffle(a); return a; }
            // the app never has two settings on that want different things from one value
            var wants = new Dictionary<string, string>(); var set = new List<Tweak>(); var groups = new HashSet<string>();
            foreach (var t in Mixed(seed % 3 == 0 ? win10 : win11))
            {
                if (set.Count == 150) break;
                if (t.ChoiceGroup is { } g && !groups.Add(g)) continue;
                if (Writes(t).Any(w => wants.TryGetValue(w.Key, out var v) && v != w.Text)) continue;
                foreach (var w in Writes(t)) wants[w.Key] = w.Text;
                set.Add(t);
            }
            Safely($"order {seed}", () =>
            {
                Sandbox.Prepare(Copy(set[0], set.Skip(1).SelectMany(t => t.Actions).ToArray()), seed % 2 == 0);
                // these two look at values every PC has
                Sandbox.Set(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval", 1);
                Sandbox.Set(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1);
                var engine = new TweakEngine { All = keep ? all : Array.Empty<Tweak>() };
                set = set.Where(engine.IsAvailable).ToList();
                var before = Sandbox.Snapshot();
                foreach (var t in Mixed(set)) engine.Apply(t);
                foreach (var t in set) Check(engine.IsApplied(t), $"order {seed}: {t.Id} isn't on with the others on");
                // some go off and on again in between
                foreach (var t in Mixed(set).Take(40)) { engine.Revert(t); if (dice.Next(2) == 0) engine.Apply(t); }
                var left = Mixed(set).ToList();
                foreach (var t in left.ToList())
                {
                    var on = left.Where(o => o != t && Writes(o).Any(w => Writes(t).Any(x => x.Key == w.Key)) && engine.IsApplied(o)).ToList();
                    if (engine.HasBackup(t)) engine.Revert(t);   // one that was on before TrapShack stays, unless asked for twice
                    left.Remove(t);
                    foreach (var o in on.Where(o => !engine.IsApplied(o))) took.Add($"{t.Id} takes {o.Id} with it");
                }
                var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                Check(diff is null, $"order {seed}: not everything is back: {diff}");
            });
        }
        foreach (var x in took) Notes.Add("undo: " + x);
    }

    static void ApplyAndUndo(List<Tweak> all)
    {
        foreach (var t in all.Where(t => !Runnable(t))) Notes.Add($"apply/undo not run in the dry run: {t.Id}");
        var ran = 0;
        foreach (var t in all.Where(Runnable))
            foreach (var filled in new[] { false, true })
                Safely($"{t.Id} ({(filled ? "values already set" : "clean")})", () =>
                {
                    Sandbox.Prepare(t, filled);
                    var engine = new TweakEngine();
                    if (!engine.IsAvailable(t)) { Notes.Add($"{t.Id} doesn't apply to the pretend PC"); return; }
                    var before = Sandbox.Snapshot();
                    var parts = Parts(t);

                    // undo when it was never applied
                    if (!engine.IsApplied(t) && !t.Actions.Any(a => a.IsApplicable() && a.IsApplied()))
                    {
                        engine.Revert(t);
                        Check(Sandbox.Difference(before, Sandbox.Snapshot()) is null, $"{t.Id}: undoing it when it was never on changed something");
                    }

                    engine.Apply(t);
                    Check(engine.IsApplied(t), $"{t.Id}: not on after applying");
                    Check(engine.HasBackup(t), $"{t.Id}: no backup was saved");
                    var after = Sandbox.Snapshot();

                    engine.Apply(t);
                    Check(Sandbox.Difference(after, Sandbox.Snapshot()) is null, $"{t.Id}: applying twice changed something more");

                    // a fresh start of the app must be able to undo it
                    engine = new TweakEngine();
                    engine.Revert(t);
                    Check(!engine.HasBackup(t), $"{t.Id}: the backup is still there after undo");
                    if (Undoable(t))
                    {
                        var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                        Check(diff is null, $"{t.Id}: undo isn't exact: {diff}");
                        Check(Parts(t) == parts, $"{t.Id}: undo isn't exact: {parts} became {Parts(t)}");
                        var undone = Sandbox.Snapshot();
                        if (!t.Actions.Any(a => a.IsApplicable() && a.IsApplied())) engine.Revert(t);
                        Check(Sandbox.Difference(undone, Sandbox.Snapshot()) is null, $"{t.Id}: undoing twice changed something");
                    }
                    ran++;
                });
        Notes.Add($"{ran} apply/undo runs completed");
    }

    /// <summary>A switch that became part of another one: undoing the new one must still put back what the old one saved.</summary>
    static void MergedSettings(List<Tweak> all)
    {
        foreach (var old in Catalog.Retired.Where(Runnable))
            Safely($"{old.Id} merged", () =>
            {
                Sandbox.Prepare(old, true);
                var before = Sandbox.Snapshot();
                new TweakEngine().Apply(old);
                var engine = new TweakEngine();
                var saved = engine.HasBackup(old);
                engine.AdoptRetired(Catalog.Retired, all);
                Check(!engine.HasBackup(old), $"{old.Id}: nothing took over its saved original");
                engine = new TweakEngine();
                var heirs = all.Where(engine.HasBackup).ToList();
                Check(!saved || heirs.Count > 0, $"{old.Id}: its saved original was lost");
                foreach (var t in heirs) engine.Revert(t);
                var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                Check(diff is null, $"{old.Id}: undo after the merge isn't exact: {diff}");
            });
    }

    /// <summary>Undo only touches what TrapShack changed, also when an update added parts to a setting or merged two of them.</summary>
    static void UndoKeepsToItself(List<Tweak> all)
    {
        static void Put(RegistryAction a, object v)
        {
            using var b = RegUtil.Base(a.Hive);
            using var k = b.CreateSubKey(a.Path);
            k.SetValue(a.ValueName, v, a.Kind);
        }
        static string? Now(RegistryAction a) => RegUtil.Read(a.Hive, a.Path, a.ValueName)?.ToString();
        Tweak Get(string id) => all.Concat(Catalog.Retired).First(t => t.Id == id);

        Safely("a part added by an update", () =>
        {
            var t = Get("perf.startup-delay");
            Sandbox.Prepare(t, false);
            var second = (RegistryAction)t.Actions[1];
            t.Actions[0].Apply();
            Put(second, 0);
            var engine = new TweakEngine();
            engine.State.SetOriginal(t.Id + "/0", "absent");
            engine.Revert(t);
            Check(Now(second) == "0", "undoing a setting saved by an older version also changed the part that was added later");
            Check(Now((RegistryAction)t.Actions[0]) == null, "undoing a setting saved by an older version didn't put its own part back");
        });

        // two settings that share a service: undone in the order they were applied, the service still goes back to the start
        foreach (var upFront in new[] { true, false })
            Safely("Windows Search, two settings", () =>
            {
                Tweak needed = Get("opt.search-only-when-needed"), off = Get("perf.search-indexing");
                Sandbox.Prepare(needed, false);
                var before = Sandbox.Snapshot();
                TweakEngine Fresh() => new() { All = all };   // as after a restart of the app
                Fresh().Apply(needed); Fresh().Apply(off);
                Fresh().Revert(upFront ? needed : off); Fresh().Revert(upFront ? off : needed);
                var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                Check(diff is null, $"Windows Search isn't as it was after undoing {(upFront ? "the first" : "the last")} one first: {diff}");
            });

        // applied while Windows' task list could be read, undone while it can't: the task's original must not be forgotten
        Safely("undo while the task list can't be read", () =>
        {
            Sandbox.Reset();
            const string task = @"\Test\Undo";
            var tasks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [task] = "Ready" };
            var here = true;
            var t = new Tweak { Id = "test.undo-parts", Category = Category.Debloat, Title = "t", Summary = "s" };
            t.Actions.Add(new RegistryAction(Microsoft.Win32.RegistryHive.CurrentUser, @"Software\UndoParts", "Always", 1));
            t.Actions.Add(new RegistryAction(Microsoft.Win32.RegistryHive.CurrentUser, @"Software\UndoParts", "Sometimes", 1, applicable: () => here));
            t.Actions.Add(new ScheduledTaskAction(task));
            Caches.DryRun(tasks, new());
            var engine = new TweakEngine();
            engine.Apply(t);
            Check(engine.IsApplied(t) && Caches.TaskState(task) == "Disabled", "undo parts: not on after applying");
            here = false;
            Caches.DryRunTasksUnread();
            var told = "";
            try { engine.Revert(t); } catch (TweakException ex) { told = ex.Message; }
            Check(RegUtil.Read(Microsoft.Win32.RegistryHive.CurrentUser, @"Software\UndoParts", "Sometimes") == null, "undo parts: a value that doesn't count on this PC any more was left behind");
            Check(engine.State.Get(t.Id + "/2") == "Ready", "undo parts: the original of a task that couldn't be read was forgotten");
            Check(told.Length > 10, "undo parts: nothing was said about the task that couldn't be put back");
            Caches.DryRun(tasks, new());
            new TweakEngine().Revert(t);
            Check(Caches.TaskState(task) == "Ready" && !new TweakEngine().HasBackup(t), "undo parts: trying again didn't put the task back");

            // a service that has been uninstalled since has nothing left to put back, and isn't listed as changed for ever
            Caches.DryRun(tasks, new());
            engine = new TweakEngine();
            engine.Apply(t);
            Caches.DryRun(new(StringComparer.OrdinalIgnoreCase), new());
            engine.Revert(t);
            Check(!engine.HasBackup(t), "undo parts: a task that is gone keeps the setting listed as changed");
        });

        // Windows is told about exactly the values a setting changes, and never from these tests
        Safely("telling Windows about a change", () =>
        {
            Check(string.Join(",", LiveSettings.Plan(new[] { Get("custom.mouse-accel") }).Tell.Select(l => l.Name)) == "Mouse acceleration", "live: mouse acceleration isn't handed over once");
            Check(LiveSettings.Plan(new[] { Get("custom.file-ext") }) is { Tell.Count: 0 } p && p.Say.Contains("ShellState"), "live: File Explorer isn't told about file extensions");
            Check(LiveSettings.Plan(new[] { Get("cz.no-transparency") }).Say.SequenceEqual(new[] { "ImmersiveColorSet" }), "live: windows aren't told about transparency");
            Check(LiveSettings.Plan(new[] { Get("extra.services") }) is { Tell.Count: 0, Say.Count: 0 }, "live: services are called out to every window");
            var covered = LiveSettings.Plan(all).Tell;
            Check(covered.Count == LiveSettings.All.Count, "live: nothing uses " + string.Join(", ", LiveSettings.All.Except(covered).Select(l => l.Name)));
            // every bit the app changes in this value has its own call
            foreach (var t in all.Where(t => t.Actions.OfType<RegistryBitAction>().Any(a => a.ValueName == "UserPreferencesMask")))
                Check(LiveSettings.Plan(new[] { t }).Tell.Count > 0, $"live: {t.Id} only counts after signing in again");
        });

        Safely("two different originals", () =>
        {
            var old = Get("cz.hide-drive-letters");
            Sandbox.Prepare(old, false);
            var from = (RegistryAction)old.Actions[0];
            var heir = all.First(t => t.ChoiceGroup == "Drive letters" && t.Actions.OfType<RegistryAction>().Any(a => a.ValueKey == from.ValueKey && a.TargetText == from.TargetText));
            var key = heir.Id + "/" + heir.Actions.ToList().FindIndex(a => a is RegistryAction r && r.ValueKey == from.ValueKey);
            var engine = new TweakEngine();
            engine.State.SetOriginal(old.Id + "/0", "DWord|4");
            engine.State.SetOriginal(key, "DWord|0");
            engine.AdoptRetired(Catalog.Retired, all);
            Check(engine.State.Get(key) == "DWord|0" && engine.State.Get(old.Id + "/0") == "DWord|4", "one of two different originals was thrown away");
            engine.State.Remove(key);
            engine.AdoptRetired(Catalog.Retired, all);
            Check(engine.State.Get(key) == "DWord|4", "the second original didn't get its turn");
            engine.State.RemovePrefix(heir.Id + "/");
            engine.State.RemovePrefix(old.Id + "/");
        });

        Safely("interrupted before the merge", () =>
        {
            var engine = new TweakEngine();
            engine.State.SetOriginal("debloat.no-edge-diagnostics/0", "DWord|1");
            engine.State.Set(TweakEngine.PendingKey, "debloat.no-edge-diagnostics");
            engine.AdoptRetired(Catalog.Retired, all);
            Check(engine.State.Has("debloat.no-edge-diagnostics/0"), "an interrupted setting lost its originals before it could be put back");
            engine.State.RemovePrefix("debloat.no-edge-diagnostics/");
            engine.State.Remove(TweakEngine.PendingKey);
        });

        Safely("classic menu key that was already there", () =>
        {
            var t = Get("custom.classic-menu");
            Sandbox.Prepare(t, false);
            const string first = @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32";
            using (var b = RegUtil.Base(Microsoft.Win32.RegistryHive.CurrentUser)) using (var k = b.CreateSubKey(first)) k.SetValue("", "");
            var before = Sandbox.Snapshot();
            var engine = new TweakEngine();
            engine.Apply(t);
            Check(engine.IsApplied(t), "classic menu: not on after applying over an existing key");
            engine.Revert(t);
            Check(Sandbox.Difference(before, Sandbox.Snapshot()) is null, "classic menu: undo didn't keep the key that was already there");
        });

        foreach (var (url, ok) in new[]
        {
            ("https://github.com/a/b/releases/download/v1/x.exe", true), ("https://release-assets.githubusercontent.com/x", true),
            ("http://github.com/x", false), ("https://github.com.example.com/x", false), ("https://evilgithubusercontent.com/x", false),
        })
            Check(Updater.IsGitHub(new Uri(url)) == ok, $"update download host rule is wrong for {url}");
    }

    static void RollBack(List<Tweak> all)
    {
        foreach (var t in all.Where(t => Runnable(t) && Undoable(t)))
            Safely($"{t.Id} roll back", () =>
            {
                Sandbox.Prepare(t, true);
                var engine = new TweakEngine();
                var before = Sandbox.Snapshot();
                var parts = Parts(t);
                var broken = Copy(t, new CustomAction("fails", () => false, () => throw new UnauthorizedAccessException("test")));
                var failed = false;
                try { engine.Apply(broken); } catch (TweakException) { failed = true; }
                Check(failed, $"{t.Id}: a failure wasn't reported");
                var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                Check(diff is null, $"{t.Id}: a failed apply left something behind: {diff}");
                Check(Parts(t) == parts, $"{t.Id}: a failed apply left {Parts(t)} instead of {parts}");
                Check(!engine.HasBackup(t), $"{t.Id}: a failed apply is still listed as applied");
            });
    }

    static void NoAdmin(List<Tweak> all)
    {
        foreach (var t in all.Where(t => Runnable(t) && t.Actions.Any(a => a.NeedsAdmin)))
            Safely($"{t.Id} without administrator", () =>
            {
                Sandbox.Prepare(t, false);
                var engine = new TweakEngine();
                if (!engine.IsAvailable(t) || !t.Actions.Any(a => a.IsApplicable() && a.NeedsAdmin)) return;
                var before = Sandbox.Snapshot();
                Privileges.DryRunAdmin = false;
                string? message = null;
                try { engine.Apply(t); } catch (TweakException ex) { message = ex.Message; }
                Check(message != null && message.Contains("administrator"), $"{t.Id}: no clear message without administrator rights");
                Check(Sandbox.Difference(before, Sandbox.Snapshot()) is null, $"{t.Id}: changed something without administrator rights");
            });
    }

    static void Missing(List<Tweak> all)
    {
        foreach (var t in all.Where(Runnable))
            Safely($"{t.Id} on an empty PC", () =>
            {
                Sandbox.Reset();   // no services, tasks, apps or power settings at all
                var engine = new TweakEngine();
                _ = engine.IsApplied(t);
                try { engine.Apply(t); engine.Revert(t); }
                catch (TweakException ex) { Check(ex.Message.Length > 10, $"{t.Id}: unclear message on an empty PC: {ex.Message}"); }
            });

        // the command itself fails
        foreach (var t in all.Where(t => Runnable(t) && t.Actions.Any(a => a is ServiceAction or ScheduledTaskAction or PowerCfgAction)))
            Safely($"{t.Id} when Windows refuses", () =>
            {
                Sandbox.Prepare(t, true);
                var engine = new TweakEngine();
                var before = Sandbox.Snapshot();
                Sandbox.FailCommand = t.Actions.Any(a => a is ServiceAction) ? "sc.exe config" : t.Actions.Any(a => a is ScheduledTaskAction) ? "schtasks.exe" : "valueindex";
                var failed = false;
                try { engine.Apply(t); } catch (TweakException ex) { failed = ex.Message.Length > 10; }
                Check(failed, $"{t.Id}: Windows refusing wasn't reported");
                Sandbox.FailCommand = null;
                // the backup of a part that couldn't be put back is kept on purpose: undo now finishes the job
                engine.RevertSaved(t);
                var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                Check(diff is null, $"{t.Id}: not back to normal after Windows refused: {diff}");
            });
    }

    static void UndoForeign(List<Tweak> all)
    {
        foreach (var t in all.Where(Runnable))
            Safely($"{t.Id} set by another tool", () =>
            {
                Sandbox.Prepare(t, false);
                foreach (var a in t.Actions.Where(a => a.IsApplicable())) a.Apply();
                var engine = new TweakEngine();
                if (!engine.IsAvailable(t)) return;
                Check(engine.IsApplied(t), $"{t.Id}: not detected when another tool switched it on");
                engine.Revert(t);
                // where the Windows default is the same as the target, "off" looks the same as "on"
                if (Undoable(t) && engine.IsApplied(t)) Notes.Add($"{t.Id}: its Windows default is the same as switched on");
            });
    }

    static void RegBackups(List<Tweak> all)
    {
        foreach (var t in all.Where(t => Runnable(t) && t.Actions.Any(a => a is RegistryAction or RegistryDeleteAction or RegistryBitAction or ServiceAction or RegistryKeyAction or SettingsPageAction)))
            foreach (var filled in new[] { false, true })
                Safely($"{t.Id} .reg backup", () =>
                {
                    Sandbox.Prepare(t, filled);
                    if (!new TweakEngine().IsAvailable(t)) return;
                    var before = Sandbox.Snapshot();
                    var text = RegBackup.Build(new[] { t });
                    foreach (var a in t.Actions.Where(a => a.IsApplicable() && a is RegistryAction or RegistryDeleteAction or RegistryBitAction or ServiceAction or RegistryKeyAction or SettingsPageAction)) a.Apply();
                    RegFile.Import(text);
                    var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                    if (t.Actions.Any(a => a is CustomAction)) return;
                    Check(diff is null, $"{t.Id}: its .reg backup doesn't restore everything: {diff}");
                });

        Sandbox.Reset();
        for (var i = 0; i < 2; i++) RegBackup.Create(all.Take(20), "test/one:" + i);
        Check(RegBackup.List().Count == 2, "backups aren't listed");
        var bytes = File.ReadAllBytes(RegBackup.List()[0].Path);
        Check(bytes[0] == 0xFF && bytes[1] == 0xFE && File.ReadAllText(RegBackup.List()[0].Path).StartsWith("Windows Registry Editor Version 5.00"), "a backup isn't a file regedit accepts");
    }

    /// <summary>
    /// Some settings had another name in earlier versions. What someone switched on back then must still show as saved and
    /// go back exactly, and a profile made then must still find its settings.
    /// </summary>
    static void EarlierNames(List<Tweak> all)
    {
        var byId = all.Concat(Catalog.Retired).ToDictionary(t => t.Id);
        Check(SettingNames.All.Values.Distinct().Count() == SettingNames.All.Count, "two earlier names lead to the same setting");
        foreach (var (was, now) in SettingNames.All)
        {
            Check(byId.ContainsKey(now), $"{was} became {now}, which isn't in the app");
            Check(!byId.ContainsKey(was) && !SettingNames.All.ContainsKey(now), $"{was} is still in use");
        }

        var file = Path.Combine(Log.Dir, "state.json");
        var wasCalled = SettingNames.All.ToDictionary(p => p.Value, p => p.Key);
        var ran = 0;
        foreach (var t in all.Where(t => Runnable(t) && Undoable(t) && wasCalled.ContainsKey(t.Id)))
            Safely($"{t.Id} (switched on by an earlier version)", () =>
            {
                Sandbox.Prepare(t, true);
                var engine = new TweakEngine();
                if (!engine.IsAvailable(t)) return;
                var before = Sandbox.Snapshot();
                engine.Apply(t);
                var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
                File.WriteAllText(file, JsonSerializer.Serialize(saved.ToDictionary(p => p.Key.StartsWith(t.Id + "/") ? wasCalled[t.Id] + p.Key[t.Id.Length..] : p.Key, p => p.Value)));
                engine = new TweakEngine();
                Check(engine.HasBackup(t) && !engine.State.HasPrefix(wasCalled[t.Id] + "/"), $"{t.Id}: what an earlier version saved isn't found");
                Check(new TweakEngine().HasBackup(t), $"{t.Id}: the new name wasn't written to the file");
                engine.Revert(t);
                var diff = Sandbox.Difference(before, Sandbox.Snapshot());
                Check(diff is null, $"{t.Id}: undoing what an earlier version did left {diff}");
                ran++;
            });
        Notes.Add($"{ran} settings undone from an earlier version's data");

        Sandbox.Reset();
        Directory.CreateDirectory(Log.Dir);
        var (a, b) = ("rd.edge-ads", "cz.taskbar-widgets");
        var (x, y) = (SettingNames.Now(a), SettingNames.Now(b));
        File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, string>
        {
            [a + "/0"] = "old", [x + "/0"] = "kept", [a + "/1"] = "one", ["app.reset/" + a] = "2", ["app.keep-windows/" + b] = "1", ["app.pending-apply"] = b,
            ["app.improved/2"] = $"{a},perf.game-mode,{b}", ["app.account-note/" + a] = "1", ["perf.game-mode/0"] = "same",
        }));
        var s = new StateStore();
        Check(s.Get(x + "/0") == "kept" && s.Get(x + "/1") == "one" && s.Get("app.reset/" + x) == "2" && s.Get("app.keep-windows/" + y) == "1" && s.Get("app.pending-apply") == y
              && s.Get("app.improved/2") == $"{x},perf.game-mode,{y}" && s.Get("perf.game-mode/0") == "same" && !File.ReadAllText(file).Contains("rd."), "saved notes from an earlier version aren't carried over");
        Check(ProfileFile.Parse($$"""{"On":["{{a}}","{{x}}","{{b}}"]}""").On.SequenceEqual(new[] { x, y }), "a profile from an earlier version doesn't find its settings");

        var day = new DateTime(2026, 12, 1);
        new Settings { TroubleUndone = { [a] = day, ["perf.game-mode"] = day } }.Save();
        Check(Settings.Load().TroubleUndone is { Count: 2 } u && u[x] == day && u["perf.game-mode"] == day, "settings undone to fix a problem aren't carried over");
        Sandbox.Reset();
    }

    static void UndoFile()
    {
        Sandbox.Reset();
        var s = new StateStore();
        s.SetOriginal("a/0", "one");
        s.SetOriginal("a/1", "two");
        var file = Path.Combine(Log.Dir, "state.json");
        Check(new StateStore().Get("a/1") == "two", "the undo file isn't read back");
        File.WriteAllText(file, "{ broken");
        s = new StateStore();
        Check(s.LoadProblem != null && s.Get("a/0") == "one", "a damaged undo file isn't recovered from its copy");
        Check(File.Exists(file + ".damaged"), "the damaged undo file wasn't kept");
        File.WriteAllText(file, "");
        File.Delete(file + ".bak");
        Check(new StateStore().LoadProblem != null, "a lost undo file isn't reported");

        Sandbox.Reset();
        Directory.CreateDirectory(Log.Dir);
        Directory.CreateDirectory(file);   // a folder in the way: saving must fail
        var refused = false;
        try { new StateStore().SetOriginal("x/0", "y"); } catch (IOException) { refused = true; }
        Check(refused, "a setting would be changed although its original couldn't be saved");

        // an antivirus has the undo file open for a moment: wait for it, never fall back to the older copy
        Sandbox.Reset();
        s = new StateStore();
        s.SetOriginal("a/0", "one");
        s.SetOriginal("a/1", "two");
        var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Task.Delay(300).ContinueWith(_ => held.Dispose());
        s = new StateStore();
        Check(s.LoadProblem == null && s.Get("a/1") == "two", "an undo file that is open elsewhere is taken for a damaged one");

        // the power goes while saving: whatever was half-written, the last complete undo data is still there
        File.WriteAllText(file + ".tmp", "{ \"a/0\": \"on");
        Check(new StateStore().Get("a/1") == "two", "a half-written save spoils the undo data");
        File.Move(file, file + ".bak", true);   // cut off between the two halves of the swap
        Check(new StateStore().Get("a/1") == "two", "a save cut off half way loses the undo data");

        // a full or blocked disk: the file that was there stays as it was
        var kept = Path.Combine(Log.Dir, "kept.txt");
        SafeFile.Write(kept, "old");
        Directory.CreateDirectory(kept + ".tmp");
        var failed = false;
        try { SafeFile.Write(kept, "new"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
        Check(failed && File.ReadAllText(kept) == "old", "a file that couldn't be saved was damaged");
        Directory.Delete(kept + ".tmp");
        SafeFile.Write(kept, "new");
        Check(File.ReadAllText(kept) == "new" && !File.Exists(kept + ".tmp"), "a safe save doesn't work");
    }

    static void ActionRules()
    {
        foreach (var tool in new[] { "powershell.exe", "reg.exe", "dism.exe", "icacls.exe", "cmd.exe", "explorer.exe", "powercfg.exe", "bcdedit.exe", "shutdown.exe" })
            Check(Path.IsPathFullyQualified(Shell.SystemTool(tool)) && File.Exists(Shell.SystemTool(tool)), $"{tool} would be looked for in the app's own folder");
        Check(Shell.SystemTool(@"C:\x\a.exe") == @"C:\x\a.exe" && Shell.SystemTool("ms-settings:display") == "ms-settings:display", "a full path or a link is changed");
        // pages hidden in Settings share one value
        Sandbox.Reset();
        var home = new SettingsPageAction(RegistryHive.LocalMachine, "home");
        var ai = new SettingsPageAction(RegistryHive.LocalMachine, "aicomponents");
        string? Value() => RegUtil.ReadString(RegistryHive.LocalMachine, SettingsPageAction.KeyPath, SettingsPageAction.ValueName);
        home.Apply(); ai.Apply(); ai.Apply();
        Check(Value() == "hide:home;aicomponents", "hidden Settings pages aren't merged: " + Value());
        home.Revert("shown");
        Check(Value() == "hide:aicomponents" && ai.IsApplied() && !home.IsApplied(), "un-hiding one page disturbs another: " + Value());
        ai.Revert("shown");
        Check(Value() == null, "un-hiding the last page leaves something behind");
        Sandbox.Set(RegistryHive.LocalMachine, SettingsPageAction.KeyPath, SettingsPageAction.ValueName, "showonly:display");
        var refused = false;
        try { home.Apply(); } catch (InvalidOperationException) { refused = true; }
        home.Revert("shown");
        Check(refused && Value() == "showonly:display", "a work policy for Settings pages was overwritten");

        // backups written by earlier versions still undo
        foreach (var (saved, start) in new[] { ("DWord|3", 3), ("demand|0", 3), ("auto|1", 2), ("delayed-auto|0", 2), ("nonsense", 3), ("", 3) })
        {
            Sandbox.Reset();
            Sandbox.Set(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Test", "Start", 4);
            new ServiceAction("Test").Revert(saved);
            Check(RegUtil.ReadInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Test", "Start") == start, $"a service saved as \"{saved}\" isn't put back");
        }
        foreach (var saved in new[] { "absent", "DWord|5", "String|hello", "MultiString|a\nb", "Binary|AQI=", "ExpandString|%TEMP%" })
            Safely("saved value " + saved, () =>
            {
                Sandbox.Reset();
                var a = new RegistryAction(RegistryHive.CurrentUser, @"Software\Test", "V", 1);
                a.Apply(); a.Revert(saved);
                Check(a.Capture() == saved, $"\"{saved}\" came back as \"{a.Capture()}\"");
            });

        // already set before TrapShack: undo leaves it alone
        Sandbox.Reset();
        var t = new Tweak { Id = "test.one", Category = Category.Gaming, Title = "t", Summary = "s" };
        t.Actions.Add(new RegistryAction(RegistryHive.CurrentUser, @"Software\Test", "A", 1));
        t.Actions.Add(new RegistryAction(RegistryHive.CurrentUser, @"Software\Test", "B", 1));
        Sandbox.Set(RegistryHive.CurrentUser, @"Software\Test", "A", 1);
        var e = new TweakEngine();
        e.Apply(t); e.Revert(t);
        Check(RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "A") == 1 && RegUtil.Read(RegistryHive.CurrentUser, @"Software\Test", "B") == null, "a value that was already set was removed by undo");

        // The originals are saved together before anything changes. Two parts for one value, one that fails, and one never reached
        RegistryAction V(string name, object to) => new(RegistryHive.CurrentUser, @"Software\Test", name, to);
        string? Saved(string key) => new StateStore().Get(key);   // what is really on the disk
        Tweak Of(string id, params TweakAction[] parts) { var x = new Tweak { Id = id, Category = Category.Gaming, Title = "t", Summary = "s" }; x.Actions.AddRange(parts); return x; }
        CustomAction Do(Action apply) => new("does something", isApplied: () => false, apply: apply, revert: _ => { });

        Sandbox.Reset();
        Sandbox.Set(RegistryHive.CurrentUser, @"Software\Test", "A", 7);
        var seen = "";
        var watch = Of("test.watch", Do(() => seen = $"{Saved("test.watch/1")} {Saved("test.watch/2")} {Saved(TweakEngine.PendingKey)} {RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "A")}"), V("A", 1), V("B", 1));
        e.Apply(watch);
        Check(seen == "DWord|7 absent test.watch 7", "the originals aren't on the disk before the first change: " + seen);
        Check(Saved("test.watch/0") == "" && Saved("test.watch/1") == "DWord|7" && Saved(TweakEngine.PendingKey) == null, "the originals changed while applying");
        e.Revert(watch);
        Check(RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "A") == 7 && RegUtil.Read(RegistryHive.CurrentUser, @"Software\Test", "B") == null && !new StateStore().HasPrefix("test.watch/"), "undo leaves something behind");

        // "off" and "at most the minimum" for one value: both are on whichever comes first, and undoing both gives back the original
        foreach (var offFirst in new[] { true, false })
        {
            Sandbox.Set(RegistryHive.CurrentUser, @"Software\Test", "D", 3);
            var off = Of("test.off", V("D", 0)); var least = Of("test.least", new RegistryAction(RegistryHive.CurrentUser, @"Software\Test", "D", 1, matcher: v => v is int i && i is 0 or 1));
            var order = offFirst ? new[] { off, least } : new[] { least, off };
            foreach (var x in order) e.Apply(x);
            Check(e.IsApplied(off) && e.IsApplied(least), $"two that are on together push each other out ({order[0].Id} first)");
            foreach (var x in order.Reverse()) e.Revert(x);
            Check(RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "D") == 3, $"undoing both doesn't give back the original ({order[0].Id} first)");
        }

        var twice = Of("test.twice", V("A", 1), V("A", 1), V("A", 2));
        e.Apply(twice);
        Check(e.State.Get("test.twice/0") == "DWord|7" && e.State.Get("test.twice/1") == TweakEngine.AlreadySet && e.State.Get("test.twice/2") == "DWord|1", "parts that share a value don't save what they really saw");
        e.Revert(twice);
        Check(RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "A") == 7, "parts that share a value aren't undone in the right order");

        var fails = Of("test.fails", V("A", 1), Do(() => throw new InvalidOperationException("no")), V("B", 1), V("C", 1));
        Sandbox.Set(RegistryHive.CurrentUser, @"Software\Test", "C", 1);
        var said = false;
        try { e.Apply(fails); } catch (TweakException) { said = true; }
        Check(said && RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "A") == 7 && !new StateStore().HasPrefix("test.fails/") && Saved(TweakEngine.PendingKey) == null, "an apply that failed leaves a value or a record behind");

        // the undo file can't be written: nothing at all may change
        var stateFile = Path.Combine(Log.Dir, "state.json.tmp");
        Directory.CreateDirectory(stateFile);
        said = false;
        try { e.Apply(Of("test.full", V("A", 1), V("B", 1))); } catch (TweakException) { said = true; }
        finally { Directory.Delete(stateFile); }
        Check(said && RegUtil.ReadInt(RegistryHive.CurrentUser, @"Software\Test", "A") == 7 && RegUtil.Read(RegistryHive.CurrentUser, @"Software\Test", "B") == null && !e.State.HasPrefix("test.full/"), "something changed without a saved backup");

        // stopped half way (power cut): the next start can see and repair it
        Check(e.State.Get(TweakEngine.PendingKey) == null, "a finished apply is still marked as running");

        string L(int n) => TrapShack.Ui.Words.Names(Enumerable.Range(0, n).Select(i => ((char)(65 + i)).ToString()));
        Check(L(0) == "" && L(1) == "A" && L(2) == "A and B" && L(3) == "A, B and C" && L(7) == "A, B, C and 4 more", "names in a message aren't listed properly: " + L(2) + " | " + L(3) + " | " + L(7));
        Check(TweakEngine.StatusText(true, false, false, true, true).Contains("TrapShack update") && TweakEngine.StatusText(true, false, true, true, true).Contains("Status: on"), "a setting with a new value blames Windows for being off");
        foreach (var text in new[] { TweakEngine.StatusText(true, false, false, false), TweakEngine.StatusText(true, false, true, true), TweakEngine.StatusText(true, false, true, false), TweakEngine.StatusText(false, false, false, false), TweakEngine.StatusText(true, true, false, false), TweakEngine.StatusText(true, false, false, true) })
            Check(text.StartsWith("Status:"), "a status message is missing");
    }

    static bool InHome(Tweak t, SystemInfo pc) =>
        Recommended.Judge(t, pc).Fit == Fit.Recommended && PageDefs.KeyOf(t) != "customize" && !Recommended.PersonalChoice.Contains(t.Id);

    static void WindowsVersions(List<Tweak> all)
    {
        Tweak T(string id) => all.First(t => t.Id == id);
        var before = SystemInfo.Current;
        try
        {
            // the switches newer builds have of their own: written there, left alone elsewhere, and gone after undo
            foreach (var (build, ubr, has) in new[] { (26100, 9444, false), (26100, 9445, true), (26200, 9445, true), (26200, 9000, false), (26300, 1, true), (22631, 9999, false), (19045, 9999, false) })
                foreach (var (id, path, name) in new[] { ("cz.hide-recent-files-start", @"Software\Microsoft\Windows\CurrentVersion\Start", "ShowSuggestedFiles"),
                                                         ("debloat.no-bing-copilot-windows-search", @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsWebSuggestionsEnabled") })
                {
                    Sandbox.Reset();
                    SystemInfo.Current = Pc(build: build); SystemInfo.Current.Ubr = ubr;
                    var e = new TweakEngine();
                    e.Apply(T(id));
                    Check(e.IsApplied(T(id)), $"{id} doesn't read as on, on {build}.{ubr}");
                    Check((RegUtil.ReadInt(RegistryHive.CurrentUser, path, name) == 0) == has, $"{name} is wrong on {build}.{ubr}");
                    e.Revert(T(id));
                    Check(RegUtil.Read(RegistryHive.CurrentUser, path, name) == null && !e.IsApplied(T(id)), $"{name} stays after undo on {build}.{ubr}");
                }
            foreach (var (build, ubr, ok) in new[] { (26100, 7170, false), (26100, 7171, true), (26200, 1, true), (22631, 9999, false) })
            {
                var pc = Pc(build: build); pc.Ubr = ubr;
                Check(Recommended.Judge(T("debloat.all-apps-view-start.list"), pc).Fit == (ok ? Fit.Recommended : Fit.Unavailable), $"the All apps list is judged wrong on {build}.{ubr}");
            }

            // Windows Search: indexing that is switched off altogether is never turned back on
            const string search = @"SYSTEM\CurrentControlSet\Services\WSearch";
            foreach (var start in new[] { 2, 3, 4 })
            {
                Sandbox.Reset();
                Sandbox.Set(RegistryHive.LocalMachine, search, "Start", start);
                Sandbox.Set(RegistryHive.LocalMachine, search, "DelayedAutostart", 1);
                var e = new TweakEngine();
                e.Apply(T("opt.search-only-when-needed"));
                Check(RegUtil.ReadInt(RegistryHive.LocalMachine, search, "Start") == (start == 4 ? 4 : 3) && e.IsApplied(T("opt.search-only-when-needed")), $"Windows Search went from {start} to something wrong");
                e.Revert(T("opt.search-only-when-needed"));
                Check(RegUtil.ReadInt(RegistryHive.LocalMachine, search, "Start") == start, $"Windows Search isn't back at {start}");
            }

            // the right-click entry: nothing stays behind, and an entry another program had comes back as it was
            foreach (var root in new[] { @"SOFTWARE\Classes\*\shell\runas", @"SOFTWARE\Classes\Directory\shell\runas" })
                foreach (var foreign in new[] { false, true })
                {
                    Sandbox.Reset();
                    if (foreign) { Sandbox.Set(RegistryHive.LocalMachine, root, "", "Other"); Sandbox.Set(RegistryHive.LocalMachine, root + @"\command", "", "other.exe"); }
                    var e = new TweakEngine();
                    e.Apply(T("cz.take-ownership-menu"));
                    Check(e.IsApplied(T("cz.take-ownership-menu")) && RegUtil.ReadString(RegistryHive.LocalMachine, root + @"\command", "")!.StartsWith("cmd.exe /c takeown /f \"%1\""), "the right-click entry isn't there");
                    e.Revert(T("cz.take-ownership-menu"));
                    Check(RegUtil.KeyExists(RegistryHive.LocalMachine, root) == foreign, $"{root}: {(foreign ? "another program's entry is gone" : "an empty entry stays")} after undo");
                    if (foreign) Check(RegUtil.ReadString(RegistryHive.LocalMachine, root + @"\command", "") == "other.exe" && RegUtil.ReadString(RegistryHive.LocalMachine, root, "") == "Other", "another program's entry isn't put back");
                }

            // tray icons on Windows 11: every icon shows, a new one switches it off again, and undo puts each one back
            Sandbox.Reset();
            SystemInfo.Current = Pc();
            const string tray = @"Control Panel\NotifyIconSettings";
            var icons = T(TrayIcons.SettingId);
            var engine = new TweakEngine();
            Check(!engine.IsAvailable(icons), "tray icons are offered where Windows has none");
            void Icon(string id, int? shown) { Sandbox.Set(RegistryHive.CurrentUser, $@"{tray}\{id}", "ExecutablePath", "x.exe"); if (shown is { } v) Sandbox.Set(RegistryHive.CurrentUser, $@"{tray}\{id}", "IsPromoted", v); }
            int? Shown(string id) => RegUtil.ReadInt(RegistryHive.CurrentUser, $@"{tray}\{id}", "IsPromoted");
            Icon("1", 1); Icon("2", 0); Icon("3", null);
            Sandbox.Set(RegistryHive.CurrentUser, tray + @"\4", "Other", 1);   // not an icon
            Check(!engine.IsApplied(icons), "hidden tray icons read as shown");
            engine.Apply(icons);
            Check(engine.IsApplied(icons) && Shown("1") == 1 && Shown("2") == 1 && Shown("3") == 1 && Shown("4") == null, "not every tray icon shows");
            Icon("5", null);
            Check(!engine.IsApplied(icons), "a new, hidden tray icon goes unnoticed");
            engine.Apply(icons); engine.Revert(icons);
            Check(Shown("1") == 1 && Shown("2") == 0 && Shown("3") == 0 && Shown("5") == null, "tray icons aren't back as they were");
        }
        finally { SystemInfo.Current = before; }
    }

    static void HomeSet(List<Tweak> all)
    {
        var byId = all.ToDictionary(t => t.Id);
        foreach (var id in HardwareRules.HardwareGated) Check(byId.ContainsKey(id), $"a hardware rule names {id}, which doesn't exist");
        foreach (var pc in Pcs())
        {
            var set = all.Where(t => InHome(t, pc)).ToList();
            // the tray stays as Windows has it, and the extras on Custom setup are safe everywhere
            Check(Recommended.Judge(byId["cz.always-show-all-system-tray-icons"], pc).Fit != Fit.Recommended, "showing every tray icon is recommended");
            foreach (var id in Recommended.BestExtras)
                Check(byId.TryGetValue(id, out var x) && x is { OneShot: false, Confirm: null } && Recommended.Judge(x, pc).Fit is not Fit.Caution, $"{id} isn't fit to be a best extra on {pc.Cpu}");
            Check(set.Count > 100, $"Apply recommended is nearly empty on {pc.Cpu}");
            Check(!set.Any(t => t.Actions.Any(a => Regex.IsMatch(a.Describe(), "DeviceGuard|HypervisorEnforced"))), "Apply recommended touches VBS or Memory integrity");
            Check(!set.Any(t => HardwareRules.HardwareReason(t, pc) != null), "Apply recommended ignores a hardware rule");
            foreach (var id in new[] { "opt.search-only-when-needed", "opt.no-edge-sidebar", "opt.no-device-extra-installers" }.Concat(pc.IsLaptop ? Array.Empty<string>() : new[] { "opt.power.screen-off", "opt.power.sleep-when-idle" }))
                Check(set.Any(t => t.Id == id), $"Apply recommended leaves out {id} on {pc.Cpu}");
        }
        // values no current Windows, Edge or Paint reads, checked against Microsoft's policy files and Windows' own programs (December 2026):
        // a setting that has nothing else to change can't be switched on there
        var unread = new HashSet<string>
        {
            "ExtendedUIHoverTime", "CompositionPolicy", "AlwaysHibernateThumbnails", "ShowCopilotNudges", "DisableAgentConnectors", "DisableAgentWorkspaces",
            "DisableRemoteAgentConnectors", "DisableGenerativeErase", "DisableRemoveBackground", "CopilotCDPPageContext", "MaxCachedIcons",
        };
        foreach (var t in all.Where(t => t.Actions.Count > 0 && t.Actions.All(a => unread.Any(u => a.Describe().Contains("  " + u + " ")))))
            Check(Recommended.Judge(t, Pc(build: 26200)).Fit == Fit.Unavailable, $"{t.Id} can be switched on, but Windows doesn't read it");
        string Does(string id) => string.Join("\n", byId[id].Actions.Select(a => a.Describe()));
        Check(Does("cz.icon-cache-size.very-large").Contains("Max Cached Icons = 8192"), "the icon cache size isn't written under the name Windows reads");
        Check(Does("privacy.telemetry-tasks").Contains("Compatibility Appraiser Exp"), "the telemetry task of newer Windows stays on");
        Check(Does("opt.no-recall-snapshots").Contains("DisableAIDataAnalysis = 1"), "Recall snapshots aren't turned off with Microsoft's own policy");
        Check(Does("opt.hide-all-windows-update-notifications") is var quiet && quiet.Contains("  UpdateNotificationLevel = 2") && !quiet.Contains("SetUpdateNotificationLevel = 2"), "the update notification policy isn't what Microsoft's policy file says");
        Check(Recommended.Judge(byId["opt.no-automatic-maintenance"], Pc()).Fit == Fit.Optional, "Automatic Maintenance, which looks after the drives, is turned off for everyone");
        if (Environment.GetEnvironmentVariable("TS_DUMP") is { } dumpTo)
            System.IO.File.WriteAllLines(dumpTo, all.SelectMany(t => t.Actions.Select((x, n) => string.Join("\t", t.Id, n, x.GetType().Name,
                string.Join("\t", x.GetType().GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .Where(f => f.FieldType == typeof(string) || f.FieldType.IsPrimitive || f.FieldType.IsEnum || f.FieldType == typeof(object)).Select(f => f.Name + "=" + (f.GetValue(x) is byte[] by ? Convert.ToHexString(by) : f.GetValue(x) ?? "<none>"))),
                x is RegistryAction r ? "target=" + r.TargetText + "\tdef=" + (r.DefaultText ?? "<none>") : "", x.Describe())).ToList()));
        if (Environment.GetEnvironmentVariable("TS_LIST") is { } listTo) System.IO.File.WriteAllLines(listTo, all.Select(t => $"{t.Id}\t{Recommended.Judge(t, Pc()).Fit}\t{PageDefs.KeyOf(t)}\t{InHome(t, Pc())}\t{t.Title}\t{Recommended.Judge(t, Pc()).Note}"));
        Notes.Add($"Apply recommended on an X3D desktop: {all.Count(t => InHome(t, Pc()))} settings");
    }

    static IEnumerable<SystemInfo> Pcs() => new[]
    {
        Pc(), Pc("AMD Ryzen 9 9950X3D"), Pc("AMD Ryzen 9 7945HX3D", laptop: true), Pc("AMD Ryzen 7 7700X", "AMD Radeon RX 7800 XT"),
        Pc("Intel(R) Core(TM) Ultra 9 285K", "Intel(R) Arc(TM) B580"), Pc("Intel(R) Core(TM) i7-12700H", "NVIDIA GeForce RTX 4060 Laptop GPU", laptop: true),
        Pc("Intel(R) Core(TM) i3-8100", "Intel(R) UHD Graphics 630", ramGb: 8, ssd: false), Pc("AMD Ryzen 5 3500U", "AMD Radeon(TM) Graphics", laptop: true, ramGb: 8),
        Pc(build: 19045), Pc(build: 19045, edition: "Core"), Pc(build: 22631, edition: "Core"), Pc(build: 26200, edition: "Core"),
    };

    static void Hardware(List<Tweak> all)
    {
        Check(Pc("AMD Ryzen 9 9950X3D").HasDualCcdX3D && Pc("AMD Ryzen 9 7945HX3D").HasDualCcdX3D && !Pc().HasDualCcdX3D && Pc().HasX3D, "X3D processors aren't recognised correctly");
        foreach (var one in new[] { "7 5700X3D", "7 5800X3D", "5 7600X3D", "7 7800X3D", "7 9800X3D" })
            Check(Pc("AMD Ryzen " + one).HasOneCcdX3D && !Pc("AMD Ryzen " + one).X3DPicksCores, $"{one} is taken for a chip that picks cores");
        foreach (var two in new[] { "9 7900X3D", "9 7950X3D", "9 9900X3D", "9 9950X3D", "9 9950X3D2", "9 7945HX3D", "9 9955HX3D", "7 1080X3D" })
            Check(Pc("AMD Ryzen " + two).X3DPicksCores, $"{two} isn't kept on Balanced");
        Check(!Pc("AMD Ryzen 7 7700X").X3DPicksCores && !Pc("AMD Ryzen 7 7700X").HasOneCcdX3D, "an ordinary Ryzen follows the X3D rules");
        // one kind of cores: no warning, and still no button switches these on. Two kinds: a warning
        foreach (var t in all.Where(t => t.Id == "gaming.ultimate-power" || t.Id.StartsWith("opt.power.cpu-") && t.Id != "opt.power.cpu-cores-awake"))
        {
            Check(Recommended.Judge(t, Pc()).Fit == Fit.Optional, $"{t.Id} is {Recommended.Judge(t, Pc()).Fit} on a 9800X3D");
            var two = Recommended.Judge(t, Pc("AMD Ryzen 9 9950X3D"));
            Check(two.Fit == Fit.Caution && CautionWord.For(two.Note) == "Not for X3D" && CautionWord.AboutThisPc(two.Note), $"{t.Id} doesn't warn on a 9950X3D");
        }
        Check(!CautionWord.AboutThisPc("Turns a security feature off.") && !CautionWord.AboutThisPc(null), "a trade-off anyone may choose counts as not for this PC");
        Check(!Pc("AMD Ryzen 7 7700X").HasX3D && !Pc("AMD Ryzen 9 9950X").HasDualCcdX3D, "an ordinary Ryzen is taken for an X3D");
        var throttling = all.First(t => t.Id == "perf.no-intel-power-throttling");
        Fit Throttling(SystemInfo pc) => Recommended.Judge(throttling, pc).Fit;
        Check(Throttling(Pc("Intel(R) Core(TM) i7")) == Fit.Recommended && Throttling(Pc()) == Fit.Optional && Throttling(Pc(build: 19045)) == Fit.Unavailable && Throttling(Pc("Intel(R) Core(TM) i7", laptop: true)) == Fit.Caution, "power throttling isn't judged by the processor and Windows");
        Check(Pc("Intel(R) Core(TM) i7").IsIntelCpu && Pc().IsAmdCpu, "the processor maker isn't recognised");
        Check(Pc(ramGb: 8).IsLowRam && !Pc(ramGb: 16).IsLowRam && !Pc(ramGb: 32).IsLowRam, "low memory isn't recognised");
        Check(Pc().HasNvidiaGpu && Pc(gpu: "AMD Radeon RX 9070 XT").HasAmdDiscreteGpu && Pc(gpu: "Intel(R) Arc(TM) B580").HasIntelArcGpu, "graphics cards aren't recognised");

        Check(Pc(edition: "Core").IsHome && !Pc().IsHome && !Pc(build: 19045).IsWindows11 && Pc(build: 22631).IsWindows11, "the Windows version or edition isn't recognised");
        // what an explanation promises about "recommended" is what the buttons do
        foreach (var t in all)
        {
            var ever = Pcs().Any(pc => Recommended.Judge(t, pc).Fit == Fit.Recommended);
            var text = t.Detail ?? "";
            if (text.Contains("Part of the recommended set") || text.Contains("Recommended for most PCs")) Check(ever, $"{t.Id} says it is recommended, but no PC gets it from a button");
            if (text.Contains("never applies this automatically")) Check(!ever, $"{t.Id} says it is never applied automatically, but a button does");
        }
        // a setting that doesn't suit a PC always says why
        foreach (var pc in Pcs())
            foreach (var t in all)
                if (Recommended.Judge(t, pc) is { Fit: Fit.Caution or Fit.Unavailable } verdict)
                    Check(!string.IsNullOrWhiteSpace(verdict.Note), $"{t.Id}: held back on {pc.Cpu}, build {pc.Build}, {pc.EditionId}, without saying why");

        foreach (var pc in Pcs())
        {
            foreach (var t in all) Safely($"{t.Id} on {pc.Cpu}", () => Recommended.Judge(t, pc));
            if (pc.IsLaptop)
                foreach (var t in all.Where(t => t.Actions.Any(a => a is PowerCfgAction)))
                    Check(Recommended.Judge(t, pc).Fit is Fit.Caution or Fit.Unavailable, $"{t.Id}: a desktop power setting is offered on a laptop");
            if (pc.IsLowRam || pc.IsLaptop)
                Check(all.Where(t => t.Id is "perf.sysmain" or "opt.no-prefetch").All(t => Recommended.Judge(t, pc).Fit is Fit.Caution or Fit.Unavailable), "a memory-management change is offered on a PC that needs it");
            if (pc.HasX3D)
                Check(all.Where(t => t.Id.StartsWith("opt.power.cpu-lowest-speed") || t.Id == "gaming.ultimate-power").All(t => Recommended.Judge(t, pc).Fit != Fit.Recommended), $"a processor power setting is recommended on {pc.Cpu}");
        }
        foreach (var t in all.Where(t => t.Actions.OfType<RegistryAction>().Any(a => Regex.IsMatch(a.Describe(), "DeviceGuard|HypervisorEnforced"))))
            Check(Pcs().All(pc => Recommended.Judge(t, pc).Fit is Fit.Caution or Fit.Unavailable || t.Id.Contains("enable")), $"{t.Id}: changes VBS/Memory Integrity, which anti-cheats need, without a warning");
    }
}

/// <summary>Reads a .reg file the way regedit does, into the pretend registry. Anything it doesn't understand is an error.</summary>
static class RegFile
{
    public static void Import(string text)
    {
        var lines = text.Split("\r\n");
        if (lines[0] != "Windows Registry Editor Version 5.00") throw new FormatException("bad header");
        RegistryHive hive = default; string path = "";
        foreach (var line in lines.Skip(1).Where(l => l.Length > 0 && l[0] != ';'))
        {
            var key = Regex.Match(line, @"^\[(-?)(HKEY_[A-Z_]+)\\(.+)\]$");
            if (key.Success)
            {
                hive = key.Groups[2].Value switch { "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine, "HKEY_CURRENT_USER" => RegistryHive.CurrentUser, "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot, "HKEY_USERS" => RegistryHive.Users, _ => throw new FormatException(line) };
                path = key.Groups[3].Value;
                using var b = RegUtil.Base(hive);
                if (key.Groups[1].Value == "-") b.DeleteSubKeyTree(path, false);
                else b.CreateSubKey(path).Dispose();
                continue;
            }
            var v = Regex.Match(line, "^(@|\"((?:[^\"\\\\]|\\\\.)*)\")=(.+)$", RegexOptions.Singleline);
            if (!v.Success) throw new FormatException(line);
            var name = v.Groups[1].Value == "@" ? "" : Unquote(v.Groups[2].Value);
            var data = v.Groups[3].Value;
            using var root = RegUtil.Base(hive);
            using var k = root.OpenSubKey(path, true)!;
            byte[] Bytes() => data[(data.IndexOf(':') + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Convert.ToByte(x, 16)).ToArray();
            string Text() => Encoding.Unicode.GetString(Bytes()).TrimEnd('\0');
            if (data == "-") k.DeleteValue(name, false);
            else if (data[0] == '"') k.SetValue(name, Unquote(data[1..^1]), RegistryValueKind.String);
            else if (data.StartsWith("dword:")) k.SetValue(name, Convert.ToInt32(data[6..], 16), RegistryValueKind.DWord);
            else if (data.StartsWith("hex:")) k.SetValue(name, Bytes(), RegistryValueKind.Binary);
            else if (data.StartsWith("hex(b):")) k.SetValue(name, BitConverter.ToInt64(Bytes()), RegistryValueKind.QWord);
            else if (data.StartsWith("hex(2):")) k.SetValue(name, Text(), RegistryValueKind.ExpandString);
            else if (data.StartsWith("hex(1):")) k.SetValue(name, Text(), RegistryValueKind.String);
            else if (data.StartsWith("hex(7):")) k.SetValue(name, Text().Split('\0'), RegistryValueKind.MultiString);
            else throw new FormatException(line);
        }
    }

    static string Unquote(string s) => Regex.Replace(s, @"\\(.)", "$1");
}
