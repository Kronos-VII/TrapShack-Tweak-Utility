using System.IO;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>
/// The PC Cleaner's safety net. The cleaning rules come from a big community list, so they aren't trusted on their own:
/// <list type="bullet">
/// <item>a rule is used only where it clearly points at throw-away files (caches, logs, crash dumps, temporary files);</item>
/// <item>files that matter (sign-ins, saves, backups, licences, installers, Windows' own databases) are never deleted,
/// whatever a rule says;</item>
/// <item>in the registry only "recently used" history of the signed-in person is ever removed.</item>
/// </list>
/// When it isn't sure, it keeps the item.
/// </summary>
public static class CleanSafety
{
    const RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // ------------------------------------------------------------------------------------------ rules
    /// <summary>A folder that only holds throw-away files, judged by its name.</summary>
    static readonly Regex JunkFolder = new(
        @"^(%te?mp%|te?mp|te?mp[ _\-\d\*].*|.*[ _\-\.\*]te?mp|t\*mp|TempState|TEMPINETCACHE|SystemTemp|temporary.*|INetCache|.*cache.*|logs?|.*[ _\-\.\*]logs?|.*[a-z]Logs|log[ _\-]?files?" +
        @"|.*dumps?|crash(es|pad|db|rpt|[ _\-]?reports?|reporter|reportclient)?|LiveKernelReports|BrowserMetrics.*|.*BrowserMetrics|.*SetupMetrics|.*telemetry.*" +
        @"|saved-telemetry-pings|sessionstore-logs|datareporting|shaders|shaders generated|GrShaderCache|ReportArchive|ETLLogs|thumbnails?|\$Recycle\.Bin|JumpListIcons.*|Jump List Icons.*)$", Opt);

    /// <summary>A file that is throw-away wherever it is, judged by the rule's pattern.</summary>
    static readonly Regex JunkPattern = new(
        @"^(.*\.(log|logs|etl|tmp|temp|dmp|mdmp|hdmp|wer|tblog)[\d\*\?]*|.*\.log[\._].*|\*?dmp\*?|log|log\.old|.*[_\-\*]log[s\*_\-\d]*\.txt|log[s\*_\-\d]*\.txt|thumbs\.db|.*cache[^\\]*|favicons\*?)$", Opt);

    /// <summary>Whole rules checked by hand: what they remove rebuilds itself or is only history.</summary>
    static readonly Regex CheckedRule = new(@"(Web Browsing History|Bookmark Favicons|Shopping Insights|Autoplay Preferences|Privacy Sandbox|Browser Caches|^Windows Recycle Bin|^(Google Chrome|Microsoft Edge|Brave|Opera|Vivaldi|Mozilla Firefox) (Caches|Telemetry|Security & Threat Detection))$", Opt);

