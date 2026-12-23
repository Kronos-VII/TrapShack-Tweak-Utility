using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>A folder an uninstalled program left behind.</summary>
/// <param name="OwnFolder">The folder it was installed in. The other ones hold its settings, and sometimes saves.</param>
public sealed record Leftover(string Path, bool OwnFolder, long Bytes, int Files);

/// <summary>
/// Finds what a program left behind after its own uninstaller really finished. It only offers the folder the program was
/// installed in and folders with exactly its name in the usual places. When a folder could belong to anything else, it
/// isn't offered. Nothing goes without being ticked, and it goes to the Recycle Bin.
/// </summary>
public static class Leftovers
{
    static string Special(Environment.SpecialFolder f) => Environment.GetFolderPath(f).TrimEnd('\\');

    /// <summary>The usual places programs keep their folders in, and whether programs themselves live there.</summary>
    internal static (string Path, bool ForPrograms)[] Places()
    {
        var local = Special(Environment.SpecialFolder.LocalApplicationData);
        var all = new List<(string, bool)>
        {
            (Special(Environment.SpecialFolder.ProgramFiles), true), (Special(Environment.SpecialFolder.ProgramFilesX86), true), (System.IO.Path.Combine(local, "Programs"), true),
            (Special(Environment.SpecialFolder.CommonApplicationData), false),
        };
        // another account's administrator password was used: these would be that account's folders
        if (Privileges.OtherSignedInUser() == null)
            all.AddRange(new[] { (Special(Environment.SpecialFolder.ApplicationData), false), (local, false), (System.IO.Path.GetFullPath(System.IO.Path.Combine(local, "..", "LocalLow")), false) });
        else all.RemoveAll(p => p.Item1.StartsWith(local, StringComparison.OrdinalIgnoreCase));
        return all.Where(p => p.Item1.Length > 3).ToArray();
    }

