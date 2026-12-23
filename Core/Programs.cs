using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>What removing a program could break, so the question can say it.</summary>
public enum ProgramKind { Ordinary, Runtime, Driver, Security }

/// <summary>One installed program, the way Windows itself lists it.</summary>
/// <param name="Key">Its key under Uninstall.</param>
/// <param name="Bytes">Its size; 0 when it isn't known.</param>
/// <param name="Folder">Where it is installed, when that can be told.</param>
/// <param name="Command">Its own uninstaller, exactly as it registered it.</param>
/// <param name="Msi">Installed by Windows Installer: Windows removes it itself.</param>
public sealed record Program(RegistryHive Hive, RegistryView View, string Key, string Name, string Publisher, string Version, long Bytes, DateTime? Installed, string? Folder, string? Icon, string Command, bool Msi)
{
    public ProgramKind Kind => Programs.KindOf(Name, Publisher);
    /// <summary>Installed for this person only: its uninstaller runs with their rights, not an administrator's.</summary>
    public bool Personal => Hive == RegistryHive.CurrentUser;
}

/// <summary>The programs on this PC, read from the same place as Windows' own list. Only reads.</summary>
public static class Programs
{
    internal const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>Everything one entry holds, before it is judged.</summary>
    public delegate object? Values(string name);

