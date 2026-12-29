using System.IO;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core.Drivers;

/// <summary>How to recognise one maker app wherever it's installed.</summary>
/// <param name="StartMenu">Regex for its Start menu name (works for normal and Microsoft Store apps, on any drive).</param>
/// <param name="Uninstall">Regex for its name in Installed apps.</param>
/// <param name="Exe">Paths relative to a Program Files folder or a drive root, e.g. @"NVIDIA Corporation\NVIDIA app\CEF\NVIDIA app.exe".</param>
/// <param name="Process">Process names (without .exe) it runs as.</param>
public sealed record AppSpec(string Name, string StartMenu, string Uninstall, string[] Exe, string[] Process, string DownloadUrl);

/// <summary>Where an app was found. <see cref="AppId"/> is a Start menu app id; otherwise <see cref="ExePath"/> is set.</summary>
public sealed record AppLocation(string Name, string AppId, string ExePath, string FoundBy);

/// <summary>Finds maker apps on any drive letter and opens them (as the signed-in user, not as administrator).</summary>
public static class AppFinder
{
    static List<(string Name, string AppId)> _startApps = new();
    static List<(string Name, string Icon, string Location)> _installed = new();

    /// <summary>Reads the Start menu app list and Installed apps once per scan.</summary>
    public static void Prime()
    {
        _startApps = StartApps() ?? StartAppsByPowerShell();
        PrimeInstalled();
    }

