using System.Text.Json;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace TrapShack.Core;

public sealed record InfoRow(string Label, string Value)
{
    /// <summary>For a drive: how full it is, 0 to 1, and the words for it. Below 0: not known, so nothing is shown.</summary>
    public double Full { get; init; } = -1;
    public string FullText { get; init; } = "";
    public bool HasFull => Full >= 0;
}

/// <summary>One card on the System info page: what it is, the one-line answer under its title, and the details.</summary>
public sealed record InfoSection(string Title, string Glyph, List<InfoRow> Rows, string Sub = "")
{
    /// <summary>A live figure for the ring around the card's icon: memory in use, how full the drives are. Null on cards without one.</summary>
    public InfoGauge? Gauge { get; init; }
}

/// <summary>How full something is (0 to 1) and the words for it; changes show at once on the card.</summary>
public sealed class InfoGauge : System.ComponentModel.INotifyPropertyChanged
{
    double _level = -1; string _text = "";
    public double Level { get => _level; set { if (Math.Abs(_level - value) < 0.0005) return; _level = value; Changed(nameof(Level)); } }
    public string Text { get => _text; set { if (_text == value) return; _text = value; Changed(nameof(Text)); } }
    /// <summary>For the drives: "1.2 TB free".</summary>
    public string Left { get; init; } = "";
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    void Changed(string n) => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(n));

    /// <summary>Physical memory in use right now, as Task Manager counts it.</summary>
    public void ShowMemory()
    {
        if (Sensors.Ram() is not { Pct: >= 0 } ram) return;
        Level = Math.Clamp(ram.Pct / 100, 0, 1);
        Text = $"{ram.Pct:0}% in use";
    }

    /// <summary>A size in terabytes or gigabytes, counted the way File Explorer does.</summary>
    internal static string Size(double bytes) => bytes >= 1L << 40 ? $"{bytes / (1L << 40):0.##} TB" : $"{bytes / (1 << 30):0} GB";

    /// <summary>How full the PC's drives are, all fixed drives together.</summary>
    public static InfoGauge? Drives()
    {
        try
        {
            var fixedDrives = System.IO.DriveInfo.GetDrives().Where(d => d.DriveType == System.IO.DriveType.Fixed && d.IsReady && d.TotalSize > 0).ToList();
            if (fixedDrives.Count == 0) return null;
            double total = fixedDrives.Sum(d => (double)d.TotalSize), free = fixedDrives.Sum(d => (double)d.TotalFreeSpace);
            var used = (total - free) / total;
            return new InfoGauge { Level = Math.Clamp(used, 0, 1), Text = $"{used * 100:0}% full", Left = Size(free) + " free" };
        }
        catch { return null; }
    }
}

