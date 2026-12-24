using Microsoft.Win32;
using TrapShack.Core;

namespace TrapShack.Tweaks;

/// <summary>
/// The icons beside the clock on Windows 11. Windows keeps one key per icon, and IsPromoted = 1 puts that icon on the
/// taskbar instead of behind the arrow.
/// </summary>
static class TrayIcons
{
    public const string SettingId = "cz.always-show-all-system-tray-icons";
    const string Root = @"Control Panel\NotifyIconSettings";
    const string Shown = "IsPromoted";

    /// <summary>The icons Windows knows. A key without a program in it is not an icon.</summary>
    static List<string> Icons()
    {
        using var root = RegUtil.Base(RegistryHive.CurrentUser);
        using var k = root.OpenSubKey(Root);
        return k == null ? new() : k.GetSubKeyNames().Where(n => RegUtil.Read(RegistryHive.CurrentUser, $@"{Root}\{n}", "ExecutablePath") != null).ToList();
    }

    static int? State(string icon) => RegUtil.ReadInt(RegistryHive.CurrentUser, $@"{Root}\{icon}", Shown);

    static void Write(string icon, int? value)
    {
        using var root = RegUtil.Base(RegistryHive.CurrentUser);
        using var k = root.OpenSubKey($@"{Root}\{icon}", true);
        if (value is { } v) k?.SetValue(Shown, v, RegistryValueKind.DWord);
        else k?.DeleteValue(Shown, false);
    }

    public static CustomAction ShowAll() => new(
        $@"HKCU\{Root}  →  every icon on the taskbar ({Shown} = 1)",
        isApplied: () => Icons().All(i => State(i) == 1),
        apply: () => { foreach (var i in Icons()) Write(i, 1); },
        revert: saved =>
        {
            var before = (saved ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=')).Where(p => p.Length == 2)
                .ToDictionary(p => p[0], p => int.TryParse(p[1], out var v) ? v : (int?)null);
            // an icon that came later has no original: without a value it is behind the arrow, as Windows does it
            foreach (var i in Icons()) Write(i, before.GetValueOrDefault(i));
        },
        // no value and 0 are the same to Windows (it fills in the 0 itself)
        capture: () => string.Join(";", Icons().Select(i => $"{i}={State(i) ?? 0}")),
        applicable: () => SystemInfo.Current.IsWindows11 && Icons().Count > 0);
}
