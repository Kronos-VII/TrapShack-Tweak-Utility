using System.IO;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>How a bigger change turns out on this PC.</summary>
public enum Suits { Fine, NoUse, Costs, NotYet }

/// <summary>What was found on this PC about one setting, in one line. <paramref name="Go"/>: the page that helps when it is <see cref="Suits.NotYet"/>.</summary>
public sealed record Suited(Suits How, string Says, string Go = "")
{
    /// <summary>It can't be turned on before something else is done.</summary>
    public bool Blocks => How == Suits.NotYet;
}

/// <summary>
/// What is really on this PC, so that a setting with a downside can say what it means here instead of warning everyone about
/// everything. Only reads, stays on this PC, and is never written down. What couldn't be read is null, and then nothing is claimed.
/// </summary>
public sealed record PcFacts
{
    public List<string>? Browsers { get; init; }
    /// <summary>Folders such as Documents that are inside OneDrive.</summary>
    public List<string>? InOneDrive { get; init; }
    public bool? OneDriveSignedIn { get; init; }
    /// <summary>Anti-cheats that can ask for VBS or Memory Integrity.</summary>
    public List<string>? AntiCheats { get; init; }
    public int? Printers { get; init; }
    public int? XboxGames { get; init; }
    public List<string>? Vpns { get; init; }
    public bool? RemoteDesktopOn { get; init; }
    public bool? SignInReader { get; init; }
    public bool? LightSensor { get; init; }
    public bool? Adobe { get; init; }
    public bool? Linux { get; init; }
    public bool? PhoneLink { get; init; }
    public List<string>? Microphone { get; init; }
    public List<string>? Camera { get; init; }
    /// <summary>The internet only comes in over IPv6.</summary>
    public bool? OnlyIpv6 { get; init; }

    /// <summary>The last reading. Empty until something asked for it.</summary>
    public static PcFacts Now { get; internal set; } = new();

    static DateTime _at;
    static Task<PcFacts>? _running;
    /// <summary>For the pictures and tests: a made-up PC, and then nothing is read.</summary>
    public static bool Pretend { get; set; }

    /// <summary>Looks at this PC, unless that was done a moment ago. Two that ask at once get the same answer.</summary>
    public static Task<PcFacts> ReadAsync(bool again = false)
    {
        if (Pretend || _running is { IsCompleted: false }) return _running is { IsCompleted: false } r ? r : Task.FromResult(Now);
        if (!again && DateTime.Now - _at < TimeSpan.FromMinutes(2)) return Task.FromResult(Now);
        return _running = Task.Run(() => { var f = Read(); _at = DateTime.Now; return Now = f; });
    }

    public static readonly PcFacts Example = new()
    {
        Browsers = new() { "Firefox" }, InOneDrive = new() { "Desktop", "Documents" }, OneDriveSignedIn = true, AntiCheats = new() { "Riot Vanguard" }, Printers = 0, XboxGames = 3, Vpns = new(), RemoteDesktopOn = false,
        SignInReader = false, LightSensor = false, Adobe = false, Linux = false, PhoneLink = true, Microphone = new() { "Discord" }, Camera = new(), OnlyIpv6 = false,
    };

    // ------------------------------------------------------------------ what it means

    static readonly HashSet<string> Xbox = new() { "opt.no-xbox-live-auth-manager", "opt.no-xbox-live-game-save", "opt.no-xbox-live-networking-service" };

