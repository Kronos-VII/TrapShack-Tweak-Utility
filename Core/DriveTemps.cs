using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TrapShack.Core;

/// <summary>One drive's temperature. <paramref name="Letters"/> is "C:" or "D:, E:", or "" for a drive without one.</summary>
public sealed record DriveHeat(int Number, string Name, string Letters, int Celsius, int Hot);

/// <summary>
/// How warm each drive is, asked from Windows (its storage driver reads it from the drive). Only reads, and needs no driver of
/// its own. Drives that don't report a temperature are left out. A sleeping hard disk is never woken: hard disks are only
/// asked while the Temperatures page is open, and not while they are spun down.
/// </summary>
public static class DriveTemps
{
    sealed record Drive(int Number, string Name, string Letters, bool Spins);

    /// <summary>True while someone is looking at the Temperatures page.</summary>
    public static volatile bool Watched;

    static readonly object Gate = new();
    static List<Drive>? _drives;
    static List<DriveHeat> _last = new();
    static readonly Dictionary<int, int> Slow = new();   // SSDs that only answer Windows' slower way of asking
    static long _read = long.MinValue / 2, _found = long.MinValue / 2, _slowAsked = long.MinValue / 2;
    static bool _asking;

    /// <summary>The latest temperatures, read at most every five seconds.</summary>
    public static List<DriveHeat> Read()
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            if (now - _read < 5000) return _last;
            _read = now;
            try
            {
                if (_drives == null || now - _found > 300_000) { _drives = Find(); _found = now; HealthOnly.Clear(); }
                var list = new List<DriveHeat>();
                var silent = new List<Drive>();
                foreach (var d in _drives)
                {
                    if (d.Spins && !Watched) { if (_last.FirstOrDefault(x => x.Number == d.Number) is { } old) list.Add(old); continue; }
                    if (Ask(d) is { } heat) list.Add(heat);
                    else if (!d.Spins)
                    {
                        silent.Add(d);
                        if (Slow.TryGetValue(d.Number, out var c)) list.Add(new(d.Number, d.Name, d.Letters, c, HotFor(false, 0)));
                    }
                }
                _last = list;
                if (silent.Count > 0 && Watched && !_asking && now - _slowAsked > 30_000)
                {
                    _asking = true; _slowAsked = now;
                    _ = Task.Run(() => AskSlowly(silent.Select(d => d.Number).ToHashSet()));
                }
            }
            catch (Exception ex) { Log.Quiet("Drive temperatures: " + ex.Message); }
            return _last;
        }
    }

    /// <summary>Where a drive counts as hot: what the drive itself warns at when that makes sense, else a safe usual value.</summary>
    public static int HotFor(bool spins, int warning) => warning is >= 45 and <= 100 ? warning : spins ? 55 : 70;

    /// <summary>The temperature and the drive's own warning level out of Windows' answer, or null when the drive gave none.</summary>
    public static (int Celsius, int Warning)? Parse(byte[] answer, int length)
    {
        // version, size, critical, warning (2 bytes each), count, reserved up to 24; then per sensor: index, temperature ...
        if (length < 28 || BitConverter.ToUInt16(answer, 12) == 0) return null;
        int celsius = BitConverter.ToInt16(answer, 26), warning = BitConverter.ToInt16(answer, 10);
        return celsius is > 0 and < 120 ? (celsius, warning) : null;
    }

    static DriveHeat? Ask(Drive d)
    {
        using var h = Open($@"\\.\PhysicalDrive{d.Number}");
        if (h.IsInvalid || d.Spins && GetDevicePowerState(h, out var awake) && !awake) return null;
        if (!HealthOnly.Contains(d.Number))
        {
            var answer = new byte[512];
            if (Query(h, 52, answer) is var n && n > 0 && Parse(answer, n) is { } t) return new(d.Number, d.Name, d.Letters, t.Celsius, HotFor(d.Spins, t.Warning));
        }
        if (d.Spins || AskHealth(h) is not { } celsius) return null;
        HealthOnly.Add(d.Number);   // so the question it refuses isn't put to it every five seconds
        return new(d.Number, d.Name, d.Letters, celsius, HotFor(false, 0));
    }

    static readonly HashSet<int> HealthOnly = new();   // NVMe drives (some Kingston ones) that only tell it in their health log

    /// <summary>The temperature out of an NVMe drive's own health log (log page 2). Reading it changes nothing and needs no special rights.</summary>
    static int? AskHealth(SafeFileHandle h)
    {
        var b = new byte[8 + 40 + 512];
        // the device's protocol data (50): NVMe (3), a log page (2), page 2, from the start, and where the answer goes
        foreach (var (at, value) in new[] { (0, 50), (8, 3), (12, 2), (16, 2), (24, 40), (28, 512) }) BitConverter.GetBytes(value).CopyTo(b, at);
        return DeviceIoControl(h, 0x2D1400, b, b.Length, b, b.Length, out var n, IntPtr.Zero) ? ParseHealth(b, n) : null;
    }

    /// <summary>Byte 1 and 2 of the log, in kelvin.</summary>
    public static int? ParseHealth(byte[] answer, int length) =>
        length >= 51 && BitConverter.ToUInt16(answer, 49) - 273 is > 0 and < 120 and var celsius ? celsius : null;

    static void AskSlowly(HashSet<int> wanted)
    {
        try
        {
            using var search = new ManagementObjectSearcher(new ManagementScope(@"root\Microsoft\Windows\Storage"),
                new ObjectQuery("SELECT DeviceId, Temperature FROM MSFT_StorageReliabilityCounter"), new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(10) });
            foreach (ManagementObject c in search.Get())
                using (c)
                    if (int.TryParse(c["DeviceId"]?.ToString(), out var n) && wanted.Contains(n) && c["Temperature"] is { } t && Convert.ToInt32(t) is > 0 and < 120 and var celsius)
                        lock (Gate) Slow[n] = celsius;
        }
        catch (Exception ex) { Log.Quiet("Drive temperatures, slower way: " + ex.Message); }
        finally { lock (Gate) _asking = false; }
    }

    /// <summary>Which letters are on which physical drive, by its number.</summary>
    internal static Dictionary<int, List<string>> LettersByDisk()
    {
        var letters = new Dictionary<int, List<string>>();
        foreach (var v in DriveInfo.GetDrives().Where(v => v.DriveType == DriveType.Fixed))
        {
            var name = v.Name.TrimEnd('\\');
            using var h = Open(@"\\.\" + name);
            var where = new byte[12];
            if (h.IsInvalid || !DeviceIoControl(h, 0x2D1080, null, 0, where, where.Length, out _, IntPtr.Zero)) continue;   // which disk it is on
            var disk = BitConverter.ToInt32(where, 4);
            if (!letters.TryGetValue(disk, out var on)) letters[disk] = on = new();
            on.Add(name);
        }
        return letters;
    }

    static List<Drive> Find()
    {
        var letters = LettersByDisk();
        var list = new List<Drive>();
        for (var i = 0; i < 32; i++)
        {
            using var h = Open($@"\\.\PhysicalDrive{i}");
            if (h.IsInvalid) continue;
            var about = new byte[1024];
            var n = Query(h, 0, about);
            if (n < 36) continue;
            var bus = BitConverter.ToInt32(about, 28);
            if (bus is 7 or 14 or 15 or 16) continue;   // USB sticks, and drives that are only files or pools
            var product = Text(about, n, BitConverter.ToInt32(about, 16));
            var seek = new byte[16];
            var spins = Query(h, 7, seek) >= 9 && seek[8] != 0;
            list.Add(new(i, product.Length > 0 ? product : "Drive " + i, string.Join(", ", letters.GetValueOrDefault(i) ?? new()), spins));
        }
        return list;
    }

    static string Text(byte[] from, int length, int at)
    {
        if (at <= 0 || at >= length) return "";
        var end = Array.IndexOf(from, (byte)0, at);
        return Encoding.ASCII.GetString(from, at, (end < 0 ? length : end) - at).Trim();
    }

    static SafeFileHandle Open(string path) => CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);   // 0 = may only ask about it

    static int Query(SafeFileHandle h, int property, byte[] answer)
    {
        var ask = new byte[12];
        BitConverter.GetBytes(property).CopyTo(ask, 0);
        return DeviceIoControl(h, 0x2D1400, ask, ask.Length, answer, answer.Length, out var n, IntPtr.Zero) ? n : 0;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint create, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool GetDevicePowerState(SafeFileHandle device, out bool on);
}
