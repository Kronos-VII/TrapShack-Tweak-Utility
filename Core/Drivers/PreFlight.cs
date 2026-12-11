using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace TrapShack.Core.Drivers;

/// <summary>Checks that run before anything is installed. A failed blocking check stops the install before it starts.</summary>
public static class PreFlight
{
    public sealed record Check(string Name, bool Ok, bool Blocking, string Message);

    public static async Task<List<Check>> RunAsync(PcProfile pc)
    {
        var list = new List<Check>();

        var admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        list.Add(new("Administrator", admin, true, admin ? "Running as administrator" : "TrapShack needs administrator rights to install drivers."));

        var online = await InternetAsync();
        list.Add(new("Internet", online, true, online ? "Connected" : "No internet connection. Drivers can't be downloaded."));

        var wuOff = WindowsUpdateDrivers.ServiceDisabled();
        list.Add(new("Windows Update service", !wuOff, true, wuOff
            ? "The Windows Update service is disabled. Set it to Manual (TrapShack Tweak Utility > Optimizations > Update), then try again."
            : "Available"));

        var power = OnMains(pc);
        list.Add(new("Power", power, true, power ? "On mains power" : "Plug the laptop in first. A driver install must never be cut off by a flat battery."));

        long free = 0;
        try { free = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace; } catch { }
        var space = free == 0 || free > 3L * 1024 * 1024 * 1024;
        list.Add(new("Disk space", space, true, space ? $"{free / (1024 * 1024 * 1024)} GB free" : "Less than 3 GB free on the Windows drive. Free up some space first."));

        var pending = RestartPending();
        list.Add(new("Restart", !pending, false, pending ? "Windows is waiting for a restart from an earlier update. Restarting first is best, but not required." : "No restart pending"));

        foreach (var c in list) Log.Info($"[Drivers] Pre-flight {c.Name}: {(c.Ok ? "OK" : c.Blocking ? "BLOCKED" : "note")} - {c.Message}");
        return list;
    }

    public static async Task<bool> InternetAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            var text = await http.GetStringAsync("http://www.msftconnecttest.com/connecttest.txt");
            if (text.Contains("Microsoft Connect Test", StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch { }
        // some ad blockers and DNS filters block Microsoft's test page while everything else works
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            using var r = await http.GetAsync("https://www.microsoft.com/", HttpCompletionOption.ResponseHeadersRead);
            return true;
        }
        catch { return false; }
    }

    public static bool RestartPending()
    {
        try
        {
            using var a = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var b = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            return a != null || b != null;
        }
        catch { return false; }
    }

    static bool OnMains(PcProfile pc)
    {
        if (!pc.HasBattery) return true;
        try { return GetSystemPowerStatus(out var s) && s.ACLineStatus != 0; }   // 0 = on battery, 1 = plugged in, 255 = unknown
        catch { return true; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag;
        public int BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
}

/// <summary>Keeps a copy of each third-party driver before it's replaced (Windows' own pnputil export).</summary>
public static class DriverBackup
{
    public static string NewFolder()
    {
        var dir = Path.Combine(Log.Dir, "Drivers", "Backups", DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Exports e.g. oem42.inf with all its files. Built-in Windows drivers (not oemNN.inf) are always on the PC and need no copy.</summary>
    public static bool Export(string infName, Func<string> folder)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(infName, @"^oem\d+\.inf$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return true;
        var dest = Path.Combine(folder(), Path.GetFileNameWithoutExtension(infName));
        Directory.CreateDirectory(dest);
        var r = Shell.Run(Path.Combine(Environment.SystemDirectory, "pnputil.exe"), $"/export-driver {infName} \"{dest}\"", 120_000);
        if (!r.Ok) Log.Error($"[Drivers] Backup of {infName} failed: {r.Output.Trim()} {r.Error.Trim()}");
        return r.Ok;
    }
}
