using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using TrapShack.Core;

namespace TrapShack.DryRun;

/// <summary>
/// A pretend Windows. Registry access goes to a private, throw-away hive file; every command (sc, powercfg, schtasks,
/// PowerShell ...) is answered here instead of being run. Nothing on the real PC can be reached through the app's own code.
/// </summary>
static class Sandbox
{
    const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
    const string Schemes = @"SYSTEM\CurrentControlSet\Control\Power\User\PowerSchemes";
    const string Services = @"SYSTEM\CurrentControlSet\Services\";

    static RegistryKey _root = null!;
    static int _run;

    /// <summary>Every command the app asked for since the last reset.</summary>
    public static readonly List<string> Commands = new();
    /// <summary>Commands containing this text fail (to test error handling). Null = none.</summary>
    public static string? FailCommand;
    static List<string> _apps = new();
    static string _samples = "1", _plan = Balanced;

    public static string Folder { get; private set; } = "";

    public static void Start()
    {
        Folder = Directory.CreateTempSubdirectory("trapshack-dryrun-").FullName;
        var error = RegLoadAppKeyW(Path.Combine(Folder, "pretend.hiv"), out var handle, 0xF003F /* all access */, 1 /* private */, 0);
        if (error != 0) throw new InvalidOperationException($"Couldn't create the private registry file (error {error}).");
        _root = RegistryKey.FromHandle(new SafeRegistryHandle(handle, true));

        RegUtil.DryRunRoot = hive => _root.CreateSubKey($@"{_run}\{hive}", true);
        Shell.DryRunner = Answer;
        Log.Dir = Path.Combine(Folder, "data");
        Privileges.DryRunAdmin = true;
    }

    public static void Stop()
    {
        _root.Dispose();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        try { Directory.Delete(Folder, true); } catch { /* Windows clears the temp folder itself */ }
    }

    public static void Reset()
    {
        _run++;   // a fresh, empty registry for every run
        Commands.Clear();
        FailCommand = null;
        _samples = "1";
        _plan = Balanced;
        if (Directory.Exists(Log.Dir)) Directory.Delete(Log.Dir, true);
        _apps = new();
        Caches.DryRun(new(StringComparer.OrdinalIgnoreCase), _apps);
        SlowCheck.ForgetAll();
        Privileges.DryRunAdmin = true;
        Set(RegistryHive.LocalMachine, Schemes, "ActivePowerScheme", Balanced);
        using var b = RegUtil.Base(RegistryHive.LocalMachine);
        b.CreateSubKey(Schemes + "\\" + Balanced).Dispose();
    }

    public static void Set(RegistryHive hive, string path, string name, object value, RegistryValueKind kind = RegistryValueKind.Unknown)
    {
        using var b = RegUtil.Base(hive);
        using var k = b.CreateSubKey(path, true);
        k.SetValue(name, value, kind == RegistryValueKind.Unknown ? value is int ? RegistryValueKind.DWord : RegistryValueKind.String : kind);
    }

