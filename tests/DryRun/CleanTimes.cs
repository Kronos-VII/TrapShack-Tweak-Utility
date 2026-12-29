using System.Diagnostics;
using System.IO;
using TrapShack.Core;

namespace TrapShack.DryRun;

/// <summary>
/// Times the PC Cleaner. The scan only reads this PC; the clean works on files made for it in a new folder of its own.
/// </summary>
static class CleanTimes
{
    public static int Run()
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-cleantimes-").FullName;
        var clock = Stopwatch.StartNew();
        double Lap() { var ms = clock.Elapsed.TotalMilliseconds; clock.Restart(); return ms; }
        var rules = CleanRules.Bundled();
        Console.WriteLine($"rules read: {rules.Count} in {Lap():0} ms");
        var det = new CleanPresence();
        var here = new System.Collections.Concurrent.ConcurrentBag<CleanRule>();
        Parallel.ForEach(rules, r => { if (det.IsHere(r)) here.Add(r); });
        Console.WriteLine($"rules for this PC: {here.Count} in {Lap():0} ms");
        for (var round = 1; round <= 2; round++)
        {
            var times = new System.Collections.Concurrent.ConcurrentBag<(CleanRule Rule, double Ms, CleanScan Scan)>();
            Lap();
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(here.ToList(), System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering),
                new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 6) }, r =>
                { var c = Stopwatch.StartNew(); var s = CleanerEngine.Scan(r, default); times.Add((r, c.Elapsed.TotalMilliseconds, s)); });
            Console.WriteLine($"scan {round}: {Lap():0} ms, {times.Sum(t => t.Scan.Files.Count)} files, {CleanScan.Format(times.Sum(t => t.Scan.Bytes))}");
            foreach (var (r, ms, s) in times.OrderByDescending(t => t.Ms).Take(12)) Console.WriteLine($"  {ms,7:0} ms  {s.Files.Count,7} files  {r.Name}");
            if (round == 2)
            {
                var files = times.SelectMany(t => t.Scan.Files).ToList();
                Lap(); foreach (var f in files) CleanSafety.IsKept(f);
                var each = Lap(); Console.WriteLine($"the safety check on those files, one at a time: {each:0} ms ({each * 1000 / Math.Max(1, files.Count):0.0} µs each)");
            }
        }
        // a pretend program with many small files, cleaned for real
        foreach (var (count, size) in new[] { (12000, 4096), (300, 1 << 20) })
        {
            var root = Directory.CreateTempSubdirectory("trapshack-clean-").FullName;
            var data = new byte[size];
            Parallel.For(0, count, i => { var d = Path.Combine(root, "App", "Cache", (i % 97).ToString("x2")); Directory.CreateDirectory(d); File.WriteAllBytes(Path.Combine(d, $"f_{i:x6}"), data); });
            var scan = new CleanScan { Rule = new CleanRule { Name = "Test" } };
            foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) scan.Add(f, size);
            Lap(); var res = CleanerEngine.Clean(scan, default);
            Console.WriteLine($"clean: {res.Count} of {count} files of {CleanScan.Format(size)} in {Lap():0} ms, {res.Left} left");
            Directory.Delete(root, true);
        }
        return 0;
    }
}
