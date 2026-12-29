using System.IO;
using TrapShack.Core;
using TrapShack.Core.Drivers;

namespace TrapShack.DryRun;

/// <summary>What the app now asks Windows directly has to be word for word what PowerShell says. Only reads this PC.</summary>
static class SameAnswers
{
    public static int Run()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-same-").FullName;
        var wrong = 0;
        void Same(string what, IEnumerable<string> now, IEnumerable<string> before)
        {
            var (a, b) = (now.ToList(), before.ToList());
            var (extra, gone) = (a.Except(b).ToList(), b.Except(a).ToList());
            Console.WriteLine($"{(extra.Count + gone.Count == 0 ? "same" : "DIFFERENT")}: {what}, {a.Count} and {b.Count} answers");
            foreach (var x in extra.Take(8)) Console.WriteLine("   now    " + x);
            foreach (var x in gone.Take(8)) Console.WriteLine("   before " + x);
            wrong += extra.Count + gone.Count;
        }
        var sys = SystemInfo.Detect();
        var info = new[] { false, true }.AsParallel().AsOrdered().Select(slowly => HardwareInfo.Collect(sys, slowly).SelectMany(s => s.Rows.Select(r => $"{s.Title}: {r.Label} = {r.Value.Replace("\n", " / ")}").Prepend($"{s.Title}: {s.Sub}")).ToList()).ToList();
        Same("System info", info[0], info[1]);
        var pcs = new[] { false, true }.AsParallel().AsOrdered().Select(PcDetect.Read).ToList();
        string Pc(PcProfile p) => string.Join(" | ", p.Maker, p.Model, p.BoardMaker, p.BoardModel, p.BiosVersion, p.BiosDate, p.Cpu, p.CpuVendor, string.Join("+", p.Gpus), p.HasBattery, p.IsLaptop, p.Windows, p.WindowsBuild);
        Same("the PC", new[] { Pc(pcs[0]) }, new[] { Pc(pcs[1]) });
        IEnumerable<string> Dev(PcProfile p) => p.Devices.Select(d => string.Join(" | ", d.InstanceId, d.Name, d.Class, d.Manufacturer, string.Join("+", d.HardwareIds), string.Join("+", d.CompatibleIds), d.DriverVersion, d.DriverDate?.ToString("yyyy-MM-dd"), d.DriverProvider, d.InfName, d.ProblemCode));
        Same("devices and drivers", Dev(pcs[0]), Dev(pcs[1]));
        Same("Start menu apps", (AppFinder.StartApps() ?? new()).Select(a => a.Name + " | " + a.AppId), AppFinder.StartAppsByPowerShell().Select(a => a.Name + " | " + a.AppId));
        var (one, two) = (SystemInfo.Detect(), SystemInfo.Detect());
        var direct = one.ProbeDirect(); two.ProbeByPowerShell();
        Console.WriteLine($"hardware details answered directly: {direct} (without administrator rights Windows doesn't say anything about its features)");
        if (direct) Same("hardware details", new[] { $"{one.SystemDriveIsSsd} {one.RecallFeatureState} {string.Join("+", one.Gpus)}" }, new[] { $"{two.SystemDriveIsSsd} {two.RecallFeatureState} {string.Join("+", two.Gpus)}" });
        var clock = System.Diagnostics.Stopwatch.StartNew(); long read = 0;
        var scan = DriverScanner.ScanAsync(_ => { }, CancellationToken.None, liftPolicy: false, read: _ => read = clock.ElapsedMilliseconds).GetAwaiter().GetResult();
        Console.WriteLine($"whole driver scan: hardware shown after {read} ms, done after {clock.ElapsedMilliseconds} ms, {scan.Pc.Devices.Count} devices, Windows Update answered: {scan.WindowsUpdateOk}, policy on: {scan.PolicyBlocked}");
        clock.Restart(); var alone = PcDiagnosis.Parts.Select(p => p.Run(default)).ToList(); var after = clock.ElapsedMilliseconds;
        clock.Restart(); var together = PcDiagnosis.Parts.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(p => p.Run(default)).ToList();
        Console.WriteLine($"PC Health: {after} ms one by one, {clock.ElapsedMilliseconds} ms side by side");
        Same("PC Health", together.SelectMany(f => f.Select(y => y.Level + " " + y.Title)), alone.SelectMany(f => f.Select(y => y.Level + " " + y.Title)));
        Console.WriteLine(wrong == 0 ? "ALL THE SAME" : $"{wrong} DIFFERENCES");
        return wrong;
    }
}