    /// <summary>What these facts say about a setting; null when they say nothing about it.</summary>
    public Suited? About(string id) => id switch
    {
        "browsers.edge-remove" => Browsers switch
        {
            null => null,
            { Count: 0 } => new(Suits.NotYet, "Edge is the only browser here. Install another one first.", "apps"),
            _ => new(Suits.Fine, $"You have {Names(Browsers)}. WebView2 stays, so your apps keep working."),
        },
        "debloat.onedrive" => InOneDrive is { Count: > 0 } inside
            ? new(Suits.NotYet, $"Your {Names(inside)} {(inside.Count == 1 ? "folder is" : "folders are")} inside OneDrive. In OneDrive's settings, open Sync and backup, then Manage backup, and turn {(inside.Count == 1 ? "it" : "them")} off.", "again")
            : OneDriveSignedIn switch { false => new(Suits.Fine, "Nobody is signed in to OneDrive here."), true => new(Suits.Costs, "You are signed in to OneDrive. Files that are only online stay at onedrive.com."), _ => null },
        // these lower protection on every PC, so they are never called fine
        "opt.no-virtualization-based-security" or "opt.no-memory-integrity" => AntiCheats switch
        {
            null => null,
            { Count: > 0 } => new(Suits.Costs, $"You have {Names(AntiCheats)}, which can ask for this. Its games may not start without it."),
            _ => new(Suits.Costs, "Less protection from malware. No anti-cheat was found here that asks for it."),
        },
        "opt.printing-on-demand" => Printers switch { null => null, 0 => new(Suits.Fine, "No printer is set up here."), 1 => new(Suits.Costs, "A printer is set up here. Printing would stop."), var n => new(Suits.Costs, $"{n} printers are set up here. Printing would stop.") },
        "advanced.teredo" or _ when Xbox.Contains(id) || id == "advanced.teredo" => XboxGames switch { null => null, 0 => new(Suits.Fine, "No Game Pass or Xbox app games were found here."), 1 => new(Suits.Costs, "1 Xbox app game is installed here and may need this."), var n => new(Suits.Costs, $"{n} Xbox app games are installed here and may need this.") },
        "opt.no-remote-access-connection-manager" or "opt.no-remote-access-auto-connection-manager" => Vpns switch { null => null, { Count: 0 } => new(Suits.Fine, "No VPN was found here."), _ => new(Suits.Costs, $"You have {Names(Vpns)}, which may stop connecting.") },
        "opt.no-remote-desktop-services" or "opt.no-remote-desktop-configuration" or "opt.no-remote-desktop-services-usermode-port" => RemoteDesktopOn switch { null => null, false => new(Suits.Fine, "Connecting to this PC with Remote Desktop is off already."), _ => new(Suits.Costs, "This PC accepts Remote Desktop. That would stop.") },
        "opt.no-windows-biometric-service" => SignInReader switch { null => null, false => new(Suits.Fine, "No fingerprint reader or face camera was found here."), _ => new(Suits.Costs, "This PC has a fingerprint reader or face camera. Signing in with it would stop.") },
        "opt.no-sensor-monitoring-service" or "opt.no-sensor-data-service" => LightSensor switch { null => null, false => new(Suits.Fine, "No sensors were found here."), _ => new(Suits.Costs, "This PC has sensors. Automatic brightness and turning the screen can stop.") },
        "clean.adobe-block" => Adobe switch { null => null, false => new(Suits.NoUse, "No Adobe program is installed here, so there is nothing to block."), _ => new(Suits.Costs, "You have Adobe programs. Signing in or syncing in them may stop.") },
        "advanced.utc-clock" => Linux switch { null => null, false => new(Suits.NoUse, "No Linux was found on this PC's drives, so this would only make the clock wrong."), _ => new(Suits.Fine, "A Linux drive was found, and this is what it is for.") },
        "opt.no-phone-service" or "opt.no-microsoft-windows-sms-router-service" or "opt.no-telephony-service" => PhoneLink switch { null => null, false => new(Suits.Fine, "Phone Link isn't installed here."), _ => new(Suits.Costs, "Phone Link is installed here. Its calls or messages would stop.") },
        "opt.block-all-apps-using-microphone" => Used(Microphone, "microphone"),
        "opt.block-all-apps-using-camera" => Used(Camera, "camera"),
        "advanced.disable-ipv6" => OnlyIpv6 == true ? new(Suits.NotYet, "Your internet comes in over IPv6 only. Without it you would be offline.", "again") : null,
        _ => null,
    };

    /// <summary>Is there anything to find out about this setting?</summary>
    public static bool Covers(string id) => id == "advanced.disable-ipv6" || Example.About(id) != null;

    static Suited? Used(List<string>? apps, string what) => apps switch
    {
        null => null,
        { Count: 0 } => new(Suits.Fine, $"No program used the {what} in the last 30 days."),
        _ => new(Suits.Costs, $"{Names(apps)} used the {what} in the last 30 days and couldn't any more."),
    };

    /// <summary>"Firefox", "Firefox and Chrome", "Firefox, Chrome and 2 more".</summary>
    internal static string Names(List<string> all) => all.Count <= 1 ? string.Concat(all) : all.Count <= 3 ? string.Join(", ", all.Take(all.Count - 1)) + " and " + all[^1] : $"{all[0]}, {all[1]} and {all.Count - 2} more";

    // ------------------------------------------------------------------ reading

    static T? Try<T>(string what, Func<T?> read)
    {
        try { return read(); }
        catch (Exception ex) { Log.Quiet($"PC facts, {what}: {ex.Message}"); return default; }
    }

