using System.Text.RegularExpressions;

namespace TrapShack.Core.Drivers;

/// <summary>
/// Things TrapShack hands to their makers: graphics drivers, BIOS and board extras, laptop updates and peripheral software.
/// Every link is the maker's own official page.
/// </summary>
public static class VendorCatalog
{
    // ------------------------------------------------------------------------------------------ graphics
    public static readonly AppSpec NvidiaApp = new("NVIDIA App", @"^NVIDIA app$", @"^NVIDIA app",
        new[] { @"NVIDIA Corporation\NVIDIA app\CEF\NVIDIA app.exe" }, new[] { "NVIDIA app" },
        "https://www.nvidia.com/en-us/software/nvidia-app/");

    static readonly AppSpec GeForceExperience = new("GeForce Experience", @"^GeForce Experience$", @"^NVIDIA GeForce Experience",
        new[] { @"NVIDIA Corporation\NVIDIA GeForce Experience\NVIDIA GeForce Experience.exe" }, new[] { "NVIDIA GeForce Experience" },
        "https://www.nvidia.com/en-us/software/nvidia-app/");

    public static readonly AppSpec AmdAdrenalin = new("AMD Software: Adrenalin Edition", @"^AMD Software", @"^AMD Software",
        new[] { @"AMD\CNext\CNext\RadeonSoftware.exe" }, new[] { "RadeonSoftware" },
        "https://www.amd.com/en/support/download/drivers.html");

    static readonly AppSpec IntelGraphics = new("Intel Graphics Software", @"^Intel.*(Graphics Software|Arc Control|Graphics Command Center)", @"^Intel.*(Graphics Software|Arc Control)",
        new[] { @"Intel\Intel Graphics Software\IntelGraphicsSoftware.exe" }, Array.Empty<string>(),
        "https://www.intel.com/content/www/us/en/support/detect.html");

    static readonly AppSpec IntelDsa = new("Intel Driver & Support Assistant", @"Intel.*Driver.*Support Assistant", @"Intel.*Driver.*Support Assistant",
        Array.Empty<string>(), Array.Empty<string>(),
        "https://www.intel.com/content/www/us/en/support/detect.html");

    public static IEnumerable<MakerTool> Graphics(PcProfile pc)
    {
        var gpus = pc.Gpus.Count > 0 ? pc.Gpus : new List<string>();
        foreach (var gpu in gpus)
        {
            if (Regex.IsMatch(gpu, "NVIDIA|GeForce|RTX|GTX|Quadro", RegexOptions.IgnoreCase))
            {
                var app = AppFinder.Find(NvidiaApp);
                var legacy = app == null ? AppFinder.Find(GeForceExperience) : null;
                yield return Tool(ToolKind.Graphics, gpu, GpuLine(pc, gpu, true) + "The NVIDIA App checks for newer ones. TrapShack never installs graphics drivers from Windows Update.",
                                  app ?? legacy, (app ?? legacy)?.Name ?? NvidiaApp.Name, NvidiaApp.DownloadUrl, "Get the NVIDIA App");
            }
            else if (Regex.IsMatch(gpu, @"AMD|Radeon", RegexOptions.IgnoreCase))
            {
                yield return Tool(ToolKind.Graphics, gpu, GpuLine(pc, gpu, false) + "AMD Software: Adrenalin Edition checks for newer ones. TrapShack never installs graphics drivers from Windows Update.",
                                  AppFinder.Find(AmdAdrenalin), AmdAdrenalin.Name, AmdAdrenalin.DownloadUrl, "Get AMD Software");
            }
            else if (Regex.IsMatch(gpu, @"Intel", RegexOptions.IgnoreCase))
            {
                var app = AppFinder.Find(IntelGraphics) ?? AppFinder.Find(IntelDsa);
                yield return Tool(ToolKind.Graphics, gpu, GpuLine(pc, gpu, false) + "Intel's own tool checks for newer ones.",
                                  app, app?.Name ?? IntelDsa.Name, IntelDsa.DownloadUrl, "Open Intel's driver page");
            }
        }
    }