    /// <summary>The Start menu's own list, asked the way Get-StartApps does, without starting PowerShell. Null when Windows didn't answer.</summary>
    internal static List<(string Name, string AppId)>? StartApps()
    {
        if (Shell.DryRunner != null) return null;
        List<(string Name, string AppId)>? list = null;
        // the Windows shell wants a thread of its own kind
        var ask = new Thread(() =>
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!;
                var found = new List<(string Name, string AppId)>();
                foreach (dynamic item in shell.NameSpace("shell:::{4234d49b-0245-4df3-b780-3893943456e1}").Items())
                {
                    string name = item.Name ?? "", id = item.Path ?? "";
                    if (name.Length > 0 && id.Length > 0) found.Add((name, id));
                }
                list = found.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
            catch (Exception ex) { Log.Quiet("[Drivers] Start menu: asking PowerShell instead (" + ex.Message.Trim() + ")"); }
        }) { IsBackground = true };
        ask.SetApartmentState(ApartmentState.STA);
        ask.Start();
        return ask.Join(20_000) && list is { Count: > 0 } ? list : null;
    }

    internal static List<(string Name, string AppId)> StartAppsByPowerShell()
    {
        var list = new List<(string Name, string AppId)>();
        try
        {
            var r = Shell.AskPowerShell("[Console]::OutputEncoding = [Text.Encoding]::UTF8\n" +
                                     "ConvertTo-Json -Compress -InputObject @(Get-StartApps | ForEach-Object { [pscustomobject]@{ n = $_.Name; id = $_.AppID } })", 60_000);
            var text = r.Output.Trim();
            var start = text.IndexOf('[');
            if (start >= 0)
            {
                using var doc = JsonDocument.Parse(text[start..]);
                foreach (var e in doc.RootElement.EnumerateArray())
                {
                    var n = e.TryGetProperty("n", out var nv) ? nv.GetString() ?? "" : "";
                    var id = e.TryGetProperty("id", out var iv) ? iv.GetString() ?? "" : "";
                    if (n.Length > 0 && id.Length > 0) list.Add((n, id));
                }
            }
        }
        catch (Exception ex) { Log.Error("[Drivers] Start menu list failed: " + ex.Message); }
        return list;
    }

    static void PrimeInstalled()
    {
        _installed = new();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (k == null) continue;
                foreach (var sub in k.GetSubKeyNames())
                {
                    using var s = k.OpenSubKey(sub);
                    var name = s?.GetValue("DisplayName") as string ?? "";
                    if (name.Length == 0) continue;
                    _installed.Add((name, s?.GetValue("DisplayIcon") as string ?? "", s?.GetValue("InstallLocation") as string ?? ""));
                }
            }
            catch { }
        }
        Log.Info($"[Drivers] {_startApps.Count} Start menu apps, {_installed.Count} installed programs");
    }

    public static AppLocation? Find(AppSpec spec)
    {
        try
        {
            // 1. Start menu: the most reliable, wherever the app lives and whatever kind of app it is
            if (spec.StartMenu.Length > 0)
            {
                var rx = new Regex(spec.StartMenu, RegexOptions.IgnoreCase);
                var hit = _startApps.FirstOrDefault(a => rx.IsMatch(a.Name) && !IsUninstaller(a.Name, a.AppId));
                if (hit.AppId != null) return new AppLocation(spec.Name, hit.AppId, "", "Start menu");
            }

            var exeNames = spec.Exe.Select(e => Path.GetFileName(e)).Where(n => !string.IsNullOrEmpty(n)).Select(n => n!).ToArray();

            // 2. Installed apps: the icon is usually the app itself; or its folder plus the known file name
            if (spec.Uninstall.Length > 0)
            {
                var rx = new Regex(spec.Uninstall, RegexOptions.IgnoreCase);
                foreach (var app in _installed.Where(a => rx.IsMatch(a.Name)))
                {
                    var icon = app.Icon.Split(',')[0].Trim().Trim('"');
                    if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !IsUninstaller(Path.GetFileName(icon), icon)
                        && (exeNames.Length == 0 || exeNames.Any(n => n.Equals(Path.GetFileName(icon), StringComparison.OrdinalIgnoreCase))))
                        return new AppLocation(spec.Name, "", icon, "Installed apps");
                    if (app.Location.Length > 0)
                        foreach (var n in exeNames)
                        {
                            var found = SafeFind(app.Location.Trim('"'), n);
                            if (found != null) return new AppLocation(spec.Name, "", found, "Installed apps");
                        }
                }
            }

            // 3. App Paths (programs register their exe here so Run can start them)
            foreach (var n in exeNames)
            {
                using var k = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{n}");
                var p = (k?.GetValue("") as string)?.Trim('"');
                if (p != null && File.Exists(p)) return new AppLocation(spec.Name, "", p, "App Paths");
            }

            // 4. Already running
            foreach (var pn in spec.Process)
                foreach (var proc in Process.GetProcessesByName(pn))
                    using (proc)
                    {
                        try
                        {
                            var p = proc.MainModule?.FileName;
                            if (p != null && File.Exists(p)) return new AppLocation(spec.Name, "", p, "Running");
                        }
                        catch { }
                    }

            // 5. Every fixed drive: Program Files, Program Files (x86) and the drive root
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                foreach (var baseDir in new[] { "Program Files", "Program Files (x86)", "" })
                    foreach (var rel in spec.Exe)
                    {
                        var p = Path.Combine(drive.RootDirectory.FullName, baseDir, rel);
                        if (File.Exists(p)) return new AppLocation(spec.Name, "", p, $"Found on {drive.Name.TrimEnd('\\')}");
                    }
        }
        catch (Exception ex) { Log.Error($"[Drivers] Looking for {spec.Name} failed: {ex.Message}"); }
        return null;
    }

    /// <summary>Opens the app through Explorer, so it starts as you and not as administrator.</summary>
    public static bool Launch(AppLocation app)
    {
        var target = app.AppId.Length > 0 ? "shell:AppsFolder\\" + app.AppId : app.ExePath;
        try
        {
            Process.Start(new ProcessStartInfo(Shell.SystemTool("explorer.exe"), "\"" + target + "\"") { UseShellExecute = false });
            Log.Info($"[Drivers] Opened {app.Name} ({app.FoundBy})");
            return true;
        }
        catch (Exception ex) { Log.Error($"[Drivers] Could not open {app.Name}: {ex.Message}"); return false; }
    }

    /// <summary>Opens a web page in your normal browser (not as administrator).</summary>
    public static bool OpenUrl(string url)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return false;
        try { Process.Start(new ProcessStartInfo(Shell.SystemTool("explorer.exe"), "\"" + url + "\"") { UseShellExecute = false }); return true; }
        catch (Exception ex) { Log.Error("[Drivers] Could not open page: " + ex.Message); return false; }
    }

    static bool IsUninstaller(string name, string path) =>
        Regex.IsMatch(name + " " + path, @"uninstall|unins\d|remove", RegexOptions.IgnoreCase);

    /// <summary>Looks for a file in a folder and its sub-folders (two levels), ignoring folders it can't read.</summary>
    static string? SafeFind(string dir, string file)
    {
        try
        {
            if (!Directory.Exists(dir)) return null;
            var direct = Path.Combine(dir, file);
            if (File.Exists(direct)) return direct;
            foreach (var d1 in Directory.EnumerateDirectories(dir))
            {
                var p1 = Path.Combine(d1, file);
                if (File.Exists(p1)) return p1;
                foreach (var d2 in Directory.EnumerateDirectories(d1))
                {
                    var p2 = Path.Combine(d2, file);
                    if (File.Exists(p2)) return p2;
                }
            }
        }
        catch { }
        return null;
    }
}
