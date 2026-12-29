using System.IO;
using TrapShack.Core;
using static TrapShack.Core.NetDiagnosis;

namespace TrapShack.DryRun;

/// <summary>The repair tools' verdicts and both diagnoses, on made-up results. Nothing is repaired and nothing real is read.</summary>
static class DiagnosisChecks
{
    static void Which(Action<bool, string> check)
    {
        // cable and Wi-Fi both connected: the one Windows uses is tested, a real one before a VPN
        Adapter Net(string name, string v4, bool vpn = false, bool router = true) => new(name, false, vpn, 0, new() { v4 }, router ? new() { "192.168.1.1" } : new(), new(), false);
        var nets = new[] { Net("VPN", "10.8.0.2", vpn: true), Net("Other", "10.0.0.5", router: false), Net("Wi-Fi", "192.168.1.20"), Net("Ethernet", "192.168.1.10") };
        string First(string way) => string.Join(",", InOrder(nets, way).Select(a => a.Name));
        check(First("192.168.1.10") == "Ethernet,Wi-Fi,Other,VPN" && First("192.168.1.20") == "Wi-Fi,Ethernet,Other,VPN", "the network check starts with a connection Windows doesn't use: " + First("192.168.1.10"));
        check(First("10.8.0.2") == "Wi-Fi,Ethernet,Other,VPN" && First("") == "Wi-Fi,Ethernet,Other,VPN" && First("10.0.0.5") == "Wi-Fi,Ethernet,Other,VPN", "a VPN, or a network without a router, is tested first");

        // the card games run on is "GPU 1", not the graphics inside the processor
        foreach (var own in new[] { "NVIDIA GeForce RTX 5070 Ti", "NVIDIA GeForce GTX 1060 6GB", "NVIDIA T1000", "AMD Radeon RX 7800 XT", "AMD Radeon(TM) RX 580", "Radeon RX Vega 64", "AMD Radeon VII", "AMD Radeon Pro W7800", "AMD Radeon R9 390", "Intel(R) Arc(TM) A770 Graphics", "Intel(R) Arc(TM) B580 Graphics", "Intel(R) Arc(TM) Pro A40 Graphics" })
            check(SystemInfo.IsCard(own), own + " counts as built into the processor");
        foreach (var inside in new[] { "AMD Radeon(TM) Graphics", "AMD Radeon 780M Graphics", "AMD Radeon(TM) 890M", "AMD Radeon(TM) RX Vega 11 Graphics", "AMD Radeon(TM) Vega 8 Graphics", "Intel(R) UHD Graphics 770", "Intel(R) Iris(R) Xe Graphics", "Intel(R) Arc(TM) Graphics", "Intel(R) Arc(TM) 140V GPU", "Qualcomm(R) Adreno(TM) X1-85 GPU" })
            check(!SystemInfo.IsCard(inside), inside + " counts as a graphics card");
        check(new SystemInfo { Gpus = new() { "AMD Radeon(TM) Graphics", "NVIDIA GeForce RTX 5070 Ti" } }.MainGpu.StartsWith("NVIDIA") && new SystemInfo { Gpus = new() { "Intel(R) UHD Graphics 770" } }.MainGpu.StartsWith("Intel") && new SystemInfo().MainGpu == "", "the main graphics card");

        // an unexpected error is said in plain words, never .NET's own; what TrapShack wrote itself is kept
        string Said(Action act) { try { act(); return ""; } catch (Exception ex) { return PlainError.Say(ex); } }
        check(Said(() => new List<int>().First()) == "Something unexpected went wrong." && Said(() => File.ReadAllText(@"Z:\none\none.txt")) == "A file or folder it needs is missing.", "a .NET error is shown as it is");
        check(Said(() => throw new AggregateException(new UnauthorizedAccessException("Access to the path is denied."))) == "Windows or your antivirus didn't allow it.", "a refused file isn't said plainly");
        check(Said(() => throw new IOException("x", unchecked((int)0x80070070))) == "The drive is full." && Said(() => throw new TweakException("The screen said no")) == "The screen said no.", "a full drive or the app's own words come out wrong");
        check(Said(() => ProfileFile.Load(Path.GetTempPath() + Guid.NewGuid())) == "A file or folder it needs is missing.", "a profile that is gone isn't said plainly");

        // the log can't grow without end, and keeps whole lines
        var log = Path.Combine(Path.GetTempPath(), "trapshack-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            var lines = Enumerable.Range(0, 1000).Select(i => $"line {i} é").ToArray(); File.WriteAllLines(log, lines); var size = new FileInfo(log).Length;
            Log.KeepSmall(log, size); check(File.ReadAllLines(log).Length == 1000, "a log within its size is cut");
            Log.KeepSmall(log, size - 1); var kept = File.ReadAllLines(log);
            check(kept.Length is > 450 and < 550 && kept[^1] == lines[^1] && kept[0] == lines[1000 - kept.Length] && !File.Exists(log + ".new"), $"a log that grew too big: {kept.Length} lines kept, first {kept[0]}");
            Log.KeepSmall(log + "-none");
        }
        finally { File.Delete(log); }
    }

