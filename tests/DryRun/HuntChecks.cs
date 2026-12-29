using System.Text.Json;
using Microsoft.Win32;
using TrapShack.Core;

namespace TrapShack.DryRun;

/// <summary>"Find the setting that causes a problem": made-up causes, on paper and with the real settings on the pretend PC.</summary>
static class HuntChecks
{
    static CauseHunt Plain(int n) => new() { Groups = Enumerable.Range(0, n).Select(i => new List<string> { "s" + i }).ToList() };

    /// <summary>Answers every round truthfully. Every round goes through the settings file, as if the PC restarted in between.</summary>
    static (HuntStep End, int Rounds) Play(CauseHunt h, Func<HashSet<int>, bool> gone, Action<bool, string> check, string what)
    {
        var rounds = 0;
        while (true)
        {
            var step = h.Next();
            if (step.Kind != HuntKind.Test) return (step, rounds);
            if (++rounds > 200) { check(false, what + ": it never ends"); return (step, rounds); }
            h.Answers.Add(gone(step.Off.ToHashSet()));
            h = JsonSerializer.Deserialize<CauseHunt>(JsonSerializer.Serialize(h))!;
        }
    }

    public static void Paper(Action<bool, string> check)
    {
        static bool Same(HuntStep s, params int[] want) => s.Kind == HuntKind.Found && s.Off.OrderBy(x => x).SequenceEqual(want.OrderBy(x => x));
        foreach (var n in Enumerable.Range(1, 40).Concat(new[] { 143, 200, 256, 257 }))
        {
            var most = 0;
            for (var c = 0; c < n; c++)
            {
                var (end, rounds) = Play(Plain(n), off => off.Contains(c), check, $"{n}/{c}");
                check(Same(end, c), $"{n} settings, cause {c}: found {end.Kind} {string.Join(",", end.Off)}");
                most = Math.Max(most, rounds);
            }
            check(most <= CauseHunt.Rounds(n), $"{n} settings: said {CauseHunt.Rounds(n)} rounds, took {most}");
            var none = Play(Plain(n), _ => false, check, $"{n}/none");
            check(none.End.Kind == HuntKind.NotHere && none.End.Off.Count == 0 && none.Rounds == 1, $"{n} settings, not TrapShack: {none.End.Kind} after {none.Rounds}");
        }
        for (var n = 2; n <= 16; n++)
            for (var a = 0; a < n; a++)
                for (var b = a + 1; b < n; b++)
                {
                    // each of them causes it by itself: both have to go
                    check(Same(Play(Plain(n), off => off.Contains(a) && off.Contains(b), check, "two").End, a, b), $"{n} settings, causes {a} and {b}");
                    // only together: one of them off is enough, and only one is named
                    var one = Play(Plain(n), off => off.Contains(a) || off.Contains(b), check, "together").End;
                    check(Same(one, a) || Same(one, b), $"{n} settings, {a} together with {b}: {string.Join(",", one.Off)}");
                }
        check(Same(Play(Plain(100), off => new[] { 3, 50, 51, 99 }.All(off.Contains), check, "four").End, 3, 50, 51, 99), "four causes");
        check(Play(Plain(100), off => new[] { 1, 3, 50, 51, 99 }.All(off.Contains), check, "five").End is { Kind: HuntKind.Unsure, Off.Count: 0 }, "too many causes isn't called unsure, or leaves something off");
        // any answers at all come to an end
        var dice = new Random(4);
        for (var i = 0; i < 3000; i++) Play(Plain(dice.Next(1, 300)), _ => dice.Next(3) > 0, check, "random");

        var h = Plain(20); h.Answers = new() { true, true };
        var was = h.OffNow(); h.Answers.Add(false); h.Answers.RemoveAt(2);
        check(was.SetEquals(h.OffNow()) && h.Round == 3, "taking an answer back doesn't lead to the same round");

        var now = DateTime.Now;
        h.SetAt = now.AddMinutes(-10); h.NeedsRestart = true;
        check(h.WaitsForRestart(now, 60 * 60_000) && !h.WaitsForRestart(now, 5 * 60_000), "knowing whether the PC restarted since");
        h.NeedsRestart = false;
        check(!h.WaitsForRestart(now, 60 * 60_000), "asks for a restart nothing needs");

        var s = Plain(3); s.LeaveOut("s1");
        check(s.Groups.Count == 2 && s.Untested.SequenceEqual(new[] { "s1" }) && !s.OffNow().Contains("s1"), "leaving one out");
    }

