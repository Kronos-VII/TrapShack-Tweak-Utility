using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>What holds a startup program's on/off switch.</summary>
public enum StartupKind { Program, Store, Task }

/// <summary>One program that starts with Windows.</summary>
public sealed class StartupEntry
{
    public StartupKind Kind { get; init; }
    /// <summary>Your organisation decides this one, so it can only be looked at.</summary>
    public bool Locked { get; init; }
    public string Name { get; init; } = "";
    public string Command { get; init; } = "";
    public string Where { get; set; } = "";          // shown to the user: "Registry (this user)", "Startup folder" ...
    public string? FilePath { get; init; }            // the program (or shortcut) on disk, for its icon and publisher
    /// <summary>For a shortcut: the program it starts.</summary>
    internal string? Target { get; init; }
    public string Publisher { get; init; } = "";
    public bool Enabled { get; set; }
    /// <summary>How much Windows measured this program slowing startup, in milliseconds (0 = nothing recorded).</summary>
    public long DelayMs { get; set; }

    // where Windows keeps the on/off switch (the same place Task Manager's Startup tab uses)
    internal RegistryKey ApprovedRoot { get; init; } = Registry.CurrentUser;
    internal string ApprovedSub { get; init; } = "";
    internal string ApprovedName { get; init; } = "";
    /// <summary>The registry key the entry itself is in. Empty for a shortcut, a Store app and a scheduled one.</summary>
    internal string RunKey { get; init; } = "";
    /// <summary>Set when the entry can be saved and put back in full: false for a task that does more than start this program.</summary>
    internal bool Saveable { get; init; }
    /// <summary>Its program is gone, so the entry does nothing and can be removed.</summary>
    public bool Leftover { get; internal set; }

    /// <summary>The same entry in the same state, as far as anything on the page shows or does.</summary>
    public bool SameAs(StartupEntry o) =>
        (Kind, Locked, Name, Command, Where, FilePath, Publisher, Enabled, DelayMs, Leftover) == (o.Kind, o.Locked, o.Name, o.Command, o.Where, o.FilePath, o.Publisher, o.Enabled, o.DelayMs, o.Leftover)
        && (ApprovedRoot.Name, ApprovedSub, ApprovedName) == (o.ApprovedRoot.Name, o.ApprovedSub, o.ApprovedName);
}