    /// <summary>"Driver 621.01 from Oct 2026. " NVIDIA's own number is the last five digits of Windows' version (32.0.16.2101 → 621.01).</summary>
    static string GpuLine(PcProfile pc, string gpu, bool nvidia)
    {
        var d = pc.Devices.FirstOrDefault(x => x.Class.Equals("Display", StringComparison.OrdinalIgnoreCase) && x.Name.Equals(gpu, StringComparison.OrdinalIgnoreCase));
        if (d == null || d.DriverVersion.Length == 0) return "";
        var ver = d.DriverVersion;
        if (nvidia)
        {
            var digits = string.Concat(ver.Split('.').Skip(2));
            if (digits.Length >= 5) { var last = digits[^5..]; ver = last[..3].TrimStart('0') + "." + last[3..]; }
        }
        return $"Driver {ver}{(d.DriverDate is { } dt ? $" from {dt:MMM yyyy}" : "")}. ";
    }

    /// <summary>Intel chipset, Wi-Fi and Bluetooth extras: Intel's assistant. (AMD's chipset is installed by TrapShack itself.)</summary>
    public static IEnumerable<MakerTool> Chipset(PcProfile pc)
    {
        if (pc.CpuVendor == "Intel" && !pc.IsOemSystem)
            yield return Tool(ToolKind.Chipset, "Intel chipset", "Intel's own assistant has Intel chipset, Wi-Fi and Bluetooth drivers that are newer than Windows Update's.",
                              AppFinder.Find(IntelDsa), IntelDsa.Name, IntelDsa.DownloadUrl, "Open Intel's driver page");
    }

    // ------------------------------------------------------------------------------------------ motherboard
    sealed record BoardMaker(string Match, AppSpec Tool, Func<PcProfile, string> Page);

    static string Q(PcProfile pc) => Uri.EscapeDataString(pc.BoardModel);

    static readonly BoardMaker[] Boards =
    {
        new("gigabyte|aorus", new AppSpec("GIGABYTE Control Center", @"^GIGABYTE Control Center$|^GCC$", @"^GIGABYTE Control Center",
                Array.Empty<string>(), new[] { "GigabyteControlCenter", "GCC" }, "https://www.gigabyte.com/Support/Consumer/Download"),
            pc => "https://www.gigabyte.com/Search?kw=" + Q(pc)),
        new("asus", new AppSpec("ASUS DriverHub", @"^ASUS DriverHub$|^Armoury Crate$", @"^ASUS DriverHub|^Armoury Crate",
                Array.Empty<string>(), new[] { "ArmouryCrate" }, "https://www.asus.com/support/download-center/"),
            pc => "https://www.asus.com/searchresult?searchType=support&searchKey=" + Q(pc)),
        new("micro-star|^msi", new AppSpec("MSI Center", @"^MSI Center$", @"^MSI Center",
                Array.Empty<string>(), new[] { "MSI Center" }, "https://www.msi.com/Landing/MSI-Center"),
            pc => "https://www.msi.com/search/" + Q(pc)),
        new("asrock", new AppSpec("ASRock Motherboard Utility", @"^ASRock (Motherboard Utility|App Shop|A-Tuning)", @"^ASRock (Motherboard Utility|App Shop|A-Tuning)",
                Array.Empty<string>(), Array.Empty<string>(), "https://www.asrock.com/support/index.asp"),
            pc => $"https://www.asrock.com/mb/{(pc.CpuVendor == "Intel" ? "Intel" : "AMD")}/{Q(pc)}/index.asp"),
        new("biostar", new AppSpec("BIOSTAR", "", "", Array.Empty<string>(), Array.Empty<string>(), "https://www.biostar.com.tw/app/en/support/download.php"),
            pc => "https://www.biostar.com.tw/app/en/support/download.php"),
        new("nzxt", new AppSpec("NZXT CAM", @"^NZXT CAM$", @"^NZXT CAM", Array.Empty<string>(), new[] { "NZXT CAM" }, "https://nzxt.com/software/cam"),
            pc => "https://nzxt.com/support"),
        new("evga", new AppSpec("EVGA", "", "", Array.Empty<string>(), Array.Empty<string>(), "https://www.evga.com/support/download/"),
            pc => "https://www.evga.com/support/download/"),
        new("colorful", new AppSpec("Colorful", "", "", Array.Empty<string>(), Array.Empty<string>(), "https://en.colorful.cn/en/Service/download"),
            pc => "https://en.colorful.cn/en/Service/download"),
        new("maxsun", new AppSpec("Maxsun", "", "", Array.Empty<string>(), Array.Empty<string>(), "https://www.maxsun.com/pages/download"),
            pc => "https://www.maxsun.com/pages/download"),
        new("supermicro", new AppSpec("Supermicro", "", "", Array.Empty<string>(), Array.Empty<string>(), "https://www.supermicro.com/en/support/resources/downloadcenter/swdownload"),
            pc => "https://www.supermicro.com/en/support/resources/downloadcenter/swdownload"),
    };

