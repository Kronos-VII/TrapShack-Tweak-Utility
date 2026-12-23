using System.Collections.Concurrent;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>Turns the places named in cleaning rules into real folders and registry keys on this PC. Only reads.</summary>
public static class CleanPlaces
{
    // ------------------------------------------------------------------------------------------ folders
    /// <summary>The names between percent signs that rules use. Windows' own variables work too.</summary>
    static readonly Dictionary<string, Environment.SpecialFolder> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        ["WinDir"] = Environment.SpecialFolder.Windows, ["SystemRoot"] = Environment.SpecialFolder.Windows,
        ["System"] = Environment.SpecialFolder.System, ["SystemX86"] = Environment.SpecialFolder.SystemX86,
        ["ProgramFiles"] = Environment.SpecialFolder.ProgramFiles,
        ["ProgramFiles(x86)"] = Environment.SpecialFolder.ProgramFilesX86, ["ProgramFilesX86"] = Environment.SpecialFolder.ProgramFilesX86,
        ["ProgramData"] = Environment.SpecialFolder.CommonApplicationData, ["CommonAppData"] = Environment.SpecialFolder.CommonApplicationData,
        ["LocalAppData"] = Environment.SpecialFolder.LocalApplicationData, ["AppData"] = Environment.SpecialFolder.ApplicationData,
        ["UserProfile"] = Environment.SpecialFolder.UserProfile, ["Documents"] = Environment.SpecialFolder.MyDocuments,
        ["Desktop"] = Environment.SpecialFolder.DesktopDirectory, ["Music"] = Environment.SpecialFolder.MyMusic,
        ["Pictures"] = Environment.SpecialFolder.MyPictures, ["Videos"] = Environment.SpecialFolder.MyVideos,
    };

    static readonly Regex Placeholder = new(@"%([^%\\/]+)%", RegexOptions.Compiled);

    static string? FolderCalled(string name)
    {
        var folder = name.ToLowerInvariant() switch
        {
            "temp" or "tmp" => Path.GetTempPath(),
            "systemdrive" => Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)),
            "locallowappdata" => Path.Combine(Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) ?? "", "LocalLow"),
            _ => Known.TryGetValue(name, out var id) ? Environment.GetFolderPath(id) : null,
        };
        return string.IsNullOrEmpty(folder) ? Environment.GetEnvironmentVariable(name) : folder.TrimEnd('\\', '/');
    }

    static string FillIn(string place)
    {
        var path = Placeholder.Replace(place, m => FolderCalled(m.Groups[1].Value) ?? m.Value);
        return path is [var drive, ':'] && char.IsLetter(drive) ? path + "\\" : path;   // "C:" alone would mean the current folder
    }

    /// <summary>Every real path a rule's place stands for. On 64-bit Windows %ProgramFiles% means both program folders.</summary>
    /// <param name="followLinks">False when the result is going to be cleaned: a linked folder found by a wildcard is left
    /// alone, because the real files behind it belong to somewhere else.</param>
    public static List<string> Find(string place, bool followLinks = true)
    {
        const string programs = "%ProgramFiles%";
        var found = Matches(FillIn(place), followLinks);
        if (place.Contains(programs, StringComparison.OrdinalIgnoreCase))
            found = found.Concat(Matches(FillIn(place.Replace(programs, "%ProgramFiles(x86)%", StringComparison.OrdinalIgnoreCase)), followLinks));
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static bool IsPattern(string name) => name.AsSpan().ContainsAny('*', '?');

    /// <summary>Goes down the path one name at a time, keeping every folder that still fits. A path without wildcards is itself.</summary>
    static IEnumerable<string> Matches(string path, bool followLinks)
    {
        if (!IsPattern(path)) return new[] { path };
        var names = path.Split('\\', '/');
        var fixedPart = names.TakeWhile(n => !IsPattern(n)).ToArray();
        if (fixedPart.Length == 0) return Array.Empty<string>();

        IEnumerable<string> here = new[] { fixedPart is [var drive] ? drive + "\\" : string.Join('\\', fixedPart) };
        for (var i = fixedPart.Length; i < names.Length; i++)
        {
            var name = names[i];
            var last = i == names.Length - 1;
            here = IsPattern(name) ? here.SelectMany(folder => Inside(folder, name, files: last)).Where(p => followLinks || !IsLink(p)).ToList()
                                   : here.Select(folder => Path.Combine(folder, name));
        }
        return here;
    }

    static string[] Inside(string folder, string pattern, bool files)
    {
        try
        {
            if (!Directory.Exists(folder)) return Array.Empty<string>();
            return files ? Directory.GetFileSystemEntries(folder, pattern) : Directory.GetDirectories(folder, pattern);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    /// <summary>A folder that only points at another folder (junction or symbolic link). Unreadable counts as a link: left alone.</summary>
    public static bool IsLink(string path)
    {
        try { return File.GetAttributes(path) is var a && a.HasFlag(FileAttributes.Directory) && a.HasFlag(FileAttributes.ReparsePoint); }
        catch { return true; }
    }

    // ------------------------------------------------------------------------------------------ registry
    /// <summary>A registry key written as text, "HKCU\Software\..." or with the root's full name.</summary>
    public readonly record struct RegPlace(string Root, string Key)
    {
        static readonly (string Short, string Long, RegistryKey Open)[] Roots =
        {
            ("HKCU", "HKEY_CURRENT_USER", Registry.CurrentUser), ("HKLM", "HKEY_LOCAL_MACHINE", Registry.LocalMachine),
            ("HKCR", "HKEY_CLASSES_ROOT", Registry.ClassesRoot), ("HKU", "HKEY_USERS", Registry.Users), ("HKCC", "HKEY_CURRENT_CONFIG", Registry.CurrentConfig),
        };

        public static RegPlace Of(string text)
        {
            var cut = text.Trim().Trim('\\').Split('\\', 2);
            var root = Roots.FirstOrDefault(r => cut[0].Equals(r.Short, StringComparison.OrdinalIgnoreCase) || cut[0].Equals(r.Long, StringComparison.OrdinalIgnoreCase));
            return new(root.Short ?? cut[0].ToUpperInvariant(), cut.Length > 1 ? cut[1].Trim('\\') : "");
        }

        /// <summary>The root this key is under, or null when the text doesn't name one.</summary>
        public RegistryKey? Base { get { var me = Root; return Roots.FirstOrDefault(r => r.Short == me).Open; } }
        public RegistryKey? Open(bool write = false) => Base?.OpenSubKey(Key, write);
        public override string ToString() => Key.Length == 0 ? Root : Root + "\\" + Key;

        public bool IsIn(RegPlace other) => Within(ToString(), other.ToString());
        static bool Within(string path, string parent) =>
            path.StartsWith(parent, StringComparison.OrdinalIgnoreCase) && (path.Length == parent.Length || path[parent.Length] == '\\');
    }

    /// <summary>"key" or "key|value", the way rules write it.</summary>
    public static bool InRegistry(string text)
    {
        var bar = text.LastIndexOf('|');
        return bar < 0 ? InRegistry(text, null) : InRegistry(text[..bar], text[(bar + 1)..]);
    }

    public static bool InRegistry(string path, string? value)
    {
        try
        {
            using var key = RegPlace.Of(path).Open();
            return key != null && (value == null || key.GetValue(value) != null);
        }
        catch { return false; }
    }
}

/// <summary>Is the program a rule cleans on this PC? Many rules ask about the same place, so each answer is kept for one scan.</summary>
public sealed class CleanPresence
{
    readonly ConcurrentDictionary<string, bool> _answers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The short codes the rules format has for programs that many rules ask about.</summary>
    static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DET_WINSTORE"] = @"%LocalAppData%\Packages",
        ["DET_EDGE"] = @"%LocalAppData%\Microsoft\Edge\User Data",
        ["DET_CHROME"] = @"%LocalAppData%\Google\Chrome\User Data",
        ["DET_FIREFOX"] = @"%AppData%\Mozilla\Firefox",
        ["DET_THUNDERBIRD"] = @"%AppData%\Thunderbird",
        ["DET_OPERA"] = @"%AppData%\Opera Software\Opera Stable",
        ["DET_IE"] = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\IEXPLORE.EXE",
    };

    public bool IsHere(CleanRule rule) =>
        rule.SeenByCode != null && Codes.TryGetValue(rule.SeenByCode, out var place)
            ? place.StartsWith("HK", StringComparison.Ordinal) ? Registry(place) : Drive(place)
            : rule.SeenInRegistry.Any(Registry) || rule.SeenOnDrive.Any(Drive);

    bool Registry(string place) => _answers.GetOrAdd(place, CleanPlaces.InRegistry);

    bool Drive(string place) => _answers.GetOrAdd(place, p =>
    {
        try { return CleanPlaces.Find(p).Any(Path.Exists); } catch { return false; }
    });
}
