using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>
/// Is the hardware running as fast as it can? Memory against the speed it was sold with, each screen against its highest
/// refresh rate, how many lanes the graphics card got, and whether both memory channels and Resizable BAR are used. Only reads. When in doubt it says nothing: a part that is slow
/// on purpose, or can't go faster in this PC, isn't a finding.
/// </summary>
public static class FullSpeed
{
    /// <summary>Said with everything that is changed in the BIOS.</summary>
    const string KeyFirst = "If your drive is encrypted, have your BitLocker recovery key ready first.";
    const int DDR4 = 26, DDR5 = 34, LaptopStick = 12;

    /// <summary>One memory stick: its part number, kind (SMBIOS), and the rated and running speed Windows reports, in MT/s.</summary>
    public readonly record struct Stick(string Part, int Type, int Speed, int Running);
    /// <summary>One screen; <paramref name="Highest"/> is the best rate it offers at the resolution in use.</summary>
    public readonly record struct Rate(string Id, int Width, int Height, int Now, int Highest);
    /// <summary>A graphics card's connection. <paramref name="Generation"/> is the card's best PCI Express generation.</summary>
    public readonly record struct Link(string Name, int Lanes, int MostLanes, int Generation);

    /// <summary>One of the checks. <paramref name="Result"/>: null when it can't be judged (<paramref name="Why"/> says why), empty when all is well.</summary>
    /// <param name="Reading">What was measured, in a few words.</param>
    public sealed record Check(string Key, string Name, string Reading, List<Found>? Result, string Why = "", string Good = "");

    const string Unclear = "This PC doesn't report it clearly enough to judge.";

    /// <summary>All seven checks, always in this order. One that fails says so and doesn't stop the others.</summary>
    public static List<Check> Checks()
    {
        var pc = SystemInfo.Current;
        Check One(string key, string name, Func<Check> look)
        {
            if (pc.IsVirtualMachine) return new(key, name, "", null, "A virtual machine's hardware isn't real, so there is nothing to check.");
            try { return look(); }
            catch (Exception ex)
            {
                Log.Error($"Full speed, {name}: {ex.Message}");
                return new(key, name, "", new() { new(FoundLevel.Unknown, $"Couldn't check: {name.ToLowerInvariant()}", ex.Message.Trim()) { Key = "speed:unknown:" + key } });
            }
        }
        return new()
        {
            One("rebar", "Resizable BAR", () =>
            {
                var cards = CardWindows();
                var r = Resizable(cards, pc.Cpu, pc.IsLaptop, StartsInBiosMode());
                return new("rebar", "Resizable BAR", cards.Count == 0 || cards.All(c => c.Bytes == 0) ? "" : cards.Where(c => c.Bytes > 0).All(c => c.Bytes > SmallWindow) ? "On" : "Off", r,
                    cards.Count == 0 ? "This PC has no separate graphics card." : pc.IsLaptop ? "It is off. On a laptop its maker decides that." : "It is off or not reported, and this processor and card aren't on the list of parts made for it.",
                    "The processor can reach all of the graphics card's memory at once.");
            }),
            One("channels", "Memory sticks", () =>
            {
                var slots = Slots(out var places);
                return new("channels", "Memory sticks", slots.Count == 0 ? "" : slots.Count == 1 ? "1 stick" : $"{slots.Count} sticks", Channels(slots, places), Unclear, "The memory is spread over more than one stick, so games get its full bandwidth.");
            }),
            One("memory", "Memory speed", () =>
            {
                var sticks = Sticks();
                var now = sticks.Count == 0 ? 0 : sticks.Min(Running);
                return new("memory", "Memory speed", now > 0 ? $"{now} MT/s" : "", pc.IsLaptop ? null : Memory(sticks, IsAmd()),
                    pc.IsLaptop ? "A laptop's memory speed is set by its maker." : "This kind of memory doesn't say how fast it was sold, so there is nothing to compare with.", "It runs as fast as it was sold, or as fast as this processor likes best.");
            }),
            One("screens", "Screen refresh rate", () =>
            {
                var rates = ScreenRefresh.Rates();
                return new("screens", "Screen refresh rate", Listed(rates.Select(r => r.Now).ToList()), OnBattery() ? null : Screens(rates, pc.IsLaptop),
                    rates.Count == 0 ? Unclear : "Laptops lower it on battery to save power. Plug it in and check again.", rates.Count == 1 ? "Your screen runs at its highest rate." : "Every screen runs at its highest rate.");
            }),
            One("card", "Graphics card slot", () =>
            {
                var links = Links();
                return new("card", "Graphics card slot", string.Join(", ", links.Where(l => l.Lanes > 0 && l.MostLanes > 0).Select(l => $"{l.Lanes} of {l.MostLanes} lanes")), pc.IsLaptop ? null : Graphics(links),
                    pc.IsLaptop ? "A laptop's graphics card is wired the way its maker chose." : links.Count == 0 ? "No NVIDIA or AMD graphics card was found in a slot." : Unclear, "The card gets all the data it can use.");
            }),
            One("games", "Graphics card per game", () =>
            {
                const string name = "Graphics card per game";
                if (Privileges.OtherSignedInUser() != null) return new("games", name, "", null, "TrapShack runs with another account's rights, and this is set for each person.");
                var (strong, weak) = GameGpu.Chips();
                return new("games", name, "", GameGpu.Judge(strong, weak, GameGpu.Games(), pc.IsLaptop),
                    strong == null ? Unclear : "This PC has one graphics chip, so every game uses it.", $"No game is told to use the weaker chip instead of the {strong?.Name}.");
            }),
            One(IntegrityKey, "Memory Integrity", () =>
            {
                var on = PcDiagnosis.Ask(@"root\Microsoft\Windows\DeviceGuard", "SELECT SecurityServicesRunning FROM Win32_DeviceGuard").Select(r => r["SecurityServicesRunning"] as uint[]).FirstOrDefault(r => r != null)?.Contains(2u);
                return Integrity(on, PcFacts.AntiCheatsHere());
            }),
        };
    }

