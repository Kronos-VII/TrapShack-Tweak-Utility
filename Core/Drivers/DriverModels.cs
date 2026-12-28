using System.IO;
namespace TrapShack.Core.Drivers;

/// <summary>What the scan found out about the PC itself.</summary>
public sealed class PcProfile
{
    public string Maker { get; set; } = "";
    public string Model { get; set; } = "";
    public string BoardMaker { get; set; } = "";
    public string BoardModel { get; set; } = "";
    public string BiosVersion { get; set; } = "";
    public string BiosDate { get; set; } = "";
    public string Cpu { get; set; } = "";
    /// <summary>"AMD", "Intel" or "".</summary>
    public string CpuVendor { get; set; } = "";
    public List<string> Gpus { get; set; } = new();
    public bool IsLaptop { get; set; }
    public bool HasBattery { get; set; }
    public string Windows { get; set; } = "";
    public string WindowsBuild { get; set; } = "";
    public List<DeviceInfo> Devices { get; set; } = new();

    /// <summary>The board name people recognise, e.g. "Gigabyte X870E AORUS ELITE WIFI7".</summary>
    public string BoardName
    {
        get
        {
            var maker = ShortMaker(BoardMaker);
            if (BoardModel.Length == 0) return maker.Length > 0 ? maker + " motherboard" : "Unknown motherboard";
            return BoardModel.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? BoardModel : (maker + " " + BoardModel).Trim();
        }
    }