    public static List<Program> List()
    {
        var all = new List<Program>();
        // a standard user who typed another account's password: that account's own programs aren't theirs
        var mine = Privileges.OtherSignedInUser() == null;
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Registry64) })
        {
            if (hive == RegistryHive.CurrentUser && !mine) continue;
            using var b = RegistryKey.OpenBaseKey(hive, view);
            using var root = b.OpenSubKey(Root);
            if (root == null) continue;
            foreach (var name in root.GetSubKeyNames())
                try
                {
                    using var k = root.OpenSubKey(name);
                    if (k != null && Read(hive, view, name, n => k.GetValue(n)) is { } p) all.Add(p);
                }
                catch (Exception ex) { Log.Quiet($"Programs: {name}: {ex.Message}"); }
        }
        // the same program can be listed twice, once for 32-bit and once for 64-bit programs
        return all.GroupBy(p => (p.Name.ToLowerInvariant(), p.Version, p.Command.ToLowerInvariant())).Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static readonly Regex Guid = new(@"^\{[0-9A-F]{8}(-[0-9A-F]{4}){3}-[0-9A-F]{12}\}$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>One entry, or null when Windows wouldn't list it or offers no way to remove it.</summary>
    public static Program? Read(RegistryHive hive, RegistryView view, string key, Values get)
    {
        string Text(string n) => ProfileFile.Clean(get(n)?.ToString(), 400);
        bool On(string n) => get(n) is int and not 0;
        var name = Text("DisplayName");
        if (name.Length == 0 || On("SystemComponent") || On("NoRemove")) return null;
        if (Text("ParentKeyName").Length > 0 || Text("ParentDisplayName").Length > 0) return null;   // an update of another program
        if (Regex.IsMatch(Text("ReleaseType"), "Update|Hotfix|Service Pack", RegexOptions.IgnoreCase)) return null;
        var msi = On("WindowsInstaller") && Guid.IsMatch(key);
        var command = get("UninstallString")?.ToString()?.Trim() ?? "";
        if (command.Length == 0 && !msi) return null;
        if (msi) command = $"msiexec.exe /x {key} /norestart";   // it says when a restart is needed, and never restarts by itself

        var icon = IconFile(Text("DisplayIcon"));
        var folder = FolderOf(Text("InstallLocation")) ?? (msi ? null : Beside(Split(command)?.File));
        var size = get("EstimatedSize") switch { int kb => (long)(uint)kb * 1024, long kb => kb * 1024, _ => 0 };
        return new(hive, view, key, name, Text("Publisher"), Text("DisplayVersion"), size, Day(Text("InstallDate")) ?? Made(folder), folder, icon, command, msi);
    }

    static DateTime? Day(string text) =>
        DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year >= 2000 && d <= DateTime.Today.AddDays(1) ? d : null;

    static DateTime? Made(string? folder)
    {
        try { return folder != null && Directory.GetCreationTime(folder) is { Year: >= 2000 } d ? d.Date : null; } catch { return null; }
    }

    static string? FolderOf(string? text)
    {
        try
        {
            var p = Environment.ExpandEnvironmentVariables((text ?? "").Trim().Trim('"')).TrimEnd('\\', '/', ' ');
            return p.Length > 3 && Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\") && Directory.Exists(p) ? Path.GetFullPath(p) : null;
        }
        catch { return null; }
    }

    /// <summary>The folder an uninstaller lies in, unless that is a place where Windows or setups only keep uninstallers.</summary>
    static string? Beside(string? file)
    {
        var folder = FolderOf(Path.GetDirectoryName(file ?? ""));
        return folder == null || (folder + "\\").StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase)
            || folder.Contains(@"\Package Cache", StringComparison.OrdinalIgnoreCase) || folder.Contains(@"\InstallShield Installation Information", StringComparison.OrdinalIgnoreCase)
            || folder.Contains(@"\Common Files", StringComparison.OrdinalIgnoreCase) ? null : folder;
    }

    static string? IconFile(string text)
    {
        // "C:\app.exe",0 and C:\app.exe,-101
        var m = Regex.Match(text.Trim(), @"^""?(.+?)""?\s*(,\s*-?\d+)?$");
        if (!m.Success) return null;
        try { var p = Environment.ExpandEnvironmentVariables(m.Groups[1].Value.Trim()); return File.Exists(p) ? p : null; } catch { return null; }
    }

    // ------------------------------------------------------------------ the uninstaller's command
    /// <summary>
    /// The program and its arguments. Many entries have no quotes around a path with spaces; the file that really exists
    /// decides where the path ends, so nothing else by a shorter name is ever started. Null when the file is gone.
    /// </summary>
    public static (string File, string Args)? Split(string command, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var c = Environment.ExpandEnvironmentVariables(command).Trim();
        if (c.Length == 0) return null;
        if (c[0] == '"')
        {
            var end = c.IndexOf('"', 1);
            return end < 2 ? null : Whole(c[1..end], c[(end + 1)..]);
        }
        foreach (Match m in Regex.Matches(c, @"\.(exe|com|bat|cmd)(?=\s|$|"")", RegexOptions.IgnoreCase))
            if (Whole(c[..(m.Index + m.Length)], c[(m.Index + m.Length)..]) is { } hit) return hit;
        // "msiexec /x …" without the ending
        var space = c.IndexOf(' ');
        return Whole(space < 0 ? c : c[..space], space < 0 ? "" : c[space..]);

        (string, string)? Whole(string file, string args)
        {
            file = file.Trim().Replace('/', '\\');
            if (!file.Contains('\\'))
            {
                if (!file.Contains('.')) file += ".exe";
                if (file.Equals("winget.exe", StringComparison.OrdinalIgnoreCase)) return WingetService.Exe is { } w ? (w, args.Trim()) : null;
                try { return (Shell.SystemTool(file), args.Trim()); } catch (FileNotFoundException) { return null; }   // only Windows' own programs go without a folder
            }
            if (!Path.IsPathFullyQualified(file)) return null;
            if (exists(file)) return (file, args.Trim());
            return !Path.HasExtension(file) && exists(file + ".exe") ? (file + ".exe", args.Trim()) : null;
        }
    }

    // ------------------------------------------------------------------ what it is
    static readonly Regex Runtimes = new(@"Visual C\+\+.*(Redistributable|Runtime)|\.NET.*(Runtime|Framework|Host)|Windows Desktop Runtime|ASP\.NET|WebView2|DirectX|OpenAL|PhysX|XNA Framework|Vulkan|Java.*(Runtime|\d+ Update)|Games for Windows|Windows App Runtime|Epic Online Services|Easy ?Anti-?Cheat|BattlEye|Vanguard",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Drivers = new(@"\bdrivers?\b|NVIDIA (Graphics|HD Audio|USBC)|AMD (Software|Chipset|Ryzen Master)|Radeon Software|Chipset|Intel.*(Management Engine|Rapid Storage|Serial IO|Wireless|PROSet|Graphics)|Realtek|PawnIO|Synaptics|ELAN|Touchpad",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Security = new(@"antivirus|anti-?virus|internet security|total security|endpoint|firewall|malwarebytes|bitdefender|kaspersky|\bnorton\b|mcafee|\bavast\b|\bavg\b|\beset\b|sophos|avira|f-secure|trend micro|windows defender",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static ProgramKind KindOf(string name, string publisher) =>
        Runtimes.IsMatch(name) ? ProgramKind.Runtime
        : Security.IsMatch(name) || Security.IsMatch(publisher) ? ProgramKind.Security
        : Drivers.IsMatch(name) && !name.Contains("Driver Booster") && !name.Contains("Display Driver Uninstaller") ? ProgramKind.Driver : ProgramKind.Ordinary;

    /// <summary>The extra sentence in the question before it goes.</summary>
    public static string Caution(ProgramKind kind) => kind switch
    {
        ProgramKind.Runtime => "Games and programs may need this to start. Only remove it if you know nothing uses it.",
        ProgramKind.Driver => "This belongs to a part of your PC. Without it, that part may stop working properly.",
        ProgramKind.Security => "This helps to protect your PC. Windows' own protection takes over once it is gone and you have restarted.",
        _ => "",
    };

    /// <summary>True while Windows still lists it.</summary>
    public static bool StillThere(Program p)
    {
        try
        {
            using var b = RegistryKey.OpenBaseKey(p.Hive, p.View);
            using var k = b.OpenSubKey(Root + "\\" + p.Key);
            return k?.GetValue("DisplayName") is string { Length: > 0 };
        }
        catch (Exception ex) { Log.Error("Programs: " + ex.Message); return true; }   // when in doubt it is still installed
    }
}
