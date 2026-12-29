using System.Globalization;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>What a finished step left behind: its exit code, everything it printed and when it started.</summary>
public sealed record StepResult(int Code, string Output, DateTime Started);

/// <summary>
/// What a step really achieved, in plain words. <paramref name="Problem"/> means something still needs doing.
/// <paramref name="SkipNext"/> means the step after it has nothing to do.
/// </summary>
public sealed record Outcome(TermKind Kind, string Text, bool Problem = false, bool SkipNext = false)
{
    public static Outcome Good(string text, bool skipNext = false) => new(TermKind.Success, text, false, skipNext);
    public static Outcome Bad(string text) => new(TermKind.Warning, text, true);
}

/// <summary>
/// Reads the result of Windows' own repair tools. Several of them end with code 0 even when they found damage they
/// couldn't fix, so the code alone isn't enough. Null means "nothing certain to add": the exit code then decides.
/// DISM is run with /English, and SFC's log is always in English, so this works in every Windows language.
/// </summary>
public static class RepairVerdict
{
    /// <summary>Whether Windows' saved icons are gone, from what the step printed.</summary>
    public static Outcome? IconsCleared(StepResult r) => r.Output.Contains("ICONS LEFT")
        ? Outcome.Bad("Some saved icons are in use, so Windows keeps showing them. Restart the PC, then run this again.")
        : r.Output.Contains("ICONS CLEARED") ? Outcome.Good("Windows makes its icons again") : null;