    /// <summary>
    /// A ready-made PC from a big brand (Dell, HP, Lenovo, Acer...), desktop or laptop. Its drivers and BIOS are customised
    /// for that exact model, so the brand's own update tool handles them, not generic board or chipset packages.
    /// Self-built PCs (ASUS, MSI, Gigabyte, ASRock boards...) are not "OEM" here.
    /// </summary>
    public bool IsOemSystem => IsLaptop || System.Text.RegularExpressions.Regex.IsMatch(Maker,
        @"dell|alienware|hewlett|^hp\b|lenovo|acer|medion|fujitsu|samsung|^lg|microsoft|huawei|honor|dynabook|toshiba|packard bell|xiaomi|framework|panasonic|getac",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public string PcName => IsOemSystem ? (ShortMaker(Maker) + " " + Model).Trim() : BoardName;

    /// <summary>"Gigabyte Technology Co., Ltd." → "Gigabyte", "ASUSTeK COMPUTER INC." → "ASUS", "Micro-Star International Co., Ltd" → "MSI".</summary>
    public static string ShortMaker(string maker)
    {
        var m = maker.Trim();
        if (m.Length == 0) return "";
        if (m.Contains("gigabyte", StringComparison.OrdinalIgnoreCase)) return "Gigabyte";
        if (m.Contains("asus", StringComparison.OrdinalIgnoreCase)) return "ASUS";
        if (m.Contains("micro-star", StringComparison.OrdinalIgnoreCase) || m.Equals("msi", StringComparison.OrdinalIgnoreCase)) return "MSI";
        if (m.Contains("asrock", StringComparison.OrdinalIgnoreCase)) return "ASRock";
        if (m.Contains("lenovo", StringComparison.OrdinalIgnoreCase)) return "Lenovo";
        if (m.Contains("dell", StringComparison.OrdinalIgnoreCase)) return "Dell";
        if (m.Contains("hewlett", StringComparison.OrdinalIgnoreCase) || m.Equals("hp", StringComparison.OrdinalIgnoreCase)) return "HP";
        if (m.Contains("acer", StringComparison.OrdinalIgnoreCase)) return "Acer";
        if (m.Contains("razer", StringComparison.OrdinalIgnoreCase)) return "Razer";
        if (m.Contains("samsung", StringComparison.OrdinalIgnoreCase)) return "Samsung";
        if (m.Contains("microsoft", StringComparison.OrdinalIgnoreCase)) return "Microsoft";
        if (m.Contains("biostar", StringComparison.OrdinalIgnoreCase)) return "Biostar";
        foreach (var cut in new[] { " Co.", " Corporation", " Inc", " Ltd", " Technology", "," })
        {
            var i = m.IndexOf(cut, StringComparison.OrdinalIgnoreCase);
            if (i > 0) m = m[..i];
        }
        return m.Trim();
    }
}

/// <summary>One device Windows knows about, with the driver it has now.</summary>
public sealed class DeviceInfo
{
    public string InstanceId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Class { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public List<string> HardwareIds { get; set; } = new();
    public List<string> CompatibleIds { get; set; } = new();
    public string DriverVersion { get; set; } = "";
    public DateTime? DriverDate { get; set; }
    public string DriverProvider { get; set; } = "";
    public string InfName { get; set; } = "";
    /// <summary>Device Manager's problem code (0 = working, 28 = no driver installed).</summary>
    public int ProblemCode { get; set; }

    public bool HasDriver => DriverVersion.Length > 0 || InfName.Length > 0;
    public bool IsGpuVendorDevice => AllIds.Any(i => i.Contains("VEN_10DE", StringComparison.OrdinalIgnoreCase)    // NVIDIA
                                                  || i.Contains("VEN_1002", StringComparison.OrdinalIgnoreCase));  // AMD graphics (AMD chipset is VEN_1022)
    public IEnumerable<string> AllIds => HardwareIds.Concat(CompatibleIds).Append(InstanceId);
}

public enum OfferSource { WindowsUpdate, AmdChipset }

/// <summary>A verified driver that is newer than what the device has now.</summary>
public sealed class DriverOffer
{
    public string Id { get; set; } = "";
    public OfferSource Source { get; set; }
    public string DeviceName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Provider { get; set; } = "";
    public string CurrentVersion { get; set; } = "";
    public DateTime? CurrentDate { get; set; }
    public string NewVersion { get; set; } = "";
    public DateTime? NewDate { get; set; }
    public bool IsMissingDriver { get; set; }
    public long SizeBytes { get; set; }
    /// <summary>Who vouches for it: "Microsoft verified" or "Signed by AMD".</summary>
    public string VerifiedBy { get; set; } = "";
    /// <summary>The device's current third-party driver package (oemNN.inf), backed up before installing.</summary>
    public string InfToBackup { get; set; } = "";
    /// <summary>The Windows Update object (COM). Only touched on background threads.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public object? WuUpdate { get; set; }
    public string WuUpdateId { get; set; } = "";
    public string DownloadUrl { get; set; } = "";
    /// <summary>What the maker says about this driver, and a link to its notes (https only).</summary>
    public string Description { get; set; } = "";
    public string InfoUrl { get; set; } = "";
    /// <summary>Stable id for "Ignore": the device, whatever version comes next.</summary>
    public string IgnoreKey => "driver:" + Id;
}

public enum ToolKind { Graphics, Chipset, Motherboard, Laptop, Peripheral }

/// <summary>Something that is updated by its maker's own app or page instead of by TrapShack.</summary>
public sealed class MakerTool
{
    public ToolKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string Detail { get; set; } = "";
    public string AppName { get; set; } = "";
    public AppLocation? App { get; set; }
    /// <summary>Official page: the app's download page when it isn't installed, or the support page for the exact model.</summary>
    public string Url { get; set; } = "";
    public string UrlLabel { get; set; } = "";
    /// <summary>Stable id for "Ignore" (kind + name).</summary>
    public string Key => $"{Kind}:{Title}";
    /// <summary>Something you need to do: the maker's app for this hardware isn't installed.</summary>
    public bool NeedsApp => App == null && AppName.Length > 0;
}

/// <summary>Your choices that last between runs: hardware whose app you chose not to install.</summary>
public static class DriverPrefs
{
    static string FilePath => Path.Combine(Log.Dir, "Drivers", "ignored.txt");
    static HashSet<string>? _ignored;