    public static void Run(Action<bool, string> check)
    {
        Which(check);
        void Is(Outcome? o, bool? problem, string what) => check(o?.Problem == problem, $"repair verdict: {what}: got {o?.Text ?? "nothing"}");
        StepResult R(int code, string text = "") => new(code, text, DateTime.Now);

        // DISM ends with 0 even when it finds damage
        check(RepairVerdict.ImageScan(R(0, "No component store corruption detected.\nThe operation completed successfully.")) is { Problem: false, SkipNext: true }, "a healthy image isn't recognised");
        check(RepairVerdict.ImageScan(R(0, "The component store is repairable.")) is { SkipNext: false, Kind: TermKind.Warning }, "a damaged image would skip its repair");
        check(RepairVerdict.ImageScan(R(0, "Quelque chose d'autre")) == null, "an unreadable scan result is called something it isn't");
        Is(RepairVerdict.ImageRepair(R(0, "The restore operation completed successfully."), false), false, "image repaired");
        Is(RepairVerdict.ImageRepair(R(unchecked((int)0x800F081F), "Error: 0x800f081f"), false), true, "no clean files");
        check(RepairVerdict.ImageRepair(R(unchecked((int)0x800F081F)), true)!.Text.Contains("turned off"), "a repair that failed because updates are off doesn't say so");
        Is(RepairVerdict.ImageRepair(R(5), false), null, "another error keeps its code");

        // SFC, in the words of Windows' own repair component
        var t = new DateTime(2026, 12, 21, 10, 0, 0);
        string L(int min, string s) => t.AddMinutes(min).ToString("yyyy-MM-dd HH:mm:ss") + ", Info                  CSI    00000123 [SR] " + s;
        const string Bad = "Cannot repair member file [l:7]\"bad.dll\" of Some-Component, version 10.0.1, hash mismatch";
        Is(RepairVerdict.SystemFiles(0, RepairVerdict.ReadSfc(new[] { L(1, "Verifying 100 components"), L(2, "Verify complete") }, t)), false, "all files fine");
        Is(RepairVerdict.SystemFiles(0, RepairVerdict.ReadSfc(new[] { L(1, Bad), L(2, "Verify complete") }, t)), true, "a file SFC couldn't repair, with code 0");
        Is(RepairVerdict.SystemFiles(0, RepairVerdict.ReadSfc(new[] { L(1, Bad), L(2, "Repaired file \"\\SystemRoot\\WinSxS\\x\"\\[l:7]\"bad.dll\" by copying from backup"), L(3, "Verify complete") }, t)), false, "a file repaired from its backup");
        Is(RepairVerdict.SystemFiles(0, RepairVerdict.ReadSfc(new[] { L(-60, Bad), L(2, "Verify complete") }, t)), false, "damage from an older run");
        Is(RepairVerdict.SystemFiles(0, RepairVerdict.ReadSfc(new[] { L(1, "Unable to complete Verify and Repair transaction because some of the files that need to be repaired are in use. A reboot is required to complete this operation."), L(2, "Verify complete") }, t)), true, "files in use");
        Is(RepairVerdict.SystemFiles(0, RepairVerdict.ReadSfc(Array.Empty<string>(), t)), null, "no log must not read as fine");
        foreach (var (code, problem) in new (int, bool?)[] { (0, false), (1, false), (2, false), (3, true), (11, true), (-1, null) }) Is(RepairVerdict.DriveScan(R(code)), problem, "chkdsk code " + code);
        foreach (var id in new[] { "repair-system", "sfc", "chkdsk", "wu-reset", "net-quick", "audio-restart", "dns-google", "component-cleanup", "store-reset", "restart-explorer", "net-test", "xbox-fix", "gaming-services", "battery-report" })
            check(UtilityCatalog.Tools.First(u => u.Id == id).Steps.Any(s => s.Judge != null), $"{id} doesn't check what it achieved");
        Is(RepairVerdict.OldUpdates(R(unchecked((int)0x800F0806))), true, "old updates while a restart is waiting");
        Is(RepairVerdict.OldUpdates(R(3010)), false, "old updates, restart to finish");
        Is(RepairVerdict.OldUpdates(R(0)), null, "old updates removed");
        // ping in German, and a router that says "unreachable" with code 0
        check(RepairVerdict.Replies("Antwort von 1.1.1.1: Bytes=32 Zeit=9ms TTL=57\nAntwort von 1.1.1.1: Bytes=32 Zeit=9ms TTL=57") == 2 && RepairVerdict.Replies("Reply from 192.168.1.2: Destination host unreachable.") == 0, "ping answers are counted wrongly");
        Is(RepairVerdict.InternetReached(4, () => false), false, "all pings answered");
        Is(RepairVerdict.InternetReached(3, () => true), true, "one ping lost");
        Is(RepairVerdict.InternetReached(0, () => true), false, "only pings are blocked");
        Is(RepairVerdict.InternetReached(0, () => false), true, "no internet");
        Is(RepairVerdict.NameFound(true, () => false), false, "name found");
        check(RepairVerdict.NameFound(false, () => true) is { Problem: true } dns && dns.Text.Contains("DNS problem") && !RepairVerdict.NameFound(false, () => false).Text.Contains("DNS problem"), "a lost connection is blamed on DNS");
        Is(RepairVerdict.StoreReset(false), true, "resetting a Store that isn't there");
        Is(RepairVerdict.StoreReset(true), null, "resetting the Store");
        Is(RepairVerdict.StoreReset((bool?)null), null, "Windows doesn't say whether the Store is there");
        Is(RepairVerdict.GamingGone(true), false, "Gaming Services stayed: the next step repairs it");
        check(RepairVerdict.GamingGone(true)!.Kind == TermKind.Warning, "Gaming Services that stayed is called removed");
        Is(RepairVerdict.GamingBack(false), true, "Gaming Services isn't back");
        Is(RepairVerdict.GamingBack(true), false, "Gaming Services is back");
        Is(RepairVerdict.GamingRunning("Stopped"), true, "Gaming Services doesn't start");
        Is(RepairVerdict.GamingRunning("Running"), false, "Gaming Services runs");
        Is(RepairVerdict.GamingRunning((string?)null), false, "a PC without Gaming Services is fine");
        check(UtilityCatalog.Tools.Where(u => u.OpenAfter != null).All(u => u.OpenOnlyIfNeeded == (u.Id == "gaming-services")), "a page opens at the wrong time");
        check(UtilityCatalog.Tools.Count(u => u.Builtin) == 5 && UtilityCatalog.Tools.Select(u => u.Id).Distinct().Count() == UtilityCatalog.Tools.Length, "the built-in tools don't add up");

        // ---- the PC
        PcDiagnosis.Logged E(int id, params object?[] v) => new(id, t, v.ToList());
        FoundLevel Worst(List<Found> f) => f.Any(x => x.Level == FoundLevel.Problem) ? FoundLevel.Problem : f.Any(x => x.Level == FoundLevel.Note) ? FoundLevel.Note : FoundLevel.Good;
        void Pc(List<Found> f, FoundLevel want, string what) => check(f.Count > 0 && Worst(f) == want, $"PC diagnosis: {what}: got {string.Join(" / ", f.Select(x => x.Level + " " + x.Title))}");
        const long GB = 1L << 30;
        Pc(PcDiagnosis.Space(new() { ("C:", 200 * GB, 900 * GB), ("D:", 300 * GB, 900 * GB) }, "C:"), FoundLevel.Good, "enough space");
        Pc(PcDiagnosis.Space(new() { ("C:", 4 * GB, 900 * GB) }, "C:"), FoundLevel.Problem, "full system drive");
        // low on space: PC Cleaner while there is something to clean, Uninstall once there isn't
        foreach (var free in new[] { 4 * GB, 15 * GB })
            foreach (var (toClean, page) in new[] { (-1L, "cleaner"), (5 * GB, "cleaner"), (0L, "apps:uninstall"), (200L << 20, "apps:uninstall") })
            {
                var low = PcDiagnosis.Space(new() { ("C:", free, 900 * GB) }, "C:", toClean).Single();
                check(low.Do?.Target == page && low.Fix!.Contains("Run the PC Cleaner") == (page == "cleaner"), $"{free / GB} GB free, {toClean} to clean: it leads to {low.Do?.Target} and says \"{low.Fix}\"");
            }
        // a clean check never closes a blue screen, and is never called a repair
        check(!Health.AfterTool("stop:0x24", "chkdsk").Closes && !Health.AfterTool("stop:0xEF", "repair-system").Closes && Health.AfterTool("disk:ntfs", "chkdsk").Closes && Health.AfterTool("update:x", "wu-reset").Closes, "the wrong problems are closed after a tool ran");
        check(new[] { "chkdsk", "wu-reset", "repair-system" }.All(t => !Health.AfterTool("x", t).Said.Contains("Repaired")), "a check is called a repair");
        // orange is for downsides only
        foreach (var (fit, note, warns) in new[] { (Fit.Caution, "Anything", true), (Fit.Unavailable, "Needs an NVIDIA graphics card. You lose it.", false), (Fit.Recommended, "Also saves battery on a laptop.", false), (Fit.Optional, "A higher refresh rate uses more battery.", true),
                                                   (Fit.Recommended, "Uses an undocumented Windows feature override that a Windows update may change.", true), (Fit.Recommended, "Microsoft's own Windows 11 feature, free and safe.", false), (Fit.Optional, "Fast Startup helps on a hard disk. You will lose it.", true) })
            check(CautionWord.IsDownside(fit, note) == warns, $"the note \"{note}\" is {(warns ? "not " : "")}shown as a warning");
        // "Fix" is only on a button that repairs something here
        foreach (var level in new[] { FoundLevel.Problem, FoundLevel.Note })
        {
            string Says(FixAction a) { var row = new TrapShack.Ui.HealthRowVM { Found = new Found(level, "x") { Do = a } }; check(row.HasFix != row.HasStep && (!row.HasFix || row.Button == "Fix"), $"{a.Target} has the wrong kind of button"); return row.Button; }
            check(Says(FixAction.Tool("repair-system")) == "Fix" && Says(FixAction.Page("drivers", "Open Drivers")) == "Open Drivers" && Says(FixAction.Tool("open-memtest")) == "Open" && Says(FixAction.Tool("chkdsk")) == "Check drive" && Says(FixAction.Open("x", "Open it")) == "Open it",
                "a button says Fix but only opens something, or the other way round");
        }
        // ---- full speed: only what is really held back counts
        FullSpeed.Stick S(string part, int type, int speed, int now) => new(part, type, speed, now);
        List<FullSpeed.Stick> Two(FullSpeed.Stick s) => new() { s, s };
        void Speed(List<Found>? f, bool? held, string what) => check(held == null ? f == null : f != null && f.Count > 0 == held, $"full speed: {what}: got {(f == null ? "not judged" : string.Join(" / ", f.Select(x => x.Title)))}");
        foreach (var (part, sold) in new[] { ("CMT32GX5M2X6600C32", 6600), ("CMK16GX4M2B3200C16", 3200), ("CMK32GX5M2B6000Z30", 6000), ("F5-6000J3038F16G", 6000), ("F4-3600C16-8GVKC", 3600), ("KF560C36-16", 6000),
            ("KF426C16BB/8", 2666), ("BL8G32C16U4B.M8FE", 3200), ("TEAMGROUP-UD5-6000", 6000), ("CT16G4DFRA32A", 0), ("M378A1K43CB2-CTD", 0), ("HMCG78AGBUA081N", 0), ("", 0) })
            check(FullSpeed.SoldSpeed(part) == sold, $"part number {part} reads as {FullSpeed.SoldSpeed(part)}, not {sold}");
        Speed(FullSpeed.Memory(Two(S("F5-6000J3038F16G", 34, 4800, 4800)), true), true, "DDR5 without its profile");
        Speed(FullSpeed.Memory(Two(S("CMK16GX4M2B3200C16", 26, 2133, 2133)), false), true, "DDR4 without its profile");
        Speed(FullSpeed.Memory(Two(S("NONAME", 34, 6400, 4800)), false), true, "a rated speed only a profile can have");
        Speed(FullSpeed.Memory(Two(S("CMT32GX5M2X6600C32", 34, 6000, 6000)), true), false, "6600 memory at 6000 on AMD is right");
        Speed(FullSpeed.Memory(Two(S("CMK16GX4M2B3200C16", 26, 3200, 1600)), true), false, "a board that reports half the speed");
        Speed(FullSpeed.Memory(Two(S("CT16G4DFRA32A", 26, 3200, 2666)), false), null, "ordinary memory held back by the processor");
        Speed(FullSpeed.Memory(Enumerable.Repeat(S("F5-6000J3038F16G", 34, 4800, 3600), 4).ToList(), true), null, "four DDR5 sticks");
        Speed(FullSpeed.Memory(Two(S("F5-6000J3038F16G", 34, 0, 0)), true), null, "a board that reports no speed");
        Speed(FullSpeed.Memory(new() { S("F4-3600C16-8GVKC", 26, 3600, 3200), S("CMK16GX4M2B3200C16", 26, 3200, 3200) }, true), false, "mixed kits at the slower one's speed");
        Speed(FullSpeed.Memory(new(), true), null, "no memory listed");
        Speed(FullSpeed.Screens(new() { new("a", 2560, 1440, 60, 165) }, false), true, "a fast screen at 60 Hz");
        Speed(FullSpeed.Screens(new() { new("a", 1920, 1080, 59, 60), new("b", 1920, 1080, 143, 144), new("c", 1920, 1080, 360, 360) }, false), false, "rounded rates");
        Speed(FullSpeed.Screens(new(), false), null, "no screen");
        Speed(FullSpeed.Graphics(new() { new("G", 16, 16, 4) }), false, "a full slot");
        Speed(FullSpeed.Graphics(new() { new("G", 8, 16, 5) }), false, "half of generation 5 is a full generation 4");
        Speed(FullSpeed.Graphics(new() { new("G", 8, 8, 4) }), false, "a card that only has 8 lanes");
        Speed(FullSpeed.Graphics(new() { new("G", 8, 16, 3) }), true, "half of generation 3");
        Speed(FullSpeed.Graphics(new() { new("G", 4, 16, 5) }), true, "a card in a small slot");
        Speed(FullSpeed.Graphics(new() { new("G", 0, 0, 0) }), null, "a card that doesn't say");
        check(FullSpeed.Sum(new(), new() { "memory" })[0] is { Level: FoundLevel.Good } g1 && !g1.Title.Contains("screens"), "the good line names something that wasn't checked");
        check(TrapShack.Tweaks.Catalog.Build().Count(x => x.Title == FullSpeed.RefreshSwitch) == 1, "PC Health leads to a refresh rate setting that isn't there");
        check(PcDiagnosis.ParseStopCode("0x0000009f (0x0000000000000003, 0xffff, 0x1, 0x2)") == 0x9F, "a stop code isn't read properly");
        var none = new List<PcDiagnosis.Logged>();
        Pc(PcDiagnosis.Crashes(none, none, none, none), FoundLevel.Good, "no crashes");
        var twice = PcDiagnosis.Crashes(new() { E(1001, "0x00000124 (0x0)") }, new() { E(41, 0x124u, 0ul, 0ul, 0ul, 0ul, 0u, 0ul) }, none, none);
        check(twice.Count == 1 && twice[0].Title.Contains("once"), "one blue screen written down twice counts twice");
        Pc(PcDiagnosis.Crashes(none, new() { E(41, 0u, 0ul, 0ul, 0ul, 0ul, 0u, 0ul) }, none, none), FoundLevel.Note, "one power cut");
        Pc(PcDiagnosis.Crashes(none, none, new() { E(4101), E(4101), E(4101) }, none), FoundLevel.Problem, "graphics driver resets");
        Pc(PcDiagnosis.Crashes(none, none, none, Enumerable.Repeat(E(1000, "game.exe"), 6).ToList()), FoundLevel.Note, "an app that keeps crashing");
        Pc(PcDiagnosis.Hardware(none, none), FoundLevel.Good, "no hardware errors");
        Pc(PcDiagnosis.Hardware(new() { E(18) }, none), FoundLevel.Problem, "processor error");
        Pc(PcDiagnosis.Hardware(new() { E(17) }, none), FoundLevel.Note, "corrected error");
        Pc(PcDiagnosis.Hardware(none, new() { E(1202) }), FoundLevel.Problem, "faulty memory");
        Pc(PcDiagnosis.Devices(new()), FoundLevel.Good, "devices fine");
        Pc(PcDiagnosis.Devices(new() { ("Sound", 32), ("Old", 45) }), FoundLevel.Note, "a device switched off");
        Pc(PcDiagnosis.Devices(new() { ("Card", 28) }), FoundLevel.Problem, "a device without a driver");
        Pc(PcDiagnosis.Updates(none, false, false), FoundLevel.Good, "updates fine");
        Pc(PcDiagnosis.Updates(new() { E(20, unchecked((int)0x80070643), "KB1") }, false, false), FoundLevel.Problem, "a failed update");
        check(PcDiagnosis.Updates(new() { E(20, unchecked((int)0x80070643), "KB1") }, false, false)[0].Detail!.Contains("0x80070643"), "an update's error code isn't shown properly");
        Pc(PcDiagnosis.Updates(new() { E(20, 1, "KB1"), new(19, t.AddHours(1), new() { "KB1" }) }, false, false), FoundLevel.Good, "an update that worked later");
        Pc(PcDiagnosis.Updates(new() { E(20, 1, "9NBLGGH4R32N-Some.App") }, false, false), FoundLevel.Good, "a Store app that was open");
        Pc(PcDiagnosis.Services(new() { ["Dnscache"] = ("Running", "Auto") }), FoundLevel.Good, "services fine");
        Pc(PcDiagnosis.Services(new() { ["Dnscache"] = ("Stopped", "Auto") }), FoundLevel.Problem, "a stopped service");
        Pc(PcDiagnosis.Image(0, "No component store corruption detected."), FoundLevel.Good, "image fine");
        Pc(PcDiagnosis.Image(0, "The component store is repairable."), FoundLevel.Problem, "image damaged");
        check(new DiagnosisPart("X", _ => PcDiagnosis.Image(740, "")).Run(default)[0].Level == FoundLevel.Unknown, "something that couldn't be checked reads as an answer");

        // ---- the network: each fault must be named, and only that one
        Pings P(int sent, int back, double ms = 10) => new(sent, Enumerable.Repeat(ms, back).ToList());
        Facts Fine() => new()
        {
            Adapters = new() { new("Ethernet", false, false, 1_000_000_000, new() { "192.168.1.5" }, new() { "192.168.1.1" }, new() { "192.168.1.1" }, false) },
            Router = P(40, 40, 1), Internet = P(40, 40), InternetReached = true, NamesWork = true, NamesMs = 20, Servers = new() { ("192.168.1.1", true) }, Page = Web.Ok, SecureWorks = true, ClockOff = TimeSpan.FromSeconds(1),
        };
        void Net(string what, string? title, Action<Facts> change)
        {
            var f = Fine(); change(f);
            var bad = Decide(f).Where(x => x.Level == FoundLevel.Problem).ToList();
            check(title == null ? bad.Count == 0 : bad.Count == 1 && bad[0].Title.Contains(title) && bad[0].Fix != null, $"network diagnosis: {what}: got {(bad.Count == 0 ? "no problem" : string.Join(" / ", bad.Select(b => b.Title)))}");
        }
        Net("all fine", null, _ => { });
        Adapter Card(bool v6, params string[] v4) => new("Ethernet", false, false, 0, v4.ToList(), new(), new(), v6);
        check(Targets(Card(true)).All(a => a.Contains(':')) && Targets(Card(true, "169.254.3.4")).All(a => a.Contains(':')), "an IPv6-only network is tested with IPv4 addresses");
        check(Targets(Card(true, "192.168.1.5")).Contains("1.1.1.1") && Targets(Card(false)).Contains("1.1.1.1"), "a normal network isn't tested with IPv4 addresses");
        check(Targets(Card(true)).Concat(Targets(Card(false))).All(a => System.Net.IPAddress.TryParse(a, out _)), "a test address is misspelled");
        var half = Fine(); half.V4Down = true;
        check(Decide(half).Any(x => x.Level == FoundLevel.Problem && x.Title.Contains("Only part")), "a dead IPv4 connection is hidden by a working IPv6 one");
        check(Decide(Fine()).All(x => x.Level == FoundLevel.Good), "a healthy connection gets remarks");
        Net("no adapter", "isn't connected", f => f.Adapters.Clear());
        Net("no address", "gave it no address", f => f.Adapters[0] = f.Adapters[0] with { V4 = new() { "169.254.7.7" }, Gateways = new() });
        Net("no router", "no router to go through", f => f.Adapters[0] = f.Adapters[0] with { Gateways = new() });
        Net("provider down", "the internet doesn't", f => { f.InternetReached = false; f.Internet = P(5, 0); });
        Net("router dead", "Neither the router", f => { f.InternetReached = false; f.Internet = P(5, 0); f.Router = P(5, 0); });
        Net("a router that ignores pings", null, f => f.Router = P(5, 0));
        Net("a network that blocks pings", null, f => { f.Router = P(5, 0); f.Internet = P(4, 0); });
        Net("DNS down", "Your DNS server", f => { f.NamesWork = false; f.PublicDnsWorks = true; f.Servers = new() { ("192.168.1.1", false) }; });
        Net("DNS blocked", "at all", f => { f.NamesWork = false; });
        Net("one lost answer", null, f => f.Internet = P(40, 39));
        Net("loss at home", "your own router", f => { f.Router = P(20, 15); f.Internet = P(20, 14); f.LossIsReal = true; });
        Net("loss outside", "to the internet got lost", f => { f.Internet = P(20, 15); f.LossIsReal = true; });
        Net("a router and server that limit pings", null, f => { f.Router = P(20, 12); f.Internet = P(20, 11); });
        Net("sign-in page", "sign in", f => f.Page = Web.SignIn);
        Net("wrong clock", "clock is wrong", f => { f.ClockOff = TimeSpan.FromDays(3); f.SecureWorks = false; });
        Net("dead proxy", "proxy that isn't there", f => { f.Proxy = "127.0.0.1:8080"; f.ProxyAnswers = false; f.Page = Web.Failed; f.SecureWorks = false; });
        Net("web blocked", "web pages are blocked", f => { f.Page = Web.Failed; f.SecureWorks = false; });
        Net("only Microsoft's test page blocked", null, f => { f.Page = Web.Failed; f.ClockOff = null; });
        Net("stopped service", "have stopped", f => f.StoppedServices.Add("DNS Client"));
        var hosts = new Facts();
        ReadHosts(hosts, new[] { "# 1.2.3.4 a.com", "127.0.0.1 localhost", "::1 localhost", "0.0.0.0 ads.example.com # x", "0.0.0.0 fe2.update.microsoft.com", "" });
        check(hosts.HostsLines == 2 && hosts.HostsBlocks.Count == 1, "the hosts file isn't read properly");
        var q = Question(0x1234, "a.bc");
        check(q.Length == 12 + 6 + 4 && q[12] == 1 && q[14] == 2 && !IsAnswer(q, 0x1234), "the DNS question is malformed");
        var a = (byte[])q.Clone(); a[2] = 0x81; a[3] = 0x80; a[7] = 1;
        check(IsAnswer(a, 0x1234) && !IsAnswer(a, 0x1235), "a DNS answer isn't recognised");
        a[3] = 0x83; check(!IsAnswer(a, 0x1234), "a DNS error reads as an answer");
    }