    public static void Settings(Action<bool, string> check, List<Tweak> all)
    {
        foreach (var id in new[] { "clean.bitlocker", "debloat.onedrive", "browsers.edge-remove", "ai.recall-feature", "clean.reserved-storage", "opt.keep-system-restore-on" })
            check(all.FirstOrDefault(t => t.Id == id) is { } t && !CauseHunt.CanTest(t), $"{id} is gone, or would be switched back and forth");
        check(all.Any(t => t.Id == "gaming.ultimate-power"), "the power plan setting has another id");
        var can = all.Where(CauseHunt.CanTest).ToList();
        check(can.All(t => !t.OneShot && !t.StoreRestore), "a one-time action would be tested");
        var h = CauseHunt.Start(can, Array.Empty<string>());
        check(h.All().OrderBy(x => x).SequenceEqual(can.Select(t => t.Id).OrderBy(x => x)), "settings lost or doubled when they are grouped");
        var by = all.ToDictionary(t => t.Id);
        var restart = h.Groups.Select(g => g.Any(id => CauseHunt.AsksRestart(by[id]))).ToList();
        check(restart.SequenceEqual(restart.OrderBy(x => x)), "settings that need a restart aren't last");
        var usual = CauseHunt.Start(can.Where(t => t.Evaluate(Program.Pc()).Fit == Fit.Recommended), Array.Empty<string>());
        Console.WriteLine($"   recommended on a gaming PC: {usual.All().Count()} settings in {usual.Groups.Count} groups, {CauseHunt.Rounds(usual.Groups.Count)} rounds");
        foreach (var g in usual.Groups.Where(g => g.Count > 1)) Console.WriteLine($"   together: {string.Join(", ", g)}");
    }

    /// <summary>The whole search with real settings: every round exactly as asked, and afterwards everything as it was.</summary>
    public static void Real(Action<bool, string> check, List<Tweak> set, Action<IReadOnlyList<Tweak>> prepare, int seed)
    {
        var dice = new Random(seed);
        prepare(set);
        var engine = new TweakEngine { All = set };
        set = set.Where(engine.IsAvailable).ToList();
        var untouched = Sandbox.Snapshot();
        foreach (var t in set) engine.Apply(t);
        var usable = set.Where(t => engine.IsApplied(t) && engine.ChangedByUs(t) && CauseHunt.CanTest(t)).ToList();
        var full = Sandbox.Snapshot();
        static bool Same(SortedDictionary<string, string> want, out string differs)
        {
            var now = Sandbox.Snapshot();
            // the list of hidden Settings pages means the same in any order
            static string? Plain(string? v) => v != null && v.Contains("hide:") ? string.Join(";", v[(v.IndexOf("hide:") + 5)..].Split(';').OrderBy(p => p)) : v;
            var keys = want.Keys.Union(now.Keys).Where(k => Plain(want.GetValueOrDefault(k)) != Plain(now.GetValueOrDefault(k))).ToList();
            differs = string.Join("; ", keys.Take(4).Select(k => $"{k}: {want.GetValueOrDefault(k) ?? "none"} became {now.GetValueOrDefault(k) ?? "none"}"));
            return keys.Count == 0;
        }
        HashSet<string> On() => usable.Where(engine.IsApplied).Select(t => t.Id).ToHashSet();
        void Set(IReadOnlySet<string> off) { foreach (var (t, on) in CauseHunt.Steps(usable, off, On())) if (on) engine.Apply(t); else engine.Revert(t); }

        for (var run = 0; run < 2; run++)
        {
            var hunt = CauseHunt.Start(usable, Array.Empty<string>());
            var first = true;
            var causes = Enumerable.Range(0, run == 1 && seed % 2 == 1 ? 2 : 1).Select(_ => hunt.Groups[dice.Next(hunt.Groups.Count)]).ToList();
            if (run == 1 && seed % 2 == 0 && hunt.Groups.FirstOrDefault(g => g.Contains("gaming.ultimate-power")) is { } plan) causes = new() { plan };
            while (true)
            {
                Set(hunt.OffNow());
                if (first)   // what stays on when it is switched off isn't part of it
                {
                    foreach (var id in On().ToList()) { engine.Apply(set.First(t => t.Id == id)); hunt.LeaveOut(id); Console.WriteLine("   stays on: " + id); }
                    causes = causes.Where(hunt.Groups.Contains).ToList();
                    if (causes.Count == 0) causes.Add(hunt.Groups[0]);
                    first = false;
                }
                var off = hunt.OffNow(); var on = On();
                var bad = hunt.All().Where(id => on.Contains(id) == off.Contains(id)).ToList();
                check(bad.Count == 0, $"seed {seed}, run {run}, round {hunt.Round}: not as asked: {string.Join(", ", bad.Take(5))}");
                if (hunt.Over || bad.Count > 0) break;
                hunt.Answers.Add(causes.All(c => c.All(id => !on.Contains(id))));
            }
            var end = hunt.Next();
            check(end.Kind == HuntKind.Found && end.Off.Select(i => hunt.Groups[i]).ToHashSet().SetEquals(causes), $"seed {seed}, run {run}: found the wrong ones");
            Set(new HashSet<string>());
            check(Same(full, out var d), $"seed {seed}, run {run}: with everything back on the PC isn't as it was before the search: {d}");
        }
        foreach (var t in ((IEnumerable<Tweak>)set).Reverse()) if (engine.HasBackup(t)) engine.Revert(t);
        check(Same(untouched, out var left), $"seed {seed}: undo after a search doesn't bring back what was there before TrapShack: {left}");
    }
}