    /// <summary>BIOS and board extras for self-built desktops: the official page for this exact board, plus the maker's app if it's installed.</summary>
    public static IEnumerable<MakerTool> Motherboard(PcProfile pc)
    {
        if (pc.IsOemSystem) yield break;   // brand PCs: the brand's tool covers the BIOS (see BrandPc)
        var bios = pc.BiosVersion.Length > 0 ? $"BIOS {pc.BiosVersion}{(pc.BiosDate.Length > 0 ? $" from {pc.BiosDate}" : "")}. " : "";
        var detail = bios + "BIOS updates come only from the board maker. TrapShack never flashes a BIOS.";
        var maker = Boards.FirstOrDefault(b => Regex.IsMatch(pc.BoardMaker, b.Match, RegexOptions.IgnoreCase));
        if (maker != null && pc.BoardModel.Length > 0)
        {
            var app = maker.Tool.StartMenu.Length > 0 ? AppFinder.Find(maker.Tool) : null;
            yield return Tool(ToolKind.Motherboard, pc.BoardName, detail, app, app != null ? maker.Tool.Name : "", maker.Page(pc), "Open support page");
        }
        else
        {
            var q = Uri.EscapeDataString($"{PcProfile.ShortMaker(pc.BoardMaker)} {pc.BoardModel} BIOS drivers support");
            yield return Tool(ToolKind.Motherboard, pc.BoardName, detail, null, "", "https://www.bing.com/search?q=" + q, "Find support page");
        }
    }

    // ------------------------------------------------------------------------------------------ brand PCs and laptops
    sealed record BrandMaker(string Match, AppSpec Tool);

    static AppSpec Brand(string name, string startMenu, string url) => new(name, startMenu, startMenu, Array.Empty<string>(), Array.Empty<string>(), url);