    public static HashSet<string> Ignored
    {
        get
        {
            if (_ignored != null) return _ignored;
            _ignored = new(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(FilePath)) foreach (var l in File.ReadAllLines(FilePath)) if (l.Trim().Length > 0) _ignored.Add(l.Trim()); }
            catch (Exception ex) { Log.Error("[Drivers] Couldn't read ignored list: " + ex.Message); }
            return _ignored;
        }
    }

    public static void SetIgnored(string key, bool ignored)
    {
        if (ignored) Ignored.Add(key); else Ignored.Remove(key);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, Ignored.OrderBy(x => x));
        }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't save ignored list: " + ex.Message); }
    }
}

public sealed class ScanResult
{
    public PcProfile Pc { get; set; } = new();
    public List<DriverOffer> Offers { get; set; } = new();
    [System.Text.Json.Serialization.JsonIgnore] public List<MakerTool> Tools { get; set; } = new();
    public List<DeviceInfo> UpToDate { get; set; } = new();
    /// <summary>Things worth knowing (a policy blocking Windows Update drivers, no internet, a restart pending...).</summary>
    public List<string> Notes { get; set; } = new();
    public bool WindowsUpdateOk { get; set; }
    /// <summary>The "no drivers from Windows Update" policy is on and wasn't lifted for this scan.</summary>
    public bool PolicyBlocked { get; set; }
    /// <summary>The policy was lifted for this scan (so installs must lift it too).</summary>
    public bool PolicyLifted { get; set; }
    public DateTime ScannedAt { get; set; } = DateTime.Now;
}

/// <summary>
/// The last scan, kept between runs so the Drivers page opens with it instead of scanning again. It is only for showing:
/// nothing is ever installed from it (the page scans again first), and the maker apps are looked up fresh.
/// </summary>
public static class LastScan
{
    static string FilePath => Path.Combine(Log.Dir, "Drivers", "last-scan.json");
    static readonly System.Text.Json.JsonSerializerOptions Options = new() { IgnoreReadOnlyProperties = true };

    public static string ToJson(ScanResult r) => System.Text.Json.JsonSerializer.Serialize(r, Options);
    public static ScanResult? FromJson(string json) => System.Text.Json.JsonSerializer.Deserialize<ScanResult>(json, Options);

    public static void Save(ScanResult r)
    {
        if (!r.WindowsUpdateOk || r.PolicyBlocked) return;   // half a scan isn't worth remembering
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            SafeFile.Write(FilePath, ToJson(r));
        }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't save the last scan: " + ex.Message); }
    }

    /// <summary>
    /// Takes out what has been installed since, by another program or after a restart: the device's driver changed and what
    /// was offered is no longer newer. Returns how many went.
    /// </summary>
    public static int DropInstalled(ScanResult last, PcProfile now)
    {
        var done = last.Offers.Where(o => now.Devices.FirstOrDefault(d => d.InstanceId.Equals(o.Id, StringComparison.OrdinalIgnoreCase)) is { DriverVersion.Length: > 0 } d
            && d.DriverVersion != o.CurrentVersion && !DriverVersion.IsNewer(o.NewDate, o.NewVersion, d.DriverDate, d.DriverVersion, DriverVersion.SameProvider(o.Provider, d.DriverProvider))).ToList();
        foreach (var o in done) last.Offers.Remove(o);
        return done.Count;
    }

    public static ScanResult? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var r = FromJson(SafeFile.Read(FilePath));
            // another Windows build has other drivers, so an old list would be wrong
            if (r == null || !r.Pc.WindowsBuild.StartsWith(Environment.OSVersion.Version.Build.ToString())) return null;
            AppFinder.Prime();
            r.Tools = DriverScanner.MakerTools(r.Pc);
            return r;
        }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't read the last scan: " + ex.Message); return null; }
    }
}
