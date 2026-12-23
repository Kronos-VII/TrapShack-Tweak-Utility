using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrapShack.Core.Drivers;

/// <summary>A driver TrapShack kept a copy of before replacing it.</summary>
/// <param name="Inf">The driver's own setup file in the backup folder.</param>
public sealed record SavedDriver(string Inf, DateTime Saved, string Device, string InstanceId, string Version, DateTime? Date, string Provider);

/// <summary>The saved copies, and putting one back.</summary>
public static class SavedDrivers
{
    sealed record Note(string Device, string InstanceId, string Version, DateTime? Date, string Provider);

    static string Root => Path.Combine(Log.Dir, "Drivers", "Backups");

    /// <summary>Writes down which device a copy belongs to, beside the copy. Without it the copy still works: it is then read from the driver itself.</summary>
    public static void Describe(string folder, string infName, string device, string instanceId, string version, DateTime? date, string provider)
    {
        try { SafeFile.Write(Path.Combine(folder, Path.GetFileNameWithoutExtension(infName) + ".json"), JsonSerializer.Serialize(new Note(device, instanceId, version, date, provider))); }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't describe the backup: " + ex.Message); }
    }

    /// <summary>Newest first; the same version saved more than once is listed once. Blocking: call off the UI thread.</summary>
    public static List<SavedDriver> List()
    {
        var found = new List<SavedDriver>();
        try
        {
            if (!Directory.Exists(Root)) return found;
            foreach (var day in new DirectoryInfo(Root).GetDirectories())
            {
                var made = DateTime.TryParseExact(day.Name, "yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : day.CreationTime;
                foreach (var copy in day.GetDirectories())
                {
                    try { if (Read(copy, made) is { } d) found.Add(d); }
                    catch (Exception ex) { Log.Error($"[Drivers] Backup {copy.FullName}: {ex.Message}"); }   // one unreadable copy doesn't hide the others
                }
            }
        }
        catch (Exception ex) { Log.Error("[Drivers] Listing the saved drivers: " + ex.Message); }
        return found.OrderByDescending(d => d.Saved).DistinctBy(d => (d.InstanceId.Length > 0 ? d.InstanceId : d.Device, d.Version)).ToList();
    }

    static SavedDriver? Read(DirectoryInfo copy, DateTime made)
    {
        if (copy.GetFiles("*.inf").OrderBy(f => f.Name).FirstOrDefault() is not { } inf) return null;
        var (version, date, provider) = Facts(File.ReadAllText(inf.FullName));
        var noteFile = copy.FullName + ".json";
        var note = File.Exists(noteFile) ? JsonSerializer.Deserialize<Note>(SafeFile.Read(noteFile)) : null;
        // the version in the driver itself is the one Windows reports after installing it
        if (version.Length == 0) version = note?.Version ?? "";
        return version.Length == 0 ? null : new(inf.FullName, made, note?.Device ?? "", note?.InstanceId ?? "", version, date ?? note?.Date, note?.Provider is { Length: > 0 } p ? p : provider);
    }

    /// <summary>The version, date and maker a driver's setup file gives.</summary>
    public static (string Version, DateTime? Date, string Provider) Facts(string inf)
    {
        var m = Regex.Match(inf, @"^\s*DriverVer\s*=\s*(\d{1,2}/\d{1,2}/\d{4})\s*(?:,\s*([\d.]+))?", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        DateTime? date = m.Success && DateTime.TryParseExact(m.Groups[1].Value, "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var provider = Regex.Match(inf, @"^\s*Provider\s*=\s*([^;\r\n]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Groups[1].Value.Trim();
        if (Regex.Match(provider, "^\"?%(.+)%\"?$") is { Success: true } token)   // a name from the [Strings] part
            provider = Regex.Match(inf, @"^\s*" + Regex.Escape(token.Groups[1].Value) + @"\s*=\s*([^;\r\n]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase).Groups[1].Value.Trim();
        return (m.Groups[2].Value, date, provider.Trim('"', ' '));
    }

    /// <summary>The device a saved driver is for, with the ID they share. Null when it isn't connected.</summary>
    public static (DeviceInfo Device, string Id)? Find(string inf, string instanceId, IEnumerable<DeviceInfo> devices)
    {
        // the ID must stand on its own: "DEV_12" isn't in "DEV_1234"
        bool Has(string id) => id.Length > 0 && Regex.IsMatch(inf, @"(?<![\w&\\{])" + Regex.Escape(id) + @"(?![\w&\\])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        foreach (var d in devices.OrderByDescending(d => d.InstanceId.Equals(instanceId, StringComparison.OrdinalIgnoreCase)))
            if (d.HardwareIds.Concat(d.CompatibleIds).FirstOrDefault(Has) is { } id) return (d, id);
        return null;
    }

    public static bool SameVersion(string a, string b) => a.Length > 0 && b.Length > 0 && (a == b || DriverVersion.Parse(a) is { } x && DriverVersion.Parse(b) is { } y && x == y);

    // ------------------------------------------------------------------------------------------ putting one back
    public sealed record Outcome(bool Ok, bool Reboot, string Message, DeviceInfo? Device = null);

    /// <summary>
    /// Puts a saved driver back on its device: keeps a copy of the one in use, installs the saved one even though it is older,
    /// and reads from Windows which one the device really has afterwards.
    /// </summary>
    /// <param name="read">Reads the PC's devices.</param>
    /// <param name="keep">Keeps a copy of the driver in use. False: that failed, so nothing is changed.</param>
    /// <param name="install">Installs a driver file on the devices with an ID.</param>
    public static Outcome PutBack(SavedDriver saved, Action<string, double> progress, Func<List<DeviceInfo>> read, Func<DeviceInfo, bool> keep,
                                  Func<string, string, (bool Ok, bool Reboot, string Error)> install)
    {
        progress("Looking for the device", 0.1);
        if (!File.Exists(saved.Inf)) return new(false, false, "The saved copy is no longer there.");
        var inf = File.ReadAllText(saved.Inf);
        if (Find(inf, saved.InstanceId, read()) is not { } hit) return new(false, false, "The device this driver is for isn't connected. Nothing was changed.");
        var (device, id) = hit;
        if (SameVersion(device.DriverVersion, saved.Version)) return new(true, false, "This version is already in use.", device);

        progress("Backing up your current driver", 0.3);
        if (!keep(device)) return new(false, false, "Windows couldn't back up your current driver, so it was left alone.", device);

        progress("Putting the saved driver back", 0.5);
        Log.Info($"[Drivers] Putting back {device.Name}: {device.DriverVersion} -> {saved.Version}");
        var r = install(id, saved.Inf);

        progress("Checking that it worked", 0.85);
        var now = read().FirstOrDefault(d => d.InstanceId.Equals(device.InstanceId, StringComparison.OrdinalIgnoreCase));
        var back = now != null && SameVersion(now.DriverVersion, saved.Version);
        Log.Info($"[Drivers] {device.Name}: now {now?.DriverVersion ?? "not found"}{(r.Reboot ? ", restart needed" : "")}{(r.Error.Length > 0 ? ". " + r.Error : "")}");
        if (back && now!.ProblemCode is 0 or 14) return new(true, r.Reboot || now!.ProblemCode == 14, $"Version {saved.Version} is back.", now);   // 14: works after a restart
        if (r is { Ok: true, Reboot: true }) return new(true, true, $"Version {saved.Version} is used after a restart.", now ?? device);
        if (back) return new(false, r.Reboot, $"Version {saved.Version} is back, but Windows says the device has a problem (code {now!.ProblemCode}). Restart the PC first.", now);
        return new(false, r.Reboot, $"Windows kept version {(now ?? device).DriverVersion}." + (r.Error.Length > 0 ? " " + r.Error : ""), now ?? device);
    }

    /// <summary>The real thing, on this PC. Blocking: call off the UI thread.</summary>
    public static Outcome PutBack(SavedDriver saved, Action<string, double> progress, IntPtr window)
    {
        return PutBack(saved, progress, () => PcDetect.Read().Devices, Keep, (id, inf) => Install(id, inf, window));

        static bool Keep(DeviceInfo d)
        {
            string? folder = null;
            var ok = DriverBackup.Export(d.InfName, () => folder ??= DriverBackup.NewFolder());
            if (ok && folder != null) Describe(folder, d.InfName, d.Name, d.InstanceId, d.DriverVersion, d.DriverDate, d.DriverProvider);
            return ok;
        }
    }

    const uint Force = 1;   // INSTALLFLAG_FORCE: also when Windows has a newer one. Without it Windows always keeps the newest.

    [DllImport("newdev.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UpdateDriverForPlugAndPlayDevicesW(IntPtr parent, string hardwareId, string infPath, uint flags, [MarshalAs(UnmanagedType.Bool)] out bool reboot);

    /// <summary>Windows checks the driver's signature itself, exactly as when a driver is installed by hand.</summary>
    static (bool Ok, bool Reboot, string Error) Install(string hardwareId, string inf, IntPtr window)
    {
        if (UpdateDriverForPlugAndPlayDevicesW(window, hardwareId, inf, Force, out var reboot)) return (true, reboot, "");
        return (false, false, Explain(Marshal.GetLastWin32Error()));
    }

    public static string Explain(int error) => (uint)error switch
    {
        1223 => "It was cancelled.",
        0xE000020B => "The device isn't connected.",
        0xE000022F or 0xE000024B or 0x800B0109 or 0x800B0100 or 0x800B0101 => "It didn't accept the saved driver's signature.",
        0xE0000248 or 0xE0000249 => "A Windows policy on this PC doesn't allow this driver.",
        // the setup codes have their text under another number (HRESULT_FROM_SETUPAPI)
        _ => $"{new Win32Exception((error & unchecked((int)0xF0000000)) == unchecked((int)0xE0000000) ? unchecked((int)0x800F0000) | error & 0xFFFF : error).Message.TrimEnd('.')} (0x{(uint)error:X8}).",
    };
}
