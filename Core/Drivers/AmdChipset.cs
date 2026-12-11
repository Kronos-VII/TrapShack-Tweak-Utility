using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core.Drivers;

/// <summary>
/// AMD Chipset Software for desktop Ryzen boards, straight from AMD's driver server (the same place AMD's own
/// installer gets it). Laptops are left to the laptop maker's tool, because their chipset packages are customised.
/// </summary>
public static class AmdChipset
{
    const string Server = "https://drivers.amd.com/drivers/installer/chipset/";
    const string VersionFile = Server + "chipset.txt";
    const string DefaultExe = Server + "AMD_Chipset_Software.exe";
    public const string Signer = "Advanced Micro Devices, Inc.";

    static readonly HttpClient Http = MakeClient();

    static HttpClient MakeClient()
    {
        var h = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true }) { Timeout = TimeSpan.FromMinutes(20) };
        // AMD's server only serves files to requests that come from amd.com, like a browser download
        h.DefaultRequestHeaders.Referrer = new Uri("https://www.amd.com/");
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        return h;
    }

    public sealed record Latest(string Version, string Url);

    /// <summary>The installed AMD Chipset Software version, or "" when it isn't installed.</summary>
    public static string InstalledVersion()
    {
        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(root);
                if (k == null) continue;
                foreach (var name in k.GetSubKeyNames())
                {
                    using var s = k.OpenSubKey(name);
                    var display = s?.GetValue("DisplayName") as string ?? "";
                    if (!display.StartsWith("AMD Chipset Software", StringComparison.OrdinalIgnoreCase)) continue;
                    var ver = s?.GetValue("DisplayVersion") as string ?? "";
                    if (ver.Length > 0) return ver.Trim();
                }
            }
            catch { }
        }
        return "";
    }

    /// <summary>Why the last version check didn't give an answer (shown in the scan report).</summary>
    public static string LastError { get; private set; } = "";
    /// <summary>Where the newest version was read from (shown in the scan report).</summary>
    public static string LastSource { get; private set; } = "";

    /// <summary>
    /// The newest AMD Chipset Software version. Asks AMD's installer server first, then AMD's official chipset page for this
    /// board. Null if neither gives a clear answer (then only the page button is shown, nothing is offered).
    /// </summary>
    public static async Task<Latest?> LatestAsync(PcProfile pc, CancellationToken ct)
    {
        LastError = ""; LastSource = "";
        var errors = new List<string>();

        // 1. the small version file AMD's own installer reads
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(20));
            using var resp = await Http.GetAsync(VersionFile, cts.Token);
            var text = await resp.Content.ReadAsStringAsync(cts.Token);
            if (!resp.IsSuccessStatusCode) errors.Add($"version file: HTTP {(int)resp.StatusCode}");
            else if (text.Length > 20_000 || text.Contains("<html", StringComparison.OrdinalIgnoreCase)) errors.Add("version file: AMD sent a web page instead");
            else
            {
                var ver = Regex.Match(text, @"(?<![\d.])\d{1,2}\.\d{1,2}\.\d{1,2}\.\d{1,5}(?![\d.])");
                if (!ver.Success) errors.Add("version file: no version in it (\"" + Short(text) + "\")");
                else
                {
                    var url = DefaultExe;
                    var link = Regex.Match(text, @"https://drivers\.amd\.com/[^\s""'<>]+\.exe", RegexOptions.IgnoreCase);
                    if (link.Success) url = link.Value;
                    LastSource = "AMD installer server";
                    Log.Info($"[Drivers] AMD chipset latest {ver.Value} (version file)");
                    return new Latest(ver.Value, url);
                }
            }
        }
        catch (Exception ex) { errors.Add("version file: " + ex.Message); }

        // 2. AMD's official chipset download page for this board
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(25));
            var page = SupportPage(pc);
            using var resp = await Http.GetAsync(page, cts.Token);
            var html = await resp.Content.ReadAsStringAsync(cts.Token);
            if (!resp.IsSuccessStatusCode) errors.Add($"chipset page: HTTP {(int)resp.StatusCode}");
            else
            {
                // the page lists "AMD Chipset Drivers ... Revision Number 8.09.28.1124"; the first one is the newest
                var text = Regex.Replace(html, "<[^>]+>", " ");
                text = Regex.Replace(text, @"\s+", " ");
                var m = Regex.Match(text, @"AMD Chipset Drivers.{0,200}?Revision Number\s*(\d{1,2}\.\d{1,2}\.\d{1,2}\.\d{1,5})", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    var ver = m.Groups[1].Value;
                    // the page's own download link for exactly this version, from AMD's driver server
                    var url = DefaultExe;
                    foreach (Match l in Regex.Matches(html, @"https://drivers\.amd\.com/drivers/[^""'\s<>]+\.exe", RegexOptions.IgnoreCase))
                        if (l.Value.Contains("chipset", StringComparison.OrdinalIgnoreCase) && l.Value.Contains(ver)) { url = l.Value; break; }
                    LastSource = "AMD chipset page" + (url == DefaultExe ? "" : " (direct download)");
                    Log.Info($"[Drivers] AMD chipset latest {ver} (chipset page), download {url}");
                    return new Latest(ver, url);
                }
                errors.Add("chipset page: no version found on it");
            }
        }
        catch (Exception ex) { errors.Add("chipset page: " + ex.Message); }

        LastError = string.Join("; ", errors);
        Log.Error("[Drivers] AMD version check failed: " + LastError);
        return null;
    }

    static string Short(string s) { s = s.Trim().Replace("\r", " ").Replace("\n", " "); return s.Length > 120 ? s[..120] + "…" : s; }

    /// <summary>AMD's official chipset page for this board's chipset (e.g. .../chipsets/am5/x870e.html).</summary>
    public static string SupportPage(PcProfile pc)
    {
        var text = (pc.BoardModel + " " + pc.BoardName).ToUpperInvariant();
        string[] am5 = { "X870E", "X870", "B850", "B840", "X670E", "X670", "B650E", "B650", "A620" };
        string[] am4 = { "X570", "B550", "A520", "X470", "B450", "X370", "B350", "A320" };
        foreach (var c in am5) if (Regex.IsMatch(text, $@"\b{c}")) return $"https://www.amd.com/en/support/downloads/drivers.html/chipsets/am5/{c.ToLowerInvariant()}.html";
        foreach (var c in am4) if (Regex.IsMatch(text, $@"\b{c}")) return $"https://www.amd.com/en/support/downloads/drivers.html/chipsets/am4/{c.ToLowerInvariant()}.html";
        return "https://www.amd.com/en/support/download/drivers.html";
    }

    /// <summary>
    /// Downloads, checks and silently installs. Refused unless the file is signed by AMD and isn't older than what's installed.
    /// </summary>
    public static async Task<(bool Ok, bool Reboot, string Message)> InstallAsync(Latest latest, Action<string, double> stage, CancellationToken ct)
    {
        var dir = Path.Combine(Log.Dir, "Drivers", "Downloads");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "AMD_Chipset_Software.exe");
        try { if (File.Exists(file)) File.Delete(file); } catch { }
        var startedInstaller = false;   // true while the installer may still be using the file

        try
        {
            stage("Downloading from AMD", 0);
            using (var resp = await Http.GetAsync(latest.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                if (!resp.IsSuccessStatusCode) return (false, false, $"AMD's server refused the download ({(int)resp.StatusCode}).");
                var total = resp.Content.Headers.ContentLength ?? 0;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(file);
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var buf = new byte[1 << 16];
                long got = 0; int n;
                // no data for a minute means the connection died: give up instead of waiting for ever
                while (true)
                {
                    stall.CancelAfter(TimeSpan.FromMinutes(1));
                    if ((n = await src.ReadAsync(buf, stall.Token)) == 0) break;
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    got += n;
                    if (total > 0) stage("Downloading from AMD", (double)got / total);
                }
                if (total > 0 && got != total) return (false, false, "The download from AMD was incomplete. Nothing was installed.");
            }
            if (new FileInfo(file).Length < 5_000_000) { TryDelete(file); return (false, false, "The download from AMD was incomplete. Nothing was installed."); }

            stage("Checking AMD's signature", 1);
            var sig = Signature.Verify(file, Signer);
            if (!sig.Ok) { TryDelete(file); return (false, false, sig.Message); }

            // the file's own version must not be older than what's installed
            var fileVer = DriverVersion.Parse(FileVersionInfo.GetVersionInfo(file).ProductVersion)
                          ?? DriverVersion.Parse(FileVersionInfo.GetVersionInfo(file).FileVersion);
            var installed = DriverVersion.Parse(InstalledVersion());
            var expected = DriverVersion.Parse(latest.Version);
            Log.Info($"[Drivers] AMD chipset file version {fileVer}, expected {expected}, installed {installed}");
            if (fileVer != null && expected != null && fileVer.Major == expected.Major && fileVer < expected)
            { TryDelete(file); return (false, false, $"AMD's server sent an older version ({fileVer}) than it listed ({expected}). Nothing was installed."); }
            if (fileVer != null && installed != null && fileVer.Major == installed.Major && fileVer <= installed)
            { TryDelete(file); return (false, false, "The download isn't newer than what you have. Nothing was installed."); }

            startedInstaller = true;
            stage("Installing AMD chipset drivers (takes a few minutes)", 1);
            var p = Process.Start(new ProcessStartInfo(file, "/S") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir })
                    ?? throw new InvalidOperationException("The installer didn't start.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(25));
            try { await p.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { return (false, false, "The AMD installer is taking unusually long. Let it finish, then scan again."); }

            startedInstaller = false;
            var code = p.ExitCode;
            // the installer can hand work to a helper and return early: wait (up to 2 minutes) for Windows to list the new version
            var now = DriverVersion.Parse(InstalledVersion());
            for (var i = 0; i < 24 && (now == null || (expected != null && now < expected)); i++)
            {
                await Task.Delay(5000, ct);
                now = DriverVersion.Parse(InstalledVersion());
            }
            Log.Info($"[Drivers] AMD chipset installer exit {code}, installed now {now}");
            var updated = now != null && (installed == null || now > installed);
            // AMD: 0 or 2 = installed; 3010 = installed, restart needed
            if (updated) return (true, true, $"Installed {now}. Restart to finish.");
            return code is 0 or 2 or 3010
                ? (false, false, $"AMD's installer finished but Windows still lists {installed}. Restart, then scan again.")
                : (false, false, $"AMD's installer stopped with code {code}. Your current chipset drivers are still in place.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return (false, false, "The download from AMD stopped responding. Nothing was installed."); }
        catch (OperationCanceledException) { return (false, false, "Stopped."); }
        catch (Exception ex)
        {
            Log.Error("[Drivers] AMD chipset install failed: " + ex);
            return (false, false, ex.Message);
        }
        finally { if (!startedInstaller) TryDelete(file); }   // over 70 MB, and no use once it's done
    }

    static void TryDelete(string f) { try { File.Delete(f); } catch { } }
}
