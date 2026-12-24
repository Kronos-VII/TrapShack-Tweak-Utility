using System.Text.Json;

namespace TrapShack.Core.Drivers;

/// <summary>Reads the PC, the board and every device with its current driver. Only reads. Blocking: call off the UI thread.</summary>
public static class PcDetect
{
    const string Script = @"
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$ErrorActionPreference = 'SilentlyContinue'
$inv = [Globalization.CultureInfo]::InvariantCulture
$cs = Get-CimInstance Win32_ComputerSystem
$prod = Get-CimInstance Win32_ComputerSystemProduct | Select-Object -First 1
$b = Get-CimInstance Win32_BaseBoard | Select-Object -First 1
$bios = Get-CimInstance Win32_BIOS | Select-Object -First 1
$chassis = @(Get-CimInstance Win32_SystemEnclosure | ForEach-Object { $_.ChassisTypes } | ForEach-Object { [int]$_ })
$bat = @(Get-CimInstance Win32_Battery).Count
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
$gpu = @(Get-CimInstance Win32_VideoController | ForEach-Object { ""$($_.Name)"".Trim() } | Where-Object { $_ })
$os = Get-CimInstance Win32_OperatingSystem
$cv = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$sd = @{}
foreach ($d in @(Get-CimInstance Win32_PnPSignedDriver)) { if ($d.DeviceID -and -not $sd.ContainsKey($d.DeviceID)) { $sd[$d.DeviceID] = $d } }
$dev = @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.DeviceID -and $_.Present -ne $false } | ForEach-Object {
  $d = $sd[$_.DeviceID]
  [pscustomobject]@{
    id = ""$($_.DeviceID)""; name = ""$($_.Name)""; cls = ""$($_.PNPClass)""; mfr = ""$($_.Manufacturer)""
    hw = @($_.HardwareID | Where-Object { $_ }); compat = @($_.CompatibleID | Where-Object { $_ }); err = [int]$_.ConfigManagerErrorCode
    ver = $(if ($d) { ""$($d.DriverVersion)"" } else { '' })
    date = $(if ($d -and $d.DriverDate) { $d.DriverDate.ToUniversalTime().ToString('yyyy-MM-dd', $inv) } else { '' })
    prov = $(if ($d) { ""$($d.DriverProviderName)"" } else { '' })
    inf = $(if ($d) { ""$($d.InfName)"" } else { '' })
  } })
