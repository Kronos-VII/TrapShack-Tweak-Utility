using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TrapShack.Core.Gear;

/// <summary>One screen with its place on the desktop, in the screens' own pixels.</summary>
public sealed record ScreenPlace(string Device, string Name, int Hz, bool Main, ScreenMeter.RECT Area)
{
    public string Title => (Name.Length > 0 ? Name : "Screen") + (Main ? ", main" : "");
    public string Facts => $"{Area.Right - Area.Left} x {Area.Bottom - Area.Top}" + (Hz > 0 ? $", {Hz} Hz" : "");
}

/// <summary>
/// How often a screen really draws a new picture: it waits for the screen's own signal between two pictures and times it.
/// That is the screen's true rate, whatever Windows says it is set to.
/// </summary>
public static class ScreenMeter
{
    /// <summary>The screen a window is on: its device name and what it is set to. Null when Windows doesn't say.</summary>
    public static (string Device, int Width, int Height, int Hz, RECT Area)? On(IntPtr window) => About(MonitorFromWindow(window, 2));

    /// <summary>Every screen that is on, where Windows has it. Names come from the caller: reading them takes longer than the rest.</summary>
    public static List<ScreenPlace> All(Func<string, string> name)
    {
        var found = new List<IntPtr>();
        MonitorSeen see = (m, _, _, _) => { found.Add(m); return true; };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, see, IntPtr.Zero);
        GC.KeepAlive(see);
        return found.Select(About).Where(s => s != null).Select(s => s!.Value)
            .Select(s => new ScreenPlace(s.Device, name(s.Device), s.Hz, s.Area.Left == 0 && s.Area.Top == 0, s.Area)).ToList();   // the main screen is where Windows counts from
    }

    static (string Device, int Width, int Height, int Hz, RECT Area)? About(IntPtr monitor)
    {
        var info = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
        if (!GetMonitorInfo(monitor, ref info)) return null;
        var dc = CreateDC(null, info.Device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        var hz = GetDeviceCaps(dc, 116);   // VREFRESH; 0 or 1 means "whatever the hardware does"
        DeleteDC(dc);
        return (info.Device, info.Monitor.Right - info.Monitor.Left, info.Monitor.Bottom - info.Monitor.Top, hz > 1 ? hz : 0, info.Monitor);
    }

    /// <summary>Pictures per second, or 0 when it can't be measured (remote sessions, some virtual screens).</summary>
    public static double Measure(string device, int ms, CancellationToken stop)
    {
        var open = new OPENADAPTER { Device = device };
        if (D3DKMTOpenAdapterFromGdiDisplayName(ref open) != 0) return 0;
        try
        {
            var wait = new WAITVBLANK { Adapter = open.Adapter, Source = open.Source };
            var at = new List<double>();
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < ms && !stop.IsCancellationRequested)
            {
                if (D3DKMTWaitForVerticalBlankEvent(ref wait) != 0) return 0;
                at.Add(clock.Elapsed.TotalMilliseconds);
            }
            return RateOf(at);
        }
        finally { var close = new CLOSEADAPTER { Adapter = open.Adapter }; D3DKMTCloseAdapter(ref close); }
    }

    /// <summary>From the times of the signals, in ms. A signal that was noticed late, or missed, doesn't change the answer.</summary>
    public static double RateOf(List<double> at)
    {
        if (at.Count < 10) return 0;
        var gaps = at.Zip(at.Skip(1), (a, b) => b - a).OrderBy(g => g).ToList();
        var middle = gaps[gaps.Count / 2];
        if (middle <= 0) return 0;
        // each gap is one picture, or several when some were missed: the whole time divided by all of them is far more exact than one gap
        var pictures = at.Zip(at.Skip(1), (a, b) => Math.Max(1, Math.Round((b - a) / middle))).Sum();
        return pictures * 1000 / (at[^1] - at[0]);
    }

    [StructLayout(LayoutKind.Sequential)] public record struct RECT(int Left, int Top, int Right, int Bottom);
    delegate bool MonitorSeen(IntPtr monitor, IntPtr dc, IntPtr area, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorSeen each, IntPtr data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX { public int Size; public RECT Monitor, Work; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OPENADAPTER { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public uint Adapter; public uint LuidLow; public int LuidHigh; public uint Source; }
    [StructLayout(LayoutKind.Sequential)] struct WAITVBLANK { public uint Adapter, Device, Source; }
    [StructLayout(LayoutKind.Sequential)] struct CLOSEADAPTER { public uint Adapter; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr w, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFOEX info);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDC(string? driver, string device, string? port, IntPtr mode);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int what);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int D3DKMTOpenAdapterFromGdiDisplayName(ref OPENADAPTER a);
    [DllImport("gdi32.dll")] static extern int D3DKMTWaitForVerticalBlankEvent(ref WAITVBLANK a);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CLOSEADAPTER a);
}
