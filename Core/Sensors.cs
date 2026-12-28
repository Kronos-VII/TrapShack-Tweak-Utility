using LibreHardwareMonitor.Hardware;

namespace TrapShack.Core;

/// <param name="Exact">A temperature before rounding, for the live graph.</param>
/// <param name="Part">What it was read from, when the label doesn't say: a drive's letters and name.</param>
public sealed record SensorReading(string Label, string Value, bool Hot, double Pct = -1, double? Exact = null, (string Letters, string Name, int HotAt)? Part = null);

/// <summary>
/// Live temperatures, clocks and load through LibreHardwareMonitor. Its CPU access uses the PawnIO driver, which is loaded on demand;
/// if the driver or sensors are unavailable the app keeps working and simply reports no readings.
/// </summary>
public sealed class Sensors : IDisposable
{
    Computer? _pc;
    public string? Problem { get; private set; }
    /// <summary>The graphics cards the sensors found, in the same order as "GPU 1", "GPU 2".</summary>
    public List<string> GpuNames { get; private set; } = new();

    static Task<Sensors>? _early;

    /// <summary>Starts the sensors (it takes a moment) and takes one reading, so the first figures are there when a page asks.</summary>
    public static Task<Sensors> StartEarly() => _early ??= Task.Run(() =>
    {
        var s = new Sensors();
        if (s.Start()) s.Read();
        return s;
    });

    /// <summary>The driver the processor's temperature is read through. Graphics cards and drives don't need it.</summary>
    public static bool HasDriver => RegUtil.KeyExists(Microsoft.Win32.RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\PawnIO");
    /// <summary>That driver in Windows' own package list, from its maker.</summary>
    public static readonly AppDef Driver = new("pawnio", "PawnIO", "", "", "namazso.PawnIO", false, false, "PawnIO", Array.Empty<string>());

    /// <summary>Looks for the sensors again, after that driver was installed.</summary>
    public bool Restart() { Dispose(); Problem = null; return Start(); }

    public bool Start()
    {
        try
        {
            _pc = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = false, IsMotherboardEnabled = false, IsStorageEnabled = false };
            _pc.Open();
            GpuNames = Cards(_pc).Select(h => h.Name).ToList();
            return true;
        }
        catch (Exception ex)
        {
            Problem = ex.Message;
            Log.Error("Sensors unavailable: " + ex.Message);
            _pc = null;
            return false;
        }
    }

    /// <summary>"GPU 1" is the card games run on. The sensor library lists the graphics inside an AMD processor before it.</summary>
    static List<IHardware> Cards(Computer pc) =>
        SystemInfo.CardsFirst(pc.Hardware.Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel), h => h.Name);

    public List<SensorReading> Read()
    {
        var list = new List<SensorReading>();
        if (_pc == null) return list;
        try
        {
            var gpus = Cards(_pc);
            foreach (var hw in _pc.Hardware)
            {
                try { hw.Update(); foreach (var sub in hw.SubHardware) sub.Update(); }
                catch (Exception ex) { Log.Error($"Sensor read failed for {hw.Name}: {ex.Message}"); continue; }   // the other parts can still answer

                // memory is read straight from Windows below: the sensor library's figures include the page file
                if (hw.HardwareType == HardwareType.Memory) continue;

                var isGpu = gpus.Contains(hw);
                var isCpu = hw.HardwareType == HardwareType.Cpu;
                if (!isGpu && !isCpu) continue;
                var tag = isCpu ? "CPU" : gpus.Count > 1 ? $"GPU {gpus.IndexOf(hw) + 1}" : "GPU";

                var all = hw.Sensors.Concat(hw.SubHardware.SelectMany(x => x.Sensors)).ToList();
                var temps = all.Where(x => x.SensorType == SensorType.Temperature && x.Value > 0).ToList();   // 0 means Windows let it read nothing
                var main = isCpu
                    ? temps.FirstOrDefault(x => x.Name.Contains("Package") || x.Name.Contains("Tctl"))
                      ?? temps.FirstOrDefault(x => x.Name.Contains("Core Max") || x.Name.Contains("Average"))
                      ?? temps.FirstOrDefault(x => x.Name.Contains("Core"))
                      ?? temps.FirstOrDefault()
                    : temps.FirstOrDefault(x => x.Name == "GPU Core") ?? temps.FirstOrDefault(x => x.Name.Contains("Core"))
                      ?? temps.FirstOrDefault();
                if (main != null) list.Add(new($"{tag} temperature", $"{main.Value:0} °C", main.Value >= (isCpu ? 85 : 83), Exact: main.Value));

                var load = all.FirstOrDefault(x => x.SensorType == SensorType.Load && (x.Name == "CPU Total" || x.Name == "GPU Core"));
                if (load?.Value != null) list.Add(new($"{tag} load", $"{load.Value:0} %", false, load.Value.Value));

                var clk = isCpu
                    ? all.Where(x => x.SensorType == SensorType.Clock && x.Name.StartsWith("CPU Core") && x.Value.HasValue).Select(x => x.Value!.Value).DefaultIfEmpty(0).Max()
                    : all.FirstOrDefault(x => x.SensorType == SensorType.Clock && x.Name == "GPU Core")?.Value ?? 0;
                if (clk > 0) list.Add(new($"{tag} clock", $"{clk / 1000.0:0.00} GHz", false));

                var pw = all.FirstOrDefault(x => x.SensorType == SensorType.Power && x.Value > 0
                    && (x.Name.Contains("Package") || x.Name == "GPU Package" || x.Name == "GPU Power"));
                if (pw?.Value != null) list.Add(new($"{tag} power", $"{pw.Value:0} W", false));

                if (isGpu)
                {
                    var vu = all.FirstOrDefault(x => x.Name == "GPU Memory Used")?.Value;
                    var vt = all.FirstOrDefault(x => x.Name == "GPU Memory Total")?.Value;
                    if (vu.HasValue && vt is > 0) list.Add(new($"{tag} memory", $"{vu.Value / 1024:0.0} / {vt.Value / 1024:0.0} GB", vu / vt > 0.92, vu.Value / vt.Value * 100));
                }
            }
        }
        catch (Exception ex) { Log.Error("Sensor read failed: " + ex.Message); }

        if (Ram() is { } ram) list.Add(ram);
        list.AddRange(DriveTemps.Read().Select(Of));
        return list;
    }

    internal static SensorReading Of(DriveHeat d) => new($"Drive {d.Number} temperature", $"{d.Celsius} °C", d.Celsius >= d.Hot, Exact: d.Celsius, Part: (d.Letters, d.Name, d.Hot));

    /// <summary>Memory in use, straight from Windows, so it is there at once.</summary>
    public static SensorReading? Ram()
    {
        // physical memory, the same figure Task Manager and the System info page show (GiB, as Windows counts it)
        var mem = new MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0) return null;
        const double gib = 1024.0 * 1024 * 1024;
        var total = mem.ullTotalPhys / gib;
        var used = (mem.ullTotalPhys - mem.ullAvailPhys) / gib;
        var pct = used / total * 100;
        return new("RAM used", $"{used:0.0} / {total:0.0} GB", pct >= 90, pct);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    public void Dispose() { try { _pc?.Close(); } catch { } _pc = null; }
}
