using System.IO;
using TrapShack.Core;
using Microsoft.Win32;

namespace TrapShack.Tweaks;

/// <summary>Remaining clean-up and personalisation items.</summary>
public static partial class Catalog
{
    const string Deep = "Read each card first";

    static IEnumerable<Tweak> MoreCleanup()
    {
        yield return Once(Mk("clean.oosu", Category.Debloat, "Privacy tool",
            "O&O ShutUp10",
            "Downloads the free privacy tool from its publisher and opens it so you can review its settings.",
            Sometimes,
            L(new CustomAction(
                "Make a restore point and policy backup, download O&O ShutUp10++, check its signature and open it",
                isApplied: () => false,
                apply: () => PrivacyTool.Run())),
            detail: "Before opening it TrapShack makes a restore point and saves a copy of your policy registry keys under ProgramData\\TrapShack\\backups. " +
                    "The download comes from the publisher's own server and only runs if it carries a valid O&O Software signature. " +
                    "If the download is blocked, the last verified copy is used; if there is none, the official page opens instead. " +
                    "Inside the tool, its own Actions menu can undo its changes."));

        yield return Mk("clean.lockscreen", Category.Customize, Appearance,
            "Skip the lock screen",
            "The password or PIN box appears at once, with no picture to click away first.",
            Sometimes,
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Personalization", "NoLockScreen", 1, RegistryValueKind.DWord, null)),
            detail: "One key press or click less each time you sign in. The clock and notifications of the lock screen are gone too. Restore brings the lock screen back.");

        yield return Mk("clean.start-recommended", Category.Customize, Appearance,
            "Hide the Start menu recommendations",
            "Removes the Recommended section from Start (Windows 11).",
            s => W11(s, Verdict.Opt()),
            L(LM(@"SOFTWARE\Microsoft\PolicyManager\current\device\Start", "HideRecommendedSection", 1, null),
              LM(@"SOFTWARE\Microsoft\PolicyManager\current\device\Education", "IsEducationEnvironment", 1, null),
              LM(@"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1, null),
              CU(@"Software\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1, null)),
            detail: "Works fully on Pro, Enterprise and Education. On Home the setting may be ignored. " +
                    "Side effect: Windows treats the PC as an education device, which also turns off Windows Spotlight pictures on the lock screen.",
            signOut: true);

        yield return Mk("clean.new-outlook", Category.Customize, Appearance,
            "Stay on classic Outlook",
            "Hides the New Outlook switch and stops automatic migration to it.",
            Sometimes,
            L(CU(@"SOFTWARE\Microsoft\Office\16.0\Outlook\Preferences", "UseNewOutlook", 0, null),
              CU(@"Software\Microsoft\Office\16.0\Outlook\Options\General", "HideNewOutlookToggle", 1, null),
              CU(@"Software\Policies\Microsoft\Office\16.0\Outlook\Options\General", "DoNewOutlookAutoMigration", 0, null),
              CU(@"Software\Policies\Microsoft\Office\16.0\Outlook\Preferences", "NewOutlookMigrationUserSetting", 0, null)),
            detail: "Only matters if you use the desktop Outlook from Microsoft 365.");

        yield return Mk("clean.razer-block", Category.Debloat, Deep,
            "Block Razer software auto-install",
            "Stops Windows installing Razer Synapse when a Razer device is plugged in.",
            _ => Verdict.Warn("Also stops Windows downloading drivers automatically for any new device. Install drivers yourself while this is on."),
            L(LM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig", 0, 1),
              LM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer", "DisableCoInstallers", 1, 0),
              BlockFolder("Razer block", () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Installer", "Razer"))),
            detail: "Also pins Windows driver search off. Restore re-enables driver search and removes the write-deny rule from the Razer installer folder.",
            risk: Risk.Advanced);

        yield return Mk("clean.logi-block", Category.Debloat, Deep,
            "Block Logitech download assistant",
            "Stops the Logitech download assistant from installing and running at start-up.",
            Sometimes,
            L(BlockFolder("Logitech block", () => Path.Combine(
                Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "LogiDownloadAssistant"), "logi_download_assistant")),
            detail: "Logitech's pop-up offering to install its software no longer comes back. Its folder is locked, so the assistant can't be put there again. Restore removes the lock.",
            risk: Risk.Advanced);

        yield return Mk("clean.adobe-block", Category.Debloat, Deep,
            "Block Adobe background connections",
            "Adds the community Adobe block list to the hosts file to cut Adobe's background pop-ups and tracking.",
            Sometimes,
            L(AdobeHostsBlock()),
            detail: "Adobe apps may show sign-in or update problems: switch it off if they do. When you switch it on, TrapShack downloads the " +
                    "Ruddernation-Designs Adobe URL block list and adds it to the hosts file between its own markers. Only plain block lines are kept. " +
                    "Restore removes exactly that block.",
            risk: Risk.Advanced);

        yield return Mk("clean.reserved-storage", Category.Debloat, Deep,
            "Turn off reserved storage",
            "Gives back the few GB Windows holds back for updates.",
            Sometimes,
            L(new CustomAction(
                "Run DISM /Online /Set-ReservedStorageState /State:Disabled (restore sets it to Enabled)",
                // Windows' own answer (the same state DISM /Get-ReservedStorageState reports). ShippedWithReserves only
                // records how Windows was set up, and DISM doesn't change it, so it can't tell whether this is on.
                isApplied: ReservedStorageOff,
                apply: () => { SlowCheck.Forget("reserved-storage.off"); Dism("/Online /Set-ReservedStorageState /State:Disabled"); },
                revert: _ => { SlowCheck.Forget("reserved-storage.off"); Dism("/Online /Set-ReservedStorageState /State:Enabled"); })),
            detail: "Updates may fail if the disk is almost full afterwards. Keep some free space.",
            risk: Risk.Advanced, restart: true);

        yield return Mk("clean.widgets", Category.Debloat, Deep,
            "Remove Widgets",
            "Uninstalls the board with news, weather and other widgets.",
            s => W11(s, Verdict.Opt()),
            L(new AppxAction("Microsoft.WidgetsPlatformRuntime", "MicrosoftWindows.Client.WebExperience")),
            detail: "Reinstall from the Microsoft Store if you want them back.", store: true);

        yield return Mk("clean.store-search", Category.Debloat, Deep,
            "Stop Store results in Start search",
            "Searching in Start no longer suggests apps from the Microsoft Store.",
            Sometimes,
            L(new CustomAction(
                "Deny Everyone access to the Store search database (restore removes the rule)",
                isApplied: () => StoreDbPaths().Any() && StoreDbPaths().All(StoreDbBlocked),
                apply: () => StoreDb(true),
                revert: _ => StoreDb(false)),
              CU(@"Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsStoreSuggestionsEnabled", 0)),
            detail: "When you search in Start apps you would have to download first are no longer in the list. It turns the suggestions off and stops search reading the Store's own list. Restore puts both back.",
            risk: Risk.Advanced);

        yield return Mk("clean.bitlocker", Category.Debloat, Deep,
            "Turn off BitLocker on the system drive",
            "Decrypts the system drive in the background. Your files stay as they are.",
            s => s.IsVirtualMachine ? Verdict.Opt("A virtual machine's drive is protected by the host instead.")
               : s.IsLaptop ? Verdict.Warn("Decrypting removes disk encryption. A laptop's files are exposed if it's lost or stolen.")
               : Verdict.Rec("Software encryption costs SSD speed, and a desktop that stays at home gains little from it."),
            L(new CustomAction(
                "Decrypt the system drive with Windows' own BitLocker interface (restore runs Enable-BitLocker)",
                isApplied: BitLockerOff,
                apply: () =>
                {
                    SlowCheck.Forget("bitlocker.off");
                    var r = Shell.PowerShell(BitLockerVolume +
                        "if (-not $v) { 'none'; exit 0 }" +
                        "$r = Invoke-CimMethod -InputObject $v -MethodName Decrypt;" +
                        "if ($r.ReturnValue -ne 0) { throw ('Windows refused to decrypt (code ' + $r.ReturnValue + ')') }", 120_000);
                    if (!r.Ok) throw new InvalidOperationException((r.Output + r.Error).Trim());
                },
                revert: _ => { SlowCheck.Forget("bitlocker.off"); Ps("Enable-BitLocker -MountPoint $env:SystemDrive -EncryptionMethod XtsAes128 -RecoveryPasswordProtector"); })),
            detail: "Decryption runs in the background and the PC stays usable; it can take an hour or more on a big drive. " +
                    "A drive whose BitLocker is only paused is still encrypted, so it counts as on. " +
                    "Restore re-encrypts with a new recovery password you must save.",
            risk: Risk.Advanced,
            confirm: "This decrypts your system drive. Continue?");
    }

    static bool ReservedStorageOff() => SlowCheck.Get("reserved-storage.off", () =>
        (Shell.DryRunner == null ? WindowsAnswers.ReservedStorageOn() : null) is { } on ? !on : Shell.PowerShell("(Get-WindowsReservedStorageState).ReservedStorageState", 60_000).Output.Trim().Equals("Disabled", StringComparison.OrdinalIgnoreCase));

    static bool BitLockerOff() => SlowCheck.Get("bitlocker.off", () => BitLockerState() is "off" or "decrypting" or "none");

    /// <summary>
    /// Asks Windows the few questions that can take a while (seconds each when only PowerShell can answer) all at once, so the answers are ready
    /// by the time the app reads what is already applied. Only reads; the answers are the same ones the checks give.
    /// </summary>
    public static void WarmSlowChecks() =>
        Parallel.Invoke(
            () => StartClock.Time("reserved storage", () => ReservedStorageOff()),
            () => StartClock.Time("BitLocker", () => BitLockerOff()),
            () => StartClock.Time("Defender samples", () => DefenderSampleConsent()));

    /// <summary>The system drive's BitLocker volume, through the WMI class every Windows edition has (device encryption included).</summary>
    const string BitLockerVolume =
        "$v = Get-CimInstance -Namespace root/cimv2/Security/MicrosoftVolumeEncryption -ClassName Win32_EncryptableVolume " +
        "-Filter \"DriveLetter='$env:SystemDrive'\" -ErrorAction SilentlyContinue;";

    /// <summary>"none" (no BitLocker here), "off" (fully decrypted), "decrypting", or "on" (encrypted, encrypting or paused).</summary>
    static string BitLockerState()
    {
        if (Shell.DryRunner == null && WindowsAnswers.BitLocker() is { } direct) return direct;
        var r = Shell.PowerShell(BitLockerVolume +
            "if (-not $v) { 'none'; exit 0 }" +
            "$c = (Invoke-CimMethod -InputObject $v -MethodName GetConversionStatus).ConversionStatus;" +
            "switch ($c) { 0 { 'off' } 3 { 'decrypting' } default { 'on' } }", 60_000);
        var answer = r.Output.Trim().ToLowerInvariant();
        return answer is "none" or "off" or "decrypting" or "on" ? answer : "none";
    }

    static void Dism(string args)
    {
        var r = Shell.Run("dism.exe", args, 300_000);
        if (!r.Ok) throw new InvalidOperationException($"dism {args} failed: {(r.Output + r.Error).Trim()}");
    }

    static void Ps(string script)
    {
        var r = Shell.PowerShell(script);
        if (!r.Ok) throw new InvalidOperationException((r.Output + r.Error).Trim());
    }

    // ---------------------------------------------------------------------------------------------- hosts file block lists
    const string AdobeListUrl = "https://github.com/Ruddernation-Designs/Adobe-URL-Block-List/raw/refs/heads/master/hosts";
    const string AdobeStart = "# >>> TrapShack Adobe block list (switch off in TrapShack to remove)";
    const string AdobeEnd = "# <<< TrapShack Adobe block list";

    static string HostsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    static CustomAction AdobeHostsBlock() => new(
        "Add the Adobe block list to the hosts file between markers (restore removes the block)",
        isApplied: () => File.Exists(HostsPath) && ReadHosts(HostsPath).Text.Contains(AdobeStart),
        apply: () =>
        {
            string list;
            using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("TrapShack");
                list = http.GetStringAsync(AdobeListUrl).GetAwaiter().GetResult();
            }
            // keep only plain "0.0.0.0 host" / "127.0.0.1 host" lines, nothing else from the download
            var rx = new System.Text.RegularExpressions.Regex(@"^(0\.0\.0\.0|127\.0\.0\.1)\s+[A-Za-z0-9][A-Za-z0-9.\-]*$");
            var lines = list.Split('\n').Select(l => l.Trim()).Where(l => rx.IsMatch(l))
                            .Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"\s+", " ")).Distinct().ToList();
            if (lines.Count < 5) throw new InvalidOperationException("The Adobe block list couldn't be downloaded. Check the internet connection and try again.");
            var (old, letters) = File.Exists(HostsPath) ? ReadHosts(HostsPath) : ("", System.Text.Encoding.Latin1);
            var text = RemoveBlock(old, AdobeStart, AdobeEnd).TrimEnd(Blank);
            text += "\r\n\r\n" + AdobeStart + "\r\n" + string.Join("\r\n", lines) + "\r\n" + AdobeEnd + "\r\n";
            WriteHosts(text, letters);
            Log.Info($"Added {lines.Count} Adobe block entries to the hosts file.");
        },
        revert: _ =>
        {
            if (!File.Exists(HostsPath)) return;
            var (old, letters) = ReadHosts(HostsPath);
            var text = RemoveBlock(old, AdobeStart, AdobeEnd);
            if (text != old) WriteHosts(text.TrimEnd(Blank) + "\r\n", letters);
        });

    static string RemoveBlock(string text, string start, string end)
    {
        var i = text.IndexOf(start, StringComparison.Ordinal);
        if (i < 0) return text;
        var j = text.IndexOf(end, i, StringComparison.Ordinal);
        j = j < 0 ? text.Length : j + end.Length;
        return text.Remove(i, j - i);
    }

    static readonly char[] Blank = { ' ', '\t', '\r', '\n' };   // in Latin-1 the plain TrimEnd could take half of somebody's last letter

    /// <summary>
    /// The hosts file and how to write it back. Latin-1 gives every byte a letter of its own, so whatever encoding somebody's
    /// notes in it have, they are written back exactly as they were. (Windows itself can't use a UTF-16 one.)
    /// </summary>
    internal static (string Text, System.Text.Encoding Letters) ReadHosts(string path)
    {
        var raw = File.ReadAllBytes(path);
        return raw.Length > 1 && (raw[0], raw[1]) is (0xFF, 0xFE) or (0xFE, 0xFF) ? (File.ReadAllText(path), new System.Text.UTF8Encoding(false)) : (System.Text.Encoding.Latin1.GetString(raw), System.Text.Encoding.Latin1);
    }

    static void WriteHosts(string text, System.Text.Encoding letters)
    {
        // write next to it first, then swap in, so a failed write never leaves a half-written hosts file
        var tmp = HostsPath + ".trapshack.tmp";
        SafeFile.Write(tmp, text, letters);
        try
        {
            // one step, and the file keeps its own permissions
            if (File.Exists(HostsPath)) File.Replace(tmp, HostsPath, null, ignoreMetadataErrors: true);
            else File.Move(tmp, HostsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            File.Copy(tmp, HostsPath, true);   // another program is holding it open: write into it instead
            File.Delete(tmp);
        }
        Shell.Run("ipconfig.exe", "/flushdns", 15_000);
    }

    static void Icacls(string args)
    {
        var r = Shell.Run("icacls.exe", args, 60_000);
        Log.Info($"icacls {args} -> exit {r.ExitCode}: {(r.Output + r.Error).Trim()}");
        if (!r.Ok) throw new InvalidOperationException($"icacls failed: {(r.Output + r.Error).Trim()}");
    }

    static CustomAction BlockFolder(string name, Func<string> path, string? killProcess = null) => new(
        $"{name}: deny write access to the installer folder (restore removes the rule)",
        isApplied: () => IsDenied(path()),
        apply: () =>
        {
            if (killProcess != null) Shell.Run("taskkill.exe", $"/f /im {killProcess}.exe", 15_000);
            var p = path();
            if (Directory.Exists(p))
            {
                foreach (var f in Directory.GetFiles(p)) { try { File.Delete(f); } catch { } }
                foreach (var d in Directory.GetDirectories(p)) { try { Directory.Delete(d, true); } catch { } }
            }
            else Directory.CreateDirectory(p);
            Icacls($"\"{p}\" /deny \"*S-1-1-0:(W)\"");
        },
        revert: _ =>
        {
            var p = path();
            if (Directory.Exists(p)) Icacls($"\"{p}\" /remove:d \"*S-1-1-0\"");
        });

    static string EveryoneName()
    {
        try
        {
            var name = new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.WorldSid, null)
                .Translate(typeof(System.Security.Principal.NTAccount)).Value;
            return name.Contains('\\') ? name[(name.LastIndexOf('\\') + 1)..] : name;
        }
        catch { return "Everyone"; }
    }

    /// <summary>True when icacls' answer holds a rule that keeps this group out.</summary>
    internal static bool ShowsDeny(string output, string everyone) =>
        output.Split('\n').Any(l => l.Contains(everyone + ":", StringComparison.OrdinalIgnoreCase) && l.Contains("(DENY)"));

    static bool IsDenied(string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (!Directory.Exists(path) && !(parent != null && Directory.Exists(parent) && Directory.GetFileSystemEntries(parent, Path.GetFileName(path)).Length > 0)) return false;
        var r = Shell.Run("icacls.exe", $"\"{path}\"", 30_000);
        // "Everyone" has another name on non-English Windows ("Jeder", "Tout le monde"): ask Windows for it
        return r.Ok && ShowsDeny(r.Output, EveryoneName());
    }

    /// <summary>
    /// Every Store search database for this account. Found by listing the folder: once the block is in place, Windows
    /// refuses even "does this file exist?", so File.Exists would wrongly answer no.
    /// </summary>
    static IEnumerable<string> StoreDbPaths()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        if (!Directory.Exists(root)) yield break;
        foreach (var pkg in Directory.GetDirectories(root, "Microsoft.WindowsStore_*"))
        {
            var dir = Path.Combine(pkg, "LocalState");
            if (!Directory.Exists(dir)) continue;
            string[] hits;
            try { hits = Directory.GetFiles(dir, "store.db"); } catch { continue; }
            foreach (var db in hits) yield return db;
        }
    }

    /// <summary>
    /// The block works when Windows refuses to open the file, so that is the test: try to open it for reading.
    /// "Access denied" means it's blocked. (A file that another program has open is not blocked.)
    /// </summary>
    static bool StoreDbBlocked(string db)
    {
        try
        {
            using var f = new FileStream(db, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (UnauthorizedAccessException) { return true; }
        catch (Exception ex)
        {
            Log.Info($"Store search block check: {db}: {ex.GetType().Name}: {ex.Message}. Asking icacls instead.");
            return IsDenied(db);
        }
    }

    static void StoreDb(bool deny)
    {
        // Where the database doesn't exist yet (fresh accounts, EU PCs), create it empty first so
        // Windows can't create it later without the block.
        if (deny && !StoreDbPaths().Any())
        {
            var db = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Packages", "Microsoft.WindowsStore_8wekyb3d8bbwe", "LocalState", "store.db");
            Directory.CreateDirectory(Path.GetDirectoryName(db)!);
            if (!File.Exists(db)) File.Create(db).Dispose();
        }
        foreach (var db in StoreDbPaths())
        {
            Icacls(deny ? $"\"{db}\" /deny \"*S-1-1-0:F\"" : $"\"{db}\" /remove:d \"*S-1-1-0\"");
        }
    }
}