/// <summary>Reads detailed hardware and OS information (WMI/CIM through Windows PowerShell). Blocking: call off the UI thread.</summary>
public static class HardwareInfo
{
    const string Script = @"
$inv = [Globalization.CultureInfo]::InvariantCulture
$c = Get-CimInstance Win32_Processor | Select-Object -First 1
$g = @(Get-CimInstance Win32_VideoController)
$b = Get-CimInstance Win32_BaseBoard | Select-Object -First 1
$bios = Get-CimInstance Win32_BIOS | Select-Object -First 1
$m = @(Get-CimInstance Win32_PhysicalMemory)
$d = @(Get-PhysicalDisk -ErrorAction SilentlyContinue)
$os = Get-CimInstance Win32_OperatingSystem
$vr = @(@(Get-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11cd-be05-08002be10318}\0*' -ErrorAction SilentlyContinue) +
       @(Get-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\Video\*\0000' -ErrorAction SilentlyContinue) |
       Where-Object { $_.DriverDesc -and $_.'HardwareInformation.qwMemorySize' } |
       ForEach-Object { $v = $_.'HardwareInformation.qwMemorySize'
                        [pscustomobject]@{ name=""$($_.DriverDesc)"".Trim(); mem=$(try { if ($v -is [byte[]]) { [double][BitConverter]::ToUInt64($v, 0) } else { [double]$v } } catch { 0 }) } })
$slots = $null; try { $slots = (Get-CimInstance Win32_PhysicalMemoryArray -ErrorAction Stop | Measure-Object -Property MemoryDevices -Sum).Sum } catch {}
$tpm = $null
try {
  $t = Get-CimInstance -Namespace root/cimv2/security/microsofttpm -ClassName Win32_Tpm -ErrorAction Stop
  $tpm = 'none'
  if ($t) { $tpm = [pscustomobject]@{ ver = ""$($t.SpecVersion)"".Split(',')[0].Trim(); on = [bool]$t.IsEnabled_InitialValue; act = [bool]$t.IsActivated_InitialValue } }
} catch {}
$sb = ''; try { $sb = ""$(Confirm-SecureBootUEFI -ErrorAction Stop)"" } catch {
  if ($_.Exception -is [System.PlatformNotSupportedException]) { $sb = 'unsupported' }
  else { try { $sb = ""$([bool](Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\SecureBoot\State' -Name UEFISecureBootEnabled -ErrorAction Stop).UEFISecureBootEnabled)"" } catch { $sb = 'unknown' } }
}
$dg = $null
try {
  $x = Get-CimInstance -Namespace root/Microsoft/Windows/DeviceGuard -ClassName Win32_DeviceGuard -ErrorAction Stop
  $dg = [pscustomobject]@{ vbs = [int]$x.VirtualizationBasedSecurityStatus; run = @($x.SecurityServicesRunning | ForEach-Object { [int]$_ }) }
} catch {}
$net = @()
try {
  $net = @(Get-NetAdapter -Physical -ErrorAction Stop | Where-Object { $_.Status -eq 'Up' } | ForEach-Object {
    $ip = (Get-NetIPAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue | Select-Object -First 1).IPAddress
    $dns = @((Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses)
    [pscustomobject]@{ desc=""$($_.InterfaceDescription)""; speed=""$($_.LinkSpeed)""; media=""$($_.PhysicalMediaType)""; ip=""$ip""; dns=($dns -join ', ') } })
} catch {}
[pscustomobject]@{
  cpu = [pscustomobject]@{ name=$c.Name.Trim(); cores=$c.NumberOfCores; threads=$c.NumberOfLogicalProcessors; mhz=$c.MaxClockSpeed; l3=$c.L3CacheSize; socket=$c.SocketDesignation }
  gpu = @($g | ForEach-Object { $n = $_.Name; $real = ($vr | Where-Object { $_.name -eq ""$n"".Trim() -and $_.mem -gt 0 } | Select-Object -First 1).mem
                                $dd = $(try { $_.DriverDate.ToUniversalTime().ToString('yyyy-MM-dd', $inv) } catch { '' })
                                [pscustomobject]@{ name=$n; driver=$_.DriverVersion; date=$dd; vram=$(if ($real) { $real } else { $_.AdapterRAM }); w=$_.CurrentHorizontalResolution; h=$_.CurrentVerticalResolution; hz=$_.CurrentRefreshRate } })
  boardMaker = ""$($b.Manufacturer)"".Trim()
  board = ""$($b.Product)"".Trim()
  biosVer = ""$($bios.SMBIOSBIOSVersion)"".Trim()
  biosDate = $(try { $bios.ReleaseDate.ToUniversalTime().ToString('yyyy-MM-dd', $inv) } catch { '' })
  firmware = ""$env:firmware_type""
  ram = @($m | ForEach-Object { [pscustomobject]@{ cap=$_.Capacity; mhz=$_.ConfiguredClockSpeed; maker=""$($_.Manufacturer)"".Trim(); part=""$($_.PartNumber)"".Trim(); type=[int]$_.SMBIOSMemoryType } })
  slots = $slots
  disks = @($d | ForEach-Object { [pscustomobject]@{ id=""$($_.DeviceId)""; name=$_.FriendlyName; type=""$($_.MediaType)""; bus=""$($_.BusType)""; size=$_.Size; health=""$($_.HealthStatus)"" } })
  os = [pscustomobject]@{ caption=$os.Caption; installed=$os.InstallDate.ToString('yyyy-MM-dd', $inv); boot=$os.LastBootUpTime.ToString('yyyy-MM-dd HH:mm', $inv) }
  tpm = $tpm
  secureBoot = $sb
  dg = $dg
  net = $net
} | ConvertTo-Json -Depth 5 -Compress";

    // icons (Segoe MDL2 Assets)
    const string GOs = "windows", GCpu = "", GGpu = "gpu", GRam = "", GBoard = "", GDisk = "", GNet = "", GShield = "";

    /// <summary>Only a PC that really can't do it is "not supported": a check that failed says so.</summary>
    internal static string SecureBoot(string said) => said switch { "True" => "On", "False" => "Off", "unsupported" => "Not supported here", _ => "Couldn't check" };
    internal static string NoTpm(string said) => said == "none" ? "Not found" : "Couldn't check";

    /// <summary>"2 × 16 GB", or "16 GB + 8 GB" when the sticks differ.</summary>
    internal static string SlotText(FullSpeed.Link l) => l.Lanes > 0 && l.MostLanes > 0 ? $"{l.Lanes} of {l.MostLanes} lanes" : "";

    internal static string Sticks(IEnumerable<double> gb)
    {
        var sizes = gb.GroupBy(g => Math.Round(g, 1)).OrderByDescending(g => g.Key).ToList();
        return string.Join(" + ", sizes.Select(g => (sizes.Count == 1 || g.Count() > 1 ? $"{g.Count()} × " : "") + $"{g.Key:0.#} GB"));
    }

    /// <summary>"C:, D:  412 GB free of 931 GB", counted the way File Explorer does.</summary>
    internal static string SpaceText(List<string> letters, double free, double total)
    {
        return $"{string.Join(", ", letters)}  {InfoGauge.Size(free)} free of {InfoGauge.Size(total)}";
    }

    /// <summary>Space on each physical drive, by its number: all its letters together. A drive without a letter, or a pool over several, isn't in it.</summary>
    static Dictionary<int, (List<string> Letters, double Free, double Total)> DiskSpace()
    {
        var all = new Dictionary<int, (List<string>, double, double)>();
        try
        {
            foreach (var (disk, letters) in DriveTemps.LettersByDisk())
            {
                var on = letters.Select(l => new System.IO.DriveInfo(l)).Where(d => d.IsReady && d.TotalSize > 0).ToList();
                if (on.Count > 0) all[disk] = (on.Select(d => d.Name.TrimEnd('\\')).ToList(), on.Sum(d => (double)d.TotalFreeSpace), on.Sum(d => (double)d.TotalSize));
            }
        }
        catch (Exception ex) { Log.Quiet("Space on each drive: " + ex.Message); }
        return all;
    }

    internal static InfoSection ScreenCard(List<ScreenNow> screens) => new("Screens", "\uE7F4",
        screens.Select((s, i) => new InfoRow(screens.Count == 1 ? "Screen" : $"Screen {i + 1}", (s.Name.Length > 0 ? s.Name + "\n" : "") + s.Text + (s.Main && screens.Count > 1 ? ", main screen" : ""))).ToList(),
        screens.Count == 1 ? "1 screen is on" : $"{screens.Count} screens are on");

    /// <summary>The kind of memory, by its number in the SMBIOS standard. One that isn't in the list says nothing.</summary>
    internal static string MemoryType(int code) => code switch { 24 => "DDR3", 26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2", 29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5", _ => "" };

    /// <summary>True when a new reading says the same, so the cards on screen can stay as they are.</summary>
    internal static bool Same(List<InfoSection> a, List<InfoSection> b) =>
        a.Count == b.Count && a.Zip(b).All(x => x.First.Title == x.Second.Title && x.First.Sub == x.Second.Sub && x.First.Rows.SequenceEqual(x.Second.Rows));

    static JsonElement ByPowerShell()
    {
        var r = Shell.AskPowerShell(Script, 60_000);
        if (!r.Ok || string.IsNullOrWhiteSpace(r.Output)) throw new InvalidOperationException(r.Error);
        var json = r.Output.Trim();
        var start = json.IndexOf('{');
        return JsonDocument.Parse(start > 0 ? json[start..] : json).RootElement;
    }

    /// <summary>
    /// What the script above reads, asked straight from Windows and all at the same time: a moment instead of seconds. Null
    /// when one of the main parts doesn't answer; the script is asked then.
    /// </summary>
    static JsonElement? Direct()
    {
        if (Shell.DryRunner != null) return null;
        try
        {
            static Task<T> Get<T>(Func<T> read) => Task.Run(read);
            // the parts the script can do without either
            static Task<T?> Maybe<T>(Func<T?> read) where T : class => Task.Run(() => { try { return read(); } catch { return null; } });
            static JsonArray List(IEnumerable<JsonNode?> items) => new(items.ToArray());
            static string Day(DateTime? at, string how = "yyyy-MM-dd") => at?.ToString(how, System.Globalization.CultureInfo.InvariantCulture) ?? "";

            var cpu = Get(() => Wmi.Ask(Wmi.Main, "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed, L3CacheSize, SocketDesignation FROM Win32_Processor")[0]);
            var gpus = Get(() => Wmi.Ask(Wmi.Main, "SELECT Name, DriverVersion, DriverDate, AdapterRAM, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate FROM Win32_VideoController"));
            var board = Get(() => Wmi.Ask(Wmi.Main, "SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault());
            var bios = Get(() => Wmi.Ask(Wmi.Main, "SELECT SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault());
            var ram = Get(() => Wmi.Ask(Wmi.Main, "SELECT Capacity, ConfiguredClockSpeed, Manufacturer, PartNumber, SMBIOSMemoryType FROM Win32_PhysicalMemory"));
            var os = Get(() => Wmi.Ask(Wmi.Main, "SELECT Caption, InstallDate, LastBootUpTime FROM Win32_OperatingSystem")[0]);
            var slots = Maybe<object>(() => Wmi.Ask(Wmi.Main, "SELECT MemoryDevices FROM Win32_PhysicalMemoryArray").Sum(a => a.Number("MemoryDevices")));
            var disks = Maybe(() => Wmi.Ask(@"root\Microsoft\Windows\Storage", "SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus FROM MSFT_PhysicalDisk"));
            var vram = Get(VideoMemory);
            var tpm = Get(Tpm);
            var guard = Maybe(() => Wmi.Ask(@"root\Microsoft\Windows\DeviceGuard", "SELECT VirtualizationBasedSecurityStatus, SecurityServicesRunning FROM Win32_DeviceGuard").FirstOrDefault());
            var net = Maybe(Connections);
            var secure = Get(SecureBootState);
            Task.WaitAll(cpu, gpus, board, bios, ram, os, slots, disks, vram, tpm, guard, net, secure);

            var (c, b, f, w) = (cpu.Result, board.Result, bios.Result, os.Result);
            var root = new JsonObject
            {
                ["cpu"] = new JsonObject { ["name"] = c.Text("Name"), ["cores"] = c.Number("NumberOfCores"), ["threads"] = c.Number("NumberOfLogicalProcessors"), ["mhz"] = c.Number("MaxClockSpeed"), ["l3"] = c.Number("L3CacheSize"), ["socket"] = c.Text("SocketDesignation") },
                ["gpu"] = List(gpus.Result.Select(g => new JsonObject
                {
                    ["name"] = g.Text("Name"), ["driver"] = g.Text("DriverVersion"), ["date"] = Day(g.Time("DriverDate")?.ToUniversalTime()),
                    ["vram"] = vram.Result.FirstOrDefault(v => v.Name.Equals(g.Text("Name"), StringComparison.OrdinalIgnoreCase) && v.Bytes > 0) is { Bytes: > 0 } real ? real.Bytes : g.Number("AdapterRAM"),
                    ["w"] = g.Number("CurrentHorizontalResolution"), ["h"] = g.Number("CurrentVerticalResolution"), ["hz"] = g.Number("CurrentRefreshRate"),
                })),
                ["boardMaker"] = b?.Text("Manufacturer") ?? "", ["board"] = b?.Text("Product") ?? "",
                ["biosVer"] = f?.Text("SMBIOSBIOSVersion") ?? "", ["biosDate"] = Day(f?.Time("ReleaseDate")?.ToUniversalTime()),
                ["firmware"] = Environment.GetEnvironmentVariable("firmware_type") ?? "",
                ["ram"] = List(ram.Result.Select(m => new JsonObject { ["cap"] = m.Number("Capacity"), ["mhz"] = m.Number("ConfiguredClockSpeed"), ["maker"] = m.Text("Manufacturer"), ["part"] = m.Text("PartNumber"), ["type"] = m.Number("SMBIOSMemoryType") })),
                ["slots"] = slots.Result is double many ? many : null,
                ["disks"] = List((disks.Result ?? new()).Select(d => new JsonObject
                {
                    ["id"] = d.Text("DeviceId"), ["name"] = d.Text("FriendlyName"), ["type"] = KindOfDisk(d.Number("MediaType")), ["bus"] = Bus((int)d.Number("BusType")), ["size"] = d.Number("Size"),
                    ["health"] = d.Number("HealthStatus") switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" },
                })),
                ["os"] = new JsonObject { ["caption"] = w.Text("Caption"), ["installed"] = Day(w.Time("InstallDate")), ["boot"] = Day(w.Time("LastBootUpTime"), "yyyy-MM-dd HH:mm") },
                ["tpm"] = tpm.Result, ["secureBoot"] = secure.Result,
                ["dg"] = guard.Result is { } g2 ? new JsonObject { ["vbs"] = g2.Number("VirtualizationBasedSecurityStatus"), ["run"] = List(((g2["SecurityServicesRunning"] as uint[]) ?? Array.Empty<uint>()).Select(r => (JsonNode?)(int)r)) } : null,
                ["net"] = net.Result ?? new JsonArray(),
            };
            return JsonDocument.Parse(root.ToJsonString()).RootElement;
        }
        catch (Exception ex) { Log.Quiet("System info: asking PowerShell instead (" + (ex.InnerException ?? ex).Message.Trim() + ")"); return null; }
    }

    /// <summary>The words PowerShell's Get-PhysicalDisk uses for the same numbers.</summary>
    internal static string KindOfDisk(double media) => media switch { 3 => "HDD", 4 => "SSD", 5 => "SCM", _ => "Unspecified" };
    static string Bus(int bus) => bus switch
    {
        1 => "SCSI", 2 => "ATAPI", 3 => "ATA", 4 => "1394", 5 => "SSA", 6 => "Fibre Channel", 7 => "USB", 8 => "RAID", 9 => "iSCSI", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC",
        14 => "Virtual", 15 => "File Backed Virtual", 16 => "Spaces", 17 => "NVMe", 18 => "SCM", 19 => "UFS", _ => "Unknown",
    };

    /// <summary>The real memory of each graphics card, from its driver's own entry.</summary>
    static List<(string Name, double Bytes)> VideoMemory()
    {
        var list = new List<(string, double)>();
        using var machine = RegUtil.Base(Microsoft.Win32.RegistryHive.LocalMachine);
        void Add(Microsoft.Win32.RegistryKey? card)
        {
            if (card?.GetValue("DriverDesc") is not string name || card.GetValue("HardwareInformation.qwMemorySize") is not { } size) return;
            list.Add((name.Trim(), size is byte[] { Length: >= 8 } raw ? BitConverter.ToUInt64(raw, 0) : size is long l ? (ulong)l : size is int i ? (uint)i : 0));
        }
        void Each(string path, Func<string, string?> entry)
        {
            using var all = machine.OpenSubKey(path);
            foreach (var name in all?.GetSubKeyNames() ?? Array.Empty<string>())
                if (entry(name) is { } sub)
                    try { using var k = all!.OpenSubKey(sub); Add(k); } catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { }
        }
        Each(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11cd-be05-08002be10318}", n => n.StartsWith('0') ? n : null);
        Each(@"SYSTEM\CurrentControlSet\Control\Video", n => n + @"\0000");
        return list;
    }

    /// <summary>The security chip. One of the current kind (2.0) is known at once; for anything else Windows' slower list is asked.</summary>
    static JsonNode? Tpm()
    {
        static JsonNode Chip(string version, bool on, bool active) => new JsonObject { ["ver"] = version, ["on"] = on, ["act"] = active };
        try { if (Tbsi_GetDeviceInfo(16, out var chip) == 0 && chip.Version == 2) return Chip("2.0", true, true); } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        try
        {
            return Wmi.Ask(@"root\cimv2\Security\MicrosoftTpm", "SELECT SpecVersion, IsEnabled_InitialValue, IsActivated_InitialValue FROM Win32_Tpm").FirstOrDefault() is { } t
                ? Chip(t.Text("SpecVersion").Split(',')[0].Trim(), t.Yes("IsEnabled_InitialValue"), t.Yes("IsActivated_InitialValue")) : "none";
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential)] struct TpmDevice { public uint Struct, Version, Interface, Revision; }
    [DllImport("tbs.dll")] static extern uint Tbsi_GetDeviceInfo(uint size, out TpmDevice info);

    /// <summary>What Windows noted when it started. Without a note: a PC with a legacy BIOS can't have it, any other isn't known.</summary>
    static string SecureBootState()
    {
        if (RegUtil.ReadInt(Microsoft.Win32.RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") is { } on) return on != 0 ? "True" : "False";
        return Environment.GetEnvironmentVariable("firmware_type") == "UEFI" ? "unknown" : "unsupported";
    }

    /// <summary>The real network adapters that are connected.</summary>
    static JsonArray Connections()
    {
        var ways = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
        static int? Index(System.Net.NetworkInformation.NetworkInterface n) { try { return n.GetIPProperties().GetIPv4Properties()?.Index; } catch (System.Net.NetworkInformation.NetworkInformationException) { return null; } }
        var list = new JsonArray();
        foreach (var a in Wmi.Ask(@"root\StandardCimv2", "SELECT InterfaceIndex, InterfaceDescription, HardwareInterface, InterfaceOperationalStatus, TransmitLinkSpeed, NdisPhysicalMedium FROM MSFT_NetAdapter"))
        {
            if (!a.Yes("HardwareInterface") || a.Number("InterfaceOperationalStatus") != 1) continue;
            var ip = ways.FirstOrDefault(n => Index(n) == (int)a.Number("InterfaceIndex"))?.GetIPProperties();
            const System.Net.Sockets.AddressFamily v4 = System.Net.Sockets.AddressFamily.InterNetwork;
            list.Add(new JsonObject
            {
                ["desc"] = a.Text("InterfaceDescription"), ["speed"] = LinkSpeed((decimal)a.Number("TransmitLinkSpeed")),
                ["media"] = a.Number("NdisPhysicalMedium") switch { 1 => "Wireless LAN", 8 => "Wireless WAN", 9 => "Native 802.11", 10 => "BlueTooth", 14 => "802.3", _ => "Unspecified" },
                ["ip"] = ip?.UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == v4)?.Address.ToString() ?? "",
                ["dns"] = string.Join(", ", ip?.DnsAddresses.Where(d => d.AddressFamily == v4).Select(d => d.ToString()) ?? Array.Empty<string>()),
            });
        }
        return list;
    }

    /// <summary>"2.5 Gbps", rounded the way Windows writes it.</summary>
    internal static string LinkSpeed(decimal bits)
    {
        var units = new[] { "", "K", "M", "G", "T" };
        var i = 0;
        for (; bits >= 1000 && i < units.Length - 1; i++) bits /= 1000;
        return Math.Round(bits, 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " " + units[i] + "bps";
    }

    public static List<InfoSection> Collect(SystemInfo sys) => Collect(sys, false);

    /// <param name="slowly">Only the tests: with PowerShell, to compare the two.</param>
    internal static List<InfoSection> Collect(SystemInfo sys, bool slowly)
    {
        var result = new List<InfoSection>();
        JsonElement root;
        try { root = (slowly ? null : Direct()) ?? ByPowerShell(); }
        catch (Exception ex)
        {
            Log.Error("Hardware query failed: " + ex.Message);
            result.Add(new InfoSection("This PC", GOs, new()
            {
                new("Windows", sys.FriendlyOs), new("Processor", sys.Cpu),
                new("Graphics", sys.Gpus.Count > 0 ? string.Join(", ", sys.Gpus) : "Not detected"), new("Memory", $"{sys.RamGb:0.#} GB"), new("Device", sys.DeviceType),
            }, "Details couldn't be read, so this is the short version"));
            return result;
        }

        static IEnumerable<JsonElement> Items(JsonElement root, string n) =>
            !root.TryGetProperty(n, out var e) ? Array.Empty<JsonElement>()
            : e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : e.ValueKind == JsonValueKind.Object ? new[] { e } : Array.Empty<JsonElement>();
        static string S(JsonElement e, string n) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind != JsonValueKind.Null
                ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()).Trim() : "";
        static double N(JsonElement e, string n) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
        static void Add(List<InfoRow> rows, string label, string value) { if (!string.IsNullOrWhiteSpace(value)) rows.Add(new(label, value)); }

        // how each separate card is connected; a card that doesn't say is left out
        static Dictionary<string, (string Lanes, string Bar)> CardFacts(SystemInfo pc)
        {
            var facts = new Dictionary<string, (string, string)>();
            if (pc.IsVirtualMachine) return facts;
            try
            {
                var links = FullSpeed.Links();
                foreach (var card in FullSpeed.CardWindows()) facts.TryAdd(card.Name, (SlotText(links.FirstOrDefault(l => l.Name == card.Name)), FullSpeed.BarText(card)));
            }
            catch (Exception ex) { Log.Error("Graphics card slot: " + ex.Message); }
            return facts;
        }

        // the script's dates, written like every other date in the app
        static string Date(string s) => DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "yyyy-MM-dd HH:mm" }, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
            ? d.ToString("d MMM yyyy") + (s.Length > 10 ? ", " + d.ToString("t") : "") : s;

        // ---- Operating system
        var os = root.TryGetProperty("os", out var o) ? o : default;
        var osRows = new List<InfoRow>();
        Add(osRows, "Edition", S(os, "caption").Replace("Microsoft ", ""));
        Add(osRows, "Version", sys.DisplayVersion);
        Add(osRows, "Build", sys.Build > 0 ? $"{sys.Build}.{sys.Ubr}" : "");
        Add(osRows, "Installed", Date(S(os, "installed")));
        Add(osRows, "Last restart", Date(S(os, "boot")));
        Add(osRows, "Domain", sys.DomainJoined ? "Joined to a domain" : "Not joined");
        result.Add(new InfoSection("Operating system", GOs, osRows, $"{sys.OsName}, {sys.DeviceType}"));

        // ---- CPU
        var cpu = root.TryGetProperty("cpu", out var c) ? c : default;
        var cpuRows = new List<InfoRow>();
        Add(cpuRows, "Cores", N(cpu, "cores") > 0 ? $"{N(cpu, "cores"):0} cores, {N(cpu, "threads"):0} threads" : "");
        Add(cpuRows, "Base clock", N(cpu, "mhz") > 0 ? $"{N(cpu, "mhz") / 1000.0:0.00} GHz" : "");
        Add(cpuRows, "L3 cache", N(cpu, "l3") > 0 ? $"{N(cpu, "l3") / 1024.0:0.#} MB" : "");
        Add(cpuRows, "Socket", S(cpu, "socket"));
        Add(cpuRows, "Vendor", sys.CpuBrand + (sys.HasX3D ? ", 3D V-Cache" : ""));
        result.Add(new InfoSection("Processor", GCpu, cpuRows, S(cpu, "name").Length > 0 ? S(cpu, "name") : sys.Cpu));

        var screens = ScreenRefresh.Now();
        // ---- GPU: one card each, numbered as on the Temperatures page
        var gpus = SystemInfo.CardsFirst(Items(root, "gpu").Where(g => !S(g, "name").Contains("Basic", StringComparison.OrdinalIgnoreCase)), g => S(g, "name"));
        var cardFacts = CardFacts(sys);
        for (var i = 0; i < gpus.Count; i++)
        {
            var g = gpus[i];
            var rows = new List<InfoRow>();
            var vram = N(g, "vram");
            // the real size comes from the driver's registry entry; Win32_VideoController.AdapterRAM is 32-bit and stops
            // just under 4 GB, so a value in that last stretch is the cap, not the card, and is left out
            Add(rows, "VRAM", vram > 0 && (vram < 4.0e9 || vram >= 4294967296.0) ? $"{vram / 1073741824.0:0.#} GB" : "");
            if (cardFacts.TryGetValue(S(g, "name"), out var slot)) { Add(rows, "Slot", slot.Lanes); Add(rows, "Resizable BAR", slot.Bar); }
            Add(rows, "Driver", S(g, "driver"));
            Add(rows, "Driver date", Date(S(g, "date")));
            if (screens.Count == 0) Add(rows, "Display", N(g, "w") > 0 ? $"{N(g, "w"):0} × {N(g, "h"):0}" : "");
            if (screens.Count == 0) Add(rows, "Refresh rate", N(g, "hz") > 1 ? $"{N(g, "hz"):0} Hz" : "");
            result.Add(new InfoSection(gpus.Count > 1 ? $"Graphics {i + 1}" : "Graphics", GGpu, rows, S(g, "name")));
        }

        // ---- Screens: every one that is on
        if (screens.Count > 0) result.Add(ScreenCard(screens));

        // ---- Memory
        var mods = Items(root, "ram").ToList();
        var ramRows = new List<InfoRow>();
        if (mods.Count > 0)
        {
            Add(ramRows, "Modules", Sticks(mods.Select(x => N(x, "cap") / 1073741824.0)));
            var slots = N(root, "slots");
            Add(ramRows, "Slots", slots >= mods.Count && slots > 0 ? $"{mods.Count} of {slots:0} used" : "");
            var mhz = mods.Max(x => N(x, "mhz"));
            Add(ramRows, "Speed", mhz > 0 ? $"{mhz:0} MT/s" : "");
            Add(ramRows, "Type", MemoryType((int)mods.Max(x => N(x, "type"))));
            Add(ramRows, "Maker", string.Join(", ", mods.Select(x => S(x, "maker")).Where(m => m.Length > 0 && !m.StartsWith("0000") && !m.Equals("Unknown", StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase)));
            Add(ramRows, "Part number", string.Join("\n", mods.Select(x => S(x, "part")).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)));
        }
        var memGauge = new InfoGauge(); memGauge.ShowMemory();
        result.Add(new InfoSection("Memory", GRam, ramRows, $"{sys.RamGb:0.#} GB usable") { Gauge = memGauge });

        // ---- Board and firmware
        var boardRows = new List<InfoRow>();
        Add(boardRows, "Maker", S(root, "boardMaker"));
        Add(boardRows, "BIOS", S(root, "biosVer"));
        Add(boardRows, "BIOS date", Date(S(root, "biosDate")));
        Add(boardRows, "Firmware", S(root, "firmware") switch { "UEFI" => "UEFI", "Legacy" => "Legacy BIOS", var f => f });
        result.Add(new InfoSection("Motherboard", GBoard, boardRows, S(root, "board").Length > 0 ? S(root, "board") : "Unknown board"));

        // ---- Storage
        var diskRows = new List<InfoRow>();
        double totalTb = 0;
        var di = 0;
        var space = DiskSpace();
        foreach (var d in Items(root, "disks"))
        {
            // name on one line, the facts under it, so nothing gets cut off
            di++;
            var size = N(d, "size") / 1e9;
            totalTb += size / 1000;
            var sizeText = size >= 1000 ? $"{size / 1000:0.#} TB" : $"{size:0} GB";
            var facts = string.Join(", ", new[] { $"{sizeText} {S(d, "type")}".Trim(), S(d, "bus"), S(d, "health") }.Where(x => x.Length > 0 && x != "Unspecified"));
            var on = int.TryParse(S(d, "id"), out var id) && space.TryGetValue(id, out var sp) ? sp : default;
            diskRows.Add(new($"Drive {di}", $"{S(d, "name")}\n{facts}") { Full = on.Total > 0 ? Math.Round((on.Total - on.Free) / on.Total, 2) : -1, FullText = on.Total > 0 ? SpaceText(on.Letters, on.Free, on.Total) : "" });
        }
        if (diskRows.Count > 0)
            result.Add(new InfoSection("Storage", GDisk, diskRows,
                $"{di} drive{(di == 1 ? "" : "s")}, {(totalTb >= 1 ? $"{totalTb:0.#} TB" : $"{totalTb * 1000:0} GB")} in total") { Gauge = InfoGauge.Drives() });

        // ---- Network: the connections that are up
        var nets = Items(root, "net").ToList();
        if (nets.Count > 0)
        {
            var ni = nets.FindIndex(x => !S(x, "media").Contains("802.11"));
            if (ni < 0) ni = 0;
            var n = nets[ni];
            var wifi = S(n, "media").Contains("802.11") || S(n, "desc").Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase)
                       || S(n, "desc").Contains("Wireless", StringComparison.OrdinalIgnoreCase);
            var rows = new List<InfoRow>();
            Add(rows, "Connection", wifi ? "Wi-Fi" : "Wired (Ethernet)");
            Add(rows, "Link speed", S(n, "speed"));
            Add(rows, "Local address", S(n, "ip"));
            Add(rows, "DNS", S(n, "dns"));
            if (nets.Count > 1) Add(rows, "Also connected", string.Join(", ", nets.Where((_, k) => k != ni).Select(x => S(x, "desc"))));
            result.Add(new InfoSection("Network", wifi ? "\uE701" : GNet, rows, S(n, "desc")));
        }

        // ---- Security features that matter for games and Windows 11
        var secRows = new List<InfoRow>();
        var sb = S(root, "secureBoot");
        Add(secRows, "Secure Boot", SecureBoot(sb));
        if (root.TryGetProperty("tpm", out var tpm) && tpm.ValueKind == JsonValueKind.Object)
        {
            var ver = S(tpm, "ver");
            var on = tpm.TryGetProperty("on", out var te) && te.ValueKind == JsonValueKind.True;
            Add(secRows, "TPM", (ver.Length > 0 ? ver : "Present") + (on ? ", on" : ", off in firmware"));
        }
        else Add(secRows, "TPM", NoTpm(S(root, "tpm")));
        if (root.TryGetProperty("dg", out var dg) && dg.ValueKind == JsonValueKind.Object)
        {
            var vbs = (int)N(dg, "vbs");
            Add(secRows, "Virtualization security", vbs switch { 2 => "Running", 1 => "Set up, not running", _ => "Off" });
            var running = Items(dg, "run").Select(x => x.ValueKind == JsonValueKind.Number ? x.GetInt32() : 0).ToList();
            Add(secRows, "Memory integrity", running.Contains(2) ? "On" : "Off");
        }
        if (secRows.Count > 0)
            result.Add(new InfoSection("Security", GShield, secRows, "What the hardware and Windows have switched on"));

        return result;
    }
}
