using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace TrapShack.Core;

/// <summary>Reads which program a shortcut (.lnk) starts. Only looks: Windows isn't asked to search for a moved program.</summary>
public static class ShortcutTarget
{
    /// <summary>The full path in the shortcut, whether it still exists or not. Null for anything that isn't a shortcut to a file.</summary>
    public static string? Of(string file)
    {
        if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
        object? link = null;
        try
        {
            link = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"))!)!;
            ((IPersistFile)link).Load(file, 0);
            var path = new StringBuilder(1024);
            ((IShellLinkW)link).GetPath(path, path.Capacity, IntPtr.Zero, 0);
            return path.Length > 0 ? path.ToString() : null;
        }
        catch (Exception ex) { Log.Quiet($"Shortcut {System.IO.Path.GetFileName(file)}: {ex.Message}"); return null; }
        finally { if (link != null) Marshal.FinalReleaseComObject(link); }
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int length, IntPtr findData, uint flags);
        // the rest of the interface isn't used
    }
}