    /// <summary>Takes everything that isn't clearly throw-away out of the rules. A rule with nothing left disappears.</summary>
    public static List<CleanRule> Filter(List<CleanRule> rules)
    {
        foreach (var r in rules)
        {
            var known = CheckedRule.IsMatch(r.Name);
            var safe = new List<CleanTarget>();
            foreach (var k in r.Targets)
            {
                var folders = k.Folder.Split('\\', '/');
                if (known || folders.Any(f => JunkFolder.IsMatch(f))) { safe.Add(k); continue; }
                var patterns = k.Pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => JunkPattern.IsMatch(p)).ToList();
                if (patterns.Count > 0) safe.Add(k with { Pattern = string.Join(';', patterns) });
            }
            r.Targets.Clear();
            r.Targets.AddRange(safe);
            r.Registry.RemoveAll(k => !RegistryAllowed(k.KeyPath, k.ValueName));
        }
        return rules.Where(r => r.Targets.Count > 0 || r.Registry.Count > 0).ToList();
    }

    // ------------------------------------------------------------------------------------------ files
    /// <summary>Folders whose contents are kept: what's needed to repair, reinstall or undo, and what people made.</summary>
    static readonly Regex KeptFolder = new(
        @"\\(Package Cache|SetupCache|Installers?|Installer2|MSOCache|Config\.Msi|\$PatchCache\$|InstallShield Installation Information|Redist|Redistributables?|_?CommonRedist|Prerequisites|packages?" +
        @"|Downloads?|DriverStore|FileRepository|WinSxS|servicing|catroot2?|System Volume Information|Recovery|Windows\.old|\$WINDOWS\.~BT|\$WinREAgent|Panther\\Rollback" +
        @"|SoftwareDistribution\\DataStore|Microsoft\\Network\\Downloader|Microsoft\\Crypto|Microsoft\\Protect|Microsoft\\Vault|Microsoft\\Credentials|SystemCertificates|Windows Defender" +
        @"|(auto|reg|registry ?)?[ _]?back-?ups?|.* backups?|backups? .*|install_backup|autosaves?|savegames?|save games?|saves|savedata|save data|SavedSearches|replays?|demos|recordings?|screenshots?|bookmarks|licen[sc]es?|certificates|ClientCertificates|security_state|keys|credentials" +
        @"|Local Storage|IndexedDB|leveldb|Session Storage|Sessions|Sync Data|Extension State|Extension Rules|Extension Scripts|Extensions|Local Extension Settings|Sync Extension Settings|databases|file system)(?=\\)", Opt);

    /// <summary>A kept folder doesn't cover an obvious cache or log folder inside it, e.g. Saved Games\...\Shaders\Cache.</summary>
    static readonly Regex SurelyJunk = new(@"\\(te?mp|logs?|crashes|crashdumps|[^\\]*cache|[^\\]*cache_?data)\\", Opt);

    /// <summary>Files kept by name wherever they are (except in Temp and the Recycle Bin).</summary>
    static readonly Regex KeptFile = new(
        @"^(Login Data.*|Cookies.*|Safe Browsing Cookies.*|Web Data.*|Account Web Data.*|Local State|(Secure )?Preferences.*|Bookmarks.*|Extension Cookies.*|Trust Tokens.*|Network Persistent State.*|Device Bound Sessions.*" +
        @"|cert\d*\.db.*|key\d*\.db.*|logins.*\.json|cookies\.sqlite.*|places\.sqlite.*|permissions\.sqlite.*|content-prefs\.sqlite.*|prefs\.js|sessionstore.*|qmgr.*|Amcache.*" +
        // the live parts of a small database: deleting some of them breaks the rest
        @"|\d{6}\.(log|ldb|sst)|CURRENT|MANIFEST-\d+|.*\.(ldb|jfm|jrs|edb|evtx|regtrans-ms|blf|hve|dat)\.?(log\d*)?|NTUSER.*|UsrClass.*|SYSTEM|SOFTWARE|SECURITY|SAM|DEFAULT" +
        // uninstallers and install records
        @"|unins.*|uninst.*|INSTALL\.LOG|.*\.(isu|installstate|installlog|msi|msp|mst|msix|msixbundle|appx|appxbundle|cab|inf|cat|sys|reg|rcb)|vc.*redist.*|dxsetup.*" +
        // licences, keys, passwords, saves and recordings
        @"|.*\.(lic|license|key|pfx|p12|pem|kdbx|sav|save|savegame|replay|dem|ckn|civ5save|civ6save|pst|ost|docx?|xlsx?|pptx?|psd|blend|mp4|mkv|mov|wav|flac))$", Opt);

    /// <summary>Programs and their parts are only junk inside a Temp folder, a cache or the Recycle Bin.</summary>
    static readonly Regex Program = new(@"\.(exe|dll|com|bat|cmd|ps1|msc|cpl|ocx|drv|scr|jar|pak|asar|node)$", Opt);

    static readonly string RecycleBin = @"\$Recycle.Bin\";

    static readonly string[] TempRoots = new[]
    {
        Path.GetTempPath(),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SystemTemp"),
    }.Select(p => p.TrimEnd('\\') + "\\").ToArray();

    public static bool InTemp(string path) => TempRoots.Any(t => path.StartsWith(t, StringComparison.OrdinalIgnoreCase));

    static readonly string[] Personal = new[]
    {
        Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyPictures,
        Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
    }.Select(Environment.GetFolderPath)
     // the usual places too: the ones above can have been moved to OneDrive or another drive
     .Concat(new[] { "Downloads", "Saved Games", "Documents", "Desktop", "Pictures", "Music", "Videos" }.Select(n => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), n)))
     .Append(Environment.GetEnvironmentVariable("OneDrive") ?? "")
     .Where(p => p.Length > 3).Select(p => p.TrimEnd('\\') + "\\").ToArray();

    /// <summary>True for a folder with documents, pictures, saved games and the like, anything in it, and anything it is in.</summary>
    public static bool TouchesPersonal(string folder)
    {
        var f = folder.TrimEnd('\\') + "\\";
        return Personal.Any(p => f.StartsWith(p, StringComparison.OrdinalIgnoreCase) || p.StartsWith(f, StringComparison.OrdinalIgnoreCase));
    }

    static readonly Regex JunkFile = new(@"(\.(log|tmp|dmp|mdmp|etl)(\.\d+|\.old)?|^thumbs\.db)$", Opt);
    static readonly Regex JunkPath = new(@"\\(logs?|te?mp|crashes|crash ?dumps?|dumps|cache|[^\\]*cache)\\", Opt);

    /// <summary>Where programs and games are installed. A "cache" or "shaders" folder in there can be part of the program itself.</summary>
    static readonly Regex Installed = new(@"\\(Program Files( \(x86\))?|steamapps\\common|Epic Games|XboxGames|GOG Games|EA Games|Riot Games|WindowsApps)\\", Opt);
    static readonly Regex InstalledJunk = new(@"\\([^\\]*logs?|crash[^\\]*|dumps?|SetupMetrics|Steam\\appcache\\httpcache|Steam\\config\\htmlcache)\\", Opt);

    /// <summary>Steam's own data: signed-in accounts, game settings, and downloads that aren't finished yet.</summary>
    static readonly Regex SteamData = new(@"\\(Steam\\userdata|Steam\\depotcache|Steam\\package|steamapps\\(temp|downloading|workshop))\\", Opt);

    /// <summary>Windows' own registry files and driver lists.</summary>
    static readonly Regex WindowsData = new(@"\\Windows\\(System32|SysWOW64)\\(config\\(?!systemprofile\\)|drivers\\etc\\|catroot2?\\|DriverStore\\)|\\Windows\\Installer\\", Opt);

    /// <summary>True when a file must never be deleted, whatever a rule says.</summary>
    public static bool IsKept(string path)
    {
        // what's in the Recycle Bin was thrown away on purpose
        if (path.Contains(RecycleBin, StringComparison.OrdinalIgnoreCase)) return false;
        if (_pending.Contains(path)) return true;
        if (InTemp(path)) return false;
        if (WindowsData.IsMatch(path) || SteamData.IsMatch(path)) return true;
        if (Environment.ProcessPath is { } me && path.Equals(me, StringComparison.OrdinalIgnoreCase)) return true;
        var name = Path.GetFileName(path);
        if (KeptFile.IsMatch(name) && !(name.EndsWith(".dat", StringComparison.OrdinalIgnoreCase) && SurelyJunk.IsMatch(path) || name.Contains("FontCache", StringComparison.OrdinalIgnoreCase))) return true;
        var kept = KeptFolder.Match(path);
        if (kept.Success && !(SurelyJunk.IsMatch(path[(kept.Index + kept.Length)..]) && !IsHardKept(kept.Value))) return true;
        if (Installed.IsMatch(path) && !JunkFile.IsMatch(name) && !InstalledJunk.IsMatch(path)) return true;
        if (Program.IsMatch(name) && !SurelyJunk.IsMatch(path)) return true;
        // documents, pictures, saved games...: only obvious junk, and only from a folder that says so
        if (Personal.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)) && !(JunkFile.IsMatch(name) || JunkPath.IsMatch(path))) return true;
        return false;
    }

    /// <summary>Kept even when a folder inside is called "cache": needed to repair or undo.</summary>
    static bool IsHardKept(string folder) => Regex.IsMatch(folder, @"Package Cache|SetupCache|Installer|MSOCache|PatchCache|DriverStore|WinSxS|servicing|catroot|Recovery|Windows\.old|DataStore|Downloader|back-?up|Crypto|Protect|Vault|Credentials", Opt);

    /// <summary>Files Windows is going to replace at the next restart to finish an install: deleting them would break it.</summary>
    static volatile HashSet<string> _pending = Pending();

    /// <summary>Reads that list again. Called for every scan and right before deleting: something may have been installed since.</summary>
    public static void LookAgain() => _pending = Pending();

    /// <summary>The list as Windows keeps it. The dry-run tests put a pretend one here.</summary>
    internal static Func<string[]?>? PendingList;

    static HashSet<string> Pending()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            if ((PendingList != null ? PendingList() : k?.GetValue("PendingFileRenameOperations")) is string[] list)
                // pairs: the file, then where it goes ("" = it's only going to be deleted)
                for (var i = 0; i + 1 < list.Length; i += 2)
                    if (list[i + 1].Length > 0) set.Add(list[i].TrimStart('!').Replace(@"\??\", ""));
        }
        catch { }
        return set;
    }

    // ------------------------------------------------------------------------------------------ registry
    /// <summary>The name of a list of recently used things. Nothing else is removed from the registry.</summary>
    static readonly Regex History = new(
        @"^(.*recent.*(file|list|doc|project|folder|item|movie|search|picture|image|song|track|playlist|app|template|database|url|session|connection)?.*|.*MRU.*|.*history.*|mru\w*|last ?(open|opened|save|saved|used|export|import|browse|input|output|source)? ?_?(dir|directory|folder|path|file|filename|search|url|project|document)\w*|.*(typed|search)(urls?|paths?|history|terms?)|MostRecently.*|WordWheelQuery|StabilityMetrics|Find ?What\w*|Search ?(Strings?|Terms?|List))$", Opt);

    /// <summary>Anything to do with installing, licences, accounts, devices, security or how Windows and programs work.</summary>
    static readonly Regex KeptRegistry = new(
        @"licen[sc]e|serial|activat|registrat|uninstall|installe?[rd]?\b|setup|redist|\\Run(Once)?(\\|\||$)|\\(Policies|Services|Drivers?|Devices?|Credentials|Cryptography|SystemCertificates|AppCompatFlags|Image File Execution Options|Environment|Control Panel|Keyboard Layout|GraphicsDrivers|DirectX|Direct3D|GameBar|GameDVR|GameConfigStore|ContentDeliveryManager|PushNotifications|WIA|MIME)(\\|\||$)|account|log-?in|sign-?in|token|passw|credential|secret|\bkey$|proxy|serverlist|favou?rite|bookmark|profile|save ?game|progress|highscore|key ?bind|driver", Opt);

    public static bool RegistryAllowed(string keyPath, string? value)
    {
        var path = keyPath.Trim().TrimEnd('\\');
        // only this person's own settings: never the machine's, other accounts', or file types
        if (!Regex.IsMatch(path, @"^(HKCU|HKEY_CURRENT_USER)\\", Opt)) return false;
        var parts = path.Split('\\');
        if (parts.Length < 4) return false;   // HKCU\Software\Maker is too broad to ever remove anything from
        if (KeptRegistry.IsMatch(path + (value != null ? "|" + value : ""))) return false;
        return History.IsMatch(value ?? parts[^1]);
    }
}
