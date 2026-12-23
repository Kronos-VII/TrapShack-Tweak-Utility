using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// On a PC with two graphics chips: which games are told to use the weaker one, in the same place as Windows' own
/// Settings, Display, Graphics. A game nobody chose for is left to Windows, because Windows and the driver pick for it.
/// </summary>
public static class GameGpu
{
    /// <param name="Id">Tells the chips apart, also two of the same kind.</param>
    /// <param name="MainScreen">The main screen is plugged into this one.</param>
    public readonly record struct Chip(long Id, string Name, bool MainScreen);
    public readonly record struct Game(string Exe, string Name, string Setting);

    const string Store = @"System\GameConfigStore\Children", Preferences = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string Word = "GpuPreference=";

    // ------------------------------------------------------------------ conclusions
    /// <summary>Null when there is nothing to choose between.</summary>
    public static List<Found>? Judge(Chip? strong, Chip? weak, List<Game> games, bool laptop)
    {
        if (strong is not { } s || weak is not { } w || s.Id == w.Id) return null;
        var found = new List<Found>();
        var slow = games.Where(g => UsesWeaker(g.Setting)).ToList();
        if (slow.Count > 0)
            found.Add(Found.Note(slow.Count == 1 ? $"{slow[0].Name} is set to use the weaker graphics chip" : $"{slow.Count} games are set to use the weaker graphics chip",
                (slow.Count > 1 ? string.Join(", ", slow.Take(4).Select(g => g.Name)) + (slow.Count > 4 ? $" and {slow.Count - 4} more. " : ". ") : "") + $"Windows is told to run {(slow.Count == 1 ? "it" : "them")} on the {w.Name} instead of the {s.Name}.",
                $"Fix sets {(slow.Count == 1 ? "it" : "them")} to High performance. Restart the game afterwards.") with { Key = "speed:games", Do = new(FixKind.Games, "") });
        // a laptop's screen is often wired to the built-in chip, and that is fine there
        if (!laptop && w.MainScreen && !s.MainScreen)
            found.Add(Found.Note($"Your main screen is plugged into the weaker graphics chip", $"It hangs on the {w.Name}, so games may run on that one, and pictures from the {s.Name} take a detour.",
                $"Plug the screen's cable into the {s.Name} itself, not into the motherboard.") with { Key = "speed:screenchip" });
        return found;
    }

    /// <summary>1 is "Power saving" in Windows' settings, 2 "High performance", 0 "Let Windows decide". A chip picked by name is somebody's own choice.</summary>
    public static bool UsesWeaker(string setting) => setting.Split(';', StringSplitOptions.TrimEntries).Any(t => t.Equals(Word + "1", StringComparison.OrdinalIgnoreCase));

    /// <summary>The same entry with "High performance"; whatever else Windows keeps in it (Auto HDR for this game…) stays.</summary>
    public static string WithStronger(string setting) =>
        string.Join(";", setting.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(t => !t.StartsWith(Word, StringComparison.OrdinalIgnoreCase)).Append(Word + "2")) + ";";

    // ------------------------------------------------------------------ reading
    /// <summary>The games Windows has seen on this PC that somebody made a choice for.</summary>
    public static List<Game> Games()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var b = RegUtil.Base(RegistryHive.CurrentUser);
        using (var root = b.OpenSubKey(Store))
            foreach (var name in root?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                using var k = root!.OpenSubKey(name);
                if (k?.GetValue("MatchedExeFullPath") is string { Length: > 3 } exe) seen.Add(exe);
            }
        var list = new List<Game>();
        using var choices = b.OpenSubKey(Preferences);
        foreach (var exe in choices?.GetValueNames() ?? Array.Empty<string>())
            if (seen.Contains(exe) && choices!.GetValue(exe) is string setting && File.Exists(exe)) list.Add(new(exe, NameOf(exe), setting));
        return list.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static string NameOf(string exe)
    {
        var plain = Path.GetFileNameWithoutExtension(exe);
        try
        {
            var i = FileVersionInfo.GetVersionInfo(exe);
            var name = ProfileFile.Clean(string.IsNullOrWhiteSpace(i.ProductName) ? i.FileDescription : i.ProductName, 60);
            // some games only carry the name of what they were made with
            return name.Length < 3 || name.Contains("Unreal", StringComparison.OrdinalIgnoreCase) || name.Contains("Unity", StringComparison.OrdinalIgnoreCase) || name.StartsWith("BootstrapPackagedGame") ? plain : name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return plain; }
    }

