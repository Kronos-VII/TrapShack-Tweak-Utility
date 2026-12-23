using System.Runtime.InteropServices;
using System.Text;

namespace TrapShack.Core;

/// <summary>
/// Every Store-style app installed for any user, asked straight from Windows' own package manager. It is the same source
/// Get-AppxPackage -AllUsers reads, without starting PowerShell (which takes seconds). Only reads.
/// </summary>
public static class AppxList
{
    /// <summary>Name and folder of each package, or null when Windows didn't answer in full (the caller then asks PowerShell).</summary>
    public static List<(string Name, string Home)>? Read()
    {
        var started = RoInitialize(1) >= 0;   // 1 = multithreaded; fails harmlessly when the thread is already set up another way
        try
        {
            var found = new List<(string, string)>();
            IntPtr instance = Activate("Windows.Management.Deployment.PackageManager"), manager = IntPtr.Zero, list = IntPtr.Zero, item = IntPtr.Zero;
            try
            {
                var id = new Guid("9A7D4B65-5E8F-4FC7-A2E5-7F6925CB8B53");   // IPackageManager
                Check(Marshal.QueryInterface(instance, in id, out manager));
                list = GetObject(manager, 11);    // FindPackages(): every user's packages (needs administrator rights)
                item = GetObject(list, 6);        // First()
                for (var more = GetFlag(item, 7); more; more = GetFlag(item, 8))   // HasCurrent, then MoveNext
                {
                    IntPtr package = GetObject(item, 6), packageId = IntPtr.Zero;
                    try
                    {
                        packageId = GetObject(package, 6);
                        found.Add((GetText(packageId, 6), Folder(GetText(packageId, 12))));   // Name, FullName
                    }
                    finally { Free(packageId); Free(package); }
                }
            }
            finally { Free(item); Free(list); Free(manager); Free(instance); }
            return found.Count > 0 ? found : null;
        }
        catch (Exception ex) { Log.Quiet("App list: asking PowerShell instead (" + ex.Message.Trim() + ")"); return null; }
        finally { if (started) RoUninitialize(); }
    }

    /// <summary>The folder a package lives in, or "" when Windows doesn't say (it is only used for the app's logo).</summary>
    static string Folder(string fullName)
    {
        uint size = 1024;
        var path = new StringBuilder((int)size);
        if (GetPackagePathByFullName(fullName, ref size, path) == 0) return path.ToString();
        size = 1024;
        return GetStagedPackagePathByFullName(fullName, ref size, path) == 0 ? path.ToString() : "";
    }

    // ---- calling a Windows Runtime object: each method has a fixed place in the object's table of methods
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ObjectGetter(IntPtr self, out IntPtr value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FlagGetter(IntPtr self, out byte value);

    static T Method<T>(IntPtr obj, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size));

    static IntPtr GetObject(IntPtr obj, int slot)
    {
        Check(Method<ObjectGetter>(obj, slot)(obj, out var value));
        return value != IntPtr.Zero ? value : throw new InvalidOperationException("Windows returned nothing");
    }

    static bool GetFlag(IntPtr obj, int slot)
    {
        Check(Method<FlagGetter>(obj, slot)(obj, out var value));
        return value != 0;
    }

    static string GetText(IntPtr obj, int slot)
    {
        Check(Method<ObjectGetter>(obj, slot)(obj, out var text));
        try { return Marshal.PtrToStringUni(WindowsGetStringRawBuffer(text, out var length), (int)length); }
        finally { WindowsDeleteString(text); }
    }

    static IntPtr Activate(string className)
    {
        Check(WindowsCreateString(className, className.Length, out var name));
        try { Check(RoActivateInstance(name, out var instance)); return instance; }
        finally { WindowsDeleteString(name); }
    }

    static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    static void Free(IntPtr obj) { if (obj != IntPtr.Zero) Marshal.Release(obj); }

    [DllImport("combase.dll")] static extern int RoInitialize(int type);
    [DllImport("combase.dll")] static extern void RoUninitialize();
    [DllImport("combase.dll")] static extern int RoActivateInstance(IntPtr className, out IntPtr instance);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string text, int length, out IntPtr result);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr text);
    [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr text, out uint length);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagePathByFullName(string fullName, ref uint length, StringBuilder path);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetStagedPackagePathByFullName(string fullName, ref uint length, StringBuilder path);
}
