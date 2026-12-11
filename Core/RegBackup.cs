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
public static class RegBackup
{
    const int Keep = 20;

    public static string Folder => Path.Combine(Log.Dir, "Backups");

    /// <summary>Saves the backup, reads it back and returns the file. Throws when it can't be saved.</summary>
    public static string Create(IEnumerable<Tweak> tweaks, string label)
    {
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(label.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-')).Trim();
        var file = Path.Combine(Folder, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} {safe}.reg");
        var text = Build(tweaks);
        File.WriteAllText(file, text, Encoding.Unicode);   // the encoding regedit itself uses
        if (File.ReadAllText(file, Encoding.Unicode) != text)
            throw new IOException("The registry backup couldn't be read back after saving.");
        Log.Info($"Registry backup saved: {file}");
        Prune();
        return file;
    }

    const string CleanerLabel = "PC Cleaner";

    /// <summary>Saves the registry items the PC Cleaner is about to delete. Null when there was nothing to save.</summary>
    public static string? CreateForCleaner(IEnumerable<(string Key, string? Value)> items)
    {
        var sb = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n; TrapShack backup made before the PC Cleaner ran. Double-click this file to put these items back.\r\n");
        var any = false;
        foreach (var (key, value) in items.Distinct())
        {
            var cut = key.IndexOf('\\');
            if (cut < 0) continue;
            RegistryHive? hive = key[..cut].ToUpperInvariant() switch
            {
                "HKCU" or "HKEY_CURRENT_USER" => RegistryHive.CurrentUser,
                "HKLM" or "HKEY_LOCAL_MACHINE" => RegistryHive.LocalMachine,
                "HKCR" or "HKEY_CLASSES_ROOT" => RegistryHive.ClassesRoot,
                "HKU" or "HKEY_USERS" => RegistryHive.Users,
                _ => null,
            };
            if (hive is not { } h) throw new NotSupportedException("Can't back up " + key);
            any |= AppendKey(sb, h, key[(cut + 1)..], value);
        }
        if (!any) return null;
        Directory.CreateDirectory(Folder);
        var file = Path.Combine(Folder, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss} {CleanerLabel}.reg");
        var text = sb.ToString();
        File.WriteAllText(file, text, Encoding.Unicode);
        if (File.ReadAllText(file, Encoding.Unicode) != text) throw new IOException("The registry backup couldn't be read back after saving.");
        Log.Info($"Registry backup saved before cleaning: {file}");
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
        var r = Shell.Run("reg.exe", $"import \"{file}\" /reg:64", 60_000);
        if (r.Ok) { Log.Info($"Registry backup restored: {file}"); return (true, "The saved registry values are back."); }
        return (false, (r.Error + r.Output).Trim());
    }

    static void Prune()
    {
        // counted apart, so cleaning often never pushes out the backups made before tweaks
        foreach (var old in List().GroupBy(f => f.Name.EndsWith(CleanerLabel)).SelectMany(g => g.Skip(Keep)))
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
        return k.GetValueKind(name) switch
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
