using System.IO;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>One thing in a registry backup: a setting by its name, or a place in the registry. Changes = putting it back would alter something now.</summary>
/// <param name="Turn">What happens to it, in a word or two. Only means something while it changes.</param>
public sealed record BackupItem(string Title, bool Changes, IReadOnlyList<string> Places, string Turn = BackupItem.Back)
{
    public const string On = "Turns on", Off = "Turns off", Back = "Goes back";
}

public static partial class RegBackup
{
    /// <summary>What a backup holds, in names people know. Changes nothing. Throws when the file can't be read.</summary>
    public static List<BackupItem> Contents(string file, IEnumerable<Tweak> all) => Contents(Lines(Text(file)), all, Differs);

    static string Id(string key, string? value) => (key + "\n" + (value ?? "*")).ToUpperInvariant();

    internal static List<BackupItem> Contents(List<(string Key, string? Value, string Data)> lines, IEnumerable<Tweak> all, Func<string, string?, string, bool> differs)
    {
        var left = new Dictionary<string, (string Key, string? Value, string Data)>();
        foreach (var l in lines) left[Id(l.Key, l.Value)] = l;
        var byKey = left.GroupBy(l => l.Value.Key.ToUpperInvariant()).ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList());

        // a setting is in the backup when everything it changes on this PC is
        var fits = new List<(Tweak T, HashSet<string> Ids)>();
        foreach (var t in all.Where(t => !t.OneShot))
        {
            var ids = new HashSet<string>();
            var whole = true;
            foreach (var a in t.Actions)
            {
                var part = Holds(a).ToList();
                if (part.Count == 0) continue;
                var here = part.SelectMany(p => p.Value != null ? left.ContainsKey(Id(p.Key, p.Value)) ? new[] { Id(p.Key, p.Value) } : Array.Empty<string>()
                                                                : byKey.GetValueOrDefault(p.Key.ToUpperInvariant())?.ToArray() ?? Array.Empty<string>()).ToList();
                if (here.Count > 0) ids.UnionWith(here);
                else if (Applies(a)) { whole = false; break; }
            }
            if (whole && ids.Count > 0) fits.Add((t, ids));
        }

        // the setting that explains the most comes first, so a small one inside a bigger one isn't named twice
        var found = new List<BackupItem>();
        var open = new HashSet<string>(left.Keys);
        foreach (var (t, ids) in fits.OrderByDescending(f => f.Ids.Count))
        {
            var name = t.ChoiceGroup ?? t.Title;
            if (!ids.Overlaps(open)) continue;
            open.ExceptWith(ids);
            var held = ids.Select(i => left[i]).ToList();
            if (found.Any(f => f.Title == name)) continue;
            var changes = held.Any(h => differs(h.Key, h.Value, h.Data));
            found.Add(new(name, changes, held.Select(Place).ToList(), changes ? Turn(t, all, left) : BackupItem.Back));
        }
        found = found.OrderBy(f => f.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        foreach (var g in left.Where(l => open.Contains(l.Key)).Select(l => l.Value).GroupBy(l => l.Key, StringComparer.OrdinalIgnoreCase))
            found.Add(new(Short(g.Key), g.Any(h => differs(h.Key, h.Value, h.Data)), g.Select(Place).ToList()));
        return found;
    }

    /// <summary>"Turns off", or the option a drop-down goes back to. "Goes back" when neither can be said for certain.</summary>
    static string Turn(Tweak t, IEnumerable<Tweak> all, Dictionary<string, (string Key, string? Value, string Data)> saved)
    {
        try
        {
            if (t.ChoiceGroup is { } group)
            {
                var options = all.Where(o => o.ChoiceGroup == group && o.ChoiceLabel != null).ToList();
                bool Default(Tweak o) => o.ChoiceLabel!.Contains("default", StringComparison.OrdinalIgnoreCase);
                var to = options.Where(o => States(o, saved) is { Count: > 0 } s && s.All(x => x.After == true)).OrderBy(Default).FirstOrDefault()
                         ?? (States(t, saved).All(x => x.Gone) ? options.FirstOrDefault(Default) : null);
                return to == null ? BackupItem.Back : "Back to " + to.ChoiceLabel!.Replace(" (default)", "");
            }
            var states = States(t, saved);
            if (states.Count == 0 || states.Any(s => s.After == null)) return BackupItem.Back;
            bool now = states.All(s => s.Now), after = states.All(s => s.After == true);
            return now == after ? BackupItem.Back : after ? BackupItem.On : BackupItem.Off;
        }
        catch (Exception ex) { Log.Quiet("What a backup does to a setting: " + ex.Message); return BackupItem.Back; }
    }