    static PcFacts Read()
    {
        // another person's rights: what this account has says nothing about who sits here
        var mine = Privileges.OtherSignedInUser() == null;
        var programs = Try("programs", () => Programs.List().Select(p => p.Name).ToList());
        var parts = Task.Run(() => Try("parts", () => Wmi.Ask(Wmi.Main, "SELECT PNPClass, Present FROM Win32_PnPEntity WHERE PNPClass='Sensor' OR PNPClass='Biometric'", 8).Where(r => r.Yes("Present")).Select(r => r.Text("PNPClass")).ToList()));
        var linux = Task.Run(() => Try<bool?>("drives", () => Wmi.Ask(@"root\Microsoft\Windows\Storage", "SELECT GptType, MbrType FROM MSFT_Partition", 8)
            .Any(r => LinuxPart.IsMatch(r.Text("GptType")) || r.Number("MbrType") is 0x83 or 0x8E)));
        return new()
        {
            Browsers = Try("browsers", () => BrowsersHere(mine)),
            InOneDrive = mine ? Try("OneDrive", FoldersInOneDrive) : null,
            OneDriveSignedIn = mine ? Try<bool?>("OneDrive account", () => OneDriveRoots().Count > 0) : null,
            AntiCheats = Try("anti-cheat", AntiCheatsHere),
            Printers = Try<int?>("printers", () => PrintersHere(mine)),
            XboxGames = Try<int?>("Xbox games", () => XboxGamesHere()),
            Vpns = programs == null ? null : Try("VPNs", () => programs.Select(n => Vpn.Match(n)).Where(m => m.Success).Select(m => m.Value.Trim()).Concat(WindowsVpn() ? new[] { "a Windows VPN connection" } : Array.Empty<string>()).Distinct(StringComparer.OrdinalIgnoreCase).ToList()),
            RemoteDesktopOn = Try<bool?>("Remote Desktop", () => RegUtil.ReadInt(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") is { } deny ? deny == 0 : null),
            SignInReader = parts.Result?.Contains("Biometric", StringComparer.OrdinalIgnoreCase),
            LightSensor = parts.Result?.Contains("Sensor", StringComparer.OrdinalIgnoreCase),
            Adobe = programs?.Any(n => n.StartsWith("Adobe ", StringComparison.OrdinalIgnoreCase)),
            Linux = linux.Result,
            PhoneLink = Try<bool?>("Phone Link", () => AppxList.Read()?.Any(a => a.Name.StartsWith("Microsoft.YourPhone", StringComparison.OrdinalIgnoreCase))),
            Microphone = mine ? Try("microphone", () => UsedBy("microphone")) : null,
            Camera = mine ? Try("camera", () => UsedBy("webcam")) : null,
            OnlyIpv6 = Try("network", NoIpv4),
        };
    }

    public static List<string> AntiCheatsHere() => new[] { ("vgc", "Riot Vanguard"), ("FACEIT", "FACEIT Anti-Cheat"), ("FACEITService", "FACEIT Anti-Cheat") }
        .Where(s => RegUtil.KeyExists(RegistryHive.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + s.Item1)).Select(s => s.Item2).Distinct().ToList();

    static readonly Regex LinuxPart = new("0fc63daf-8483-4772-8e79-3d69d8477de4|4f68bce3-e8cd-4db1-96e7-fbcaf984b709|e6d6d379-f507-44c2-a23c-238f2a3df928|bc13c2ff-59e6-4262-a352-b275fd6f7172", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Vpn = new(@"\b(NordVPN|ExpressVPN|Surfshark|Proton ?VPN|Mullvad VPN|CyberGhost|Private Internet Access|Windscribe|TunnelBear|IPVanish|OpenVPN|WireGuard|Tailscale|Hamachi|Cisco (AnyConnect|Secure Client)|GlobalProtect|FortiClient)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static List<string> BrowsersHere(bool mine)
    {
        const string root = @"SOFTWARE\Clients\StartMenuInternet";
        var names = new List<string>();
        foreach (var hive in mine ? new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser } : new[] { RegistryHive.LocalMachine })
        {
            using var b = RegUtil.Base(hive);
            using var all = b.OpenSubKey(root);
            foreach (var key in all?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                if (key.Contains("Edge", StringComparison.OrdinalIgnoreCase) || key.Contains("IEXPLORE", StringComparison.OrdinalIgnoreCase)) continue;
                // one that was uninstalled can leave its name behind: its program has to be there
                if (RegUtil.ReadString(hive, $@"{root}\{key}\shell\open\command", "") is not { } command || !File.Exists(command.Trim().Trim('"'))) continue;
                names.Add(RegUtil.ReadString(hive, $@"{root}\{key}\Capabilities", "ApplicationName") is { Length: > 1 and < 40 } name && name[0] != '@' ? name : key.Split('-')[0].Split('.')[0]);
            }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static List<string> OneDriveRoots()
    {
        var roots = new List<string>();
        using var b = RegUtil.Base(RegistryHive.CurrentUser);
        using var accounts = b.OpenSubKey(@"SOFTWARE\Microsoft\OneDrive\Accounts");
        foreach (var name in accounts?.GetSubKeyNames() ?? Array.Empty<string>())
            if (RegUtil.ReadString(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\OneDrive\Accounts\" + name, "UserFolder") is { Length: > 3 } folder) roots.Add(folder);
        return roots;
    }

    /// <summary>The person's own folders that OneDrive has taken in. Files in there can be online only, and then they don't open without it.</summary>
    public static List<string> FoldersInOneDrive()
    {
        var roots = OneDriveRoots().Concat(new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }.Select(Environment.GetEnvironmentVariable).OfType<string>()).Where(r => r.Length > 3).ToList();
        return new[] { ("Desktop", Environment.SpecialFolder.DesktopDirectory), ("Documents", Environment.SpecialFolder.MyDocuments), ("Pictures", Environment.SpecialFolder.MyPictures), ("Music", Environment.SpecialFolder.MyMusic), ("Videos", Environment.SpecialFolder.MyVideos) }
            .Where(f => Environment.GetFolderPath(f.Item2) is { Length: > 3 } path && roots.Any(r => Within(path, r))).Select(f => f.Item1).ToList();
    }

    internal static bool Within(string path, string root) => (path.TrimEnd('\\') + "\\").StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    static int PrintersHere(bool mine)
    {
        using var b = RegUtil.Base(RegistryHive.LocalMachine);
        using var all = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Print\Printers");
        var real = (all?.GetSubKeyNames() ?? Array.Empty<string>()).Count(n => !Regex.IsMatch(n, "PDF|XPS|OneNote|Fax", RegexOptions.IgnoreCase));
        if (!mine) return real;
        using var u = RegUtil.Base(RegistryHive.CurrentUser);
        using var shared = u.OpenSubKey(@"Printers\Connections");
        return real + (shared?.SubKeyCount ?? 0);
    }

    /// <summary>The Xbox app keeps every game in a folder of its own, with this file in it.</summary>
    static int XboxGamesHere() => DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }).Select(d => Path.Combine(d.Name, "XboxGames")).Where(Directory.Exists)
        .SelectMany(Directory.GetDirectories).Count(g => File.Exists(Path.Combine(g, "Content", "MicrosoftGame.config")) || File.Exists(Path.Combine(g, "Content", "gamelaunchhelper.exe")));

    static bool WindowsVpn() => new[] { Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData }
        .Select(f => Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Network\Connections\Pbk\rasphone.pbk")).Any(f => File.Exists(f) && File.ReadLines(f).Any(l => l.StartsWith('[')));

    static List<string> UsedBy(string what)
    {
        var root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + what;
        var since = DateTime.UtcNow.AddDays(-30);
        var names = new List<string>();
        using var b = RegUtil.Base(RegistryHive.CurrentUser);
        void Look(string path, bool program)
        {
            using var all = b.OpenSubKey(path);
            foreach (var key in all?.GetSubKeyNames() ?? Array.Empty<string>())
            {
                if (key == "NonPackaged") { Look(path + @"\NonPackaged", true); continue; }
                using var k = all!.OpenSubKey(key);
                if (k?.GetValue("LastUsedTimeStart") is not long start || start <= 0 || DateTime.FromFileTimeUtc(start) < since) continue;
                names.Add(program ? NameOfProgram(key.Replace('#', '\\')) : key.Split('_')[0].Split('.')[^1]);
            }
        }
        Look(root, false);
        return names.Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static string NameOfProgram(string file)
    {
        try { if (File.Exists(file) && System.Diagnostics.FileVersionInfo.GetVersionInfo(file).ProductName is { Length: > 1 and < 40 } name) return ProfileFile.Clean(name, 40); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(file);
    }

    static bool? NoIpv4()
    {
        var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)).SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
            .Where(a => !a.Equals(System.Net.IPAddress.Any) && !a.Equals(System.Net.IPAddress.IPv6Any)).ToList();
        return up.Count == 0 ? null : up.All(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6);
    }
}
