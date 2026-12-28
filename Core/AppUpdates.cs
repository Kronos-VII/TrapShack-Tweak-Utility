using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>An installed app with a newer version ready. <paramref name="Source"/> is winget's name for where it comes from.</summary>
public sealed record AppUpdate(string Id, string Name, string Installed, string Available, string Source);

/// <summary>What else is known about a newer version: its maker's page on what changed, and how big the download is. Null and 0 when it isn't given.</summary>
public sealed record UpdateAbout(string? Notes, long Bytes);

/// <summary>Newer versions of the apps on this PC, found and installed through winget. Nothing here throws to the caller.</summary>
public static class AppUpdates
{
    /// <summary>
    /// Reads winget's table. Its headings are translated, so only their places count: name, id, installed, available, source.
    /// Only the first table is used: the second lists apps whose maker asks not to update them this way.
    /// </summary>
    public static List<AppUpdate> Parse(string output)
    {
        var list = new List<AppUpdate>();
        var lines = output.Replace("\r\n", "\n").Split('\n', '\r');
        var rule = Array.FindIndex(lines, l => l.Length > 20 && l.Trim().All(c => c == '-') && l.Trim().Length > 20);
        if (rule < 1) return list;
        // the heading can share its line with what is left of a progress display, so only the end of it is trusted
        var starts = Regex.Matches(lines[rule - 1], @"\S+").Select(m => m.Index).ToArray();
        foreach (var line in lines.Skip(rule + 1))
        {
            if (string.IsNullOrWhiteSpace(line)) break;
            string[]? cells = null;
            if (starts.Length == 5 && line.Length > starts[4] && starts.Skip(1).All(s => line[s - 1] == ' '))
                cells = starts.Select((s, i) => line[s..(i < 4 ? starts[i + 1] : line.Length)].Trim()).ToArray();
            // wide letters (Chinese, Japanese…) move the columns: the last four never hold a space, except "< 1.2"
            else if (Regex.Match(line, @"^(.+?)\s+(\S+\.\S+|[0-9A-Z]{12,14})\s+((?:[<>] )?\S+)\s+(\S+)\s+(winget|msstore)\s*$") is { Success: true } m)
                cells = Enumerable.Range(1, 5).Select(i => m.Groups[i].Value).ToArray();
            if (cells == null || cells.Any(c => c.Length == 0)) break;   // the table has ended
            // a shortened id ("Some.Very.Long…") can't be updated by name
            if (cells[1].Contains('…') || cells[1].Contains(' ')) continue;
            list.Add(new(cells[1], cells[0].TrimEnd('…'), cells[2], cells[3], cells[4]));
        }
        return list.Where(u => !Older(u)).GroupBy(u => u.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }

    /// <summary>
    /// Epic has a new launcher that counts from 0.1 again. winget can't tell it from the old one (1.3.210.0) and offers the
    /// old one as its "update", which would replace the new one.
    /// </summary>
    static bool Older(AppUpdate u) =>
        u.Id.Equals("EpicGames.EpicGamesLauncher", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(u.Installed, @"^1(\.\d+){3}$");

    /// <summary>Asks winget what has a newer version. Null when it couldn't say (no internet, no winget).</summary>
    public static async Task<List<AppUpdate>?> ListAsync(CancellationToken ct = default)
    {
        if (!WingetService.Available) return null;
        var (code, text, stopped) = await WingetService.RunAsync("upgrade --accept-source-agreements --disable-interactivity", new Progress<DlProgress>(), ct);
        if (stopped) return null;
        var list = Parse(text);
        // "nothing to update" ends with a code of its own on some versions, so an answer with a table or a known code counts
        if (list.Count > 0 || code == 0 || code == Nothing || code == None) return list;
        Log.Error($"winget upgrade ended with 0x{code:X8}");
        return null;
    }

    /// <summary>
    /// The two addresses in what "winget show" prints. Its headings are translated, so they are told by their place and by the
    /// address itself: the setup file is the last address, what changed is one of its maker's pages that says so.
    /// </summary>
    public static (string? Notes, string? Setup) ReadShow(string output)
    {
        string? notes = null, setup = null;
        foreach (var line in output.Replace("\r", "\n").Split('\n'))
        {
            if (Regex.Match(line, @"^(\s*)[^:\s][^:]*:\s+(https://\S+)\s*$") is not { Success: true } m || !Uri.TryCreate(m.Groups[2].Value, UriKind.Absolute, out var at)) continue;
            if (m.Groups[1].Length > 0) setup = at.AbsoluteUri;
            else if (Regex.IsMatch(at.PathAndQuery, @"releas|change-?log|changes|what.?s-?new|version-?history|(?:^|[/_-])(?:news|notes|history)", RegexOptions.IgnoreCase)) notes = at.AbsoluteUri;
        }
        return (notes, setup);
    }

    static readonly Lazy<System.Net.Http.HttpClient> Web = new(() =>
    {
        var h = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return h;
    });

    /// <summary>Asks winget for the maker's notes, and the maker's server how big the file is. Nothing is downloaded.</summary>
    public static async Task<UpdateAbout> AboutAsync(AppUpdate u, CancellationToken ct = default)
    {
        if (!WingetService.Available || u.Source != "winget") return new(null, 0);   // the Store tells neither
        var r = await Task.Run(() => Shell.Ask(WingetService.Exe!, $"show --id {u.Id} -e --source winget --accept-source-agreements --disable-interactivity", 30_000), ct);
        if (!r.Ok) return new(null, 0);
        var (notes, setup) = ReadShow(r.Output);
        if (setup == null) return new(notes, 0);
        try
        {
            using var ask = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Head, setup);
            using var said = await Web.Value.SendAsync(ask, ct);
            // a web page in place of the file says nothing about its size
            var real = said.IsSuccessStatusCode && said.Content.Headers.ContentType?.MediaType?.StartsWith("text/") != true;
            return new(notes, real ? said.Content.Headers.ContentLength ?? 0 : 0);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { return new(notes, 0); }
    }

    /// <summary>"96 MB", or "" when it isn't known.</summary>
    public static string SizeText(long bytes) => bytes < 1024 ? "" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1 << 20 ? $"{Math.Max(1, bytes / (double)(1 << 20)):0} MB" : $"{bytes / 1024} KB";

    const int Nothing = unchecked((int)0x8A15002B), None = unchecked((int)0x8A150014);
    const int RestartToFinish = unchecked((int)0x8A150109), Restarting = unchecked((int)0x8A15010B);

    /// <summary>True when the update is in but only counts after a restart.</summary>
    public static bool NeedsRestart(int code) => code is RestartToFinish or Restarting;

    /// <summary>Why an update didn't go through, and what to do. The codes are winget's own ("winget error 0x8A150101").</summary>
    public static string Why(int code) => unchecked((uint)code) switch
    {
        0x8A150101 or 0x8A150103 or 0x8A150111 => "It's open. Close it, then try again.",
        0x8A150102 => "Another installation is running. Try again when it's done.",
        0x8A150105 => "The drive is full. Free some space, then try again.",
        0x8A150107 => "No internet connection.",
        0x8A15010A => "Restart the PC, then try again.",
        0x8A15010C => "Its setup was cancelled.",
        0x8A15010F => "A policy on this PC doesn't allow it.",
        0x8A150056 => "Its setup refuses administrator rights. Update it from inside the app.",
        0x8A150011 => "The download didn't match what its maker published, so it wasn't installed. Try again in a day.",
        0x8A15002B or 0x8A15004F => "Its newer version doesn't fit this PC or how it was installed. Update it from inside the app, or skip it.",
        _ => $"Its setup reported a problem (0x{unchecked((uint)code):X8}). Update it from inside the app, or skip it.",
    };

    /// <summary>
    /// The apps whose setup said "done" while winget still finds the old version. An app that waits for a restart keeps its
    /// old version until then, so only that app is left out.
    /// </summary>
    public static List<AppUpdate> NotReplaced(IEnumerable<AppUpdate> done, List<AppUpdate> left, ISet<string> waiting) =>
        done.Where(u => !waiting.Contains(u.Id) && left.Any(l => l.Id.Equals(u.Id, StringComparison.OrdinalIgnoreCase) && l.Installed == u.Installed)).ToList();

    public sealed record Outcome(bool Ok, string Message, bool Restart = false, bool Stopped = false);

    public static async Task<Outcome> UpdateAsync(AppUpdate u, IProgress<DlProgress> progress, CancellationToken ct)
    {
        // the id comes from winget itself; anything that could be read as another option is refused
        if (!Regex.IsMatch(u.Id, @"^[\w.+\-]+$") || u.Id.StartsWith('-') || !Regex.IsMatch(u.Source, @"^[\w.\-]+$") || u.Source.StartsWith('-')) return new(false, "Its name can't be used. Update it from inside the app.");
        var (code, _, stopped) = await WingetService.RunAsync(
            $"upgrade --id {u.Id} -e --source {u.Source} --silent --accept-package-agreements --accept-source-agreements --disable-interactivity", progress, ct);
        if (stopped) return new(false, "Stopped", Stopped: true);
        if (code == 0) return new(true, "Updated");
        if (NeedsRestart(code)) return new(true, "Updated. Restart to finish.", Restart: true);
        Log.Error($"winget upgrade {u.Id} ended with 0x{code:X8}");
        return new(false, Why(code));
    }
}
