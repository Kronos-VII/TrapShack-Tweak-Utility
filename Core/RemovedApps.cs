using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// The listed Windows apps that were removed from this PC, by TrapShack or by hand, and how each one can come back. Windows
/// keeps a list of the built-in apps that were taken off; what TrapShack removes is written down as well, because apps that
/// didn't come with Windows aren't on that list.
/// </summary>
public static class RemovedApps
{
    static string File => Path.Combine(Log.Dir, "removed-apps.json");
    static readonly object Gate = new();

    /// <summary>Remembers that these packages were just removed.</summary>
    public static void Note(IEnumerable<string> patterns)
    {
        lock (Gate)
        {
            try
            {
                var all = Noted();
                foreach (var p in patterns) all[p] = DateTime.Now;
                Directory.CreateDirectory(Log.Dir);
                SafeFile.Write(File, JsonSerializer.Serialize(all));
            }
            catch (Exception ex) { Log.Error("Could not write down the removed app: " + ex.Message); }   // the app is gone either way
        }
    }

    static Dictionary<string, DateTime> Noted()
    {
        try
        {
            if (System.IO.File.Exists(File) && JsonSerializer.Deserialize<Dictionary<string, DateTime>>(SafeFile.Read(File)) is { } d) return new(d, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) { Log.Error("Could not read the removed apps: " + ex.Message); }
        return new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The listed apps that were removed and aren't installed now. Blocking: call off the UI thread.</summary>
    public static List<WinAppDef> List()
    {
        lock (Gate) return Pick(WinAppCatalog.All, Noted().Keys, TakenOff(), d => Caches.AppxMatchesAny(d.Appx.Split('|')));
    }

    public static List<WinAppDef> Pick(IEnumerable<WinAppDef> all, IEnumerable<string> noted, IEnumerable<string> takenOff, Func<WinAppDef, bool> installed)
    {
        var mine = new HashSet<string>(noted, StringComparer.OrdinalIgnoreCase);
        var names = takenOff.ToList();
        return all.Where(d => d.Appx.Split('|') is var parts && (parts.Any(mine.Contains) || names.Any(n => parts.Any(p => Matches(n, p)))) && !installed(d)).ToList();
    }

    static bool Matches(string name, string pattern) =>
        Regex.IsMatch(name, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Windows' own list of the built-in apps that were removed (its keys are "Name_publisher").</summary>
    static List<string> TakenOff()
    {
        try
        {
            using var b = RegUtil.Base(RegistryHive.LocalMachine);
            using var k = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Deprovisioned");
            return k?.GetSubKeyNames().Select(n => n.Split('_')[0]).Where(n => n.Length > 0).ToList() ?? new();
        }
        catch (Exception ex) { Log.Error("Removed built-in apps: " + ex.Message); return new(); }
    }

    // ------------------------------------------------------------------ getting one back
    /// <summary>The Store's own page for the app, or a search for its name when its page isn't known. Null when the Store stopped offering it.</summary>
    public static string? StoreLink(WinAppDef d) => d.Tier == RemoveTier.Perm ? null
        : d.Store is { Length: > 0 } id ? "ms-windows-store://pdp/?ProductId=" + id
        : "ms-windows-store://search/?query=" + Uri.EscapeDataString(d.Name);

    /// <summary>The same place on the Store's website, for a PC without the Store app.</summary>
    public static string? WebLink(WinAppDef d) => d.Tier == RemoveTier.Perm ? null
        : d.Store is { Length: > 0 } id ? "https://apps.microsoft.com/detail/" + id
        : "https://apps.microsoft.com/search?query=" + Uri.EscapeDataString(d.Name);

    /// <summary>Opens the Store there. Null: it opened. Otherwise what went wrong.</summary>
    public static string? OpenStore(WinAppDef d)
    {
        if ((Caches.AppxMatchesAny(new[] { "Microsoft.WindowsStore" }) ? StoreLink(d) : WebLink(d)) is not { } link) return "The Microsoft Store doesn't offer this app any more.";
        try { using var _ = Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); return null; }
        catch (Exception ex) { Log.Error("Could not open the Store: " + ex.Message); return "Windows couldn't open the Store: " + ex.Message; }
    }
}
