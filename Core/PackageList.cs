using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>Every app in Windows' package list, to search through. It only reads.</summary>
public static class PackageList
{
    public sealed record Package(string Name, string Id, string Version);

    /// <summary>All of them in one go, about two seconds. Null when the list couldn't be read.</summary>
    public static List<Package>? Read()
    {
        if (!WingetService.Available) return null;
        var r = Shell.Ask(WingetService.Exe!, "search --query \"\" --source winget --accept-source-agreements --disable-interactivity", 60_000);
        var all = r.ExitCode == 0 ? Parse(r.Output ?? "") : new();
        if (all.Count >= 1000) return all;   // less is an error, or half a list
        Log.Error($"The package list couldn't be read: 0x{r.ExitCode:X8}, {all.Count} apps");
        return null;
    }

    // what an id can look like. Anything else is left out: the id becomes part of a command
    static readonly Regex Safe = new(@"^[\p{L}\p{N}][\p{L}\p{N}._+\-]*$", RegexOptions.Compiled);

    /// <summary>Reads winget's table. Its headings are translated, so only their places count: name, id, version.</summary>
    public static List<Package> Parse(string output)
    {
        var list = new List<Package>();
        var lines = output.Replace("\r\n", "\n").Split('\n', '\r');
        var rule = Array.FindIndex(lines, l => l.Trim() is { Length: > 20 } t && t.All(c => c == '-'));
        if (rule < 1) return list;
        var starts = Regex.Matches(lines[rule - 1], @"\S+").Select(m => m.Index).ToArray();
        foreach (var line in lines.Skip(rule + 1))
        {
            string name, id, version;
            if (starts.Length == 3 && line.Length > starts[2] && line[starts[1] - 1] == ' ' && line[starts[2] - 1] == ' ' && line[starts[1]] != ' ' && !line[starts[1]..starts[2]].Trim().Contains(' '))
                (name, id, version) = (line[..starts[1]].Trim(), line[starts[1]..starts[2]].Trim(), line[starts[2]..].Trim());
            // wide letters (Chinese, Japanese…) move the columns: the last two never hold a space
            else if (Regex.Match(line, @"^(.+?)\s+(\S+\.\S+)\s+(\S+)\s*$", RegexOptions.RightToLeft) is { Success: true } m)
                (name, id, version) = (m.Groups[1].Value.Trim(), m.Groups[2].Value, m.Groups[3].Value);
            else continue;
            if (name.Length > 0 && Safe.IsMatch(id)) list.Add(new(name, id, version));
        }
        return list;
    }

    /// <summary>The apps with every word of the search in their name or package name, the closest first.</summary>
    public static List<Package> Find(IReadOnlyList<Package> all, string search)
    {
        var q = search.Trim();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (q.Length < 2 || words.Length == 0) return new();
        const StringComparison Any = StringComparison.OrdinalIgnoreCase;
        int Far(Package p) => p.Name.Equals(q, Any) ? 0 : p.Name.StartsWith(q + " ", Any) ? 1 : p.Name.StartsWith(q, Any) ? 2 : p.Name.Contains(" " + q, Any) ? 3 : p.Name.Contains(q, Any) ? 4 : p.Id.Contains("." + q, Any) ? 5 : 6;
        return all.Where(p => words.All(w => p.Name.Contains(w, Any) || p.Id.Contains(w, Any)))
                  .OrderBy(Far).ThenBy(p => p.Name.Length).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