    public const string IntegrityKey = "integrity";

    /// <summary>
    /// A security feature that costs some speed. Having it on is a choice and never counts as held back: it only says what it costs, and which
    /// games here may ask for it.
    /// </summary>
    public static Check Integrity(bool? on, List<string> antiCheats)
    {
        const string name = "Memory Integrity";
        var asks = antiCheats.Count > 0 ? $" {PcFacts.Names(antiCheats)} can ask for it, so {(on == true ? "leave it on for those games" : "turn it back on if one of those games won't start")}." : "";
        if (on == null) return new(IntegrityKey, name, "", null, Unclear);
        return on.Value
            ? new(IntegrityKey, name, "On", null, "It protects Windows from bad drivers, and costs most PCs about 5% or less in games." + asks)
            : new(IntegrityKey, name, "Off", new(), "", "It takes no speed from your games. Windows is a little less protected." + asks);
    }

    static string Listed(List<int> rates) => rates.Count == 0 ? "" : (rates.Count == 1 ? $"{rates[0]}" : string.Join(", ", rates.Take(rates.Count - 1)) + " and " + rates[^1]) + " Hz";

    public static List<Found> Look()
    {
        var checks = Checks().Where(c => c.Key != IntegrityKey).ToList();   // being less protected is nothing to praise
        return Sum(checks.SelectMany(c => c.Result ?? new()).ToList(), checks.Where(c => c.Result is { Count: 0 }).Select(c => c.Name.ToLowerInvariant().Replace("resizable bar", "Resizable BAR")).ToList());
    }

    /// <summary>The good line only names what could really be checked.</summary>
    public static List<Found> Sum(List<Found> found, List<string> fine)
    {
        if (found.Count > 0) return found;
        return new() { Found.Good(fine.Count == 0 ? "No hardware reports running below its speed"
            : $"Nothing is held back: {string.Join(", ", fine)}") };
    }

    // ------------------------------------------------------------------ memory
    internal static List<Stick> Sticks() => PcDiagnosis.Ask(@"root\cimv2", "SELECT PartNumber, SMBIOSMemoryType, Speed, ConfiguredClockSpeed, FormFactor FROM Win32_PhysicalMemory")
        .Where(m => Number(m, "FormFactor") != LaptopStick)
        .Select(m => new Stick(m["PartNumber"]?.ToString()?.Trim() ?? "", Number(m, "SMBIOSMemoryType"), Number(m, "Speed"), Number(m, "ConfiguredClockSpeed"))).ToList();