    static readonly BrandMaker[] Brands =
    {
        new("alienware", Brand("Alienware Update", @"Alienware (Update|Command Center)|Dell Command \| Update|SupportAssist", "https://www.dell.com/support/home/")),
        new("dell", Brand("Dell Command | Update", @"Dell Command \| Update|SupportAssist|Dell Update", "https://www.dell.com/support/home/")),
        new(@"hewlett|^hp\b", Brand("HP Support Assistant", @"HP Support Assistant|OMEN Gaming Hub|myHP|HP Smart", "https://support.hp.com/drivers")),
        new("lenovo", Brand("Lenovo Vantage", @"Lenovo (Commercial )?Vantage|Legion Space|Lenovo System Update", "https://support.lenovo.com/")),
        new("asus", Brand("MyASUS", @"^MyASUS$|^Armoury Crate$|ASUS DriverHub", "https://www.asus.com/support/download-center/")),
        new("acer", Brand("Acer Care Center", @"Acer Care Center|AcerSense|PredatorSense|NitroSense", "https://www.acer.com/support")),
        new("micro-star|^msi", Brand("MSI Center", @"^MSI Center", "https://www.msi.com/support")),
        new("razer", Brand("Razer Synapse", @"Razer Synapse", "https://mysupport.razer.com/")),
        new("gigabyte|aorus", Brand("GIGABYTE Control Center", @"GIGABYTE Control Center", "https://www.gigabyte.com/Support")),
        new("samsung", Brand("Samsung Update", @"Samsung Update", "https://www.samsung.com/support/")),
        new("huawei|honor", Brand("PC Manager", @"PC Manager|Huawei PC Manager|HONOR PC Manager", "https://consumer.huawei.com/en/support/")),
        new("^lg", Brand("LG Update", @"LG Update|LG Update Center", "https://www.lg.com/us/support/software-firmware-drivers")),
        new("dynabook|toshiba", Brand("dynabook Service Station", @"Service Station", "https://support.dynabook.com/")),
        new("medion", Brand("MEDION", "", "https://www.medion.com/gb/service/start/")),
        new("fujitsu", Brand("Fujitsu DeskUpdate", @"DeskUpdate", "https://support.ts.fujitsu.com/")),
        new("xiaomi", Brand("Xiaomi PC Manager", @"Xiaomi PC Manager|Mi PC Manager", "https://www.mi.com/global/support/")),
        new("framework", Brand("Framework", "", "https://knowledgebase.frame.work/")),
    };

