using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Logged = TrapShack.Core.PcDiagnosis.Logged;

namespace TrapShack.Core;

public enum PastKind { Problem, Solved, Update, Driver, Program, TrapShack }

/// <summary>One thing that happened on this PC. <paramref name="DayOnly"/>: Windows wrote down the day, not the time.</summary>
public sealed record Past(DateTime At, PastKind Kind, string Key, string Title, string? Detail = null, bool DayOnly = false)
{
    /// <summary>For the first time a problem shows up: what was changed in the days before it.</summary>
    public string? Before { get; init; }
    /// <summary>For a line that sums up a day: each thing in it with its own time, so a problem at noon isn't linked to the evening.</summary>
    public List<Part>? Parts { get; init; }
    /// <summary>What happened to the programs in <see cref="Parts"/>.</summary>
    public string Verb { get; init; } = "";
    /// <summary>The settings TrapShack switched on together, for "Undo these".</summary>
    public List<string>? Ids { get; init; }

    public sealed record Part(DateTime At, string Name, bool DayOnly = false);
}

/// <summary>
/// The health history: problems and changes side by side, from Windows' own logs and what TrapShack did. It works from the
/// first day, because Windows has been writing these down all along. It only reads.
/// </summary>
public static class HealthHistory
{
    public const int Days = 30;
    /// <summary>How far before a problem a change still counts as "shortly before".</summary>
    public const int Lead = 3;

    /// <summary>Reads everything. A log that can't be read is left out and named in <paramref name="unread"/>.</summary>
    public static List<Past> Read(out List<string> unread)
    {
        var all = new List<Past>();
        var missing = new List<string>();
        void Part(string name, Func<IEnumerable<Past>> read)
        {
            try { all.AddRange(read()); }
            catch (EventLogNotFoundException) { }   // a log that was never made has nothing in it
            catch (Exception ex) { Log.Error($"History: {name}: {ex.Message}"); missing.Add(name); }
        }
        const int back = Days + Lead + 1;
        Part("crashes", () => Problems(
            PcDiagnosis.Events("System", "Microsoft-Windows-WER-SystemErrorReporting", Days, 1001), PcDiagnosis.Events("System", "Microsoft-Windows-Kernel-Power", Days, 41),
            PcDiagnosis.Events("System", "Display", Days, 4101), PcDiagnosis.Events("System", "Microsoft-Windows-WHEA-Logger", Days, 1, 18, 20, 46),
            PcDiagnosis.Events("System", "disk", Days, 7, 52), PcDiagnosis.Events("Application", "Application Error", Days, 1000)));
        Part("Windows updates", () => Updates(PcDiagnosis.Events("Setup", "Microsoft-Windows-Servicing", back, 2, 4), PcDiagnosis.Events("System", "Microsoft-Windows-WindowsUpdateClient", back, 19, 20)));
        Part("drivers", () => Drivers(PcDiagnosis.Events("Microsoft-Windows-Kernel-PnP/Configuration", "Microsoft-Windows-Kernel-PnP", 90, 400), DeviceNames()));
        Part("programs", () => Programs(PcDiagnosis.Events("Application", "MsiInstaller", back, 1033, 1034), Installed(DateTime.Today.AddDays(-back))));
        Part("TrapShack", () => Own(Journal.Read()));
        unread = missing;
        return Arrange(all, DateTime.Now.AddDays(-Days));
    }