    static bool IsAmd() => PcDiagnosis.Ask(@"root\cimv2", "SELECT Manufacturer FROM Win32_Processor").Any(c => c["Manufacturer"]?.ToString()?.Contains("AMD") == true);

    static int Number(ManagementBaseObject o, string name) => o[name] is { } v ? Convert.ToInt32(v) : 0;

    static readonly Regex[] SoldAs =
    {
        new(@"^CM[A-Z0-9]*GX[45]M\d+[A-Z](\d{4,5})[CZ]\d", RegexOptions.Compiled),   // Corsair   CMK32GX5M2B6000C36
        new(@"^F[45]-(\d{4,5})[A-Z]", RegexOptions.Compiled),                         // G.Skill   F5-6000J3038F16G
        new(@"^KF[45](\d{2})[CS]\d{2}", RegexOptions.Compiled),                       // Kingston  KF560C36-16
        new(@"^BL[A-Z]?\d*[KG]\d*G?(\d{2})C\d{2}", RegexOptions.Compiled),            // Crucial Ballistix  BL8G32C16U4B
        new(@"UD[45]-(\d{4,5})", RegexOptions.Compiled),                              // Team      UD5-6000
    };

    /// <summary>The speed in a performance kit's part number, or 0 when the part number doesn't say.</summary>
    public static int SoldSpeed(string part)
    {
        foreach (var r in SoldAs)
            if (r.Match(part.ToUpperInvariant()) is { Success: true } m)
            {
                var n = int.Parse(m.Groups[1].Value);
                return n switch { 26 => 2666, 29 => 2933, 37 => 3733, 42 => 4266, < 100 => n * 100, _ => n };
            }
        return 0;
    }

    /// <summary>The speed in MT/s; some boards report half of it.</summary>
    static int Running(Stick s) => s.Running > 0 && s.Running < (s.Type == DDR5 ? 3200 : s.Type == DDR4 ? 2133 : 0) ? s.Running * 2 : s.Running;

    /// <summary>Null when it can't be judged; empty when the memory is as fast as it should be.</summary>
    public static List<Found>? Memory(List<Stick> sticks, bool amd)
    {
        if (sticks.Count == 0 || sticks.Any(s => s.Type != sticks[0].Type) || sticks[0].Type is not (DDR4 or DDR5)) return null;
        var ddr5 = sticks[0].Type == DDR5;
        if (ddr5 && sticks.Count > 2) return null;   // four DDR5 sticks rarely reach their speed, and running slower is right then
        int slowest = ddr5 ? 3200 : 2133, fastest = ddr5 ? 12000 : 5333, ordinary = ddr5 ? 5600 : 3200;
        int Rated(Stick s)
        {
            var sold = SoldSpeed(s.Part);
            // without a performance kit's part number, only a speed that no ordinary stick has proves there is a profile to turn on
            if (sold == 0) sold = s.Speed > ordinary ? s.Speed : 0;
            return sold >= slowest && sold <= fastest ? sold : 0;
        }
        var rated = sticks.Min(Rated);
        var now = sticks.Min(Running);
        if (rated == 0 || now < slowest || now > fastest) return null;
        // on AMD, 6000 is where DDR5 works best: faster memory set to 6000 is a good choice, not a loss
        var worth = ddr5 && amd ? Math.Min(rated, 6000) : rated;
        if (now >= worth * 0.9) return new();
        return new() { Found.Note($"Memory runs at {now} MT/s, but was sold as {rated}", "New memory starts slower until its profile is turned on. That costs some speed in games, mostly where the processor is the limit.",
            "Turn on EXPO, XMP or DOCP in the BIOS. It is an overclock: if you turned it off because of crashes, or your board doesn't offer it, hide this note. " + KeyFirst) with { Key = "speed:memory" } };
    }

    // ------------------------------------------------------------------ memory channels
    /// <summary>Where one stick sits, in the board's own words. <paramref name="Form"/>: 8 is a full-size stick, 12 a laptop one; anything else may be soldered on.</summary>
    public readonly record struct Slot(string Bank, string Place, int Form);

