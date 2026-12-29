using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>One .reg backup on disk.</summary>
public sealed record RegBackupFile(string Path, DateTime Made, string Name);

/// <summary>
/// Writes a normal Windows .reg file with the current value of everything a batch is about to change, so it can be put
/// back even without TrapShack (double-click the file). A value that doesn't exist yet is written as "remove it again".
/// </summary>
public static partial class RegBackup
{
    const int Keep = 20;

    public static string Folder => Path.Combine(Log.Dir, "Backups");

    /// <summary>A name that is still free: two backups in the same second must not replace each other.</summary>
    static string NewFile(string label)
    {
        for (var at = DateTime.Now; ; at = at.AddSeconds(1))
        {
            var file = Path.Combine(Folder, $"{at:yyyy-MM-dd HH-mm-ss} {label}.reg");
            if (!File.Exists(file)) return file;
        }
    }

    /// <summary>Saves the backup, reads it back and returns the file. Throws when it can't be saved.</summary>
    public static string Create(IEnumerable<Tweak> tweaks, string label)
    {
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(label.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-')).Trim();
        var file = NewFile(safe);
        var text = Build(tweaks);
        SafeFile.Write(file, text, Encoding.Unicode);   // the encoding regedit itself uses
        if (File.ReadAllText(file, Encoding.Unicode) != text)
            throw new IOException("The registry backup couldn't be read back after saving.");
        Log.Info($"Registry backup saved: {file}");
        Prune();
        return file;
    }

    const string CleanerLabel = "PC Cleaner", BeforeLabel = "before going back";
    public const string UndoLabel = "before undoing", HuntLabel = "before looking for a cause";
    internal const string GamesLabel = "before changing graphics cards";

    /// <summary>What a backup was made for, in plain words.</summary>
    public static string Title(string name) => name.EndsWith(CleanerLabel) ? "Before the PC Cleaner ran"
        : name.EndsWith(BeforeLabel) ? "Before a backup was put back"
        : name.EndsWith(GamesLabel) ? "Before games got the stronger graphics card"
        : name.EndsWith(UndoLabel) ? "Before settings were undone"
        : name.EndsWith(HuntLabel) ? "Before looking for the setting behind a problem"
        : name.EndsWith("before turning back on") ? "Before settings were turned back on"
        : name.EndsWith("before applying") ? "Before settings were applied" : "Registry backup";

    /// <summary>Every value a backup file would change: (key, value name). A null name is a whole key it would remove.</summary>
    public static List<(string Key, string? Value)> Touches(string text) => Lines(text).Select(l => (l.Key, l.Value)).ToList();

    /// <summary>The same with what each value is set to, as the file writes it.</summary>
    internal static List<(string Key, string? Value, string Data)> Lines(string text)
    {
        var list = new List<(string, string?, string)>();
        var key = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("[-") && line.EndsWith(']')) { list.Add((line[2..^1], null, "")); key = ""; }
            else if (line.StartsWith('[') && line.EndsWith(']')) key = line[1..^1];
            else if (key.Length > 0 && line.StartsWith("@=")) list.Add((key, "", line[2..]));
            else if (key.Length > 0 && System.Text.RegularExpressions.Regex.Match(line, "^\"((?:[^\"\\\\]|\\\\.)*)\"=") is { Success: true } m)
                list.Add((key, System.Text.RegularExpressions.Regex.Replace(m.Groups[1].Value, @"\\(.)", "$1"), line[m.Length..]));
        }
        return list;
    }

    static string Text(string file) => File.ReadAllText(file);   // the mark at the start says which encoding it is

    /// <summary>How many values a backup holds, or 0 when it can't be read.</summary>
    public static int Count(string file)
    {
        try { return Touches(Text(file)).Count; }
        catch (Exception ex) { Log.Error("Reading a registry backup failed: " + ex.Message); return 0; }
    }

    /// <summary>Saves how everything in a backup is right now, so putting that backup back can be undone too. Throws when it can't be saved.</summary>
    public static string CreateBefore(string file)
    {
        var sb = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n; TrapShack backup made before another backup was put back. Double-click this file to undo that.\r\n");
        foreach (var g in Touches(Text(file)).GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase))
        {
            var cut = g.Key.IndexOf('\\');
            var hive = cut < 0 ? null : HiveOf(g.Key[..cut]);
            if (hive is not { } h) throw new NotSupportedException("Can't back up " + g.Key);
            var path = g.Key[(cut + 1)..];
            if (g.Any(t => t.Value == null)) AppendKey(sb, h, path, null);   // the backup removes this key: keep all of it
            var values = g.Where(t => t.Value != null).Select(t => t.Value!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (values.Count == 0) continue;
            // a key the backup would bring back is removed again by its own undo
            if (!RegUtil.KeyExists(h, path)) { sb.Append("\r\n[-").Append(g.Key).Append("]\r\n"); continue; }
            sb.Append("\r\n[").Append(g.Key).Append("]\r\n");
            foreach (var n in values) sb.Append(n.Length == 0 ? "@" : Quote(n)).Append('=').Append(ReadValue(h, path, n)).Append("\r\n");
        }
        Directory.CreateDirectory(Folder);
        var made = NewFile(BeforeLabel);
        var text = sb.ToString();
        SafeFile.Write(made, text, Encoding.Unicode);
        if (File.ReadAllText(made, Encoding.Unicode) != text) throw new IOException("The registry backup couldn't be read back after saving.");
        Log.Info($"Registry backup saved before going back: {made}");
        Prune();
        return made;
    }

    static RegistryHive? HiveOf(string name) => name.ToUpperInvariant() switch
    {
        "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
        "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
        "HKCR" or "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
        "HKU" or "HKEY_USERS" => RegistryHive.Users,
        _ => null,
    };

    /// <summary>Saves the registry items the PC Cleaner is about to delete. Null when there was nothing to save.</summary>
    public static string? CreateForCleaner(IEnumerable<(string Key, string? Value)> items) => CreateFor(items, CleanerLabel, "before the PC Cleaner ran");

    /// <summary>Saves these registry items as they are. Null when none of them exists. Throws when it can't be saved.</summary>
    internal static string? CreateFor(IEnumerable<(string Key, string? Value)> items, string label, string when)
    {
        var sb = new StringBuilder($"Windows Registry Editor Version 5.00\r\n\r\n; TrapShack backup made {when}. Double-click this file to put these items back.\r\n");
        var any = false;
        foreach (var (key, value) in items.Distinct())
        {
            var cut = key.IndexOf('\\');
            if (cut < 0) continue;
            if (HiveOf(key[..cut]) is not { } h) throw new NotSupportedException("Can't back up " + key);
            any |= AppendKey(sb, h, key[(cut + 1)..], value);
        }
        if (!any) return null;
        Directory.CreateDirectory(Folder);
        var file = NewFile(label);
        var text = sb.ToString();
        SafeFile.Write(file, text, Encoding.Unicode);
        if (File.ReadAllText(file, Encoding.Unicode) != text) throw new IOException("The registry backup couldn't be read back after saving.");
        Log.Info($"Registry backup saved {when}: {file}");
        Prune();
        return file;
    }

    /// <summary>One value, or a whole key with everything under it.</summary>
    static bool AppendKey(StringBuilder sb, RegistryHive hive, string path, string? only)
    {
        using var b = RegUtil.Base(hive);
        using var k = b.OpenSubKey(path);
        if (k == null || (only != null && k.GetValue(only) == null)) return false;
        sb.Append("\r\n[").Append(HiveName(hive)).Append('\\').Append(path).Append("]\r\n");
        foreach (var n in only != null ? new[] { only } : k.GetValueNames())
            sb.Append(n.Length == 0 ? "@" : Quote(n)).Append('=').Append(ReadValue(hive, path, n)).Append("\r\n");
        if (only == null) foreach (var s in k.GetSubKeyNames()) AppendKey(sb, hive, path + "\\" + s, null);
        return true;
    }

    /// <summary>Newest first.</summary>
    public static List<RegBackupFile> List()
    {
        try
        {
            if (!Directory.Exists(Folder)) return new();
            return new DirectoryInfo(Folder).GetFiles("*.reg").OrderByDescending(f => f.LastWriteTime)
                .Select(f => new RegBackupFile(f.FullName, f.LastWriteTime, Path.GetFileNameWithoutExtension(f.Name))).ToList();
        }
        catch (Exception ex) { Log.Error("Listing registry backups failed: " + ex.Message); return new(); }
    }

    /// <summary>Puts a backup's values back with Windows' own reg.exe.</summary>
    public static (bool Ok, string Message) Restore(string file)
    {
        if (!File.Exists(file)) return (false, "That backup file is no longer there.");
        Shell.Result r;
        try { r = Shell.Run("reg.exe", $"import \"{file}\" /reg:64", 60_000); }
        catch (Exception ex) { Log.Error("reg.exe didn't start: " + ex.Message); return (false, ex.Message); }
        if (r.Ok) { Log.Info($"Registry backup restored: {file}"); return (true, "The saved registry values are back."); }
        return (false, (r.Error + r.Output).Trim());
    }

    static void Prune()
    {
        // counted apart, so cleaning, undoing or going back often never pushes out the backups made before tweaks
        foreach (var old in List().GroupBy(f => f.Name.EndsWith(CleanerLabel) ? 1 : f.Name.EndsWith(BeforeLabel) ? 2 : f.Name.EndsWith(UndoLabel) ? 3 : 0).SelectMany(g => g.Skip(Keep)))
            try { File.Delete(old.Path); } catch { /* it goes next time */ }
    }

    /// <summary>The .reg text for the current state of everything these tweaks would change.</summary>
    public static string Build(IEnumerable<Tweak> tweaks)
    {
        var keys = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var createdKeys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);   // keys a tweak would add: undo removes them

        void Value(RegistryHive hive, string path, string name)
        {
            var key = $@"{HiveName(hive)}\{path}";
            if (!keys.TryGetValue(key, out var values)) keys[key] = values = new(StringComparer.OrdinalIgnoreCase);
            values[name] = ReadValue(hive, path, name);
        }

        foreach (var action in tweaks.SelectMany(t => t.Actions))
        {
            bool applicable;
            try { applicable = action.IsApplicable(); } catch { continue; }
            if (!applicable) continue;
            switch (action)
            {
                case RegistryAction a: Value(a.Hive, a.Path, a.ValueName); break;
                case RegistryDeleteAction a: Value(a.Hive, a.Path, a.ValueName); break;
                case RegistryBitAction a: Value(a.Hive, a.Path, a.ValueName); break;
                case SettingsPageAction a: Value(a.Hive, SettingsPageAction.KeyPath, SettingsPageAction.ValueName); break;
                case ServiceAction s:
                    var path = $@"SYSTEM\CurrentControlSet\Services\{s.ServiceName}";
                    Value(RegistryHive.LocalMachine, path, "Start");
                    Value(RegistryHive.LocalMachine, path, "DelayedAutostart");
                    break;
                case RegistryKeyAction k:
                    if (!RegUtil.KeyExists(k.Hive, k.Path)) createdKeys.Add($@"{HiveName(k.Hive)}\{k.Path}");
                    else
                        foreach (var n in ValueNames(k.Hive, k.Path).DefaultIfEmpty("")) Value(k.Hive, k.Path, n);
                    break;
            }
        }

        var sb = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n");
        sb.Append("; TrapShack backup made ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
          .Append(". Double-click this file to put these values back.\r\n");
        foreach (var (key, values) in keys)
        {
            sb.Append("\r\n[").Append(key).Append("]\r\n");
            foreach (var (name, data) in values) sb.Append(name.Length == 0 ? "@" : Quote(name)).Append('=').Append(data).Append("\r\n");
        }
        foreach (var key in createdKeys) sb.Append("\r\n[-").Append(key).Append("]\r\n");
        return sb.ToString();
    }

    static IEnumerable<string> ValueNames(RegistryHive hive, string path)
    {
        using var b = RegUtil.Base(hive);
        using var k = b.OpenSubKey(path);
        return k?.GetValueNames() ?? Array.Empty<string>();
    }

    static string HiveName(RegistryHive hive) => hive switch
    {
        RegistryHive.LocalMachine => "HKEY_LOCAL_MACHINE",
        RegistryHive.CurrentUser => "HKEY_CURRENT_USER",
        RegistryHive.ClassesRoot => "HKEY_CLASSES_ROOT",
        RegistryHive.Users => "HKEY_USERS",
        _ => throw new NotSupportedException($"Unexpected registry hive {hive}"),
    };

    static string ReadValue(RegistryHive hive, string path, string name)
    {
        using var b = RegUtil.Base(hive);
        using var k = b.OpenSubKey(path);
        var value = k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (k == null || value == null) return "-";
        return (value is long ? RegistryValueKind.QWord : value is byte[] && k.GetValueKind(name) != RegistryValueKind.None ? RegistryValueKind.Binary : k.GetValueKind(name)) switch
        {
            RegistryValueKind.String => ((string)value).AsSpan().IndexOfAny('\r', '\n') >= 0 ? Hex("hex(1)", Utf16((string)value)) : Quote((string)value),
            RegistryValueKind.DWord => "dword:" + ((int)value).ToString("x8", CultureInfo.InvariantCulture),
            RegistryValueKind.QWord => Hex("hex(b)", BitConverter.GetBytes((long)value)),
            RegistryValueKind.Binary => Hex("hex", (byte[])value),
            RegistryValueKind.ExpandString => Hex("hex(2)", Utf16((string)value)),
            RegistryValueKind.MultiString => Hex("hex(7)", Utf16(string.Concat(((string[])value).Select(s => s + "\0")))),
            _ => Hex("hex(0)", value as byte[] ?? Array.Empty<byte>()),
        };
    }

    static byte[] Utf16(string s) => Encoding.Unicode.GetBytes(s + "\0");

    static string Hex(string type, byte[] data) =>
        type + ":" + string.Join(",", data.Select(x => x.ToString("x2", CultureInfo.InvariantCulture)));

    static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
