using System.IO;
using System.Text;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>
/// The checks behind "Apply recommended" (Test everything.bat). They use the app's own list of what each Apply
/// recommended button applies (<see cref="MainWindow.RecommendedSet"/>), so they test exactly what the buttons do.
///
/// On your PC (reads only):
///  * <see cref="DryRun"/>: what each button would change, value by value, written to a file you can read.
///  * <see cref="Conflicts"/>: two settings that write the same value differently.
/// In Windows Sandbox only:
///  * <see cref="Defaults"/>: each setting's "Windows default" against a fresh Windows, before anything is changed.
///  * <see cref="RoundTrip"/>: Apply recommended for real (your PC's own list, handed over by the PC scan), checked,
///    the app "restarted", applied again, everything undone, and every value compared with how it started.
/// </summary>
public static class DeepCheck
{
    const string Part = "Apply recommended";

    /// <summary>The file the PC scan writes and the Sandbox reads: the ids your PC's buttons would apply.</summary>
    public const string PcIdsFile = "Recommended on this PC.ids";
    public const string PcIdsInSandbox = "PC recommended.ids";

    // ------------------------------------------------------------------ scopes, the same ones the buttons use
    internal static IEnumerable<(string Name, Func<TweakVM, bool>? Scope)> Scopes() => new (string, Func<TweakVM, bool>?)[]
    {
        ("Home: Apply all recommended", null),
        ("Debloat page", v => v.PageKey == "debloat"),
        ("Optimizations (all areas)", v => PageDefs.Get(v.PageKey).Section == PageDefs.Optimizations && v.PageKey != "customize"),
        ("Customization page", v => v.PageKey == "customize"),
    };

    static bool Undoable(Tweak t) =>
        !t.OneShot && !t.StoreRestore && !t.Actions.OfType<AppxAction>().Any() && !SelfTest.LeftOut.ContainsKey(t.Id);

    static string? Safe(Func<string?> f) { try { return f(); } catch (Exception ex) { return "(couldn't read: " + ex.Message + ")"; } }