    // ------------------------------------------------------------------ putting it together
    /// <summary>Newest first. The first time each problem shows up gets a line about what was changed in the three days before.</summary>
    public static List<Past> Arrange(IEnumerable<Past> all, DateTime from)
    {
        var list = all.OrderBy(p => p.At).ToList();
        var changes = list.Where(p => p.Kind is PastKind.Update or PastKind.Driver or PastKind.Program or PastKind.TrapShack).ToList();
        var seen = new HashSet<string>();
        for (var i = 0; i < list.Count; i++)
        {
            var p = list[i];
            // a problem already there on the first days may have begun earlier, so nothing is said about how it started
            if (p.Kind != PastKind.Problem || !seen.Add(p.Key) || p.At < from.AddDays(Lead)) continue;
            var before = changes.Select(c => ChangedBefore(c, p.At)).Where(c => c.Text != null).OrderByDescending(c => c.At).Select(c => c.Text).Distinct().ToList();
            list[i] = p with
            {
                Before = before.Count == 0 ? "First time in this period. Nothing was changed in the 3 days before."
                    : "First time in this period. Changed in the 3 days before: " + string.Join("; ", before.Take(4)) + (before.Count > 4 ? $"; and {before.Count - 4} more" : "") + ".",
            };
        }
        return list.Where(p => p.At >= from).OrderByDescending(p => p.At.Date).ThenBy(p => p.DayOnly).ThenByDescending(p => p.At).ToList();
    }