    /// <summary>For each part of a setting the backup holds: is it on now, would it be on afterwards (null: can't tell), and was there no value.</summary>
    static List<(bool Now, bool? After, bool Gone)> States(Tweak t, Dictionary<string, (string Key, string? Value, string Data)> saved)
    {
        var list = new List<(bool, bool?, bool)>();
        foreach (var a in t.Actions.Where(Applies))
        {
            var at = Holds(a).Select(p => saved.TryGetValue(Id(p.Key, p.Value), out var line) ? line.Data : null).ToList();
            if (a is RegistryKeyAction k)
            {
                var key = Holds(a).First().Key;
                // the key taken away again, or written out with what is in it
                bool? there = saved.ContainsKey(Id(key, null)) ? false : saved.Values.Any(l => l.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ? true : null;
                if (there != null) list.Add((a.IsApplied(), there == k.Present, false));
                continue;
            }
            if (at.Count == 0 || at[0] == null) continue;
            var value = Value(at[0]!);
            bool? after = a switch
            {
                RegistryAction r => r.IsOnWith(value),
                RegistryDeleteAction => value == null,
                RegistryBitAction b => b.IsOnWith(value),
                ServiceAction s => value is int start ? s.IsOnWith(start, at[1] is { } d && Value(d) is 1) : null,
                _ => null,
            };
            list.Add((a.IsApplied(), after, value == null));
        }
        return list;
    }

    /// <summary>A value as the backup file writes it, back in the form the registry gives. Null: the value isn't there.</summary>
    internal static object? Value(string data)
    {
        if (data is "-" or "") return null;
        if (data[0] == '"') return System.Text.RegularExpressions.Regex.Replace(data[1..^1], @"\\(.)", "$1");
        if (data.StartsWith("dword:")) return int.Parse(data[6..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);
        var colon = data.IndexOf(':');
        var bytes = data[(colon + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(b => Convert.ToByte(b, 16)).ToArray();
        string Words() => System.Text.Encoding.Unicode.GetString(bytes);
        return data[..colon] switch
        {
            "hex(b)" => BitConverter.ToInt64(bytes),
            "hex(1)" or "hex(2)" => Words().TrimEnd('\0'),
            "hex(7)" => Words().Split('\0', StringSplitOptions.RemoveEmptyEntries),
            _ => bytes,
        };
    }

    static string Place((string Key, string? Value, string Data) l) => l.Value switch { null => l.Key, "" => l.Key + "  (Default)", _ => $"{l.Key}  {l.Value}" };

    /// <summary>The last two parts of a key are enough to recognise it by; the whole of it is in the tooltip.</summary>
    static string Short(string key)
    {
        var parts = key.Split('\\');
        return parts.Length <= 3 ? key : string.Join('\\', parts[^2..]);
    }

    static bool Applies(TweakAction a) { try { return a.IsApplicable(); } catch { return false; } }

    /// <summary>The registry values an action has in a backup. A null value stands for the whole key.</summary>
    static IEnumerable<(string Key, string? Value)> Holds(TweakAction action) => action switch
    {
        RegistryAction a => new[] { ($@"{HiveName(a.Hive)}\{a.Path}", (string?)a.ValueName) },
        RegistryDeleteAction a => new[] { ($@"{HiveName(a.Hive)}\{a.Path}", (string?)a.ValueName) },
        RegistryBitAction a => new[] { ($@"{HiveName(a.Hive)}\{a.Path}", (string?)a.ValueName) },
        SettingsPageAction a => new[] { ($@"{HiveName(a.Hive)}\{SettingsPageAction.KeyPath}", (string?)SettingsPageAction.ValueName) },
        ServiceAction s => new[] { ($@"{HiveName(RegistryHive.LocalMachine)}\SYSTEM\CurrentControlSet\Services\{s.ServiceName}", (string?)"Start") ,
                                   ($@"{HiveName(RegistryHive.LocalMachine)}\SYSTEM\CurrentControlSet\Services\{s.ServiceName}", "DelayedAutostart") },
        RegistryKeyAction k => new[] { ($@"{HiveName(k.Hive)}\{k.Path}", (string?)null) },
        _ => Array.Empty<(string, string?)>(),
    };

    /// <summary>Would putting this line back change anything now?</summary>
    static bool Differs(string key, string? value, string data)
    {
        var cut = key.IndexOf('\\');
        if (cut < 0 || HiveOf(key[..cut]) is not { } hive) return true;
        var path = key[(cut + 1)..];
        try { return value == null ? RegUtil.KeyExists(hive, path) : ReadValue(hive, path, value) != data; }
        catch { return true; }   // not readable: better said than hidden
    }
}
