using System.Diagnostics;
using System.IO;
using TrapShack.Core;
using TrapShack.Core.Drivers;
using TrapShack.Tweaks;

namespace TrapShack.DryRun;

/// <summary>How long every look at this PC takes, one at a time. It only reads.</summary>
static class FeatureTimes
{
    public static async Task<int> Run()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-times-").FullName;
        async Task T(string name, Func<Task<string>> work)
        {
            var c = Stopwatch.StartNew(); string said;
            try { said = await work(); } catch (Exception ex) { said = "stopped: " + ex.Message; }
            Console.WriteLine($"{c.ElapsedMilliseconds,7} ms  {name}: {said}");
        }
        Task S(string name, Func<string> work) => T(name, () => Task.Run(work));
        var sys = SystemInfo.Detect();
        for (var round = 1; round <= 2; round++)
        {
            Console.WriteLine($"round {round}");
            await S("hardware for the settings", () => { SystemInfo.Detect(); return ""; });
            await S("slow hardware part", () => { sys.ProbeSlow(); return ""; });
            await S("scheduled tasks", () => { Caches.RefreshTasks(); return ""; });
            await S("Windows apps", () => { Caches.RefreshAppx(); return ""; });
            List<Tweak> tweaks = new();
            await S("slow checks", () => { Catalog.WarmSlowChecks(); return ""; });
            await S("settings list", () => { tweaks = Catalog.Build(); return tweaks.Count + ""; });
            var engine = new TweakEngine { All = tweaks };
            await S("what is applied, one by one", () =>
            {
                var slow = tweaks.Select(t => { var c = Stopwatch.StartNew(); engine.IsApplied(t); return (t.Id, c.Elapsed.TotalMilliseconds); }).OrderByDescending(x => x.TotalMilliseconds).Take(6).ToList();
                return string.Join(", ", slow.Select(x => $"{x.Id} {x.TotalMilliseconds:0}"));
            });
            await S("backup text for every setting", () => RegBackup.Build(tweaks).Length + " letters");
            await S("PC Health, every part", () =>
            {
                var took = PcDiagnosis.Parts.Select(p => { var c = Stopwatch.StartNew(); p.Run(default); return (p.Name, c.ElapsedMilliseconds); }).OrderByDescending(x => x.ElapsedMilliseconds).Take(6);
                return string.Join(", ", took.Select(x => $"{x.Name} {x.ElapsedMilliseconds}"));
            });
            await S("saving the undo file 100 times", () => { var s = new StateStore(); for (var i = 0; i < 1500; i++) s.SetMany(new[] { "demo.setting-" + i + "/0" }, "DWord|1"); var c = Stopwatch.StartNew(); for (var i = 0; i < 100; i++) s.Set("x", i + ""); return $"{c.ElapsedMilliseconds / 100.0} ms each"; });
            await S("System info page", () => { return HardwareInfo.Collect(sys).Count + ""; });
            await S("programs", () => Programs.List().Count + "");
            await S("store: what is installed", () => WingetService.DetectInstalled().Count + "");
            await S("startup apps", () => StartupApps.Read().Count + "");
            await S("restore points", () => RestorePoints.List().Count + "");
            await S("past health", () => HealthHistory.Read(out _).Count + "");
            await S("batteries", () => BatteryHealth.Read().Count + "");
            await S("drive heat", () => DriveTemps.Read().Count + "");
            await S("FPS check", () => FullSpeed.Checks().Count + "");
            await S("settings repair look", () => TweakDoctor.Scan().Count + "");
            await S("backed up drivers", () => SavedDrivers.List().Count + "");
            PcProfile pc = null!;
            await S("drivers: hardware", () => { pc = PcDetect.Read(); return pc.Devices.Count + ""; });
            await S("drivers: maker apps", () => { AppFinder.Prime(); return ""; });
            await T("drivers: AMD's site", async () => (await AmdChipset.LatestAsync(pc, default))?.Version ?? "none");
            await S("drivers: Windows Update", () => { var (h, e) = WindowsUpdateDrivers.Search(); return h.Count + " " + e; });
            await T("app updates", async () => (await AppUpdates.ListAsync())?.Count + "");
            await S("drive space C:", () => { var u = DriveUse.Look(@"C:\", new DriveUse.Meter(), default); return u.Top.Files + " files"; });
        }
        return 0;
    }
}
