using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// "Diagnose my PC": reads what Windows itself recorded about its health (drives, crashes, hardware errors, devices,
/// updates, services, system files) and says what is wrong and which tool fixes it. Nothing is changed.
/// </summary>
public static class PcDiagnosis
{
    const int Days = 30;
    const string FullRepair = "Run Full system repair.";

    static readonly Func<string, DateTime> Always = _ => DateTime.MinValue;

    public static readonly DiagnosisPart[] Parts = Build(Always);

    /// <summary>The checks. <paramref name="since"/> gives, for each problem's key, when it was last marked as solved: older log entries don't count.</summary>
    public static DiagnosisPart[] Build(Func<string, DateTime> since) => new DiagnosisPart?[]
    {
        new("Drives", _ => Drives(since)),
        new("Free space", _ => Space(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => (d.Name.TrimEnd('\\'), d.AvailableFreeSpace, d.TotalSize)).ToList(), Environment.GetEnvironmentVariable("SystemDrive") ?? "C:", LeftToClean())),
        new("Crashes", _ => Crashes(since)),
        new("Hardware errors", _ => Hardware(since)),
        new("Devices and drivers", _ => Devices()),
        new("Full speed", _ => FullSpeed.Look()),
        new("Windows Update", _ => Updates(since)),
        new("Windows services", _ => Services(RepairVerdict.Services())),
        new("Harmful tweaks", _ => Tweaks()),
        new("Protection", _ => Protection()),
        new("Windows image", _ => Image()),
        SystemInfo.Current is { IsLaptop: true, IsVirtualMachine: false } ? new("Battery", _ => BatteryHealth.Judge(BatteryHealth.Read())) : null,
    }.OfType<DiagnosisPart>().ToArray();

    // ------------------------------------------------------------------ reading
    internal static List<ManagementBaseObject> Ask(string scope, string query)
    {
        using var search = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(query), new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(25) });
        using var found = search.Get();
        return found.Cast<ManagementBaseObject>().ToList();
    }

    public readonly record struct Logged(int Id, DateTime At, List<object?> Values)
    {
        public string Text(int i) => i < Values.Count ? Values[i]?.ToString() ?? "" : "";
        public long Number(int i) { try { return i < Values.Count ? Convert.ToInt64(Values[i], CultureInfo.InvariantCulture) : 0; } catch { return 0; } }
    }

    internal static List<Logged> Events(string log, string provider, int days, params int[] ids)
    {
        var ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
        var query = $"*[System[Provider[@Name='{provider}'] and ({string.Join(" or ", ids.Select(i => "EventID=" + i))}) and TimeCreated[timediff(@SystemTime) <= {ms}]]]";
        var list = new List<Logged>();
        using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, query) { ReverseDirection = true });
        while (list.Count < 2000 && reader.ReadEvent() is { } e)
            using (e) list.Add(new(e.Id, e.TimeCreated ?? DateTime.MinValue, e.Properties.Select(p => (object?)p.Value).ToList()));
        return list;
    }

    static string Times(int n) => n == 1 ? "once" : n == 2 ? "twice" : n.ToString("N0") + " times";
    static string Last(IEnumerable<Logged> e) { var at = e.Max(x => x.At); return $"Last: {at:d MMM}, {at:t}."; }

    // ------------------------------------------------------------------ drives
    static List<Found> Drives(Func<string, DateTime> since)
    {
        var found = new List<Found>();
        var disks = Ask(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName, HealthStatus FROM MSFT_PhysicalDisk");
        foreach (var d in disks)
        {
            var name = d["FriendlyName"]?.ToString()?.Trim() ?? "Drive";
            if (Convert.ToInt32(d["HealthStatus"] ?? 5) is 1 or 2)
                found.Add(Found.Problem($"{name} reports that it is failing", "Windows reads this from the drive itself.", "Back up everything on this drive now, then replace it. No software can repair this.") with { Key = "drive:" + name, Do = Backup, Serious = true });
        }
        try
        {
            foreach (var c in Ask(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, Wear FROM MSFT_StorageReliabilityCounter"))
                if (c["Wear"] is { } w && Convert.ToInt32(w) is >= 90 and <= 100 and var wear)
                    found.Add(Found.Note($"{disks.FirstOrDefault(d => d["DeviceId"]?.ToString() == c["DeviceId"]?.ToString())?["FriendlyName"] ?? "An SSD"} has used {wear}% of its rated life", "It can keep working for a long time, but it is wearing out.", "Keep a backup and plan to replace it.") with { Key = "wear:" + c["DeviceId"] });
        }
        catch (ManagementException) { }   // not every drive reports its wear

        foreach (var v in Ask(@"root\Microsoft\Windows\Storage", "SELECT DriveLetter, HealthStatus, FileSystem, DriveType FROM MSFT_Volume WHERE DriveType = 3"))
        {
            // small boot partitions without a letter are often marked by mistake, so only drives you can open count
            var letter = Convert.ToUInt16(v["DriveLetter"] ?? 0);
            if (letter == 0 || v["FileSystem"]?.ToString() != "NTFS" || Convert.ToInt32(v["HealthStatus"] ?? 0) is not (1 or 2 or 3)) continue;
            found.Add(Found.Problem($"Windows marked drive {(char)letter}: as needing a file system repair", null, CheckDrive(((char)letter) + ":")) with { Key = "volume:" + (char)letter, Do = IsSystem((char)letter + ":") ? FixAction.Tool("chkdsk") : FixAction.Open("shell:MyComputerFolder", "Open") });
        }

        var disk = Events("System", "disk", Days, 7, 11, 51, 52, 153);
        var bad = disk.Where(e => e.Id is 7 or 52 && e.At > since("disk:bad")).ToList();
        if (bad.Count > 0) found.Add(Found.Problem($"A drive reported bad blocks or a coming failure {Times(bad.Count)} in the last {Days} days", $"{bad[0].Text(0)}. {Last(bad)}", "Back up now. If it is a USB drive, try another cable or port first. Otherwise replace the drive.") with { Key = "disk:bad", Do = Backup, Logged = true, Serious = true });
        var slow = disk.Where(e => e.Id is 11 or 51 or 153).ToList();
        foreach (var p in new[] { "stornvme", "storahci" }) slow.AddRange(Events("System", p, Days, 129));
        slow.RemoveAll(e => e.At <= since("disk:slow"));
        if (slow.Count >= 3) found.Add(Found.Note($"A drive had to retry or reset {Times(slow.Count)} in the last {Days} days", $"This causes short freezes. {Last(slow)}", "Check the drive's cable or slot and update its firmware. A USB drive that was unplugged early also causes this.") with { Key = "disk:slow", Logged = true });
        var ntfs = Events("System", "Ntfs", Days, 55).Concat(Events("System", "Microsoft-Windows-Ntfs", Days, 55)).Where(e => e.At > since("disk:ntfs")).ToList();
        if (ntfs.Count > 0) found.Add(Found.Problem($"Windows found file system damage {Times(ntfs.Count)} in the last {Days} days", Last(ntfs), "Run Check the system drive. For another drive: right-click it, Properties, Tools, Check.") with { Key = "disk:ntfs", Do = FixAction.Tool("chkdsk"), Logged = true });

        if (found.Count == 0) found.Add(disks.Count == 0 ? new(FoundLevel.Unknown, "Windows doesn't report the health of this PC's drives") : Found.Good(disks.Count == 1 ? "The drive reports good health" : disks.Count == 2 ? "Both drives report good health" : $"All {disks.Count} drives report good health"));
        return found;
    }

    static readonly FixAction Backup = FixAction.Open("ms-settings:backup", "Back up");

    static bool IsSystem(string drive) => drive.Equals(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:", StringComparison.OrdinalIgnoreCase);

    static string CheckDrive(string drive) => "Back up anything important, then " + (IsSystem(drive)
        ? "run Check the system drive and restart." : $"right-click {drive} in File Explorer, Properties, Tools, Check.");

    /// <summary>What PC Cleaner could still free, as it last measured it. Below 0: it hasn't looked yet.</summary>
    public static Func<long> LeftToClean { get; set; } = () => -1;

    /// <param name="toClean">What PC Cleaner could still free, or below 0. With little left, cleaning isn't the advice: removing something big is.</param>
    public static List<Found> Space(List<(string Name, long Free, long Size)> drives, string system, long toClean = -1)
    {
        const long GB = 1L << 30;
        var cleaned = toClean is >= 0 and < GB;
        var go = cleaned ? FixAction.Page("apps:uninstall", "Open Uninstall") : FixAction.Page("cleaner", "Open PC Cleaner");
        var found = new List<Found>();
        foreach (var (name, free, size) in drives)
        {
            var isSystem = name.Equals(system, StringComparison.OrdinalIgnoreCase);
            if (isSystem && free < 10 * GB) found.Add(Found.Problem($"Only {CleanScan.Format(free)} free on {name}", "Windows needs room for updates and the page file. This full, updates fail and the PC slows down.", cleaned ? "There is little left to clean. Uninstall a program or game you don't use, or move something big to another drive." : "Run the PC Cleaner, then move or uninstall something big.") with { Key = "space:" + name, Do = go });
            else if (isSystem && free < 20 * GB) found.Add(Found.Note($"{CleanScan.Format(free)} free on {name}", "Big Windows updates can need about 20 GB.", cleaned ? "There is little left to clean. Uninstall a program or game you don't use, or move something big to another drive." : "Run the PC Cleaner.") with { Key = "space:" + name, Do = go });
            else if (!isSystem && size > 32 * GB && free < size / 50) found.Add(Found.Note($"{name} is almost full ({CleanScan.Format(free)} free)") with { Key = "space:" + name });
        }
        if (found.Count == 0) found.Add(Found.Good("Enough free space"));
        return found;
    }

    // ------------------------------------------------------------------ crashes
    /// <summary>What a stop code usually points at. Only well-known codes; anything else is shown as its number.</summary>
    public static (string What, string Fix) StopCode(long code) => code switch
    {
        0x124 or 0x101 => ("the processor or another part of the hardware", "Turn off any overclock or undervolt (EXPO and XMP too) and check temperatures. If it continues, test the power supply and processor."),
        0x1A or 0x4E or 0x50 or 0x109 or 0x12B => ("the memory (RAM), sometimes a driver", "Run the Memory test. If it finds errors, turn off EXPO or XMP and test again."),
        0x116 or 0x117 or 0x119 or 0x113 or 0x10E or 0x141 => ("the graphics card or its driver", "Update the graphics driver on the Drivers page and turn off any graphics overclock."),
        0x9F or 0xD1 or 0x0A or 0x3B or 0x1E or 0x7E or 0xC2 or 0xC4 or 0x139 or 0x133 or 0xC5 => ("a driver", "Update drivers on the Drivers page, starting with whatever you installed last."),
        0x7A or 0x77 or 0x24 or 0x7B or 0xF4 or 0xED or 0x154 => ("the system drive", "Back up, then run Check the system drive."),
        0xEF or 0xC000021A => ("damaged Windows files or a program that broke a core part of Windows", FullRepair),
        _ => ("something Windows doesn't name", "Update drivers, then run Full system repair. Reliability history shows what changed that day."),
    };

    /// <summary>"0x0000009f (0x…, …)" → 0x9F.</summary>
    public static long ParseStopCode(string text)
    {
        var m = Regex.Match(text, "0x([0-9a-fA-F]+)");
        return m.Success && long.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }

    /// <summary>Every blue screen once. Windows usually writes one down twice; the second record only counts when the first is missing.</summary>
    public static List<(long Code, DateTime At)> Stops(List<Logged> blue, List<Logged> power)
    {
        var stops = blue.Select(e => (Code: ParseStopCode(e.Text(0)), e.At)).Where(s => s.Code != 0).ToList();
        foreach (var e in power.Where(e => e.Number(0) != 0))
            if (stops.All(s => Math.Abs((s.At - e.At).TotalMinutes) > 10)) stops.Add((e.Number(0), e.At));
        return stops;
    }

    static List<Found> Crashes(Func<string, DateTime> since) => Crashes(
        Events("System", "Microsoft-Windows-WER-SystemErrorReporting", Days, 1001),
        Events("System", "Microsoft-Windows-Kernel-Power", Days, 41),
        Events("System", "Display", Days, 4101),
        Events("Application", "Application Error", 14, 1000), since);

    public static List<Found> Crashes(List<Logged> blue, List<Logged> power, List<Logged> display, List<Logged> apps, Func<string, DateTime>? since = null)
    {
        since ??= Always;
        var found = new List<Found>();
        var stops = Stops(blue, power);
        foreach (var g in stops.Where(s => s.At > since(StopKey(s.Code))).GroupBy(s => s.Code).OrderByDescending(g => g.Count()).Take(4))
        {
            var (what, fix) = StopCode(g.Key);
            found.Add(Found.Problem($"Blue screen {Times(g.Count())} in the last {Days} days (code 0x{g.Key:X})", $"This usually points at {what}. Last: {g.Max(x => x.At):d MMM}, {g.Max(x => x.At):t}.", fix) with { Key = StopKey(g.Key), Do = StopFix(g.Key), Logged = true });
        }
        var cut = power.Where(e => e.Number(0) == 0 && e.At > since("power")).ToList();
        if (cut.Count > 0)
        {
            var held = cut.Count(e => e.Number(6) != 0);
            var detail = held == cut.Count ? "The power button was held down each time, so the PC was probably frozen." : "The power went out, the PC froze and was switched off, or the power supply gave way.";
            var fix = "If you didn't do this yourself, check temperatures, the power supply and any overclock.";
            found.Add((cut.Count >= 3 ? Found.Problem($"The PC went off without shutting down {Times(cut.Count)} in the last {Days} days", $"{detail} {Last(cut)}", fix)
                                     : Found.Note($"The PC went off without shutting down {Times(cut.Count)} in the last {Days} days", $"{detail} {Last(cut)}", cut.Count == 1 ? null : fix)) with { Key = "power", Do = cut.Count >= 3 ? FixAction.Page("temps", "Open Temperatures") : null, Logged = true });
        }
        display = display.Where(e => e.At > since("display")).ToList();
        if (display.Count > 0)
            found.Add(new(display.Count >= 3 ? FoundLevel.Problem : FoundLevel.Note, $"The graphics driver stopped and recovered {Times(display.Count)} in the last {Days} days", Last(display), "Update the graphics driver on the Drivers page and turn off any graphics overclock.") { Key = "display", Do = FixAction.Page("drivers", "Open Drivers"), Logged = true });
        foreach (var g in apps.Where(a => a.At > since(AppKey(a.Text(0)))).GroupBy(a => a.Text(0), StringComparer.OrdinalIgnoreCase).Where(g => g.Key.Length > 0 && g.Count() >= 5).OrderByDescending(g => g.Count()).Take(3))
            found.Add(Found.Note($"{g.Key} crashed {Times(g.Count())} in the last 14 days", Last(g), "Update or reinstall that program.") with { Key = AppKey(g.Key), Do = FixAction.Page("apps:updates", "Open app updates"), Logged = true });
        if (found.Count == 0) found.Add(Found.Good($"No blue screens or sudden shutdowns in the last {Days} days"));
        return found;
    }

    static string StopKey(long code) => $"stop:0x{code:X}";
    static string AppKey(string app) => "app:" + app.ToLowerInvariant();

    /// <summary>The first thing to try for a blue screen, matching the words in <see cref="StopCode"/>.</summary>
    static FixAction StopFix(long code)
    {
        var (_, fix) = StopCode(code);
        return fix.Contains("Memory test") ? FixAction.Tool("open-memtest") : fix.Contains("Check the system drive") ? FixAction.Tool("chkdsk")
             : fix.StartsWith("Run Full") ? FixAction.Tool("repair-system") : fix.StartsWith("Turn off") ? FixAction.Page("temps", "Open Temperatures") : FixAction.Page("drivers", "Open Drivers");
    }

    static List<Found> Hardware(Func<string, DateTime> since) => Hardware(
        Events("System", "Microsoft-Windows-WHEA-Logger", Days, 1, 17, 18, 19, 20, 46, 47),
        Events("System", "Microsoft-Windows-MemoryDiagnostics-Results", 90, 1101, 1102, 1201, 1202), since);

    public static List<Found> Hardware(List<Logged> whea, List<Logged> memory, Func<string, DateTime>? since = null)
    {
        since ??= Always;
        var found = new List<Found>();
        var fatal = whea.Where(e => e.Id is 1 or 18 or 20 or 46 && e.At > since("whea:fatal")).ToList();
        if (fatal.Count > 0) found.Add(Found.Problem($"The hardware reported a serious error {Times(fatal.Count)} in the last {Days} days",
            (fatal.Any(e => e.Id == 46) ? "It came from the memory. " : fatal.Any(e => e.Id is 18 or 20) ? "It came from the processor. " : "") + Last(fatal),
            "Turn off any overclock or undervolt (EXPO and XMP too), check temperatures, then run the Memory test.") with { Key = "whea:fatal", Do = FixAction.Tool("open-memtest"), Logged = true });
        var mild = whea.Where(e => e.Id is 17 or 19 or 47 && e.At > since("whea:mild")).ToList();
        if (mild.Count > 0) found.Add(Found.Note($"The hardware corrected a small error {Times(mild.Count)} in the last {Days} days",
            (mild.Any(e => e.Id is 19 or 47) ? "It came from the processor or memory, often an overclock that isn't fully stable. " : "It came from a PCI Express device such as the graphics card or an SSD. ") + Last(mild),
            mild.Any(e => e.Id is 19 or 47) ? "Ease off any overclock, undervolt, EXPO or XMP." : "Usually harmless. If you also get freezes, reseat the card and update the BIOS.") with { Key = "whea:mild", Logged = true });
        var test = memory.OrderByDescending(e => e.At).FirstOrDefault();
        if (test.Id is 1102 or 1202) found.Add(Found.Problem("The last memory test found faulty RAM", $"Tested {test.At:d MMM}.", "Turn off EXPO or XMP and test again. If it still fails, replace the memory.") with { Key = "memory", Do = FixAction.Tool("open-memtest"), Serious = true });
        if (found.Count == 0) found.Add(Found.Good(test.Id is 1101 or 1201 ? "No hardware errors, and the last memory test passed" : $"No hardware errors in the last {Days} days"));
        return found;
    }

    // ------------------------------------------------------------------ devices
    static List<Found> Devices() => Devices(Ask(@"root\cimv2", "SELECT Name, ConfigManagerErrorCode, Present FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
        .Where(d => d["Present"] is not false).Select(d => (d["Name"]?.ToString() ?? "Unknown device", Convert.ToInt32(d["ConfigManagerErrorCode"]))).ToList());

    public static List<Found> Devices(List<(string Name, int Code)> devices)
    {
        var found = new List<Found>();
        foreach (var (name, code) in devices)
        {
            if (code is 45 or 47) continue;   // unplugged, or ready to be
            if (code is 22 or 32) { found.Add(Found.Note($"{name} is turned off", code == 22 ? "It was disabled in Device Manager." : "Its driver is set not to start.", "Fine if you turned it off on purpose. Otherwise turn it on in Device Manager.") with { Key = "device-off:" + name, Do = FixAction.Open("devmgmt.msc", "Open") }); continue; }
            if (code == 14) { found.Add(Found.Note($"{name} needs a restart to work", null, "Restart the PC.") with { Key = "device-restart:" + name }); continue; }
            var (why, fix) = code switch
            {
                28 or 1 or 18 => ("It has no driver.", "Install its driver from the Drivers page."),
                43 => ("The device reported a fault.", "Unplug it or shut the PC down fully, then try again. If it stays, reinstall its driver from the Drivers page."),
                52 => ("Its driver isn't properly signed, so Windows blocked it.", "Install the maker's own driver from the Drivers page."),
                48 => ("Windows blocked its driver because it causes trouble.", "Install a newer driver from the Drivers page."),
                12 => ("It clashes with another device.", "Try another slot or port, and update the BIOS."),
                _ => ("It couldn't start.", "Reinstall its driver from the Drivers page."),
            };
            found.Add(Found.Problem($"{name} isn't working (code {code})", why, fix) with { Key = "device:" + name, Do = code == 12 ? null : FixAction.Page("drivers", "Open Drivers") });
        }
        if (found.Count == 0) found.Add(Found.Good("Every device is working"));
        return found;
    }

    // ------------------------------------------------------------------ updates
    static List<Found> Updates(Func<string, DateTime> since)
    {
        bool Key(string path) => RegUtil.KeyExists(RegistryHive.LocalMachine, path);
        return Updates(Events("System", "Microsoft-Windows-WindowsUpdateClient", Days, 19, 20),
            RegUtil.ReadInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\wuauserv", "Start") == 4,
            Key(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") || Key(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"), since);
    }

    /// <summary>Store apps and the virus lists that arrive several times a day: not worth a line in the history.</summary>
    public static bool IsRoutine(string update) => StoreApp.IsMatch(update) || update.Contains("KB2267602");

    static readonly Regex StoreApp = new(@"^9[A-Z0-9]{11}-", RegexOptions.Compiled);

    public static List<Found> Updates(List<Logged> log, bool turnedOff, bool restart, Func<string, DateTime>? since = null)
    {
        since ??= Always;
        var found = new List<Found>();
        if (turnedOff) found.Add(Found.Note("Windows Update is turned off", "This PC gets no security fixes, and repairs can't download clean files.", "Fine if you chose this. Otherwise turn updates back on in the Tweaks page.") with { Key = "updates-off", Do = FixAction.Page("updates", "Open setting") });
        var worked = log.Where(e => e.Id == 19).GroupBy(e => e.Text(0)).ToDictionary(g => g.Key, g => g.Max(e => e.At));
        // Store apps that were open at the time fail and simply try again later
        var failed = log.Where(e => e.Id == 20 && e.At > since("update:" + e.Text(1)) && !StoreApp.IsMatch(e.Text(1)) && !(worked.TryGetValue(e.Text(1), out var ok) && ok > e.At)).GroupBy(e => e.Text(1)).ToList();
        foreach (var g in failed.Take(4))
            found.Add(Found.Problem($"An update keeps failing: {g.Key}", $"Tried {Times(g.Count())}, error 0x{(uint)g.First().Number(0):X8}.", "Restart and check for updates again. If it still fails, run Reset Windows Update, then Full system repair.") with { Key = "update:" + g.Key, Do = FixAction.Tool("wu-reset"), Logged = true });
        if (restart) found.Add(Found.Note("Windows is waiting for a restart to finish an update or repair", null, "Restart the PC.") with { Key = "restart" });
        if (found.Count == 0) found.Add(Found.Good("No failed updates"));
        return found;
    }

    // ------------------------------------------------------------------ services and tweaks
    static readonly (string Name, string Display)[] AlwaysRunning =
    {
        ("CryptSvc", "Cryptographic Services"), ("Audiosrv", "Windows Audio"), ("AudioEndpointBuilder", "Windows Audio Endpoint Builder"), ("Dnscache", "DNS Client"),
        ("Dhcp", "DHCP Client"), ("nsi", "Network Store Interface"), ("mpssvc", "Windows Defender Firewall"), ("BFE", "Base Filtering Engine"), ("EventLog", "Windows Event Log"),
        ("Schedule", "Task Scheduler"), ("Winmgmt", "Windows Management Instrumentation"), ("Power", "Power"), ("ProfSvc", "User Profile Service"),
    };

    public static List<Found> Services(Dictionary<string, (string State, string Start)> services)
    {
        if (services.Count == 0) throw new InvalidOperationException("Windows didn't list its services.");
        // ones switched off are the harmful tweaks check's job; these should be running and aren't
        var stopped = AlwaysRunning.Where(s => services.TryGetValue(s.Name, out var now) && now.Start == "Auto" && now.State is not ("Running" or "Start Pending")).Select(s => s.Display).ToList();
        return new() { stopped.Count == 0 ? Found.Good("The services Windows needs are running")
            : Found.Problem($"Not running although {(stopped.Count == 1 ? "it" : "they")} should be: {string.Join(", ", stopped)}", null, "Restart the PC. If it stays stopped, run Full system repair.") with { Key = "services", Do = FixAction.Tool("repair-system") } };
    }

    static List<Found> Tweaks()
    {
        var bad = TweakDoctor.Scan();
        return new() { bad.Count == 0 ? Found.Good("No harmful tweaks from other tools")
            : Found.Problem($"{bad.Count} harmful change{(bad.Count == 1 ? "" : "s")} made by other tools or guides", string.Join("; ", bad.Take(5).Select(b => b.Title)) + (bad.Count > 5 ? "…" : ""), "Run Repair harmful tweaks.") with { Key = "tweaks", Do = FixAction.Tool("repair-tweaks") } };
    }

    // ------------------------------------------------------------------ protection
    [DllImport("wscapi.dll")] static extern int WscGetSecurityProviderHealth(uint providers, out int health);

    static List<Found> Protection()
    {
        var found = new List<Found>();
        void Ask(uint provider, string bad, string fix)
        {
            var hr = WscGetSecurityProviderHealth(provider, out var health);
            if (hr != 0) throw new InvalidOperationException("Windows' Security Center isn't running, so it can't say.");
            if (health is 2 or 3) found.Add(Found.Problem(bad, null, fix) with { Key = "protection:" + provider, Do = FixAction.Open("windowsdefender:", "Open"), Serious = true });
        }
        Ask(0x4, "No antivirus is protecting this PC, or it is out of date", "Open Windows Security and turn on or update virus protection.");
        Ask(0x1, "No firewall is on", "Open Windows Security and turn the firewall on.");
        if (found.Count == 0) found.Add(Found.Good("Antivirus and firewall are on"));
        return found;
    }

    // ------------------------------------------------------------------ system files
    static List<Found> Image()
    {
        var r = Shell.Run("DISM.exe", "/Online /English /Cleanup-Image /CheckHealth", 120_000);
        return Image(r.ExitCode, r.Output);
    }

    /// <summary>For both the quick look at Windows' own damage mark and the full scan.</summary>
    public static List<Found> Image(int code, string output)
    {
        if (code == 0 && output.Contains("No component store corruption detected", StringComparison.OrdinalIgnoreCase)) return new() { Found.Good("Windows' own files are healthy") };
        if (output.Contains("component store is repairable", StringComparison.OrdinalIgnoreCase)) return new() { Found.Problem("Windows' own files are damaged", "Windows can repair them.", FullRepair) with { Key = "image", Do = FixAction.Tool("repair-system") } };
        if (output.Contains("component store cannot be repaired", StringComparison.OrdinalIgnoreCase)) return new() { Found.Problem("Windows' own files are badly damaged", null, FullRepair + " If that fails, repair Windows from Settings > System > Recovery. Your files and apps stay.") with { Key = "image", Do = FixAction.Tool("repair-system") } };
        throw new InvalidOperationException($"Windows' image tool didn't give a clear answer (code 0x{code:X}).");
    }
}
