using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>
/// Opens the window where you left it: the same size, place and screen, and maximised if it was. Measured in the screen's own pixels,
/// so screens with different scaling don't change it. When that screen is gone or smaller now, the window is fitted onto one that is there,
/// and when nothing of it would show, it opens in the middle as usual.
/// </summary>
public static class WindowPlace
{
    public readonly record struct Box(int Left, int Top, int Width, int Height)
    {
        public int Right => Left + Width;
        public int Bottom => Top + Height;
        public long Shared(Box o) => (long)Math.Max(0, Math.Min(Right, o.Right) - Math.Max(Left, o.Left)) * Math.Max(0, Math.Min(Bottom, o.Bottom) - Math.Max(Top, o.Top));
    }

    /// <summary>The place to open at, wholly on the screen that holds most of it; null when it is on none of them, or makes no sense.</summary>
    public static Box? Fit(Box was, IReadOnlyList<Box> screens)
    {
        if (was.Width < 200 || was.Height < 200) return null;
        var on = screens.OrderByDescending(was.Shared).FirstOrDefault();
        if (was.Shared(on) < (long)was.Width * was.Height / 10) return null;
        int w = Math.Min(was.Width, on.Width), h = Math.Min(was.Height, on.Height);
        return new(Math.Clamp(was.Left, on.Left, on.Right - w), Math.Clamp(was.Top, on.Top, on.Bottom - h), w, h);
    }

    /// <summary>Call once, before the window has shown.</summary>
    public static void Keep(Window w, Settings settings)
    {
        w.SourceInitialized += (_, _) =>
        {
            try { Restore(w, settings.Window); } catch (Exception ex) { Log.Error("Window place: " + ex.Message); }
        };
        w.Closing += (_, e) =>
        {
            if (e.Cancel) return;
            try { if (Read(w) is { } place && place != settings.Window) { settings.Window = place; settings.Save(); } }
            catch (Exception ex) { Log.Error("Window place: " + ex.Message); }
        };
    }

    static void Restore(Window w, SavedWindow? was)
    {
        if (was == null || Fit(new(was.Left, was.Top, was.Width, was.Height), Screens()) is not { } at) return;
        var hwnd = new WindowInteropHelper(w).Handle;
        // twice: moving to a screen with other scaling makes Windows resize the window, and the second time it is already there
        for (var i = 0; i < 2; i++) SetWindowPos(hwnd, IntPtr.Zero, at.Left, at.Top, at.Width, at.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        if (was.Maximised) w.WindowState = WindowState.Maximized;
    }

    internal static SavedWindow? Read(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return null;
        var p = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(hwnd, ref p)) return null;
        var max = w.WindowState == WindowState.Maximized || w.WindowState == WindowState.Minimized && (p.flags & WPF_RESTORETOMAXIMIZED) != 0;
        // as it stands, also when it is snapped to a side of the screen
        if (w.WindowState == WindowState.Normal && GetWindowRect(hwnd, out var r)) return new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, false);
        // otherwise the size it goes back to, which Windows counts from the corner of the work area
        r = p.rcNormalPosition;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        int dx = 0, dy = 0;
        if (GetMonitorInfo(MonitorFromRect(ref r, 2), ref info)) { dx = info.rcWork.Left - info.rcMonitor.Left; dy = info.rcWork.Top - info.rcMonitor.Top; }
        return new(r.Left + dx, r.Top + dy, r.Right - r.Left, r.Bottom - r.Top, max);
    }

    /// <summary>Every screen without its taskbar.</summary>
    static List<Box> Screens()
    {
        var all = new List<Box>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(m, ref info)) all.Add(new(info.rcWork.Left, info.rcWork.Top, info.rcWork.Right - info.rcWork.Left, info.rcWork.Bottom - info.rcWork.Top));
            return true;
        }, IntPtr.Zero);
        return all;
    }

    const uint SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    const int WPF_RESTORETOMAXIMIZED = 0x2;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)]
    struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT ptMinPosition, ptMaxPosition; public RECT rcNormalPosition; }

    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, ref RECT rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
}