    /// <summary>What of a change came in the three days before a problem, and when the last of it did. Null when nothing did.</summary>
    static (DateTime At, string? Text) ChangedBefore(Past c, DateTime problem)
    {
        var from = problem.AddDays(-Lead);
        if (c.Parts == null) return c.At <= problem && c.At >= from ? (c.At, c.Title) : default;
        // with only the day known, the same day counts, but it is said that the order isn't known
        var parts = c.Parts.Where(x => x.DayOnly ? x.At.Date <= problem.Date && x.At.Date >= from.Date : x.At <= problem && x.At >= from).ToList();
        if (parts.Count == 0) return default;
        var at = parts.Max(x => x.At);
        if (c.Kind != PastKind.Program) return (at, c.Title);
        var names = parts.GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Key + (g.All(x => x.DayOnly && x.At.Date == problem.Date) ? " (same day, time unknown)" : "")).ToList();
        var (title, detail) = Sum(names, c.Verb);
        return (at, detail == null ? title : $"{title}: {detail}");
    }

    static (string Title, string? Detail) Sum(List<string> names, string verb) => names.Count == 1 ? ($"{names[0]} {verb}", null)
        : ($"{names.Count} programs {verb}", string.Join(", ", names.Take(6)) + (names.Count > 6 ? $" and {names.Count - 6} more" : ""));

    static string Times(int n) => n == 1 ? "" : n == 2 ? " twice" : $" {n} times";

    public static IEnumerable<Past> Problems(List<Logged> blue, List<Logged> power, List<Logged> display, List<Logged> whea, List<Logged> disk, List<Logged> apps)
    {
        var stops = PcDiagnosis.Stops(blue, power);
        foreach (var g in stops.GroupBy(s => (s.Code, s.At.Date)))
            yield return new(g.Min(x => x.At), PastKind.Problem, "stop:" + g.Key.Code, $"Blue screen{Times(g.Count())} (code 0x{g.Key.Code:X})", $"This usually points at {PcDiagnosis.StopCode(g.Key.Code).What}.");
        IEnumerable<Past> Daily(IEnumerable<Logged> events, string key, Func<int, string> title) =>
            events.GroupBy(e => e.At.Date).Select(g => new Past(g.Min(x => x.At), PastKind.Problem, key, title(g.Count())));
        foreach (var p in Daily(power.Where(e => e.Number(0) == 0), "power", n => $"The PC went off without shutting down{Times(n)}")) yield return p;
        foreach (var p in Daily(display, "display", n => $"The graphics driver stopped and recovered{Times(n)}")) yield return p;
        foreach (var p in Daily(whea, "whea", n => $"The hardware reported a serious error{Times(n)}")) yield return p;
        foreach (var p in Daily(disk, "disk", n => $"A drive reported bad blocks or a coming failure{Times(n)}")) yield return p;
        // one crash of a program says nothing; the ones that keep crashing do
        foreach (var app in apps.GroupBy(a => a.Text(0), StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0 && g.Count() >= 3))
            foreach (var p in Daily(app, "app:" + app.Key.ToLowerInvariant(), n => $"{app.Key} crashed{Times(n)}")) yield return p;
    }

    static readonly Regex Kb = new(@"KB\d{6,8}", RegexOptions.Compiled);

    public static IEnumerable<Past> Updates(List<Logged> servicing, List<Logged> client)
    {
        const string installed = "5112";   // Windows' own number for "Installed"; the word beside it is translated
        var done = new HashSet<string>();
        // the longer name from Windows Update first, then what only the servicing log knows
        foreach (var g in client.Where(e => e.Id == 19 && !PcDiagnosis.IsRoutine(e.Text(0))).GroupBy(e => e.Text(0)))
        {
            if (Kb.Match(g.Key) is { Success: true } m) done.Add(m.Value);
            yield return new(g.Min(e => e.At), PastKind.Update, "update:" + g.Key, "Windows Update: " + g.Key);
        }
        foreach (var g in servicing.Where(e => Kb.IsMatch(e.Text(0)) && e.Text(1) == installed && e.Text(3) == "0x0").GroupBy(e => Kb.Match(e.Text(0)).Value))
            if (done.Add(g.Key)) yield return new(g.Min(e => e.At), PastKind.Update, "update:" + g.Key, "Windows Update: " + g.Key);
        foreach (var g in client.Where(e => e.Id == 20 && !PcDiagnosis.IsRoutine(e.Text(1))).GroupBy(e => (Name: e.Text(1), e.At.Date)))
            yield return new(g.Min(e => e.At), PastKind.Problem, "update:" + g.Key.Name, $"An update failed{Times(g.Count())}: {g.Key.Name}", $"Error 0x{(uint)g.First().Number(0):X8}.");
    }

    /// <summary>
    /// Windows writes a line every time it sets a device up, changed or not. Only a different version than the time before is
    /// a change. Microsoft's own drivers come with Windows' updates, which are listed already.
    /// </summary>
    public static IEnumerable<Past> Drivers(List<Logged> setups, Dictionary<string, string> names)
    {
        var last = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var changed = new List<(DateTime At, string Maker, string Device, string Old, string New)>();
        foreach (var e in setups.OrderBy(e => e.At))
        {
            var (device, version, maker) = (e.Text(0), e.Text(4), e.Text(5).Trim());
            if (device == "" || version == "" || maker == "") continue;
            if (last.TryGetValue(device, out var old) && old != version && maker != "Microsoft") changed.Add((e.At, Maker(maker), names.GetValueOrDefault(device) ?? "", old, version));
            last[device] = version;
        }
        foreach (var g in changed.GroupBy(c => (c.At.Date, c.Maker)))
        {
            var lines = g.GroupBy(c => c.Device).Select(d => (d.Key.Length > 0 ? d.Key + ": " : "") + $"{d.First().Old} to {d.Last().New}").Distinct().ToList();
            yield return new(g.Min(c => c.At), PastKind.Driver, "driver:" + g.Key.Maker, $"{g.Key.Maker} driver{(lines.Count == 1 ? "" : "s")} changed", string.Join("; ", lines.Take(4)) + (lines.Count > 4 ? $"; and {lines.Count - 4} more" : "")) { Parts = g.Select(c => new Past.Part(c.At, c.Device)).ToList() };
        }
    }

    /// <summary>"Advanced Micro Devices, Inc." and its other spellings are all AMD.</summary>
    static string Maker(string name) => name.StartsWith("Advanced Micro", StringComparison.OrdinalIgnoreCase) ? "AMD"
        : Regex.Replace(name, @",?\s+(Inc|Corp|Corporation|Corp|Ltd|LLC|Co|Semiconductor Corp)\.?$", "", RegexOptions.IgnoreCase).Trim();

    public static IEnumerable<Past> Programs(List<Logged> msi, List<(string Name, DateTime Day)> dated)
    {
        // some programs run their setup again every day without changing anything: a version counts once
        var added = msi.Where(e => e.Id == 1033 && e.Text(3) == "0").OrderBy(e => e.At).DistinctBy(e => (e.Text(0), e.Text(1))).Select(e => (Name: e.Text(0), e.At, DayOnly: false))
            .Concat(dated.Select(d => (d.Name, At: d.Day, DayOnly: true))).Where(p => p.Name.Length > 0).ToList();
        foreach (var g in added.GroupBy(p => p.At.Date))
        {
            // the same program often shows up twice: once with its time, once with only its day
            var names = g.OrderBy(p => p.DayOnly).Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var timed = g.Where(p => !p.DayOnly).ToList();
            var parts = timed.Concat(g.Where(p => p.DayOnly && !timed.Any(t => t.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase)))).Select(p => new Past.Part(p.At, p.Name, p.DayOnly)).ToList();
            var (title, detail) = Sum(names, "installed or updated");
            yield return new(timed.Count > 0 ? timed.Min(p => p.At) : g.Key, PastKind.Program, "programs", title, detail, timed.Count == 0) { Parts = parts, Verb = "installed or updated" };
        }
        foreach (var g in msi.Where(e => e.Id == 1034 && e.Text(3) == "0" && e.Text(0).Length > 0).GroupBy(e => e.At.Date))
        {
            // an update removes the old version first, and that is no removal
            var names = g.Select(e => e.Text(0)).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !added.Any(a => a.At.Date == g.Key && a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).ToList();
            if (names.Count == 0) continue;
            var gone = g.Where(e => names.Contains(e.Text(0), StringComparer.OrdinalIgnoreCase)).ToList();
            var (title, detail) = Sum(names, "removed");
            yield return new(gone.Min(e => e.At), PastKind.Program, "removed", title, detail) { Parts = gone.Select(e => new Past.Part(e.At, e.Text(0))).ToList(), Verb = "removed" };
        }
    }

    public static IEnumerable<Past> Own(List<Journal.Entry> entries) => entries.Select(e => new Past(e.At,
        e.Kind switch { Journal.Problem => PastKind.Problem, Journal.Solved => PastKind.Solved, _ => PastKind.TrapShack }, e.Key ?? "own", e.Title, e.Detail) { Ids = e.Ids });

    // ------------------------------------------------------------------ reading
    static Dictionary<string, string> DeviceNames()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var d in PcDiagnosis.Ask(@"root\cimv2", "SELECT PNPDeviceID, Name FROM Win32_PnPEntity")) names[d["PNPDeviceID"]?.ToString() ?? ""] = d["Name"]?.ToString() ?? ""; }
        catch (Exception ex) { Log.Error("History: device names: " + ex.Message); }   // the versions alone still say enough
        return names;
    }

    /// <summary>Programs and the day they were installed or last updated, as their setup wrote it down.</summary>
    static List<(string Name, DateTime Day)> Installed(DateTime from)
    {
        var list = new List<(string, DateTime)>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Registry64) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var apps = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var id in apps?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                try
                {
                    using var k = apps!.OpenSubKey(id);
                    if (k?.GetValue("SystemComponent") is 1 || k?.GetValue("DisplayName") is not string { Length: > 0 } name || k.GetValue("InstallDate") is not string date) continue;
                    if (DateTime.TryParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) && day >= from && day <= DateTime.Today) list.Add((name.Trim(), day));
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { }
            }
        }
        return list;
    }

    /// <summary>The newest Windows update of the last ten days ("KB5137299" and when), for the note about settings Windows changed back.</summary>
    public static (string Name, DateTime At)? NewestUpdate()
    {
        try
        {
            var newest = Updates(PcDiagnosis.Events("Setup", "Microsoft-Windows-Servicing", 10, 2, 4), new()).OrderByDescending(p => p.At).FirstOrDefault();
            return newest == null ? null : (Kb.Match(newest.Title).Value, newest.At);
        }
        catch (Exception ex) { Log.Error("Newest update: " + ex.Message); return null; }
    }
}