    // ================================================================== 1. dry run (your PC, reads only)
    public static List<FullTest.Row> DryRun(MainWindow w, string outDir)
    {
        var rows = new List<FullTest.Row>();
        var sb = new StringBuilder();
        sb.AppendLine("What each Apply recommended button would change on this PC");
        sb.AppendLine("Nothing was changed: this only reads. \"now\" is the value on this PC at the time of the scan.");
        sb.AppendLine();
        var ids = new StringBuilder();

        foreach (var (name, scope) in Scopes())
        {
            var set = w.RecommendedSet(scope);
            var would = set.Where(v => !v.IsOn).ToList();
            sb.AppendLine($"==== {name}: {set.Count} recommended here, {set.Count - would.Count} already on, {would.Count} would be applied");

            // the button must never pick anything that isn't recommended for this PC
            var wrong = set.Where(v => v.V.Fit != Fit.Recommended).ToList();
            if (wrong.Count > 0)
                rows.Add(new(Part, $"{name}: only recommended settings", "FAIL",
                    "these would be applied but aren't marked recommended: " + string.Join(", ", wrong.Select(v => v.T.Id))));
            if (!name.StartsWith("Customization"))
            {
                // only Customization's own button may apply what's on the Customization page
                var personal = set.Where(v => Recommended.PersonalChoice.Contains(v.T.Id) || v.PageKey == "customize").ToList();
                rows.Add(new(Part, $"{name}: leaves Customization alone", personal.Count == 0 ? "PASS" : "FAIL",
                    personal.Count == 0 ? "no Customization setting is in its list" : "in its list: " + string.Join(", ", personal.Select(v => v.T.Id))));
            }

            foreach (var v in would)
            {
                sb.AppendLine($"  {v.T.Title}   [{v.T.Id}, {PageDefs.Get(v.PageKey).Title}]" + (v.T.OneShot ? "   (one-time clean-up)" : ""));
                if (!string.IsNullOrWhiteSpace(v.V.Note)) sb.AppendLine($"      why: {v.V.Note}");
                foreach (var a in v.T.Actions)
                {
                    bool applicable;
                    try { applicable = a.IsApplicable(); } catch { applicable = false; }
                    if (!applicable) continue;
                    sb.AppendLine($"      {a.Describe()}");
                    sb.AppendLine($"          now: {Safe(a.TestState) ?? "(nothing)"}");
                }
            }
            sb.AppendLine();
            foreach (var v in set) ids.AppendLine((scope == null ? "home:" : name.StartsWith("Customization") ? "customize:" : "page:") + v.T.Id);
            rows.Add(new(Part, $"{name}: what it would change", "PASS",
                $"{would.Count} setting(s) would be applied, {set.Count - would.Count} already on (listed value by value in \"What Apply recommended would change.txt\")"));
        }

        File.WriteAllText(Path.Combine(outDir, "What Apply recommended would change.txt"), sb.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, PcIdsFile), ids.ToString(), Encoding.UTF8);
        return rows;
    }

    // ================================================================== 2. settings that fight (anywhere, reads only)
    public static List<FullTest.Row> Conflicts(MainWindow w)
    {
        var rows = new List<FullTest.Row>();
        var recommended = Scopes().SelectMany(s => w.RecommendedSet(s.Scope)).Select(v => v.T.Id).ToHashSet();
        var vms = w.CheckVms;

        var fights = new List<string>();
        var differentDefaults = new List<string>();
        var harmless = 0;

        // registry values
        var writes = vms.SelectMany(v => v.T.Actions.OfType<RegistryAction>().Select(a => (V: v, A: a)))
                        .GroupBy(x => x.A.ValueKey);
        foreach (var g in writes)
        {
            var list = g.ToList();
            if (list.Select(x => x.V.T.Id).Distinct().Count() < 2) continue;
            for (var i = 0; i < list.Count; i++)
                for (var j = i + 1; j < list.Count; j++)
                {
                    var (a, b) = (list[i], list[j]);
                    if (a.V.T.Id == b.V.T.Id) continue;
                    if (string.Equals(a.A.TargetText, b.A.TargetText, StringComparison.OrdinalIgnoreCase)) continue;
                    if (a.V.T.ChoiceGroup != null && a.V.T.ChoiceGroup == b.V.T.ChoiceGroup) continue;   // options of one drop-down
                    if (a.A.AlsoAccepts(b.A) || b.A.AlsoAccepts(a.A)) { harmless++; continue; }
                    if (recommended.Contains(a.V.T.Id) && recommended.Contains(b.V.T.Id))
                        fights.Add($"{g.Key}: {a.V.T.Id} sets {a.A.TargetText}, {b.V.T.Id} sets {b.A.TargetText}");
                    else harmless++;
                }
            var defaults = list.Select(x => x.A.DefaultText ?? "(removed)").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (defaults.Count > 1)
                differentDefaults.Add($"{g.Key}: " + string.Join("; ", list.GroupBy(x => x.A.DefaultText ?? "(removed)", StringComparer.OrdinalIgnoreCase)
                    .Select(d => $"{d.Key} in {string.Join(", ", d.Select(x => x.V.T.Id).Distinct())}")));
        }

        // services
        foreach (var g in vms.SelectMany(v => v.T.Actions.OfType<ServiceAction>().Select(a => (V: v, A: a))).GroupBy(x => x.A.ServiceName, StringComparer.OrdinalIgnoreCase))
        {
            var list = g.ToList();
            for (var i = 0; i < list.Count; i++)
                for (var j = i + 1; j < list.Count; j++)
                {
                    var (a, b) = (list[i], list[j]);
                    if (a.V.T.Id == b.V.T.Id || a.A.TargetMode == b.A.TargetMode) continue;
                    if (a.V.T.ChoiceGroup != null && a.V.T.ChoiceGroup == b.V.T.ChoiceGroup) continue;
                    if (recommended.Contains(a.V.T.Id) && recommended.Contains(b.V.T.Id))
                        fights.Add($"service {g.Key}: {a.V.T.Id} sets {a.A.TargetMode}, {b.V.T.Id} sets {b.A.TargetMode}");
                    else harmless++;
                }
            var defaults = list.Select(x => x.A.WindowsDefault).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (defaults.Count > 1)
                differentDefaults.Add($"service {g.Key}: " + string.Join("; ", list.GroupBy(x => x.A.WindowsDefault, StringComparer.OrdinalIgnoreCase)
                    .Select(d => $"{d.Key} in {string.Join(", ", d.Select(x => x.V.T.Id).Distinct())}")));
        }

        rows.Add(new(Part, "No two recommended settings fight over a value", fights.Count == 0 ? "PASS" : "FAIL",
            fights.Count == 0
                ? $"none ({harmless} pair(s) write different values, but never both from Apply recommended: opposite choices you pick yourself)"
                : "both are applied by Apply recommended, so the second undoes the first:\n" + string.Join("\n", fights)));
        rows.Add(new(Part, "Settings that share a value agree on Windows' default", differentDefaults.Count == 0 ? "PASS" : "FAIL",
            differentDefaults.Count == 0 ? "all agree"
                : "Undo to Windows defaults would put back different values depending on which setting is undone:\n" + string.Join("\n", differentDefaults)));
        return rows;
    }

    // ================================================================== 3. Windows defaults (Sandbox, before anything changes)
    public static List<FullTest.Row> Defaults(List<Tweak> tweaks)
    {
        var rows = new List<FullTest.Row>();
        var wrongValue = new List<string>();
        var removesWindowsValue = new List<string>();
        var writesWhereNone = 0;
        var checkedValues = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in tweaks)
            foreach (var a in t.Actions.OfType<RegistryAction>())
            {
                if (!seen.Add(a.ValueKey)) continue;
                checkedValues++;
                bool same; string now;
                try { same = a.CurrentIsDefault(out now); } catch { continue; }
                if (same) continue;
                if (now == "(no value)") { writesWhereNone++; continue; }   // Windows has no value; the default written is what "no value" means
                if (a.DefaultText == null) removesWindowsValue.Add($"{t.Id}: {a.ValueKey} is {now} on a fresh Windows, but Undo to defaults removes it");
                else wrongValue.Add($"{t.Id}: {a.ValueKey} is {now} on a fresh Windows, but Undo to defaults sets {a.DefaultText}");
            }

        var services = new List<string>();
        foreach (var t in tweaks)
            foreach (var a in t.Actions.OfType<ServiceAction>())
            {
                if (!seen.Add("svc:" + a.ServiceName)) continue;
                string? now;
                try { if (!a.IsApplicable()) continue; now = a.CurrentStartMode; } catch { continue; }
                if (now != null && !string.Equals(now, a.WindowsDefault, StringComparison.OrdinalIgnoreCase))
                    services.Add($"{t.Id}: service {a.ServiceName} is {now} on a fresh Windows, but Undo to defaults sets {a.WindowsDefault}");
            }

        rows.Add(new(Part, "Windows defaults: values", wrongValue.Count == 0 ? "PASS" : "CHECK",
            $"{checkedValues} values compared with a fresh Windows; {writesWhereNone} have no value until something sets one (fine)" +
            (wrongValue.Count == 0 ? "" : "\ndiffer:\n" + string.Join("\n", wrongValue))));
        rows.Add(new(Part, "Windows defaults: values Undo would remove", removesWindowsValue.Count == 0 ? "PASS" : "CHECK",
            removesWindowsValue.Count == 0 ? "none" : string.Join("\n", removesWindowsValue)));
        rows.Add(new(Part, "Windows defaults: services", services.Count == 0 ? "PASS" : "CHECK",
            services.Count == 0 ? "every service's default matches a fresh Windows"
                : "(the Sandbox switches a few services off by itself, so some of these may be the Sandbox, not TrapShack)\n" + string.Join("\n", services)));
        return rows;
    }

    // ================================================================== 4. Apply recommended for real (Sandbox only)
    public static List<FullTest.Row> RoundTrip(string name, List<Tweak> set, List<Tweak> all, Action<string>? say, Action? allOn = null)
    {
        if (!SelfTest.Allowed) throw new InvalidOperationException("Only inside Windows Sandbox.");
        var rows = new List<FullTest.Row>();
        var skipped = set.Where(t => !Undoable(t)).Select(t => t.Id).ToList();
        var engine0 = new TweakEngine();
        var locked = new HashSet<string>();   // settings the Sandbox itself can't save; their undo is still checked
        var todo = set.Where(Undoable).Where(t => { try { return engine0.IsAvailable(t); } catch { return false; } }).Distinct().ToList();
        if (todo.Count == 0) { rows.Add(new(Part, name, "SKIP", "nothing to apply here")); return rows; }

        Dictionary<string, (string Describe, string? State)> Snapshot()
        {
            Caches.RefreshTasks();
            var map = new Dictionary<string, (string, string?)>();
            foreach (var t in all)
                for (var i = 0; i < t.Actions.Count; i++)
                {
                    var a = t.Actions[i];
                    try { if (!a.IsApplicable()) continue; map[$"{t.Id}/{i}"] = (a.Describe(), a.TestState()); }
                    catch { }
                }
            return map;
        }
        bool On(TweakEngine e, Tweak t) { try { return e.IsApplied(t); } catch { return false; } }

        say?.Invoke($"{name}: reading every value first");
        var before = Snapshot();

        // a. apply everything, in the button's order (settings first, one-time clean-ups are left out here)
        var e1 = new TweakEngine();
        var failed = new List<string>();
        for (var i = 0; i < todo.Count; i++)
        {
            var t = todo[i];
            say?.Invoke($"{name}: applying {i + 1} of {todo.Count}: {t.Title}");
            var r = FullTest.Within(TimeSpan.FromMinutes(5), () => e1.Apply(t));
            if (r.Error?.Message == NvidiaLowLatency.Locked) locked.Add(t.Id);
            else if (!r.Finished || r.Error != null) failed.Add($"{t.Id}: {(r.Error?.Message ?? "took over 5 minutes")}");
        }
        Caches.RefreshTasks();
        var notOn = todo.Where(t => !locked.Contains(t.Id) && !failed.Any(f => f.StartsWith(t.Id + ":")) && !On(e1, t)).Select(t => t.Id).ToList();
        rows.Add(new(Part, $"{name}: every setting applies", failed.Count == 0 ? "PASS" : "FAIL",
            failed.Count == 0 ? $"{todo.Count - locked.Count} applied" + (locked.Count > 0 ? $" (the Sandbox can't save the NVIDIA driver's settings, so not: {string.Join(", ", locked)})" : "") + (skipped.Count > 0 ? $" (left out, never undone in tests: {string.Join(", ", skipped)})" : "") : string.Join("\n", failed)));
        rows.Add(new(Part, $"{name}: all still on after applying them all together", notOn.Count == 0 ? "PASS" : "FAIL",
            notOn.Count == 0 ? "nothing undid anything else" : "switched off again by a later setting or by Windows:\n" + string.Join("\n", notOn)));

        // b. the app closes and opens again (backups read back from disk), then the button is pressed a second time
        say?.Invoke($"{name}: restarting the app's memory and applying again");
        var e2 = new TweakEngine();
        var second = new List<string>();
        foreach (var t in todo)
        {
            var r = FullTest.Within(TimeSpan.FromMinutes(5), () => e2.Apply(t));
            if (!r.Finished || r.Error != null && r.Error.Message != NvidiaLowLatency.Locked) second.Add($"{t.Id}: {(r.Error?.Message ?? "took over 5 minutes")}");
        }
        rows.Add(new(Part, $"{name}: pressing it a second time is harmless", second.Count == 0 ? "PASS" : "FAIL",
            second.Count == 0 ? "applied again after a restart without errors" : string.Join("\n", second)));

        allOn?.Invoke();

        // c. undo everything (newest first), as Undo all does
        say?.Invoke($"{name}: undoing everything");
        var e3 = new TweakEngine();
        var undoFailed = new List<string>();
        for (var i = todo.Count - 1; i >= 0; i--)
        {
            var t = todo[i];
            var r = FullTest.Within(TimeSpan.FromMinutes(5), () => { e3.Revert(t); });
            if (!r.Finished || r.Error != null) undoFailed.Add($"{t.Id}: {(r.Error?.Message ?? "took over 5 minutes")}");
        }
        rows.Add(new(Part, $"{name}: undo runs", undoFailed.Count == 0 ? "PASS" : "FAIL",
            undoFailed.Count == 0 ? $"{todo.Count} undone" : string.Join("\n", undoFailed)));

        // d. everything exactly as it started, and no backups left behind
        say?.Invoke($"{name}: comparing every value with how it started");
        var after = Snapshot();
        var diffs = new List<string>();
        foreach (var (key, (describe, was)) in before)
        {
            var now = after.TryGetValue(key, out var x) ? x.State : null;
            if (!string.Equals(was, now, StringComparison.OrdinalIgnoreCase))
                diffs.Add($"{key[..key.LastIndexOf('/')]}: {describe}\n      before: {was ?? "(nothing)"}\n      after:  {now ?? "(nothing)"}");
        }
        var e4 = new TweakEngine();
        var leftovers = todo.Where(t => e4.HasBackup(t)).Select(t => t.Id).ToList();
        rows.Add(new(Part, $"{name}: after undo, this PC is exactly as before", diffs.Count == 0 ? "PASS" : "FAIL",
            diffs.Count == 0 ? $"all {before.Count} values the app can change are identical to before" : string.Join("\n", diffs)));
        rows.Add(new(Part, $"{name}: no backups left behind", leftovers.Count == 0 ? "PASS" : "FAIL",
            leftovers.Count == 0 ? "state.json is clean" : "still has a backup after undo: " + string.Join(", ", leftovers)));
        return rows;
    }

    /// <summary>The ids your PC's buttons would apply, handed to the Sandbox by Test everything.bat (if it ran).</summary>
    public static (List<string> Home, List<string> Customize) ReadPcIds(string sandboxOutDir)
    {
        var path = Path.Combine(sandboxOutDir, PcIdsInSandbox);
        var home = new List<string>(); var customize = new List<string>();
        if (!File.Exists(path)) return (home, customize);
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.StartsWith("home:")) home.Add(line[5..].Trim());
            else if (line.StartsWith("customize:")) customize.Add(line[10..].Trim());
        }
        return (home, customize);
    }
}
