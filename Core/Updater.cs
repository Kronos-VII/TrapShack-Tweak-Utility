using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <param name="Size">The program's size as GitHub lists it (0 when not given).</param>
/// <param name="Sha256">GitHub's SHA-256 fingerprint of the program, in hex, when GitHub gives one.</param>
public sealed record UpdateInfo(Version Latest, string Tag, string DownloadUrl, string Notes, long Size = 0, string? Sha256 = null);

/// <summary>Checks GitHub releases for a newer TrapShack Tweak Utility.exe and puts it in place.</summary>
public static class Updater
{
    static readonly HttpClient Http = Make(followRedirects: true);

    /// <summary>For the download itself: every hop is checked before it is followed.</summary>
    static readonly HttpClient Download = Make(followRedirects: false);

    static HttpClient Make(bool followRedirects)
    {
        var c = new HttpClient(new HttpClientHandler { AllowAutoRedirect = followRedirects }) { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("TrapShack-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static Version Current =>
        Assembly.GetExecutingAssembly().GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);

    public static string CurrentText => Current.ToString(3);

    /// <summary>Returns null when already up to date. Throws with a readable message when the check cannot be done.</summary>
    public static async Task<UpdateInfo?> CheckAsync(string repo)
    {
        repo = (repo ?? "").Trim().Trim('/');
        if (repo.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) repo = repo[19..];
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) repo = repo[..^4];
        var parts = repo.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) throw new InvalidOperationException("Enter the repository as owner/name, for example Kronos-VII/TrapShack-Tweak-Utility.");
        repo = parts[0] + "/" + parts[1];

        using var resp = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest");
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("No release has been published on that repository yet.");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException("GitHub answered with " + (int)resp.StatusCode + ". Try again in a minute.");

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
            throw new InvalidOperationException("The latest release has a version name TrapShack cannot read (" + tag + ").");
        if (latest <= Current) return null;

        string? url = null, sha = null;
        long size = 0;
        if (root.TryGetProperty("assets", out var assets))
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                url = a.GetProperty("browser_download_url").GetString();
                if (a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var n)) size = n;
                // GitHub lists a fingerprint for each uploaded file ("sha256:...")
                if (a.TryGetProperty("digest", out var dg) && dg.ValueKind == JsonValueKind.String
                    && dg.GetString() is { } d && d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    sha = d[7..].Trim().ToLowerInvariant();
                break;
            }
        if (url == null) throw new InvalidOperationException("The newest release on GitHub has no program attached yet.");

        // Already running that release? Never offer it again, even if its version number was set wrong:
        //  1. this exact program file is the one on GitHub (same SHA-256 fingerprint), or
        //  2. the updater installed that release last time (it notes the release after swapping the file).
        if (string.Equals(InstalledRelease(), tag, StringComparison.OrdinalIgnoreCase))
        {
            Log.Info($"Update check: {tag} was already installed here (its version number inside is {CurrentText})");
            return null;
        }
        if (sha != null && await RunningSha256Async() is { } mine && mine == sha)
        {
            Log.Info($"Update check: this program is already {tag} (same file as on GitHub)");
            return null;
        }