    /// <summary>Laptops and ready-made brand PCs: BIOS, chipset and special drivers come from the brand's own tool for the exact model.</summary>
    public static IEnumerable<MakerTool> BrandPc(PcProfile pc)
    {
        if (!pc.IsOemSystem) yield break;
        var kind = pc.IsLaptop ? "laptop" : "PC";
        var title = pc.PcName.Length > 0 ? pc.PcName : "This " + kind;
        var bios = pc.BiosVersion.Length > 0 ? $"BIOS {pc.BiosVersion}{(pc.BiosDate.Length > 0 ? $" from {pc.BiosDate}" : "")}. " : "";
        if (pc.Maker.Contains("Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            yield return Tool(ToolKind.Laptop, title, bios + "Surface drivers and firmware come through Windows Update, which TrapShack already checks.", null, "", "", "");
            yield break;
        }
        var bm = Brands.FirstOrDefault(l => Regex.IsMatch(pc.Maker, l.Match, RegexOptions.IgnoreCase));
        if (bm != null)
        {
            var app = bm.Tool.StartMenu.Length > 0 ? AppFinder.Find(bm.Tool) : null;
            var detail = bios + $"BIOS, chipset and special drivers for this {kind} are made for your exact model. " +
                         (bm.Tool.StartMenu.Length > 0 ? $"{bm.Tool.Name} installs them safely." : "Get them from the official support page.");
            yield return Tool(ToolKind.Laptop, title, detail, app, bm.Tool.StartMenu.Length > 0 ? bm.Tool.Name : "", bm.Tool.DownloadUrl,
                              bm.Tool.StartMenu.Length > 0 ? $"Get {bm.Tool.Name}" : "Open support page");
        }
        else
        {
            var q = Uri.EscapeDataString($"{pc.Maker} {pc.Model} drivers BIOS support");
            yield return Tool(ToolKind.Laptop, title, bios + $"BIOS and special drivers are made for your exact model. Get them from the maker's support page.",
                              null, "", "https://www.bing.com/search?q=" + q, "Find support page");
        }
    }

    // ------------------------------------------------------------------------------------------ peripherals
    /// <summary>
    /// USB vendor id → brand and its app. <c>NameMatch</c> keeps only devices whose name matches (for vendor ids other products share);
    /// <c>SkipProducts</c> drops every device of a product (same vendor and product id) that has a matching name, e.g. webcams
    /// from the Logitech G HUB entry, or Elgato gear that uses Corsair's vendor id.
    /// </summary>
    sealed record Peripheral(string Vid, string Brand, string NameMatch, AppSpec App, string SkipProducts = "");

    const string Webcam = @"StreamCam|Brio|Webcam|\bC9\d\d\b|\bC6\d\d\b|MX Brio|Camera";

    static AppSpec App(string name, string startMenu, string url, params string[] processes) =>
        new(name, startMenu, startMenu, Array.Empty<string>(), processes, url);

    static readonly Peripheral[] Peripherals =
    {
        new("046D", "Logitech webcam", Webcam, App("Logi Tune", @"Logi Tune|Logitech Capture", "https://www.logitech.com/en-us/video-collaboration/software/logi-tune-software.html")),
        new("046D", "Logitech", "", new("Logitech G HUB", @"Logitech G HUB|Logi Options", @"Logitech G HUB|Logi Options", new[] { @"LGHUB\lghub.exe" }, new[] { "lghub" }, "https://www.logitechg.com/innovation/g-hub.html"), Webcam),
        new("1532", "Razer", "", App("Razer Synapse", @"Razer Synapse", "https://www.razer.com/synapse-4", "Razer Synapse", "RazerAppEngine")),
        new("1B1C", "Corsair", "", new("Corsair iCUE", @"^iCUE|Corsair iCUE", @"iCUE", new[] { @"Corsair\CORSAIR iCUE 5 Software\iCUE.exe", @"Corsair\CORSAIR iCUE 4 Software\iCUE.exe" }, new[] { "iCUE" }, "https://www.corsair.com/us/en/s/downloads"), "Elgato"),
        new("1B1C", "Elgato", "elgato", App("Elgato", @"^Elgato|Stream Deck|Camera Hub|Wave Link", "https://www.elgato.com/downloads")),
        new("1038", "SteelSeries", "", new("SteelSeries GG", @"SteelSeries GG", @"SteelSeries GG", new[] { @"SteelSeries\GG\SteelSeriesGG.exe" }, new[] { "SteelSeriesGG" }, "https://steelseries.com/gg")),
        new("31E3", "Wooting", "", App("Wootility", @"Wootility", "https://wooting.io/wootility", "Wootility")),
        new("0951", "HyperX", "hyperx", App("HyperX NGENUITY", @"NGENUITY", "https://hyperx.com/pages/ngenuity")),
        new("03F0", "HyperX", "hyperx", App("HyperX NGENUITY", @"NGENUITY", "https://hyperx.com/pages/ngenuity")),
        new("0FD9", "Elgato", "", App("Elgato", @"^Elgato|Stream Deck|Camera Hub|Wave Link", "https://www.elgato.com/downloads")),
        new("1E7D", "Turtle Beach / ROCCAT", "", App("Turtle Beach Swarm", @"Swarm", "https://www.turtlebeach.com/pages/swarm")),
        new("10F5", "Turtle Beach", "", App("Turtle Beach Swarm", @"Swarm", "https://www.turtlebeach.com/pages/swarm")),
        new("0B05", "ASUS ROG", "", App("Armoury Crate", @"^Armoury Crate$", "https://rog.asus.com/armoury-crate/", "ArmouryCrate")),
        new("1E71", "NZXT", "", App("NZXT CAM", @"^NZXT CAM$", "https://nzxt.com/software/cam", "NZXT CAM")),
        new("2516", "Cooler Master", "", App("Cooler Master MasterPlus", @"MasterPlus|MasterCTRL|Cooler Master", "https://www.coolermaster.com/en-global/downloads/")),
        new("0DB0", "MSI", "", App("MSI Center", @"^MSI Center", "https://www.msi.com/Landing/MSI-Center")),
        new("1044", "GIGABYTE / AORUS", "", App("GIGABYTE Control Center", @"GIGABYTE Control Center", "https://www.gigabyte.com/Support/Consumer/Download")),
        new("2DC8", "8BitDo", "", App("8BitDo Ultimate Software", @"8BitDo", "https://www.8bitdo.com/software/")),
        new("044F", "Thrustmaster", "", App("Thrustmaster", @"Thrustmaster", "https://support.thrustmaster.com/en/")),
        new("0EB7", "Fanatec", "", App("Fanatec App", @"Fanatec", "https://fanatec.com/eu-en/racing-hardware/fanatec-app")),
        new("1395", "EPOS / Sennheiser", "", App("EPOS Gaming Suite", @"EPOS|Sennheiser", "https://www.eposaudio.com/en/us/support/software")),
        new("1235", "Focusrite", "", App("Focusrite Control", @"Focusrite", "https://focusrite.com/downloads")),
        new("1220", "TC-Helicon GoXLR", "goxlr", App("GoXLR App", @"GoXLR", "https://help.tc-helicon.com/hc/en-us/articles/360041342991")),
        new("19F7", "RØDE", "", App("RØDE Central", @"R(Ø|O)DE Central|RØDE Connect|RODE Connect", "https://rode.com/en/apps/rode-central")),
        new("14ED", "Shure", "", App("ShurePlus MOTIV", @"Shure", "https://www.shure.com/en-US/products/software")),
        new("3434", "Keychron", "", App("Keychron Launcher", "", "https://launcher.keychron.com/")),
        new("0738", "Mad Catz", "", App("Mad Catz", "", "https://madcatz.com/en/support/download")),
    };

    public static IEnumerable<MakerTool> PeripheralTools(PcProfile pc)
    {
        var seen = new HashSet<string>();
        foreach (var p in Peripherals)
        {
            var devices = pc.Devices.Where(d => d.AllIds.Any(id => id.Contains("VID_" + p.Vid, StringComparison.OrdinalIgnoreCase))).ToList();
            if (p.SkipProducts.Length > 0)
            {
                var skip = devices.Where(d => Regex.IsMatch(d.Name + " " + d.Manufacturer + " " + d.Class, p.SkipProducts, RegexOptions.IgnoreCase))
                                  .Select(Product).Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                devices = devices.Where(d => !skip.Contains(Product(d))).ToList();
            }
            if (p.NameMatch.Length > 0)
                devices = devices.Where(d => Regex.IsMatch(d.Name + " " + d.Manufacturer, p.NameMatch, RegexOptions.IgnoreCase)).ToList();
            if (devices.Count == 0 || !seen.Add(p.App.Name)) continue;

            var names = devices.Select(d => d.Name).Where(n => n.Length > 0 && !Regex.IsMatch(n, @"^(USB|HID|USB Input|HID-compliant|USB Composite|USB Audio|Generic)", RegexOptions.IgnoreCase))
                               .Distinct().Take(3).ToList();
            var app = p.App.StartMenu.Length > 0 ? AppFinder.Find(p.App) : null;
            var detail = (names.Count > 0 ? string.Join(", ", names) + ". " : "")
                         + $"Firmware and software for {p.Brand} gear come from {p.App.Name}.";
            yield return Tool(ToolKind.Peripheral, p.Brand, detail, app, p.App.StartMenu.Length > 0 ? p.App.Name : "", p.App.DownloadUrl,
                              p.App.StartMenu.Length > 0 ? $"Get {p.App.Name}" : $"Open {p.App.Name}");
        }
    }

    /// <summary>"VID_046D&amp;PID_0893" from a device's ids, so all parts of one product (camera, mic, controls) go together.</summary>
    static string Product(DeviceInfo d)
    {
        foreach (var id in d.AllIds)
        {
            var m = Regex.Match(id, @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
            if (m.Success) return (m.Groups[1].Value + "&" + m.Groups[2].Value).ToUpperInvariant();
        }
        return "";
    }

    static MakerTool Tool(ToolKind kind, string title, string detail, AppLocation? app, string appName, string url, string urlLabel) =>
        new() { Kind = kind, Title = title, Detail = detail, App = app, AppName = appName, Url = url, UrlLabel = urlLabel };
}