    /// <summary>Makes the pretend PC one that this tweak fits: its services, tasks, apps and power settings exist.</summary>
    /// <param name="filled">True also gives every registry value an odd value of its own, so undo has something exact to restore.</param>
    public static void Prepare(Tweak t, bool filled)
    {
        Reset();
        var tasks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in t.Actions)
            switch (a)
            {
                case ServiceAction s:
                    Set(RegistryHive.LocalMachine, Services + s.ServiceName, "Start", s.TargetMode == "auto" ? 3 : 2);
                    break;
                case ScheduledTaskAction:
                    tasks[TaskPath(a)] = "Ready";
                    break;
                case AppxAction:
                    _apps.AddRange(AppPatterns(a).Select(p => p.Replace("*", "Example")));
                    break;
                case PowerCfgAction p:
                    using (var b = RegUtil.Base(RegistryHive.LocalMachine))
                        b.CreateSubKey($@"SYSTEM\CurrentControlSet\Control\Power\PowerSettings\{p.Subgroup}\{p.Setting}").Dispose();
                    if (filled)
                    {
                        Set(RegistryHive.LocalMachine, $@"{Schemes}\{Balanced}\{p.Subgroup}\{p.Setting}", "ACSettingIndex", 41);
                        Set(RegistryHive.LocalMachine, $@"{Schemes}\{Balanced}\{p.Subgroup}\{p.Setting}", "DCSettingIndex", 42);
                    }
                    break;
                case RegistryBitAction bit:
                    Set(bit.Hive, bit.Path, bit.ValueName, new byte[] { 0x9E, 0x1E, 0x07, 0x80, 0x12, 0x01, 0x00, 0x00 }, RegistryValueKind.Binary);
                    break;
                case RegistryKeyAction k when !k.IsApplied():
                    break;
                case RegistryKeyAction k:
                    using (var b = RegUtil.Base(k.Hive))
                    {
                        if (RegUtil.KeyExists(k.Hive, k.Path)) b.DeleteSubKeyTree(k.Path, false);
                        else { using var x = b.CreateSubKey(k.Path); x.SetValue("", "example"); }
                    }
                    break;
                case RegistryAction r when filled: Set(r.Hive, r.Path, r.ValueName, Odd(r.Kind), r.Kind); break;
                case RegistryDeleteAction d when filled: Set(d.Hive, d.Path, d.ValueName, 77); break;
                case RegistryDeleteAction d: Set(d.Hive, d.Path, d.ValueName, 1); break;
            }
        // switches that only exist next to a service are looked at too
        Set(RegistryHive.LocalMachine, Services + "WSAIFabricSvc", "Start", 2);
        if (t.Id == "opt.system-restore-protection") Set(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval", 0);
        if (t.Id == "essential.hibernation") Set(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1);
        Caches.DryRun(tasks, _apps);
    }

    static object Odd(RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.DWord => 77,
        RegistryValueKind.QWord => 77L,
        RegistryValueKind.Binary => new byte[] { 7, 7 },
        RegistryValueKind.MultiString => new[] { "odd", "value" },
        RegistryValueKind.ExpandString => @"%SystemRoot%\odd",
        _ => "odd \"quoted\" \\ value",
    };

    static string TaskPath(TweakAction a) => Regex.Match(a.Describe(), @"^Scheduled task (.+?)  →").Groups[1].Value;
    static string[] AppPatterns(TweakAction a) => a.Describe()["Remove apps: ".Length..].Split(", ");

    /// <summary>Every value in the pretend registry. (Power plans are compared through their own actions instead.)</summary>
    public static SortedDictionary<string, string> Snapshot()
    {
        var all = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Walk(RegistryKey k, string at)
        {
            foreach (var n in k.GetValueNames())
            {
                var v = k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                all[at + "|" + n] = k.GetValueKind(n) + ":" + v switch { byte[] b => Convert.ToHexString(b), string[] m => string.Join("\n", m), _ => v?.ToString() };
            }
            foreach (var s in k.GetSubKeyNames())
            {
                using var c = k.OpenSubKey(s);
                if (c != null && !(at + "\\" + s).Contains("PowerSchemes", StringComparison.OrdinalIgnoreCase)) Walk(c, at + "\\" + s);
            }
        }
        using var top = _root.CreateSubKey(_run.ToString());
        Walk(top, "");
        return all;
    }

    public static string? Difference(SortedDictionary<string, string> before, SortedDictionary<string, string> after)
    {
        foreach (var (k, v) in before)
            if (!after.TryGetValue(k, out var now)) return $"{k} was {v}, now gone";
            else if (now != v) return $"{k} was {v}, now {now}";
        foreach (var (k, v) in after) if (!before.ContainsKey(k)) return $"{k} = {v} was left behind";
        return null;
    }

    // ------------------------------------------------------------------ pretend commands
    static Shell.Result Ok(string text = "") => new(0, text, "");