        var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        return new UpdateInfo(latest, tag, url, notes, size, sha);
    }

    /// <summary>Downloads the new exe, checks it against GitHub's fingerprint and reports progress.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<(long Done, long Total)> progress)
    {
        // the new version runs with administrator rights, so without a fingerprint to check it against it isn't installed
        if (info.Sha256 is not { Length: 64 })
            throw new InvalidOperationException("GitHub didn't give a fingerprint for this release, so it can't be checked and wasn't installed. Try again later, or download it from the GitHub page.");
        var dir = UpdateDir;
        Privileges.SecureFolder(dir);
        var file = Path.Combine(dir, "TrapShackTweakUtility.new.exe");
        using var resp = await FromGitHubAsync(info.DownloadUrl);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        await using (var src = await resp.Content.ReadAsStreamAsync())
        await using (var dst = File.Create(file))
            await Downloads.CopyAsync(src, dst, done => progress.Report((done, total)));
        var length = new FileInfo(file).Length;
        if (length < 1_000_000 || (info.Size > 0 && length != info.Size))
        {
            try { File.Delete(file); } catch { }
            throw new InvalidOperationException("The download was incomplete. Nothing was changed; try again.");
        }
        if (await Task.Run(() => Fingerprint(file)) != info.Sha256)
        {
            try { File.Delete(file); } catch { }
            throw new InvalidOperationException("The download didn't match GitHub's fingerprint, so it wasn't installed. Nothing was changed; try again.");
        }
        return file;
    }

    /// <summary>GitHub itself, or the storage its release files are served from.</summary>
    internal static bool IsGitHub(Uri u) => u.IsAbsoluteUri && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort
        && (u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    static async Task<HttpResponseMessage> FromGitHubAsync(string url)
    {
        Uri.TryCreate(url, UriKind.Absolute, out var at);
        for (var hop = 0; hop < 6; hop++)
        {
            if (at == null || !IsGitHub(at)) throw new InvalidOperationException("The release points to a download outside GitHub, so it wasn't installed.");
            var resp = await Download.GetAsync(at, HttpCompletionOption.ResponseHeadersRead);
            if ((int)resp.StatusCode is not (301 or 302 or 303 or 307 or 308) || resp.Headers.Location is not { } next) return resp;
            resp.Dispose();
            at = new Uri(at, next);
        }
        throw new InvalidOperationException("GitHub kept sending the download somewhere else. Nothing was changed; try again later.");
    }

    static string Fingerprint(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)).ToLowerInvariant();
    }

    /// <summary>
    /// Where an update waits to be installed. Only administrators can write here: the new version starts with administrator
    /// rights, so a file in the ordinary temp folder could be swapped by another program between download and install.
    /// </summary>
    static string UpdateDir => Path.Combine(Log.Dir, "Update");

    /// <summary>Where the updater notes which release it installed.</summary>
    static string InstalledMarker => Path.Combine(Log.Dir, "installed-release.txt");

    static string? InstalledRelease()
    {
        try { return File.Exists(InstalledMarker) ? File.ReadAllText(InstalledMarker).Trim() : null; }
        catch { return null; }
    }

    static string? _runningSha;

    /// <summary>SHA-256 of the running program file, worked out once per run (in the background).</summary>
    static async Task<string?> RunningSha256Async()
    {
        if (_runningSha != null) return _runningSha;
        try
        {
            var exe = Environment.ProcessPath;
            if (exe == null || !File.Exists(exe)) return null;
            await using var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            _runningSha = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(fs)).ToLowerInvariant();
            return _runningSha;
        }
        catch { return null; }
    }

    /// <summary>The release notes for people to read: the line about downloading the zip by hand is left out.</summary>
    public static string ReadableNotes(string notes) =>
        Regex.Replace(notes ?? "", @"\s*Download \S+\.zip and unzip it.*$", "",
            RegexOptions.Singleline).Trim();

    /// <summary>True when this copy can replace itself (not a development run from the bin folder).</summary>
    public static bool CanSelfUpdate => Environment.ProcessPath is { } p && !p.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase);

    const string InstallArg = "--install-update";

    /// <summary>
    /// Starts the downloaded program, which puts itself in place once this one has closed (see <see cref="FinishInstall"/>).
    /// Throws, with nothing changed, when Windows or an antivirus won't start it. Caller then shuts the app down.
    /// </summary>
    public static void StartSwap(string newFile, string tag)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot find the running program.");
        if (!CanSelfUpdate)
            throw new InvalidOperationException("Updating only works from the finished program in the dist folder, not from a development run.");
        if (!File.Exists(newFile))
            throw new InvalidOperationException("Your antivirus removed the download before it could be installed.");
        var psi = new ProcessStartInfo(newFile) { UseShellExecute = false };
        foreach (var a in new[] { InstallArg, Environment.ProcessId.ToString(), exe, Regex.Replace(tag ?? "", @"[^A-Za-z0-9._\-]", "") })
            psi.ArgumentList.Add(a);
        Process? p;
        try { p = Process.Start(psi); }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException("Windows or your antivirus wouldn't start the new version (" + ex.Message.TrimEnd('.') + ").");
        }
        using (p)
            // it waits for this app to close, so ending this early means it was stopped
            if (p == null || p.WaitForExit(1500))
                throw new InvalidOperationException("The new version was stopped before it could be installed, most likely by your antivirus.");
    }

    /// <summary>True when this start is the second half of an update, which shows no window.</summary>
    public static bool IsInstallRun(string[] args) => args.Length >= 3 && args[0] == InstallArg;

    /// <summary>
    /// Runs in the new version, from the update folder: waits for the old one to close, puts a copy of itself in its
    /// place and starts that. The old program is kept until the new one is really there and running, and is put back if
    /// anything goes wrong, so an update can never leave someone without the app.
    /// </summary>
    public static void FinishInstall(string[] args)
    {
        var self = Environment.ProcessPath ?? "";
        var target = args[2];
        // only ever from the folder that ordinary programs can't write to, and only over a program
        if (!string.Equals(Path.GetDirectoryName(self), UpdateDir, StringComparison.OrdinalIgnoreCase)
            || !Path.IsPathFullyQualified(target) || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return;
        if (int.TryParse(args[1], out var pid))
            try { using var old = Process.GetProcessById(pid); if (!old.WaitForExit(120_000)) return; }
            catch (ArgumentException) { }   // already closed

        var started = InstallOver(self, target, 12, 5000, t => Process.Start(new ProcessStartInfo(t) { UseShellExecute = false }));
        if (!started) return;
        try { if (args.Length > 3 && args[3].Length > 0) File.WriteAllText(InstalledMarker, args[3]); } catch { }
    }

    /// <summary>Puts <paramref name="source"/> in place of <paramref name="target"/> and starts it, or puts the old one back and starts that.</summary>
    internal static bool InstallOver(string source, string target, int tries, int settleMs, Func<string, Process?> start)
    {
        string fresh = target + ".new", old = target + ".old";
        bool Good(string f) { try { return File.Exists(f) && new FileInfo(f).Length == new FileInfo(source).Length; } catch { return false; } }
        var wanted = Fingerprint(source);
        bool moved = false, placed = false, copied = false;
        for (var i = 0; i < tries; i++)
        {
            try
            {
                // always a copy of our own, compared byte for byte: a file left there by something else is never used
                if (!copied || !Good(fresh))
                {
                    File.Copy(source, fresh, true);
                    using (var f = new FileStream(fresh, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) f.Flush(flushToDisk: true);
                    if (Fingerprint(fresh) != wanted) throw new IOException("the copy doesn't match the download");
                    copied = true;
                }
                // the old program moves aside first, and is only deleted once the new one runs
                if (!moved && File.Exists(target)) File.Move(target, old, true);
                moved = true;
                File.Move(fresh, target, true);
                placed = true;
                break;
            }
            catch (Exception ex) { Log.Error($"Update, try {i + 1}: {ex.Message}"); Thread.Sleep(1500); }
        }

        Process? p = null;
        if (placed && Good(target))
        {
            try
            {
                p = start(target);
                // still there and still running a moment later: an antivirus that objects does so right away
                if (p != null && (!p.WaitForExit(settleMs) || p.ExitCode == 0) && Good(target))
                {
                    try { File.Delete(old); } catch { }
                    Log.Info("Update installed");
                    return true;
                }
            }
            catch (Exception ex) { Log.Error("The new version didn't start: " + ex.Message); }
            finally { p?.Dispose(); }
        }

        Log.Error("The update didn't work, so the version you had was put back.");
        try { File.Delete(fresh); } catch { }
        if (moved && File.Exists(old))
            try { File.Move(old, target, true); }
            catch (Exception ex) { Log.Error("Could not put the old version back (it's still at " + old + "): " + ex.Message); }
        try { start(target)?.Dispose(); } catch (Exception ex) { Log.Error("Could not start TrapShack again: " + ex.Message); }
        return false;
    }

    /// <summary>At a normal start: clears what updates leave behind.</summary>
    public static void CleanUp()
    {
        try
        {
            foreach (var f in new[] { "TrapShackTweakUtility.new.exe", "swap.bat" })
            {
                var path = Path.Combine(UpdateDir, f);
                if (File.Exists(path)) File.Delete(path);
            }
            if (Environment.ProcessPath is { } exe && CanSelfUpdate)
                foreach (var f in new[] { exe + ".new", exe + ".old" })
                    if (File.Exists(f)) File.Delete(f);
        }
        catch { /* still in use: cleared at the next start */ }
        try
        {
            using var me = System.Diagnostics.Process.GetCurrentProcess();
            var mine = me.Modules.Cast<System.Diagnostics.ProcessModule>().Select(m => m.FileName).FirstOrDefault(f => Path.GetFileName(f).Equals("wpfgfx_cor3.dll", StringComparison.OrdinalIgnoreCase));
            if (RemoveOldCopies(Path.GetDirectoryName(mine), DateTime.UtcNow.AddDays(-1)) is var n and > 0) Log.Quiet($"Removed what {n} earlier version(s) of TrapShack left in the Temp folder");
        }
        catch (Exception ex) { Log.Quiet("Earlier versions' files: " + ex.Message); }
    }

    /// <summary>
    /// Every version unpacks a few of its files into a folder of its own, Temp\.net\(its name)\(a code), and nothing ever
    /// removes the ones of earlier versions. Only folders beside the one in use are looked at. A copy that is running
    /// can't be renamed, so it stays whole.
    /// </summary>
    internal static int RemoveOldCopies(string? inUse, DateTime olderThan)
    {
        if (inUse == null || Directory.GetParent(inUse) is not { Exists: true, Parent.Name: ".net" } all) return 0;   // not the one-file app
        var gone = 0;
        foreach (var d in all.GetDirectories())
        {
            if (d.FullName.Equals(Path.GetFullPath(inUse), StringComparison.OrdinalIgnoreCase) || d.LastWriteTimeUtc > olderThan
                || (d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            try
            {
                var aside = d.Name.EndsWith(".old") ? d.FullName : d.FullName + ".old";
                if (aside != d.FullName) Directory.Move(d.FullName, aside);
                Directory.Delete(aside, true);
                gone++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // another copy is using it
        }
        return gone;
    }
}