    internal static List<Slot> Slots(out int places)
    {
        // use 3 = system memory; a board can list flash chips here too
        places = PcDiagnosis.Ask(@"root\cimv2", "SELECT MemoryDevices, Use FROM Win32_PhysicalMemoryArray").Where(a => Number(a, "Use") == 3).Sum(a => Number(a, "MemoryDevices"));
        return PcDiagnosis.Ask(@"root\cimv2", "SELECT BankLabel, DeviceLocator, FormFactor FROM Win32_PhysicalMemory")
            .Select(m => new Slot(m["BankLabel"]?.ToString() ?? "", m["DeviceLocator"]?.ToString() ?? "", Number(m, "FormFactor"))).ToList();
    }

    static readonly Regex ChannelName = new(@"Channel\s*([A-H])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex ControllerName = new(@"Controller\s*(\d)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The channel a stick is on ("0A"), or null when the board doesn't name it.</summary>
    static string? ChannelOf(Slot s)
    {
        var text = s.Bank + " " + s.Place;
        return ChannelName.Match(text) is { Success: true } c ? ControllerName.Match(text).Groups[1].Value + c.Groups[1].Value.ToUpperInvariant() : null;
    }

    /// <summary>One stick, or two on the same channel, leaves half of the memory's bandwidth unused.</summary>
    public static List<Found>? Channels(List<Slot> sticks, int places)
    {
        if (sticks.Count == 0 || sticks.Any(s => s.Form is not (8 or LaptopStick))) return null;
        const string cost = "The processor can read from two sticks at once, so half of the memory's bandwidth is unused. Many games lose FPS, most of all with graphics built into the processor.";
        if (sticks.Count == 1)
            return places < 2 ? null : new() { Found.Note("Memory runs on a single stick", cost,
                "Add a second stick of the same kind, or swap it for a matched pair. The board's manual shows which two slots belong together.") with { Key = "speed:channels" } };
        if (sticks.Count == 2 && ChannelOf(sticks[0]) is { } a && a == ChannelOf(sticks[1]))
            return new() { Found.Note("Both memory sticks look like they share one channel", cost,
                "Shut down, unplug the PC and move one stick. On most boards the right pair is the second and fourth slot from the processor; the manual says which.") with { Key = "speed:channels" } };
        return new();
    }

    // ------------------------------------------------------------------ screens
    /// <summary>The words that find the refresh rate switch among all settings.</summary>
    public const string RefreshSwitch = "Run screens at their highest refresh rate";

    public static List<Found>? Screens(List<Rate> screens, bool laptop)
    {
        if (screens.Count == 0) return null;
        return screens.Where(s => s.Highest >= s.Now * 1.1).Select(s => Found.Note($"A {s.Width} x {s.Height} screen runs at {s.Now} Hz, but can do {s.Highest}",
            "A higher rate looks smoother and shows every frame sooner." + (laptop ? " It also uses more battery." : ""),
            $"Turn on \"{RefreshSwitch}\". It goes back by itself if the picture isn't right.")
            with { Key = "speed:screen:" + s.Id, Do = FixAction.Page("find:" + RefreshSwitch, "Open setting") }).ToList();
    }

    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte Mains, Battery, Percent, Flag; public int Left, Full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER s);

    /// <summary>On battery, Windows and laptop makers lower the refresh rate on purpose.</summary>
    static bool OnBattery() => GetSystemPowerStatus(out var s) && s.Mains == 0;

    // ------------------------------------------------------------------ graphics card
    /// <summary>
    /// Only the lanes are judged. The speed of each lane drops while the card rests, so a low one says nothing.
    /// Half the lanes of a new card still carry as much as a full slot of the generation before, so that isn't a finding.
    /// </summary>
    public static List<Found>? Graphics(List<Link> cards)
    {
        cards = cards.Where(c => c.Lanes > 0 && c.MostLanes > 0 && c.Generation is >= 1 and <= 7).ToList();
        if (cards.Count == 0) return null;
        return cards.Where(c => c.Lanes < c.MostLanes && (c.Lanes <= 4 || c.Lanes << (c.Generation - 1) < 8 << 3))
            .Select(c => Found.Note($"{c.Name} uses {c.Lanes} of its {c.MostLanes} PCI Express lanes",
                "Usually a few percent slower in games, and more when a game runs out of graphics memory.",
                "Shut down and reseat the card in the top long slot. An SSD in a slot that shares its lanes, or a riser cable, can also cause this: the board's manual says which.")
                with { Key = "speed:gpu:" + c.Name }).ToList();
    }