    /// <summary>Names many programs share, or that belong to Windows. A folder called this is never offered.</summary>
    static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase)
    {
        "Common Files", "Common", "Microsoft", "Microsoft Corporation", "Windows", "WindowsApps", "Windows NT", "Windows Defender", "Windows Mail", "Windows Media Player", "Windows Photo Viewer", "Windows Security",
        "Windows Sidebar", "Windows Portable Devices", "WindowsPowerShell", "PowerShell", "ModifiableWindowsApps", "Internet Explorer", "Reference Assemblies", "MSBuild", "dotnet", "Microsoft.NET", "Uninstall Information", "InstallShield Installation Information", "Package Cache", "Packages",
        "Programs", "Program", "Temp", "Tmp", "Cache", "Caches", "Data", "Apps", "App", "Application", "Applications", "Application Data", "Games", "Game", "Tools", "Bin", "Install", "Installer", "Setup", "Update", "Updater", "Launcher", "Client", "Backup", "Backups", "Documents", "Downloads", "Desktop",
        "Google", "Mozilla", "Adobe", "Apple", "Apple Computer", "Intel", "AMD", "ATI", "NVIDIA", "NVIDIA Corporation", "Realtek", "Oracle", "Java", "Autodesk", "Corel", "JetBrains", "Valve", "Electronic Arts", "Ubisoft", "Logitech", "Razer", "Corsair", "ASUS", "MSI", "Gigabyte", "Dell", "HP", "Lenovo", "Acer",
        "Unity", "UnrealEngine", "Unreal Engine", "Electron", "CrashDumps", "D3DSCache", "ConnectedDevicesPlatform", "Publishers", "VirtualStore", "Comms", "SoftwareDistribution", "regid.1991-06.com.microsoft", "USOShared", "USOPrivate", "ssh", "npm", "pip", "TrapShack",
    };

    /// <summary>Nothing at all inside these: they hold parts that several programs, or Windows, count on.</summary>
    static readonly HashSet<string> Untouchable = new(StringComparer.OrdinalIgnoreCase)
    {
        "Common Files", "WindowsApps", "Windows NT", "Windows Defender", "WindowsPowerShell", "Internet Explorer", "Reference Assemblies", "MSBuild", "dotnet", "Microsoft.NET", "Package Cache", "Packages", "ConnectedDevicesPlatform",
        "$Recycle.Bin", "System Volume Information", "Recovery",
    };

    /// <summary>Folders that hold everybody's or everything's folders. Kept whatever places are being looked in.</summary>
    static readonly string[] Holders = new[]
    {
        Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
        Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
    }.Select(Special).Where(p => p.Length > 3).ToArray();

    /// <summary>The same folders of any account on the PC, also one that isn't running TrapShack.</summary>
    static readonly Regex OfAnAccount = new(@"^[a-z]:\\Users(\\[^\\]+(\\AppData(\\(Local|LocalLow|Roaming)(\\Programs)?)?)?)?\\?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    static readonly Regex Extras = new(@"\s*(\(.*?\)|\bv?\d+(\.\d+)+\S*|\b(x64|x86|64[- ]?bit|32[- ]?bit|amd64|arm64|en-US)\b|\bversion\b|[-–]\s*$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The program's name without its version and "(64-bit)", which folders rarely carry.</summary>
    public static string PlainName(string name)
    {
        var s = Extras.Replace(name, " ");
        s = Extras.Replace(Regex.Replace(s, @"\s+", " ").Trim(), " ").Trim(' ', '-', '–', ',', '.');
        return s.Length > 0 ? s : name.Trim();
    }

    /// <summary>The folder names that can only be this program's: its name, and its name without the spaces.</summary>
    internal static List<string> NamesOf(Program p)
    {
        var plain = PlainName(p.Name);
        return new[] { p.Name.Trim(), plain, plain.Replace(" ", "") }
            .Where(n => n.Length >= 3 && n.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0 && !n.EndsWith('.') && !Shared.Contains(n)
                && !n.Equals(p.Publisher.Trim(), StringComparison.OrdinalIgnoreCase))   // a folder with the maker's name can hold its other programs too
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// What it left. Call it only after the program is really gone. <paramref name="others"/>: everything still installed;
    /// a folder that one of them uses, or that has one's name, stays.
    /// </summary>
    public static List<Leftover> Find(Program p, IReadOnlyCollection<Program> others, IReadOnlyList<(string Path, bool ForPrograms)>? places = null, CancellationToken token = default)
    {
        places ??= Places();
        var names = NamesOf(p);
        // the same program can be installed twice (another version, a beta): then what lies around belongs to that one
        var taken = others.SelectMany(NamesOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hits = new List<(string Path, bool Own)>();
        if (p.Folder != null && IsItsOwn(p.Folder, names, places)) hits.Add((p.Folder, true));
        var maker = ProfileFile.Clean(p.Publisher, 100);
        foreach (var (place, programs) in places)
            foreach (var name in names.Where(n => !taken.Contains(n)))
            {
                hits.Add((System.IO.Path.Combine(place, name), programs));
                if (maker.Length >= 2 && maker.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0 && !maker.EndsWith('.')) hits.Add((System.IO.Path.Combine(place, maker, name), programs));
            }

        var found = new List<Leftover>();
        foreach (var (path, own) in hits.DistinctBy(h => h.Path, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(path) || !MayGo(path, others, places) || found.Any(f => Inside(path, f.Path))) continue;
            found.RemoveAll(f => Inside(f.Path, path));
            var (bytes, files) = Measure(path, token);
            found.Add(new(path, own, bytes, files));
        }
        return found.OrderByDescending(f => f.OwnFolder).ThenByDescending(f => f.Bytes).ToList();
    }

    /// <summary>What several programs left, each folder once and with the program it belongs to.</summary>
    public static List<(Program Of, Leftover Left)> FindAll(IEnumerable<Program> gone, IReadOnlyCollection<Program> others, IReadOnlyList<(string Path, bool ForPrograms)>? places = null, CancellationToken token = default)
    {
        var all = new List<(Program Of, Leftover Left)>();
        foreach (var p in gone)
            foreach (var f in Find(p, others, places, token))
            {
                if (all.Any(a => Same(a.Left.Path, f.Path) || Inside(f.Path, a.Left.Path))) continue;
                all.RemoveAll(a => Inside(a.Left.Path, f.Path));
                all.Add((p, f));
            }
        return all;
    }

    /// <summary>Its install folder counts only when it carries its name, or lies on its own where programs live: "D:\Games" is where people keep more than one thing.</summary>
    static bool IsItsOwn(string folder, List<string> names, IReadOnlyList<(string Path, bool ForPrograms)> places)
    {
        var last = System.IO.Path.GetFileName(folder.TrimEnd('\\'));
        return !Shared.Contains(last) && (names.Any(n => n.Equals(last, StringComparison.OrdinalIgnoreCase) || n.Replace(" ", "").Equals(last.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            || places.Any(p => p.ForPrograms && Inside(folder, p.Path)));
    }

    static bool Inside(string path, string folder) => path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    static bool Same(string a, string b) => a.TrimEnd('\\').Equals(b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The last word before a folder is offered, and again before it goes. False for Windows' own, personal and shared
    /// folders and everything above them, anything another program uses, and anything reached through a link.
    /// </summary>
    public static bool MayGo(string path, IReadOnlyCollection<Program> others, IReadOnlyList<(string Path, bool ForPrograms)>? places = null)
    {
        places ??= Places();
        try
        {
            if (!System.IO.Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") || !Same(System.IO.Path.GetFullPath(path), path)) return false;
            var root = System.IO.Path.GetPathRoot(path)!;
            if (Same(root, path) || new DriveInfo(root).DriveType != DriveType.Fixed) return false;
            if (Shared.Contains(System.IO.Path.GetFileName(path.TrimEnd('\\')))) return false;
            if (path.Split('\\').Any(Untouchable.Contains)) return false;
            // the places themselves, and whatever they are in
            if (OfAnAccount.IsMatch(path)) return false;
            var kept = places.Select(p => p.Path).Concat(Holders).Concat(new[] { Log.Dir, AppContext.BaseDirectory.TrimEnd('\\') });
            if (kept.Any(k => k.Length > 0 && (Same(k, path) || Inside(k, path)))) return false;
            var windows = Special(Environment.SpecialFolder.Windows);
            if (Same(windows, path) || Inside(path, windows) || Inside(windows, path) || Inside(path, Log.Dir)) return false;
            if (CleanSafety.TouchesPersonal(path)) return false;
            // another program lives in it, or it is a part of another program
            foreach (var o in others)
                foreach (var used in new[] { o.Folder, o.Icon, Programs.Split(o.Command)?.File })
                    if (used != null && (Same(used, path) || Inside(used, path) || o.Folder == used && Inside(path, used))) return false;
            // no part of the way there may be a link to somewhere else
            for (var d = new DirectoryInfo(path); d != null; d = d.Parent)
                if (d.Parent != null && (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) return false;
            return true;
        }
        catch (Exception ex) { Log.Quiet($"Leftovers: {path}: {ex.Message}"); return false; }
    }

    internal static (long Bytes, int Files) Measure(string path, CancellationToken token)
    {
        long bytes = 0; var files = 0;
        try
        {
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            { token.ThrowIfCancellationRequested(); bytes += f.Length; files++; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (bytes, files);
    }

    // ------------------------------------------------------------------ to the Recycle Bin
    /// <summary>
    /// Moves a folder to the Recycle Bin, after looking once more whether it may go. When it wouldn't fit in there, Windows
    /// itself asks before it deletes it for good. True only when the folder is really gone from its place.
    /// </summary>
    public static bool Recycle(string path, IReadOnlyCollection<Program> others, IntPtr window, IReadOnlyList<(string Path, bool ForPrograms)>? places = null)
    {
        if (!MayGo(path, others, places)) { Log.Error("Leftovers: not moved, it is in use by something else now: " + path); return false; }
        const ushort AllowUndo = 0x40, NoConfirm = 0x10, NoErrorWindow = 0x400, AskIfForGood = 0x4000, Silent = 0x4;
        var op = new SHFILEOPSTRUCT { hwnd = window, wFunc = 3, pFrom = path.TrimEnd('\\') + "\0", fFlags = AllowUndo | NoConfirm | NoErrorWindow | AskIfForGood | Silent };
        var r = SHFileOperationW(ref op);
        var gone = !Directory.Exists(path);
        if (gone) Log.Info("Moved to the Recycle Bin: " + path);
        else Log.Error($"Leftovers: {path} is still there (Windows' answer: {r}{(op.fAnyOperationsAborted ? ", stopped" : "")})");
        return gone;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd; public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;   // ends with two zeros: one here, one from the marshaller
        [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
        public ushort fFlags; [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings; [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);
}