    static bool Has(string text, string part) => text.Contains(part, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------ DISM
    public static Outcome? ImageScan(StepResult r)
    {
        if (r.Code != 0) return null;
        if (Has(r.Output, "No component store corruption detected")) return Outcome.Good("The Windows image is healthy. Nothing to repair there.", skipNext: true);
        if (Has(r.Output, "component store is repairable")) return new(TermKind.Warning, "The Windows image is damaged, and Windows can repair it.");
        if (Has(r.Output, "component store cannot be repaired")) return new(TermKind.Warning, "The Windows image is damaged, and Windows doubts it can repair it. Trying anyway.");
        return null;
    }

    public static Outcome? ImageRepair(StepResult r) => ImageRepair(r, RegUtil.ReadInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\wuauserv", "Start") == 4);

    public static Outcome? ImageRepair(StepResult r, bool updatesOff)
    {
        if (r.Code == 3010) return Outcome.Good("The Windows image was repaired. Restart the PC to finish.");
        if (r.Code == 0) return Has(r.Output, "restore operation completed successfully") ? Outcome.Good("The Windows image was repaired.") : null;
        // the clean files come from Windows Update: these codes all mean they couldn't be had
        var noSource = unchecked((uint)r.Code) is 0x800F081F or 0x800F0906 or 0x800F0907 or 0x800F0950 or 0x80070422 or 0x8024402C or 0x80240438 || Has(r.Output, "repair source was not found");
        if (!noSource) return null;
        return Outcome.Bad(updatesOff
            ? "Windows Update is turned off on this PC, and the repair needs it to download clean files. Turn Windows updates back on, then run this again."
            : "Windows couldn't download clean files for the repair. Check the internet connection, run Reset Windows Update, then run this again. If it still fails, repair Windows from Settings > System > Recovery.");
    }

    public static Outcome? OldUpdates(StepResult r) => unchecked((uint)r.Code) switch
    {
        3010 => Outcome.Good("The old update files are removed. Restart the PC to finish."),
        0x800F0806 => Outcome.Bad("Windows is waiting for a restart from an earlier update. Restart the PC, then run this again."),
        _ => null,
    };

    // ------------------------------------------------------------------ SFC
    public sealed record SfcReading(bool Finished, int Repaired, List<string> Damaged, bool NeedsRestart);

    static readonly Regex Quoted = new("\"([^\"]+)\"", RegexOptions.Compiled);

    /// <summary>Reads SFC's own lines ("[SR]") written since <paramref name="since"/>.</summary>
    public static SfcReading ReadSfc(IEnumerable<string> lines, DateTime since)
    {
        var damaged = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var repaired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool finished = false, restart = false;
        foreach (var line in lines)
        {
            var at = line.IndexOf("[SR] ", StringComparison.Ordinal);
            if (at < 19 || !DateTime.TryParseExact(line[..19], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) || time < since) continue;
            var said = line[(at + 5)..];
            var names = Quoted.Matches(said);
            string Name(bool last) => names.Count == 0 ? said : Path.GetFileName(names[last ? names.Count - 1 : 0].Groups[1].Value);
            if (said.StartsWith("Verify complete") || said.StartsWith("Repair complete")) finished = true;
            else if (said.StartsWith("Cannot repair member file") || said.StartsWith("Cannot verify component files")) damaged[Name(false)] = true;
            else if (said.StartsWith("Unable to repair") || said.StartsWith("Could not reproject corrupted file")) damaged[Name(said.StartsWith("Unable"))] = true;
            else if (said.StartsWith("Repairing file") || said.StartsWith("Repaired file") || said.StartsWith("Repairing corrupted file")) repaired.Add(Name(true));
            if (said.Contains("A reboot is required") || said.Contains("you may need to reboot") || said.Contains("boot critical components being repaired")) restart = true;
        }
        // a file it first couldn't repair and then restored from its backup is fine
        return new(finished, repaired.Count, damaged.Keys.Where(d => !repaired.Contains(d)).ToList(), restart);
    }

    public static Outcome? SystemFiles(StepResult r)
    {
        SfcReading o = new(false, 0, new(), false);
        // the log is written by another Windows service, which can be a moment behind
        for (var i = 0; i < 21 && !o.Finished; i++)
        {
            if (i > 0) Thread.Sleep(250);
            o = ReadSfc(SfcLog(r.Started), r.Started.AddSeconds(-1));
        }
        return SystemFiles(r.Code, o);
    }

    public static Outcome? SystemFiles(int code, SfcReading o)
    {
        if (o.Damaged.Count > 0)
            return Outcome.Bad($"{o.Damaged.Count} system file{(o.Damaged.Count == 1 ? " is" : "s are")} still damaged: {string.Join(", ", o.Damaged.Take(5))}{(o.Damaged.Count > 5 ? "…" : "")}. " +
                               "Run Full system repair, restart, then run this once more.");
        if (o.NeedsRestart) return Outcome.Bad("Some system files can only be replaced while Windows restarts. Restart the PC, then run this once more.");
        if (code != 0 || !o.Finished) return null;
        return Outcome.Good(o.Repaired > 0 ? $"{o.Repaired} damaged system file{(o.Repaired == 1 ? " was" : "s were")} repaired." : "Every system file is intact.");
    }

    static IEnumerable<string> SfcLog(DateTime since)
    {
        var lines = new List<string>();
        try
        {
            var folder = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Logs", "CBS"));
            // Windows starts a new log when this one is full, which can happen halfway through
            foreach (var f in folder.GetFiles("*.log").Where(f => f.LastWriteTime >= since.AddMinutes(-1)).OrderBy(f => f.LastWriteTime))
            {
                using var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(s, Encoding.UTF8);
                while (reader.ReadLine() is { } line) if (line.Contains("[SR]")) lines.Add(line);
            }
        }
        catch (Exception ex) { Log.Error("Reading the system file check's log: " + ex.Message); }
        return lines;
    }

    // ------------------------------------------------------------------ drives
    /// <summary>chkdsk's documented codes: 0 no errors, 1 errors fixed, 2 clean-up only, 3 couldn't check or couldn't fix.</summary>
    public static Outcome? DriveScan(StepResult r) => r.Code switch
    {
        0 or 2 => Outcome.Good("No file system errors on this drive."),
        1 => Outcome.Good("Windows found file system errors and fixed them."),
        < 0 => null,
        _ => Outcome.Bad("Windows found errors it can't fix while running, or couldn't finish the check (details above). Back up anything important, restart so Windows can repair the drive while it starts, then run this again."),
    };

    // ------------------------------------------------------------------ network
    /// <summary>True when an adapter has a real address and a way out (a router).</summary>
    public static bool HasConnection()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Any(n =>
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) return false;
                var ip = n.GetIPProperties();
                return ip.GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any)) &&
                       ip.UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetwork ? !a.Address.ToString().StartsWith("169.254.") : !a.Address.IsIPv6LinkLocal);
            });
        }
        catch (NetworkInformationException) { return false; }
    }

    /// <summary>Unplugged adapters make "renew" report an error even when the one in use is fine, so the result is what counts.</summary>
    public static Outcome? NewAddress(StepResult r)
    {
        for (var i = 0; i < 40; i++) { if (HasConnection()) return Outcome.Good("This PC has an address from the router."); Thread.Sleep(250); }
        return Outcome.Bad("This PC still has no address from a router. Run Diagnose my network to see where it stops.");
    }

    /// <summary>Checks that every adapter that leads to the internet really uses the chosen DNS server.</summary>
    public static Func<StepResult, Outcome?> DnsNow(string server) => _ =>
    {
        try
        {
            var used = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).Select(n => (n.Name, Ip: n.GetIPProperties()))
                .Where(n => n.Ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(System.Net.IPAddress.Any))).ToList();
            if (used.Count == 0) return null;
            var not = used.Where(n => n.Ip.DnsAddresses.All(d => d.ToString() != server)).Select(n => n.Name).ToList();
            return not.Count == 0 ? Outcome.Good("Your connection now uses " + server + ".")
                 : Outcome.Bad($"{string.Join(", ", not)} didn't take the new DNS server. A VPN or security program may be holding it.");
        }
        catch (NetworkInformationException) { return null; }
    };

    /// <summary>Real answers to a ping. "TTL=" is the same in every language; "destination unreachable" doesn't have it.</summary>
    public static int Replies(string output) => Regex.Matches(output, @"\bTTL=\d", RegexOptions.IgnoreCase).Count;

    static bool Connects()
    {
        try { using var c = new TcpClient(); return c.ConnectAsync("1.1.1.1", 443).Wait(3000) && c.Connected; }
        catch (Exception ex) when (ex is AggregateException or SocketException) { return false; }
    }

    public static Outcome? InternetReached(StepResult r) => InternetReached(Replies(r.Output), Connects);
    public static Outcome InternetReached(int replies, Func<bool> connects) =>
        replies >= 4 ? Outcome.Good("The internet answers, and nothing got lost.")
        : replies > 0 ? Outcome.Bad($"The internet answers, but {4 - replies} of 4 tests got lost. Run Diagnose my network to see where.")
        : connects() ? Outcome.Good("The internet works. This network only blocks pings.")
        : Outcome.Bad("The internet doesn't answer. Run Diagnose my network to see where it stops.");

    public static Outcome? NameFound(StepResult r)
    {
        // many websites don't answer pings, so what counts is whether the name could be looked up
        bool found;
        try { found = System.Net.Dns.GetHostAddresses("www.microsoft.com").Length > 0; } catch (SocketException) { found = false; }
        return NameFound(found, Connects);
    }
    public static Outcome NameFound(bool found, Func<bool> connects) =>
        found ? Outcome.Good("Website names are found, so DNS works.")
        : connects() ? Outcome.Bad("The internet works, but website names aren't found: that is a DNS problem. Pick another server under DNS, or run Clear DNS cache.")
        : Outcome.Bad("Website names can't be looked up without internet.");

    // ------------------------------------------------------------------ Windows' desktop, the Store and Gaming Services
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string kind, string? title);

    /// <summary>Done when the taskbar is really back. Started once more if it isn't.</summary>
    public static Outcome? Taskbar(StepResult _)
    {
        for (var i = 0; i < 200; i++)
        {
            if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero) return Outcome.Good("The taskbar and desktop are back.");
            if (i == 100) CommandRunner.Open("explorer.exe");
            Thread.Sleep(100);
        }
        return Outcome.Bad("The taskbar didn't come back. Press Ctrl+Shift+Esc, choose Run new task, type explorer and press Enter.");
    }

    /// <summary>Null when Windows doesn't say.</summary>
    static bool? HasApp(string package) => AppxList.Read()?.Any(p => p.Name.Equals(package, StringComparison.OrdinalIgnoreCase));

    public static Outcome? StoreReset(StepResult _) => StoreReset(HasApp("Microsoft.WindowsStore"));
    public static Outcome? StoreReset(bool? here) => here == false ? Outcome.Bad("The Microsoft Store isn't on this PC, so there was nothing to reset.") : null;

    public static Outcome? GamingGone(StepResult _) => GamingGone(HasApp("Microsoft.GamingServices"));
    public static Outcome? GamingGone(bool? here) => here switch
    {
        false => Outcome.Good("Gaming Services is removed."),
        true => new(TermKind.Warning, "Windows didn't remove Gaming Services. Installing it over the old one instead."),
        _ => null,
    };

    public static Outcome? GamingBack(StepResult r) => GamingBack(HasApp("Microsoft.GamingServices") ?? r.Code == 0);
    public static Outcome? GamingBack(bool? here) => here switch
    {
        true => Outcome.Good("Gaming Services is installed."),
        false => Outcome.Bad("Gaming Services didn't install by itself. Press Get on the Microsoft Store page that opens."),
        _ => null,
    };

    public static Outcome? GamingRunning(StepResult _)
    {
        try { return GamingRunning(Services().TryGetValue("GamingServices", out var s) ? s.State : null); }
        catch (Exception ex) { Log.Error("Service check: " + ex.Message); return null; }
    }
    public static Outcome GamingRunning(string? state) => state switch
    {
        null => new(TermKind.Info, "Gaming Services isn't on this PC. Only Game Pass and Xbox games need it: Reinstall Gaming Services puts it back."),
        "Running" or "Start Pending" => Outcome.Good("Gaming Services is running."),
        _ => Outcome.Bad("Gaming Services doesn't start. Run Reinstall Gaming Services."),
    };

    /// <summary>A report from an earlier time must not be shown as a new one.</summary>
    public static Outcome? BatteryReport(StepResult r)
    {
        var file = new FileInfo(UtilityCatalog.Expand("{temp}\\battery-report.html"));
        return file.Exists && file.LastWriteTime >= r.Started.AddSeconds(-2) ? Outcome.Good("The report is ready.") : Outcome.Bad("Windows didn't make a battery report.");
    }

    // ------------------------------------------------------------------ services
    /// <summary>"Running", "Stopped"… and "Auto", "Manual", "Disabled" for every service; empty when Windows doesn't answer.</summary>
    public static Dictionary<string, (string State, string Start)> Services()
    {
        var all = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        using var search = new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"), new ObjectQuery("SELECT Name, State, StartMode FROM Win32_Service"),
            new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(20) });
        using var found = search.Get();
        foreach (ManagementBaseObject s in found) using (s) all[s["Name"]?.ToString() ?? ""] = (s["State"]?.ToString() ?? "", s["StartMode"]?.ToString() ?? "");
        return all;
    }

    /// <summary>"net start" gives the same code for "already running" and "couldn't start", so the service itself is asked.</summary>
    public static Func<StepResult, Outcome?> Started(string service, string name) => _ =>
    {
        try
        {
            if (!Services().TryGetValue(service, out var s)) return null;
            if (s.State is "Running" or "Start Pending") return Outcome.Good(name + " is running.");
            return s.Start == "Disabled" ? Outcome.Bad(name + " is turned off on this PC, so it can't start. Turn it back on, then run this again.")
                                         : Outcome.Bad(name + " didn't start. Restart the PC, then run this again.");
        }
        catch (Exception ex) { Log.Error("Service check: " + ex.Message); return null; }
    };
}