[pscustomobject]@{
  maker = ""$($cs.Manufacturer)"".Trim(); model = ""$($cs.Model)"".Trim(); family = ""$($cs.SystemFamily)"".Trim(); version = ""$($prod.Version)"".Trim()
  pcType = [int]$cs.PCSystemType; chassis = $chassis; battery = $bat
  boardMaker = ""$($b.Manufacturer)"".Trim(); board = ""$($b.Product)"".Trim()
  biosVer = ""$($bios.SMBIOSBIOSVersion)"".Trim(); biosDate = $(try { $bios.ReleaseDate.ToUniversalTime().ToString('yyyy-MM-dd', $inv) } catch { '' })
  cpu = ""$($cpu.Name)"".Trim(); cpuMaker = ""$($cpu.Manufacturer)"".Trim()
  gpu = $gpu
  os = ""$($os.Caption)"".Replace('Microsoft ', '').Trim(); build = ""$($cv.CurrentBuild).$($cv.UBR)""; display = ""$($cv.DisplayVersion)""
  devices = $dev
} | ConvertTo-Json -Depth 4 -Compress";

    // chassis types that mean a portable PC (Win32_SystemEnclosure)
    static readonly int[] LaptopChassis = { 8, 9, 10, 11, 12, 14, 18, 21, 30, 31, 32 };

    public static PcProfile Read()
    {
        var r = Shell.AskPowerShell(Script, 300_000);
        var json = r.Output.Trim();
        var start = json.IndexOf('{');
        if (start < 0) throw new InvalidOperationException("Windows didn't return the device list. " + r.Error.Trim());
        using var doc = JsonDocument.Parse(json[start..]);
        var root = doc.RootElement;

        var pc = new PcProfile
        {
            Maker = S(root, "maker"),
            Model = Pick(S(root, "family"), S(root, "version"), S(root, "model")),
            BoardMaker = S(root, "boardMaker"),
            BoardModel = S(root, "board"),
            BiosVersion = S(root, "biosVer"),
            BiosDate = S(root, "biosDate"),
            Cpu = S(root, "cpu"),
            HasBattery = N(root, "battery") > 0,
            Windows = (S(root, "os") + " " + S(root, "display")).Trim(),
            WindowsBuild = S(root, "build"),
        };
        var cpuMaker = S(root, "cpuMaker");
        pc.CpuVendor = cpuMaker.Contains("AMD", StringComparison.OrdinalIgnoreCase) || pc.Cpu.Contains("AMD", StringComparison.OrdinalIgnoreCase) ? "AMD"
                     : cpuMaker.Contains("Intel", StringComparison.OrdinalIgnoreCase) || pc.Cpu.Contains("Intel", StringComparison.OrdinalIgnoreCase) ? "Intel" : "";
        pc.Gpus = Arr(root, "gpu").Select(e => e.GetString() ?? "")
                                  .Where(g => g.Length > 0 && !g.Contains("Basic Display", StringComparison.OrdinalIgnoreCase)
                                                           && !g.Contains("Remote Display", StringComparison.OrdinalIgnoreCase))
                                  .Distinct().ToList();
        var chassis = Arr(root, "chassis").Select(e => e.ValueKind == JsonValueKind.Number ? e.GetInt32() : 0).ToList();
        pc.IsLaptop = N(root, "pcType") == 2 || chassis.Any(c => LaptopChassis.Contains(c));

        foreach (var d in Arr(root, "devices"))
        {
            var info = new DeviceInfo
            {
                InstanceId = S(d, "id"),
                Name = S(d, "name"),
                Class = S(d, "cls"),
                Manufacturer = S(d, "mfr"),
                HardwareIds = Arr(d, "hw").Select(e => e.ToString()).Where(x => x.Length > 0).ToList(),
                CompatibleIds = Arr(d, "compat").Select(e => e.ToString()).Where(x => x.Length > 0).ToList(),
                DriverVersion = S(d, "ver"),
                DriverDate = DateTime.TryParseExact(S(d, "date"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                                                    System.Globalization.DateTimeStyles.None, out var dt) ? dt : null,
                DriverProvider = S(d, "prov"),
                InfName = S(d, "inf"),
                ProblemCode = (int)N(d, "err"),
            };
            if (info.InstanceId.Length > 0) pc.Devices.Add(info);
        }
        Log.Info($"[Drivers] Read {pc.Devices.Count} devices on {pc.PcName}");
        return pc;
    }

    /// <summary>On laptops the family ("Legion 7 16IAX7") or version ("ThinkPad X1 Carbon Gen 11") is the readable name;
    /// on Lenovo the model field is just a machine-type code.</summary>
    internal static string Pick(string family, string version, string model)
    {
        static bool Useful(string s) => s.Length > 2 && !s.Contains("To Be Filled", StringComparison.OrdinalIgnoreCase)
                                        && !s.Contains("System Product", StringComparison.OrdinalIgnoreCase) && !s.Equals("Default string", StringComparison.OrdinalIgnoreCase);
        if (Useful(version) && version.Any(char.IsLetter) && version.Contains(' ')) return version;
        if (Useful(model)) return model;
        if (Useful(family)) return family;
        return model;
    }

    static string S(JsonElement e, string n) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind != JsonValueKind.Null
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()).Trim() : "";

    static double N(JsonElement e, string n) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

    /// <summary>PowerShell writes a one-item array as a single value, so both shapes are accepted.</summary>
    static IEnumerable<JsonElement> Arr(JsonElement e, string n)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(n, out var v)) return Array.Empty<JsonElement>();
        return v.ValueKind switch
        {
            JsonValueKind.Array => v.EnumerateArray().ToList(),
            JsonValueKind.Null or JsonValueKind.Undefined => Array.Empty<JsonElement>(),
            _ => new[] { v },
        };
    }
}