    static Shell.Result Answer(string file, string args)
    {
        Commands.Add(file + " " + args);
        if (FailCommand != null && (file + " " + args).Contains(FailCommand, StringComparison.OrdinalIgnoreCase)) return new(5, "", "Access is denied.");
        Match m;
        switch (file.ToLowerInvariant())
        {
            case "sc.exe":
                if ((m = Regex.Match(args, @"^config (\S+) start= (\S+)$")).Success) return Configure(m.Groups[1].Value, m.Groups[2].Value);
                return Regex.IsMatch(args, @"^(query|stop|start) \S+$") ? Ok("STATE : 1  STOPPED") : new(87, "", "bad sc command: " + args);

            case "powercfg.exe":
                if ((m = Regex.Match(args, @"^/set(ac|dc)valueindex (\S+) (\S+) (\S+) (\d+)$")).Success)
                {
                    var plan = m.Groups[2].Value == "SCHEME_CURRENT" ? Balanced : m.Groups[2].Value;
                    Set(RegistryHive.LocalMachine, $@"{Schemes}\{plan}\{m.Groups[3].Value}\{m.Groups[4].Value}", m.Groups[1].Value.ToUpperInvariant() + "SettingIndex", int.Parse(m.Groups[5].Value));
                    return Ok();
                }
                if (Regex.IsMatch(args, @"^/hibernate (on|off)$"))
                {
                    Set(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", args.EndsWith("on") ? 1 : 0);
                    return Ok();
                }
                if ((m = Regex.Match(args, @"^/setactive ([0-9a-f-]{36})$")).Success) { _plan = m.Groups[1].Value; return Ok(); }
                if (args == "/getactivescheme") return Ok("Power Scheme GUID: " + _plan);
                return Regex.IsMatch(args, @"^[/-](setactive|delete|list|duplicatescheme|changename|getactivescheme)\b") ? Ok() : new(1, "", "bad powercfg command: " + args);

            case "schtasks.exe":
                return Regex.IsMatch(args, @"^/Change /TN ""\\[^""]+"" /(DISABLE|ENABLE)$") ? Ok() : new(1, "", "bad schtasks command: " + args);

            case "powershell.exe":
                if (args.Contains("Remove-AppxPackage")) _apps.Clear();
                if (args.StartsWith("Get-AppxPackage -AllUsers | ForEach-Object")) return Ok("I|Some.Other.App|C:\\x\n" + string.Join("\n", _apps.Select(a => $"I|{a}|C:\\x")));
                if ((m = Regex.Match(args, @"Set-MpPreference -SubmitSamplesConsent (\d)")).Success) _samples = m.Groups[1].Value;
                else if (args.Contains("SubmitSamplesConsent")) return Ok(_samples);
                if (Regex.IsMatch(args, "(Enable|Disable)-ComputerRestore"))
                    Set(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval", args.Contains("Enable-") ? 1 : 0);
                return Ok();

            case "reg.exe":
                return Ok();   // folder views: there are none in the pretend registry

            case "netsh.exe" or "dism.exe" or "taskkill.exe" or "icacls.exe":
                return Ok();

            default:
                return new(2, "", "The dry run doesn't know " + file);
        }
    }

    static Shell.Result Configure(string service, string mode)
    {
        var path = Services + service;
        if (!RegUtil.KeyExists(RegistryHive.LocalMachine, path)) return new(1060, "", "The specified service does not exist.");
        var start = mode switch { "boot" => 0, "system" => 1, "auto" or "delayed-auto" => 2, "demand" => 3, "disabled" => 4, _ => -1 };
        if (start < 0) return new(87, "", "bad start type " + mode);
        Set(RegistryHive.LocalMachine, path, "Start", start);
        if (mode == "delayed-auto") Set(RegistryHive.LocalMachine, path, "DelayedAutostart", 1);
        else
        {
            using var b = RegUtil.Base(RegistryHive.LocalMachine);
            using var k = b.OpenSubKey(path, true);
            k?.DeleteValue("DelayedAutostart", false);
        }
        return Ok();
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern int RegLoadAppKeyW(string file, out IntPtr key, int access, int options, int reserved);
}