    /// <summary>The chip Windows calls high performance and the one it calls power saving. The same one twice on a PC with one chip.</summary>
    public static (Chip? Strong, Chip? Weak) Chips()
    {
        var id = new Guid("c1b6694f-ff09-44a9-b03c-77900a0a1d17");   // IDXGIFactory6, Windows 10 1803 and newer
        if (CreateDXGIFactory1(ref id, out var factory) != 0) return (null, null);
        try { return (By(factory, 2), By(factory, 1)); } finally { Marshal.Release(factory); }
    }

    static Chip? By(IntPtr factory, int preference)
    {
        var id = new Guid("29038f61-3839-4626-91fd-086879011a05");   // IDXGIAdapter1
        if (Slot<EnumAdapterByGpuPreference>(factory, 29)(factory, 0, preference, ref id, out var adapter) != 0) return null;
        try
        {
            // DXGI_ADAPTER_DESC1: the name (128 letters), four numbers, three sizes, the id and flags (2 = made by software)
            var desc = Marshal.AllocHGlobal(512);
            try
            {
                if (Slot<GetDesc>(adapter, 10)(adapter, desc) != 0 || (Marshal.ReadInt32(desc, 304) & 2) != 0) return null;
                return new(Marshal.ReadInt64(desc, 296), ProfileFile.Clean(Marshal.PtrToStringUni(desc), 80), HasMainScreen(adapter));
            }
            finally { Marshal.FreeHGlobal(desc); }
        }
        finally { Marshal.Release(adapter); }
    }

    static bool HasMainScreen(IntPtr adapter)
    {
        for (var i = 0; i < 16 && Slot<EnumOutputs>(adapter, 7)(adapter, i, out var output) == 0; i++)
        {
            // DXGI_OUTPUT_DESC: the name (32 letters), its place on the desktop, whether it is in use. The main screen starts at 0,0
            var desc = Marshal.AllocHGlobal(128);
            try { if (Slot<GetDesc>(output, 7)(output, desc) == 0 && Marshal.ReadInt32(desc, 80) != 0 && Marshal.ReadInt32(desc, 64) == 0 && Marshal.ReadInt32(desc, 68) == 0) return true; }
            finally { Marshal.FreeHGlobal(desc); Marshal.Release(output); }
        }
        return false;
    }

    static T Slot<T>(IntPtr thing, int place) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(thing), place * IntPtr.Size));
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapterByGpuPreference(IntPtr self, int index, int preference, ref Guid id, out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumOutputs(IntPtr self, int index, out IntPtr output);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc(IntPtr self, IntPtr desc);
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);

    // ------------------------------------------------------------------ fixing
    /// <summary>Sets every game that is told to use the weaker chip to the stronger one, after a registry backup. Returns how many changed; throws when nothing could be saved.</summary>
    public static int Fix()
    {
        var slow = Games().Where(g => UsesWeaker(g.Setting)).ToList();
        if (slow.Count == 0) return 0;
        RegBackup.CreateFor(slow.Select(g => ($@"HKCU\{Preferences}", (string?)g.Exe)), RegBackup.GamesLabel, "before games were set to the stronger graphics card");
        using var b = RegUtil.Base(RegistryHive.CurrentUser);
        using var k = b.OpenSubKey(Preferences, true) ?? throw new IOException("Windows' list of graphics choices couldn't be opened.");
        var done = 0;
        foreach (var g in slow)
        {
            var want = WithStronger(g.Setting);
            k.SetValue(g.Exe, want, RegistryValueKind.String);
            if (k.GetValue(g.Exe) as string == want) done++;
        }
        Journal.Add(Journal.Change, slow.Count == 1 ? $"{slow[0].Name} set to the stronger graphics card" : $"{slow.Count} games set to the stronger graphics card", slow.Count == 1 ? null : string.Join(", ", slow.Take(6).Select(g => g.Name)));
        return done;
    }
}
