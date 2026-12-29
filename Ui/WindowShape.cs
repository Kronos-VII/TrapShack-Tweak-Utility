using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The round corners of the window. Windows 11 rounds a window by 8 at most and never says so on a dark desktop, so the window
/// draws its own corners there: what lies outside them is see-through, which costs nothing (it isn't a layered window, so the
/// graphics card still draws it). Maximised, or snapped next to another window, it is square and fills its place.
/// Windows 10, and a PC without a graphics driver, keep the corners Windows gives them.
/// </summary>
public static class WindowShape
{
    public const double Radius = 16;

    /// <summary>Whether this PC can show it. Asked once: a window can't change its mind later.</summary>
    public static bool Possible => Environment.OSVersion.Version.Build >= 22000 && RenderCapability.Tier >> 16 > 0;

    /// <summary>Lets the corners be see-through, and takes away Windows' own thin line, which would stay behind at the old corners.</summary>
    public static bool Prepare(Window w)
    {
        if (!Possible) return false;
        try
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            // an area outside the window: nothing is blurred, and Windows respects how see-through each pixel is
            var nowhere = CreateRectRgn(0, 0, -1, -1);
            var see = new BlurBehind { Flags = 3, Enable = true, Region = nowhere };
            var ok = DwmEnableBlurBehindWindow(hwnd, ref see) == 0;
            DeleteObject(nowhere);
            if (!ok || HwndSource.FromHwnd(hwnd)?.CompositionTarget is not { } target) return false;
            target.BackgroundColor = Colors.Transparent;
            var none = unchecked((int)0xFFFFFFFE);
            DwmSetWindowAttribute(hwnd, 34, ref none, sizeof(int));
            return true;
        }
        catch (Exception ex) { TrapShack.Core.Log.Error("Round window: " + ex.Message); return false; }
    }

    /// <summary>It fills the screen, or its half or quarter of it.</summary>
    public static bool Filled(Window w)
    {
        if (w.WindowState == WindowState.Maximized) return true;
        try { return IsWindowArranged(new WindowInteropHelper(w).Handle); } catch (EntryPointNotFoundException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BlurBehind { public uint Flags; [MarshalAs(UnmanagedType.Bool)] public bool Enable; public IntPtr Region; [MarshalAs(UnmanagedType.Bool)] public bool OnMaximized; }

    [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, ref BlurBehind how);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] static extern bool IsWindowArranged(IntPtr hwnd);
}