    // ------------------------------------------------------------------ Resizable BAR
    /// <summary>A separate graphics card and the largest piece of its memory the processor can reach at once; 0 when Windows doesn't say.</summary>
    public readonly record struct Window(string Name, ulong Bytes);

    /// <summary>Without Resizable BAR a card shows 256 MB of its memory at a time.</summary>
    const ulong SmallWindow = 256UL << 20;

    static readonly Regex CardTakesIt = new(@"\bRTX [345]0[5-9]0\b|\bRX [679]\d{3}\b|\bArc.*\b[AB]\d{3}\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex Ryzen = new(@"Ryzen.*?\b(\d{4})([A-Z0-9]*)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly Regex Core = new(@"\bi[3579]-(\d{4,5})", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Processors whose makers list Resizable BAR for them: Ryzen 3000 and later (not the 3000 ones with graphics), Core 10th generation and later, Core Ultra.</summary>
    public static bool ProcessorTakesIt(string cpu)
    {
        if (cpu.Contains("Core") && cpu.Contains("Ultra")) return true;
        if (Core.Match(cpu) is { Success: true } i) return int.Parse(i.Groups[1].Value) >= 10000;
        return Ryzen.Match(cpu) is { Success: true } r && int.Parse(r.Groups[1].Value) is var n && n >= 3000 && !(n < 4000 && r.Groups[2].Value.StartsWith("G", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Only a card and processor made for it count as held back.</summary>
    public static List<Found>? Resizable(List<Window> cards, string cpu, bool laptop, bool biosMode)
    {
        cards = cards.Where(c => c.Bytes > 0).ToList();
        if (cards.Count == 0) return null;
        var off = cards.Where(c => c.Bytes <= SmallWindow).ToList();
        if (off.Count == 0) return new();
        off = off.Where(c => CardTakesIt.IsMatch(c.Name.Replace("(TM)", ""))).ToList();
        if (laptop || off.Count == 0 || !ProcessorTakesIt(cpu)) return null;
        return off.Select(c => Found.Note($"Resizable BAR is off for {c.Name}",
            c.Name.Contains("Arc") ? "Intel's Arc cards depend on it and are clearly slower without it." : "It lets the processor reach all of the card's memory at once. Many newer games gain a few percent, some more, and a few nothing.",
            biosMode ? "This Windows was installed in the older BIOS mode, and Resizable BAR needs UEFI. Don't just turn off CSM in the BIOS: Windows wouldn't start any more. It has to be converted first (Microsoft's MBR2GPT)."
                : "In the BIOS, turn on Above 4G Decoding and Resizable BAR (also called Smart Access Memory). If the options are missing, the board or the card may need its maker's BIOS update first. " + KeyFirst)
            with { Key = "speed:rebar:" + c.Name }).ToList();
    }

    /// <summary>True when Windows started the old way (BIOS or CSM) instead of through UEFI.</summary>
    static bool StartsInBiosMode() => GetFirmwareType(out var type) && type == 1;
    [DllImport("kernel32.dll")] static extern bool GetFirmwareType(out int type);

    public static string BarText(Window w) => w.Bytes == 0 ? "" : w.Bytes > SmallWindow ? "On" : "Off";

    internal static List<Window> CardWindows()
    {
        var cards = new List<Window>();
        foreach (var g in PcDiagnosis.Ask(@"root\cimv2", "SELECT Name, PNPDeviceID FROM Win32_VideoController"))
        {
            var id = g["PNPDeviceID"]?.ToString() ?? "";
            var name = g["Name"]?.ToString()?.Trim() ?? "";
            var separate = id.StartsWith(@"PCI\VEN_10DE", StringComparison.OrdinalIgnoreCase)
                || id.StartsWith(@"PCI\VEN_1002", StringComparison.OrdinalIgnoreCase) && CardTakesIt.IsMatch(name)   // AMD's built-in graphics look the same otherwise
                || id.StartsWith(@"PCI\VEN_8086", StringComparison.OrdinalIgnoreCase) && CardTakesIt.IsMatch(name.Replace("(TM)", ""));
            if (separate && CM_Locate_DevNodeW(out var node, id, 0) == 0) cards.Add(new(name, LargestMemory(node)));
        }
        return cards;
    }

    /// <summary>The largest memory range Windows gave a device: resource types 1 (memory) and 7 (memory of 4 GB and more).</summary>
    static ulong LargestMemory(uint node)
    {
        ulong most = 0;
        if (CM_Get_First_Log_Conf(out var conf, node, 2) != 0) return 0;   // 2 = what is in use now
        try
        {
            foreach (var kind in new[] { 1, 7 })
            {
                var at = conf;
                while (CM_Get_Next_Res_Des(out var next, at, kind, out _, 0) == 0)
                {
                    if (at != conf) CM_Free_Res_Des_Handle(at);
                    at = next;
                    if (CM_Get_Res_Des_Data_Size(out var size, at, 0) != 0 || size < 24) continue;
                    var data = new byte[size];
                    if (CM_Get_Res_Des_Data(at, data, size, 0) != 0) continue;
                    // MEM_DES and MEM_LARGE_DES begin the same: count, type, first address, last address
                    ulong first = BitConverter.ToUInt64(data, 8), last = BitConverter.ToUInt64(data, 16);
                    if (last > first) most = Math.Max(most, last - first + 1);
                }
                if (at != conf) CM_Free_Res_Des_Handle(at);
            }
        }
        finally { CM_Free_Log_Conf_Handle(conf); }
        return most < SmallWindow ? 0 : most;   // a card never shows less than that, so the reading isn't complete
    }

    [DllImport("cfgmgr32.dll")] static extern int CM_Get_First_Log_Conf(out IntPtr conf, uint node, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Next_Res_Des(out IntPtr next, IntPtr at, int kind, out int got, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Res_Des_Data_Size(out uint size, IntPtr res, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Res_Des_Data(IntPtr res, [Out] byte[] data, uint size, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Free_Res_Des_Handle(IntPtr res);
    [DllImport("cfgmgr32.dll")] static extern int CM_Free_Log_Conf_Handle(IntPtr conf);

    // ------------------------------------------------------------------ graphics card slot
    internal static List<Link> Links()
    {
        var links = new List<Link>();
        foreach (var g in PcDiagnosis.Ask(@"root\cimv2", "SELECT Name, PNPDeviceID FROM Win32_VideoController"))
        {
            var id = g["PNPDeviceID"]?.ToString() ?? "";
            // Intel's cards hide behind a switch of their own that looks like any Intel port, so theirs can't be told apart
            if (!id.StartsWith(@"PCI\VEN_10DE", StringComparison.OrdinalIgnoreCase) && !id.StartsWith(@"PCI\VEN_1002", StringComparison.OrdinalIgnoreCase)) continue;
            if (CM_Locate_DevNodeW(out var node, id, 0) != 0) continue;
            // newer AMD cards have a switch on the card itself: the link that counts is the one between that switch and the board
            while (CM_Get_Parent(out var up, node, 0) == 0 && IdOf(up).StartsWith(@"PCI\VEN_1002", StringComparison.OrdinalIgnoreCase) && Read(up, 12) > 0) node = up;
            links.Add(new(g["Name"]?.ToString()?.Trim() ?? "The graphics card", Read(node, 10), Read(node, 12), Read(node, 11)));
        }
        return links;
    }

    // pciprop.h, DEVPKEY_PciDevice_*: 10 current lanes, 11 highest generation, 12 most lanes
    [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid Set; public uint Id; }
    static readonly Guid PciDevice = new("3ab22e31-8264-4b4e-9af5-a8d2d8e33e62");

    static int Read(uint node, uint what)
    {
        var key = new DEVPROPKEY { Set = PciDevice, Id = what };
        uint size = 4;
        return CM_Get_DevNode_PropertyW(node, ref key, out var type, out var value, ref size, 0) == 0 && type == 7 && size == 4 ? value : 0;   // 7 = DEVPROP_TYPE_UINT32
    }

    static string IdOf(uint node)
    {
        var text = new char[260];
        return CM_Get_Device_IDW(node, text, text.Length, 0) == 0 ? new string(text).TrimEnd('\0') : "";
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_IDW(uint node, [Out] char[] text, int length, uint flags);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_PropertyW(uint node, ref DEVPROPKEY key, out uint type, out int value, ref uint size, uint flags);
}
