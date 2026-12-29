using System.Text.RegularExpressions;

namespace TrapShack.Core.Drivers;

/// <summary>The whole scan. Reads only: nothing on the PC is changed.</summary>
public static class DriverScanner
{
    /// <summary>Never installed from Windows Update: graphics drivers go through NVIDIA/AMD/Intel, firmware means BIOS.</summary>
    static readonly string[] BlockedClasses = { "Display", "Firmware" };

    /// <summary>Device kinds that are part of Windows itself and only clutter the "up to date" list.</summary>
    static readonly string[] QuietClasses =
    {
        "SoftwareDevice", "SoftwareComponent", "Volume", "VolumeSnapshot", "LegacyDriver", "Computer", "Processor", "PrintQueue",
        "WPD", "SmartCardFilter", "Infrared", "AudioEndpoint", "DiskDrive", "HIDClass", "Keyboard", "Mouse", "Monitor", "Ports", "UCM",
        "Display", "Firmware", "MidiEndpoint", "NetService", "NetClient", "NetTrans",
    };

    /// <summary>The makers' own apps and pages for this PC's graphics, chipset, board and gear.</summary>
    public static List<MakerTool> MakerTools(PcProfile pc) =>
        VendorCatalog.Graphics(pc).Concat(VendorCatalog.Chipset(pc)).Concat(VendorCatalog.Motherboard(pc)).Concat(VendorCatalog.BrandPc(pc))
                     .Concat(VendorCatalog.PeripheralTools(pc)).OrderBy(t => t.Kind).ToList();

    /// <param name="liftPolicy">If the "no drivers from Windows Update" policy is on, it's lifted quietly only while Microsoft is asked, then restored.</param>
    public static async Task<ScanResult> ScanAsync(Action<string> status, CancellationToken ct, bool liftPolicy = true, Action<PcProfile>? read = null)
    {
        var res = new ScanResult();
        status("Reading your hardware");
        // Microsoft takes longest to answer and doesn't need to know the hardware, so it is asked first, beside everything else
        var policyOn = WuDriverPolicy.IsOn();
        var lift = policyOn && liftPolicy;
        var wuTask = Task.Run(() =>
        {
            using (lift ? WuDriverPolicy.Lift() : null)
                return WindowsUpdateDrivers.Search();
        }, ct);
        var appsTask = Task.Run(AppFinder.Prime, ct);
        PcProfile pc;
        try { pc = await Task.Run(PcDetect.Read, ct); }
        catch
        {
            // the scan is over, but the policy has to be back before anything else can start
            try { await wuTask; } catch { }
            throw;
        }
        res.Pc = pc;
        read?.Invoke(pc);

        status("Checking Microsoft's driver catalog");
        // self-built desktops only: laptops and brand PCs get a chipset package made for their model from the brand's tool
        var amdDesktop = pc.CpuVendor == "AMD" && !pc.IsOemSystem;
        var amdTask = amdDesktop ? AmdChipset.LatestAsync(pc, ct) : Task.FromResult<AmdChipset.Latest?>(null);
        await Task.WhenAll(wuTask, amdTask, appsTask);

        var (hits, wuError) = wuTask.Result;
        res.WindowsUpdateOk = wuError == null;
        if (wuError != null) res.Notes.Add(wuError);
        res.PolicyBlocked = policyOn && !lift;
        res.PolicyLifted = lift;
        if (PreFlight.RestartPending())
            res.Notes.Add("Windows is waiting for a restart from an earlier update. Restart when you can.");

        status("Comparing with what you have");
        res.Offers.AddRange(BuildOffers(pc, hits));

        // devices that still need attention after this scan
        var offeredIds = res.Offers.Select(o => o.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var noDriver = pc.Devices.Where(d => d.ProblemCode == 28 && !offeredIds.Contains(d.InstanceId)).Select(d => Label(d)).Distinct().ToList();
        if (noDriver.Count > 0)
            res.Notes.Add($"{noDriver.Count} device{(noDriver.Count == 1 ? " has" : "s have")} no driver and Microsoft has none for {(noDriver.Count == 1 ? "it" : "them")}: " +
                          string.Join(", ", noDriver.Take(5)) + (noDriver.Count > 5 ? "…" : "") + ". The maker's support page (below) will have it.");
        // 22 = turned off on purpose, 24/45 = not plugged in right now: those aren't problems
        var faulty = pc.Devices.Where(d => d.ProblemCode is > 0 and not (22 or 24 or 28 or 45) && !offeredIds.Contains(d.InstanceId)).Select(d => Label(d)).Distinct().ToList();
        if (faulty.Count > 0)
            res.Notes.Add("Device Manager reports a problem with: " + string.Join(", ", faulty.Take(5)) + (faulty.Count > 5 ? "…" : "") +
                          ". A restart or reconnecting it usually fixes this; a driver update below may too.");

        // AMD chipset (desktops)
        if (amdDesktop)
        {
            var installed = AmdChipset.InstalledVersion();
            var latest = amdTask.Result;
            if (latest == null)
                res.Tools.Add(new MakerTool
                {
                    Kind = ToolKind.Chipset, Title = "AMD chipset",
                    Detail = (installed.Length > 0 ? $"You have {installed}. " : "") + "AMD's server couldn't be checked just now, so here's AMD's official page for your chipset.",
                    Url = AmdChipset.SupportPage(pc), UrlLabel = "Open AMD chipset page",
                });
            else if (installed.Length == 0 || DriverVersion.Parse(latest.Version) > DriverVersion.Parse(installed))
                res.Offers.Insert(0, new DriverOffer
                {
                    Id = "amd-chipset", Source = OfferSource.AmdChipset, DeviceName = "AMD Chipset Software",
                    Category = "Chipset", Provider = "AMD", CurrentVersion = installed, NewVersion = latest.Version,
                    IsMissingDriver = installed.Length == 0, VerifiedBy = "Signed by AMD", DownloadUrl = latest.Url,
                    Description = "AMD's chipset drivers and Ryzen power plans for your board: they handle USB, storage, power management and " +
                                  "how Windows schedules work across your CPU's cores.",
                    InfoUrl = AmdChipset.SupportPage(pc),
                });
            else
                res.UpToDate.Add(new DeviceInfo { Name = "AMD Chipset Software", Class = "Chipset", DriverProvider = "AMD", DriverVersion = installed });
        }

        status("Finding your maker apps");
        res.Tools = await Task.Run(() => MakerTools(pc), ct);

        var offered = res.Offers.Select(o => o.Id).ToHashSet();
        res.UpToDate.AddRange(pc.Devices
            .Where(d => d.HasDriver && d.Name.Length > 0 && !QuietClasses.Contains(d.Class, StringComparer.OrdinalIgnoreCase) && !offered.Contains(d.InstanceId)
                        // Windows' own built-in drivers update with Windows itself; graphics and firmware have their own section
                        && !d.DriverProvider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) && d.DriverProvider.Length > 0
                        && !d.IsGpuVendorDevice)
            .GroupBy(d => d.Name + "|" + d.DriverVersion).Select(g => g.First())
            .OrderBy(d => Category(d.Class)).ThenBy(d => d.Name));
        res.ScannedAt = DateTime.Now;
        Log.Info($"[Drivers] Scan done: {res.Offers.Count} update(s), {res.Tools.Count} maker item(s), {res.UpToDate.Count} up to date");
        return res;
    }