/// <summary>
/// Reads and switches startup programs exactly like Task Manager's Startup tab: the program's own entry is left
/// alone and only Windows' StartupApproved flag is changed, so switching back on restores it perfectly.
/// </summary>
public static class StartupApps
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Run32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static List<StartupEntry> Read()
    {
        var list = new List<StartupEntry>();
        void FromKey(RegistryKey root, string sub, string where, string approvedName)
        {
            try
            {
                using var k = root.OpenSubKey(sub);
                if (k == null) return;
                foreach (var name in k.GetValueNames())
                {
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var cmd = k.GetValue(name)?.ToString() ?? "";
                    var file = ExeFrom(cmd);
                    list.Add(new StartupEntry
                    {
                        Name = IsInstaller(cmd) ? Friendly(name, file) + " installer" : Friendly(name, file), Command = cmd, Where = where, FilePath = file, Publisher = PublisherOf(file),
                        ApprovedRoot = root, ApprovedSub = Approved + approvedName, ApprovedName = name, RunKey = sub, Saveable = true,
                    });
                }
            }
            catch (Exception ex) { Log.Error($"Reading {sub}: {ex.Message}"); }
        }
        void FromFolder(string? folder, RegistryKey root, string where)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                foreach (var f in Directory.GetFiles(folder))
                {
                    var fn = Path.GetFileName(f);
                    if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    var target = ShortcutTarget.Of(f);
                    list.Add(new StartupEntry
                    {
                        Name = Tidy(Path.GetFileNameWithoutExtension(f)), Command = f, Where = where, FilePath = f, Target = target, Publisher = PublisherOf(target ?? f),
                        ApprovedRoot = root, ApprovedSub = Approved + "StartupFolder", ApprovedName = fn,
                    });
                }
            }
            catch (Exception ex) { Log.Error($"Reading {folder}: {ex.Message}"); }
        }

        FromKey(Registry.CurrentUser, Run, "Starts for you", "Run");
        FromKey(Registry.LocalMachine, Run, "Starts for everyone", "Run");
        FromKey(Registry.LocalMachine, Run32, "Starts for everyone (32-bit)", "Run32");
        FromFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Registry.CurrentUser, "Startup folder (you)");
        FromFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), Registry.LocalMachine, "Startup folder (everyone)");

        foreach (var e in list) e.Enabled = IsEnabled(e);
        list.AddRange(StartupMore.StoreApps());
        list.AddRange(StartupMore.Scheduled());
        foreach (var e in list) if (e.Kind != StartupKind.Store && e.FilePath == null && IsGone(e.Command))
            {
                e.Where += ", but its program is no longer there";
                e.Leftover = e.Saveable && StartupRemoval.SurelyGone(e.Command);
            }
        foreach (var e in list) if (e.Target != null && StartupRemoval.SurelyGone($"\"{e.Target}\"")) e.Where += ", but its program is no longer there";
        ApplyMeasuredDelays(list);
        return list.OrderByDescending(e => e.Enabled).ThenByDescending(e => e.DelayMs).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Off when the first byte of Windows' StartupApproved value is odd (03); absent or even (02, 06) means on.</summary>
    static bool IsEnabled(StartupEntry e)
    {
        try
        {
            using var k = e.ApprovedRoot.OpenSubKey(e.ApprovedSub);
            return k?.GetValue(e.ApprovedName) is not byte[] b || b.Length == 0 || (b[0] & 1) == 0;
        }
        catch { return true; }
    }

    /// <summary>Switches a startup program on or off the way Task Manager does. Returns null, or what went wrong.</summary>
    public static string? SetEnabled(StartupEntry e, bool on)
    {
        try
        {
            if (e.Kind != StartupKind.Program)
            {
                var problem = e.Kind == StartupKind.Store ? StartupMore.SetStore(e.ApprovedSub, on) : StartupMore.SetTask(e.ApprovedName, on);
                if (problem != null) return problem;
                e.Enabled = on;
                Log.Info($"Startup {(on ? "on" : "off")}: {e.Name}");
                return null;
            }
            using var k = e.ApprovedRoot.CreateSubKey(e.ApprovedSub, true);
            var data = new byte[12];
            data[0] = on ? (byte)2 : (byte)3;
            if (!on) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4);   // Task Manager stores when it was switched off
            k.SetValue(e.ApprovedName, data, RegistryValueKind.Binary);
            e.Enabled = on;
            Log.Info($"Startup {(on ? "on" : "off")}: {e.Name}");
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    /// <summary>How long the last startup took, as Windows measured it. Null when it has no record of that one: many PCs only record slow starts.</summary>
    public static TimeSpan? LastBootTime()
    {
        try
        {
            var q = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[EventID=100]]")
            { ReverseDirection = true };
            using var r = new EventLogReader(q);
            using var ev = r.ReadEvent();
            // an older start's time would be the wrong answer
            if (ev?.TimeCreated is not { } when || when < DateTime.Now.AddMilliseconds(-Environment.TickCount64).AddMinutes(-5)) return null;
            var xml = System.Xml.Linq.XDocument.Parse(ev.ToXml());
            var v = xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "Data" && (string?)x.Attribute("Name") == "BootTime")?.Value;
            return long.TryParse(v, out var ms) ? TimeSpan.FromMilliseconds(ms) : null;
        }
        catch { return null; }
    }

    /// <summary>
    /// Windows records apps that slowed startup (Diagnostics-Performance event 101, with the extra time in ms).
    /// The largest recorded delay per program is shown. Programs Windows never flagged show nothing.
    /// </summary>
    static void ApplyMeasuredDelays(List<StartupEntry> list)
    {
        var delays = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var q = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[EventID=101]]")
            { ReverseDirection = true };
            using var r = new EventLogReader(q);
            for (var n = 0; n < 400; n++)
            {
                using var ev = r.ReadEvent();
                if (ev == null) break;
                var xml = System.Xml.Linq.XDocument.Parse(ev.ToXml());
                string? Get(string name) => xml.Descendants().FirstOrDefault(x => x.Name.LocalName == "Data" && (string?)x.Attribute("Name") == name)?.Value;
                var file = Get("Name") ?? Get("FileName");
                if (!long.TryParse(Get("DegradationTime"), out var ms) || string.IsNullOrEmpty(file)) continue;
                var key = Path.GetFileName(file);
                if (!delays.TryGetValue(key, out var have) || ms > have) delays[key] = ms;
            }
        }
        catch { /* the log may be off or empty: no measurements */ }
        foreach (var e in list)
            if ((e.Target ?? e.FilePath) is { } file && delays.TryGetValue(Path.GetFileName(file), out var ms)) e.DelayMs = ms;
    }

    // ------------------------------------------------------------------------------------------ helpers
    /// <summary>The program a startup command runs: the quoted first part, or everything up to ".exe".</summary>
    internal static string? ExeFrom(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        string? path = null;
        if (cmd.StartsWith('"')) { var end = cmd.IndexOf('"', 1); if (end > 1) path = cmd[1..end]; }
        else
        {
            var i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            path = i > 0 ? cmd[..(i + 4)] : cmd.Split(' ')[0];
        }
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) return Behind(Path.GetFullPath(path), cmd);
        // a bare name like "ctfmon.exe": look where Windows would (System32, then the PATH folders)
        if (!Path.IsPathRooted(path))
        {
            var dirs = new[] { Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows) }
                .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
            foreach (var d in dirs)
            {
                try { var full = Path.Combine(d.Trim(), path); if (File.Exists(full)) return full; } catch { }
            }
        }
        return null;
    }

    /// <summary>Apps such as Discord are started through their own Update.exe: the app itself, in its newest version's folder.</summary>
    static string Behind(string file, string cmd)
    {
        try
        {
            if (!Path.GetFileName(file).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return file;
            var app = Regex.Match(cmd, "--processStart(?:AndWait)?[ =]+\"?([^\"]+?\\.exe)", RegexOptions.IgnoreCase).Groups[1].Value;
            if (app.Length == 0 || app.Contains('\\')) return file;
            return Directory.GetDirectories(Path.GetDirectoryName(file)!, "app-*").Select(d => Path.Combine(d, app)).Where(File.Exists)
                .OrderByDescending(f => Version.TryParse(Regex.Match(f, @"app-([\d.]+)").Groups[1].Value, out var v) ? v : new Version(0, 0)).FirstOrDefault() ?? file;
        }
        catch { return file; }
    }

    /// <summary>Not the app itself: the helper that sets the app up for each account on the PC.</summary>
    static bool IsInstaller(string cmd) => cmd.Contains("SquirrelMachineInstalls", StringComparison.OrdinalIgnoreCase) && cmd.Contains("--checkInstall", StringComparison.OrdinalIgnoreCase);

    internal static string PublisherOf(string? file)
    {
        try
        {
            if (file == null || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "";
            var maker = FileVersionInfo.GetVersionInfo(file).CompanyName?.Trim() ?? "";
            return IsBlank(maker) ? "" : maker;
        }
        catch { return ""; }
    }

    /// <summary>The program's own product name when the registry name is cryptic, tidied for display.</summary>
    internal static string Friendly(string name, string? file)
    {
        var reg = Tidy(name);
        try
        {
            if (file != null && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var info = FileVersionInfo.GetVersionInfo(file);
                var d = Tidy(info.FileDescription?.Trim() ?? "");
                if (d.Length > 0 && d.Length <= 48 && !IsBlank(d) && !d.Contains("setup", StringComparison.OrdinalIgnoreCase))
                {
                    if (!IsGeneric(d)) return d;
                    // "Update", "Launcher": say whose it is
                    if (reg.Length > 0 && !IsGeneric(reg)) return reg;
                    var maker = Regex.Match(info.CompanyName ?? "", @"^[\p{L}\p{N}]+").Value;
                    return maker.Length > 0 ? $"{maker} {d.ToLowerInvariant()}" : d;
                }
            }
        }
        catch { }
        return reg.Length > 0 ? reg : name;
    }

    /// <summary>The words a programming tool puts there until the maker fills them in: "TODO: &lt;File description&gt;".</summary>
    static bool IsBlank(string s) => s.StartsWith("TODO:", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the command names a program by its full path on a drive that is here, and it isn't there.</summary>
    public static bool IsGone(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        var path = cmd.StartsWith('"') ? cmd.Split('"')[1] : cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) is > 0 and var i ? cmd[..(i + 4)] : "";
        return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\")
               && Directory.Exists(Path.GetPathRoot(path)) && !File.Exists(path);
    }

    static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    { "update", "updater", "launcher", "helper", "service", "tray", "app", "application", "client", "agent", "startup", "autorun", "monitor", "bootstrapper" };

    static bool IsGeneric(string s) => Generic.Contains(s.Trim());

    /// <summary>"Discord - https://discord.com/" → "Discord"; "EpicGamesLauncher" → "Epic Games Launcher".</summary>
    internal static string Tidy(string s)
    {
        s = Regex.Replace(s, @"\s*[-–|:]?\s*https?://\S*", "", RegexOptions.IgnoreCase).Trim();
        if (!s.Contains(' ') && s.Length > 8 && Regex.IsMatch(s, "[a-z][A-Z]"))
            s = Regex.Replace(s, @"(?<=[a-z])(?=[A-Z])", " ");
        return s;
    }
}