    /// <summary>--diagnose: both diagnoses on this PC. They only read.</summary>
    public static void Real()
    {
        void Show(IEnumerable<Found> f) { foreach (var x in f) Console.WriteLine($"  {x.Level,-8} {x.Title}{(x.Detail != null ? " | " + x.Detail : "")}{(x.Fix != null ? " => " + x.Fix : "")}"); }
        var c = System.Diagnostics.Stopwatch.StartNew();
        foreach (var p in PcDiagnosis.Parts) { c.Restart(); var r = p.Run(default); Console.WriteLine($"{p.Name} ({c.ElapsedMilliseconds} ms)"); Show(r); }
        for (var i = 0; i < 2; i++) { var x = MeasureAsync(_ => { }, default).GetAwaiter().GetResult(); Console.WriteLine($"network run {i + 1}: lost {x.Router.Lost}/{x.Router.Sent} router, {x.Internet.Lost}/{x.Internet.Sent} internet, real loss {x.LossIsReal}"); }
        c.Restart();
        var facts = MeasureAsync(s => Console.WriteLine(s), default).GetAwaiter().GetResult();
        Console.WriteLine($"network {c.ElapsedMilliseconds} ms; lost {facts.Router.Lost}/{facts.Router.Sent} router, {facts.Internet.Lost}/{facts.Internet.Sent} internet, jitter {facts.Internet.Jitter:0.0}, names {facts.NamesMs:0} ms, clock off {facts.ClockOff?.TotalSeconds:0.0} s");
        Show(Decide(facts));
    }
}
