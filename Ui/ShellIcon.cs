using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TrapShack.Ui;

/// <summary>The icon Windows shows for a file (works for programs and shortcuts), as a WPF image.</summary>
public static class ShellIcon
{
    public static ImageSource? For(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var info = new SHFILEINFO();
        try
        {
            var r = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), SHGFI_ICON | SHGFI_LARGEICON | SHGFI_SYSICONINDEX);
            if (r == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
            // Windows' 48-pixel icon, so it is only ever scaled down; the 32-pixel one if that fails
            if (Large(info.iIcon) is { } big) return big;
            var img = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            return img;
        }
        catch { return null; }
        finally { if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon); }
    }

    const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0, SHGFI_SYSICONINDEX = 0x4000;

    static ImageSource? Large(int index)
    {
        IntPtr list = IntPtr.Zero, icon = IntPtr.Zero;
        try
        {
            var id = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");   // IImageList
            if (SHGetImageList(2, ref id, out list) != 0 || list == IntPtr.Zero) return null;   // 2 = the 48-pixel list
            icon = ImageList_GetIcon(list, index, 1);   // 1 = keep the transparency
            if (icon == IntPtr.Zero) return null;
            var img = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            img.Freeze();
            return img;
        }
        catch { return null; }
        finally
        {
            if (icon != IntPtr.Zero) DestroyIcon(icon);
            if (list != IntPtr.Zero) Marshal.Release(list);
        }
    }

    [DllImport("shell32.dll")]
    static extern int SHGetImageList(int size, ref Guid id, out IntPtr list);

    [DllImport("comctl32.dll")]
    static extern IntPtr ImageList_GetIcon(IntPtr list, int index, uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);
}
