using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace TrapShack.Core;

/// <param name="Size">The program's size as GitHub lists it (0 when not given).</param>
/// <param name="Sha256">GitHub's SHA-256 fingerprint of the program, in hex, when GitHub gives one.</param>
public sealed record UpdateInfo(Version Latest, string Tag, string DownloadUrl, string Notes, long Size = 0, string? Sha256 = null);

/// <summary>Checks GitHub releases for a newer TrapShack Tweak Utility.exe and swaps it in with a small helper script.</summary>
public static class Updater
{
    static readonly HttpClient Http = Make();

    static HttpClient Make()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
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
        if (parts.Length < 2) throw new InvalidOperationException("Enter the repository as owner/name, for example Kronos-VII/TrapShack-PC-Panel.");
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

    /// <summary>Downloads the new exe next to the running one's temp folder and reports progress 0..1.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<(long Done, long Total)> progress)
    {
        var dir = Path.Combine(Path.GetTempPath(), "TrapShackUpdate");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "TrapShackTweakUtility.new.exe");
        using var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        await using (var src = await resp.Content.ReadAsStreamAsync())
        await using (var dst = File.Create(file))
        {
            var buf = new byte[81920]; long done = 0; int n;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                done += n;
                progress.Report((done, total));
            }
        }
        var length = new FileInfo(file).Length;
        if (length < 1_000_000 || (info.Size > 0 && length != info.Size))
        {
            try { File.Delete(file); } catch { }
            throw new InvalidOperationException("The download was incomplete. Nothing was changed; try again.");
        }
        if (info.Sha256 != null)
        {
            string actual;
            await using (var fs = File.OpenRead(file))
                actual = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(fs)).ToLowerInvariant();
            if (actual != info.Sha256)
            {
                try { File.Delete(file); } catch { }
                throw new InvalidOperationException("The download didn't match GitHub's fingerprint, so it wasn't installed. Nothing was changed; try again.");
            }
        }
        return file;
    }

    /// <summary>Where the updater notes which release it installed (written by the swap helper once the file is replaced).</summary>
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
        System.Text.RegularExpressions.Regex.Replace(notes ?? "", @"\s*Download \S+\.zip and unzip it.*$", "",
            System.Text.RegularExpressions.RegexOptions.Singleline).Trim();

    /// <summary>True when this copy can replace itself (not a development run from the bin folder).</summary>
    public static bool CanSelfUpdate => Environment.ProcessPath is { } p && !p.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Starts a hidden helper that waits for this app to close, replaces the exe, and starts it again. Caller then shuts the app down.</summary>
    public static void StartSwap(string newFile, string tag)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot find the running program.");
        if (exe.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Updating only works from the finished program in the dist folder, not from a development run.");
        var safeTag = System.Text.RegularExpressions.Regex.Replace(tag ?? "", @"[^A-Za-z0-9._\-]", "");
        var bat = Path.Combine(Path.GetTempPath(), "TrapShackUpdate", "swap.bat");
        File.WriteAllText(bat,
            "@echo off\r\n" +
            "set tries=0\r\n" +
            ":retry\r\n" +
            "ping -n 3 127.0.0.1 >nul\r\n" +
            $"move /y \"{newFile}\" \"{exe}\" >nul 2>&1\r\n" +
            "if errorlevel 1 (\r\n  set /a tries+=1\r\n  if %tries% lss 20 goto retry\r\n  exit /b 1\r\n)\r\n" +
            // the file is replaced: note which release this is, so it's never offered again
            $"if not exist \"{Log.Dir}\" mkdir \"{Log.Dir}\"\r\n" +
            (safeTag.Length > 0 ? $">\"{InstalledMarker}\" echo {safeTag}\r\n" : "") +
            $"start \"\" \"{exe}\"\r\n" +
            "(goto) 2>nul & del \"%~f0\"\r\n");
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{bat}\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
    }
}
