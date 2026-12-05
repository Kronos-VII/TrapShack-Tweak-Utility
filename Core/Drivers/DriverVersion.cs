using System.Text.RegularExpressions;

namespace TrapShack.Core.Drivers;

/// <summary>Decides whether a driver is really newer. Strict on purpose: when in doubt, it isn't offered.</summary>
public static class DriverVersion
{
    static readonly Regex VersionRx = new(@"(?<![\d.])\d+(?:\.\d+){1,3}(?![\d.])", RegexOptions.Compiled);

    /// <summary>"7.06.02.123" → 7.6.2.123. Null when there's no usable version.</summary>
    public static Version? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = VersionRx.Match(text);
        if (!m.Success) return null;
        var parts = m.Value.Split('.').Select(p => int.TryParse(p, out var n) ? n : -1).ToArray();
        if (parts.Any(p => p < 0)) return null;
        return parts.Length switch
        {
            2 => new Version(parts[0], parts[1]),
            3 => new Version(parts[0], parts[1], parts[2]),
            _ => new Version(parts[0], parts[1], parts[2], parts[3]),
        };
    }

    /// <summary>Windows Update titles end with the version: "Realtek Semiconductor Corp. - MEDIA - 6.0.9733.1".</summary>
    public static string FromTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        var all = VersionRx.Matches(title);
        return all.Count > 0 ? all[^1].Value : "";
    }

    /// <summary>
    /// True only when the new driver is genuinely newer than the installed one.
    /// <list type="bullet">
    /// <item>No driver installed yet: yes.</item>
    /// <item>Unknown new date: no (can't prove it's newer).</item>
    /// <item>Older date: no (Windows Update sometimes offers these).</item>
    /// <item>Same date: only with a higher version from the same provider.</item>
    /// <item>Newer date but lower version from the same provider: no (usually an older driver repackaged).</item>
    /// </list>
    /// Versions are only compared when both drivers come from the same provider, because Microsoft's own built-in
    /// drivers use Windows version numbers (10.0.26100...) that say nothing about the maker's driver.
    /// </summary>
    public static bool IsNewer(DateTime? newDate, string? newVersion, DateTime? currentDate, string? currentVersion, bool sameProvider)
    {
        var noDriver = currentDate == null && string.IsNullOrWhiteSpace(currentVersion);
        if (noDriver) return true;
        if (newDate == null) return false;

        var nv = Parse(newVersion);
        var cv = Parse(currentVersion);
        var versionsComparable = sameProvider && nv != null && cv != null;

        // the installed driver has a version but no date: only a clearly higher version from the same maker counts
        if (currentDate == null) return versionsComparable && nv! > cv!;
        if (newDate.Value.Date < currentDate.Value.Date) return false;
        if (newDate.Value.Date == currentDate.Value.Date) return versionsComparable && nv! > cv!;
        if (versionsComparable && nv! < cv!) return false;
        if (versionsComparable && nv! == cv!) return false;
        return true;
    }

    public static bool SameProvider(string a, string b)
    {
        static string Norm(string s)
        {
            s = s.ToLowerInvariant();
            foreach (var cut in new[] { " semiconductor", " corporation", " corp.", " corp", " inc.", " inc", " co.", ",", ".", " ltd" })
                s = s.Replace(cut, "");
            return s.Trim();
        }
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        var x = Norm(a); var y = Norm(b);
        return x == y || x.StartsWith(y + " ") || y.StartsWith(x + " ");
    }

    public static string Size(long bytes) =>
        bytes <= 0 ? "" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : bytes >= 1L << 20 ? $"{bytes / (double)(1L << 20):0} MB" : $"{Math.Max(1, bytes / 1024)} KB";
}