    /// <summary>Turns Windows Update's list into offers: matched to a device, not graphics or firmware, and genuinely newer.</summary>
    public static List<DriverOffer> BuildOffers(PcProfile pc, List<WindowsUpdateDrivers.Hit> hits)
    {
        var best = new Dictionary<string, DriverOffer>(StringComparer.OrdinalIgnoreCase);
        foreach (var h in hits)
        {
            if (BlockedClasses.Contains(h.Class, StringComparer.OrdinalIgnoreCase)) { Skip(h, "graphics or firmware"); continue; }
            var dev = Match(pc.Devices, h.HardwareId);
            if (dev == null) { Skip(h, "no matching device on this PC"); continue; }
            if (dev.IsGpuVendorDevice || dev.Class.Equals("Display", StringComparison.OrdinalIgnoreCase)) { Skip(h, "graphics card, left to its maker's app"); continue; }
            if (Regex.IsMatch(h.Title + " " + h.Provider, @"NVIDIA", RegexOptions.IgnoreCase)) { Skip(h, "NVIDIA, left to the NVIDIA App"); continue; }
            // graphics add-ons (control panels, Arc/Radeon components) must match the graphics driver, so they stay with it
            if (Regex.IsMatch(dev.Class, "^(SoftwareComponent|Extension)$", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(dev.Name + " " + h.Title + " " + h.Model, @"Graphics|Radeon|GeForce|\bArc\b|Display|HDMI Audio", RegexOptions.IgnoreCase))
            { Skip(h, "part of a graphics driver"); continue; }

            var newVer = DriverVersion.FromTitle(h.Title);
            var same = DriverVersion.SameProvider(h.Provider, dev.DriverProvider) || DriverVersion.SameProvider(h.Manufacturer, dev.DriverProvider);
            var missing = dev.ProblemCode == 28 || !dev.HasDriver;
            if (!missing && !DriverVersion.IsNewer(h.Date, newVer, dev.DriverDate, dev.DriverVersion, same))
            { Skip(h, $"not newer than installed {dev.DriverVersion} ({dev.DriverDate:yyyy-MM-dd})"); continue; }

            var offer = new DriverOffer
            {
                Id = dev.InstanceId, Source = OfferSource.WindowsUpdate,
                DeviceName = dev.Name.Length > 0 ? dev.Name : h.Model,
                Category = missing ? "Missing driver" : Category(h.Class.Length > 0 ? h.Class : dev.Class),
                Provider = h.Provider.Length > 0 ? h.Provider : h.Manufacturer,
                CurrentVersion = dev.DriverVersion, CurrentDate = dev.DriverDate,
                NewVersion = newVer, NewDate = h.Date, IsMissingDriver = missing, SizeBytes = h.Size,
                VerifiedBy = "Microsoft verified", InfToBackup = dev.InfName, WuUpdate = h.Update, WuUpdateId = h.UpdateId,
                Description = CleanDescription(h.Description, h.Title), InfoUrl = h.InfoUrl,
            };
            // Windows Update can list several versions for one device: keep the newest
            if (best.TryGetValue(offer.Id, out var have) &&
                (have.NewDate > offer.NewDate || (have.NewDate == offer.NewDate && DriverVersion.Parse(have.NewVersion) >= DriverVersion.Parse(offer.NewVersion))))
                continue;
            best[offer.Id] = offer;
        }
        return best.Values.OrderBy(o => o.IsMissingDriver ? 0 : 1).ThenBy(o => o.Category).ThenBy(o => o.DeviceName).ToList();
    }

    /// <summary>The device whose own hardware ID is the driver's; a compatible-ID match only when nothing matches exactly.</summary>
    public static DeviceInfo? Match(List<DeviceInfo> devices, string hardwareId)
    {
        if (string.IsNullOrWhiteSpace(hardwareId)) return null;
        // two of the same device: the one without a driver is the one that needs it
        devices = devices.OrderBy(d => d.ProblemCode == 28 ? 0 : 1).ToList();
        return devices.FirstOrDefault(d => d.HardwareIds.Any(id => id.Equals(hardwareId, StringComparison.OrdinalIgnoreCase)))
            ?? devices.FirstOrDefault(d => d.CompatibleIds.Any(id => id.Equals(hardwareId, StringComparison.OrdinalIgnoreCase)));
    }

    static readonly string[] MainParts = { "Graphics", "Network", "Bluetooth", "Audio", "Chipset", "Storage", "Camera", "Fingerprint" };

    /// <summary>The drivers people know by name (graphics, network, sound and so on), to look at while the search is still running.</summary>
    public static List<DeviceInfo> InUse(PcProfile pc) => pc.Devices
        .Where(d => d.DriverVersion.Length > 0 && d.Name.Length > 0 && MainParts.Contains(Category(d.Class)))
        .DistinctBy(d => d.Name).OrderBy(d => Array.IndexOf(MainParts, Category(d.Class))).ThenBy(d => d.DriverProvider == "Microsoft").ThenBy(d => d.Name).Take(16).ToList();

    public static string Category(string cls) => cls.ToLowerInvariant() switch
    {
        "net" => "Network", "bluetooth" => "Bluetooth", "media" or "audioprocessingobject" => "Audio", "extension" => "Driver extension",
        "softwarecomponent" => "Software component", "system" => "System", "usb" => "USB", "hidclass" => "Input",
        "camera" or "image" => "Camera", "scsiadapter" or "hdc" or "diskdrive" => "Storage", "monitor" => "Monitor",
        "biometric" => "Fingerprint", "sensor" => "Sensors", "battery" => "Battery", "chipset" => "Chipset", "securitydevices" => "Security",
        "smartcardreader" => "Card reader", "printer" => "Printer", "usbdevice" => "USB device", "display" => "Graphics", "firmware" => "Firmware",
        _ => "Device",
    };

    /// <summary>Windows Update descriptions are often just the title again; only real text is kept.</summary>
    static string CleanDescription(string description, string title)
    {
        var d = (description ?? "").Trim();
        if (d.Length < 12 || d.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase)) return "";
        return d.Length > 600 ? d[..600].TrimEnd() + "…" : d;
    }

    static string Label(DeviceInfo d) => d.Name.Length > 0 ? d.Name : d.HardwareIds.FirstOrDefault() ?? d.InstanceId;

    static void Skip(WindowsUpdateDrivers.Hit h, string why) => Log.Info($"[Drivers] Not offered: {h.Title} ({why})");
}
