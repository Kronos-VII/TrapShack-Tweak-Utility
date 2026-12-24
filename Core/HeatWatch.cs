using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>
/// Notices a processor or graphics card that stays too hot. A short peak is normal, so only three minutes on end count, and
/// after a warning it stays quiet until the part has cooled down, for at least an hour.
/// </summary>
public sealed class HeatWatch
{
    public static readonly TimeSpan Long = TimeSpan.FromMinutes(3), Quiet = TimeSpan.FromHours(1), Cooled = TimeSpan.FromMinutes(5);
    /// <summary>Longer without a reading (the PC slept, the sensors stopped) and it starts counting again.</summary>
    static readonly TimeSpan Gap = TimeSpan.FromSeconds(45);

    sealed class Part { public DateTime? Since, Last, Warned, CoolSince; public double Top; public bool Armed = true; }
    readonly Dictionary<string, Part> _parts = new();
    readonly double _cpuLimit;
    readonly bool _aimsForLimit;

    public HeatWatch(string cpu) { _cpuLimit = CpuLimit(cpu); _aimsForLimit = AimsForLimit(cpu); }

    /// <summary>An ordinary Ryzen 7000 speeds up until it reaches 95 °C: with much to do that is how it was made to run.</summary>
    public static bool AimsForLimit(string cpu) => Regex.IsMatch(cpu, @"\bRyzen \d 7\d{3}(?!H?X3D)", RegexOptions.IgnoreCase);

    /// <summary>Where "warm because it works hard" ends. Most processors slow down at 95 to 105 °C; the X3D ones before the 9000 series already at 89 or 90.</summary>
    public static double CpuLimit(string cpu) => Regex.IsMatch(cpu, @"\b[57]\d{3}H?X3D", RegexOptions.IgnoreCase) ? 88 : 95;
    /// <summary>Graphics cards slow down between 83 and 100 °C, and normally stay well under this.</summary>
    public const double GpuLimit = 88;

    /// <summary>A warning to show, or null. Give it every reading.</summary>
    public (string Title, string Text)? Feed(DateTime now, IEnumerable<SensorReading> readings)
    {
        (string, string)? warn = null;
        var all = readings.ToList();
        var busy = _aimsForLimit && all.Any(r => r.Label == "CPU load" && r.Pct >= 60);
        foreach (var r in all)
        {
            var cpu = r.Label == "CPU temperature";
            if (!cpu && !(r.Label.StartsWith("GPU") && r.Label.EndsWith(" temperature")) || r.Exact is not { } t || t is <= 0 or > 150) continue;
            // at its target and working hard: normal. Over it, or this warm with little to do, still counts
            if (cpu && busy && t < _cpuLimit + 2) t = Math.Min(t, _cpuLimit - 3);
            if (Judge(r.Label, now, t, cpu ? _cpuLimit : GpuLimit) is { } top)
                warn ??= ($"Your {(cpu ? "processor" : "graphics card")} is too hot",
                    $"It has been at up to {top:0} °C for {Long.TotalMinutes:0} minutes. Check that its fans turn and that no dust blocks the air.");
        }
        return warn;
    }

    double? Judge(string key, DateTime now, double t, double limit)
    {
        if (!_parts.TryGetValue(key, out var p)) _parts[key] = p = new();
        if (p.Last is { } last && (now - last > Gap || now < last)) p.Since = p.CoolSince = null;
        p.Last = now;
        if (t < limit - 10) { p.CoolSince ??= now; if (now - p.CoolSince >= Cooled) p.Armed = true; }
        else p.CoolSince = null;
        // a degree or two under it for a moment doesn't mean it cooled down
        if (t < (p.Since == null ? limit : limit - 2)) { p.Since = null; return null; }
        if (p.Since == null) { p.Since = now; p.Top = t; }
        p.Top = Math.Max(p.Top, t);
        if (now - p.Since < Long || !p.Armed || p.Warned is { } w && now - w < Quiet && now >= w) return null;
        p.Armed = false; p.Warned = now;
        return p.Top;
    }
}

/// <summary>One quiet Windows notification: no sound, and Windows keeps it back during Do not disturb and full-screen games.</summary>
public static class Notice
{
    const uint Id = 0x5454;
    static CancellationTokenSource? _shown;

    public static bool Show(IntPtr window, string title, string text)
    {
        try
        {
            Remove(window);
            var icon = IntPtr.Zero;
            if (Environment.ProcessPath is { } exe) ExtractIconExW(exe, 0, IntPtr.Zero, out icon, 1);
            var data = Data(window);
            // NIF_ICON | NIF_TIP | NIF_INFO; NIIF_WARNING | NIIF_NOSOUND | NIIF_RESPECT_QUIET_TIME
            data.uFlags = 0x2 | 0x4 | 0x10; data.hIcon = icon; data.szTip = "TrapShack"; data.szInfoTitle = title; data.szInfo = text; data.dwInfoFlags = 0x2 | 0x10 | 0x80;
            var ok = Shell_NotifyIconW(0, ref data);
            if (icon != IntPtr.Zero) DestroyIcon(icon);   // Windows keeps its own copy
            if (!ok) { Log.Error("Windows didn't take the notification."); return false; }
            // its small icon near the clock goes away again by itself
            var mine = _shown = new CancellationTokenSource();
            _ = Task.Delay(TimeSpan.FromSeconds(30), mine.Token).ContinueWith(t => { if (!t.IsCanceled) Remove(window); }, TaskScheduler.Default);
            return true;
        }
        catch (Exception ex) { Log.Error("Notification: " + ex.Message); return false; }
    }

    public static void Remove(IntPtr window)
    {
        if (Interlocked.Exchange(ref _shown, null) is not { } was) return;
        was.Cancel();
        var data = Data(window);
        Shell_NotifyIconW(2, ref data);
    }

    static NOTIFYICONDATA Data(IntPtr window) => new() { cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = window, uID = Id, szTip = "", szInfo = "", szInfoTitle = "" };

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint what, ref NOTIFYICONDATA data);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconExW(string file, int index, IntPtr large, out IntPtr small, uint count);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
}
