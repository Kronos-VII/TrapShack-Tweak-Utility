namespace TrapShack.Ui;

/// <summary>Small wording helpers: "1 item" but "2 items", and "today, 3:02 PM".</summary>
public static class Words
{
    public static string Count(int n, string one, string? many = null) => $"{n:N0} {(n == 1 ? one : many ?? one + "s")}";

    /// <summary>A number at the start of a sentence: "Two" up to "Ten" in words, larger ones in figures.</summary>
    public static string Number(int n) => n is >= 1 and <= 10
        ? new[] { "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten" }[n - 1] : n.ToString("N0");

    /// <summary>"A", "A and B", "A, B and C" or "A, B, C and 4 more".</summary>
    public static string Names(IEnumerable<string> all, int most = 3)
    {
        var l = all.ToList();
        return l.Count > most ? string.Join(", ", l.Take(most)) + $" and {l.Count - most} more"
             : l.Count > 1 ? string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1] : l.FirstOrDefault() ?? "";
    }

    /// <summary>A line under a title always ends the way a sentence does.</summary>
    public static string Line(string s) => s.Length > 0 && (char.IsLetterOrDigit(s[^1]) || s[^1] is ')' or '"' or '%') ? s + "." : s;

    /// <summary>A date with its time, the same everywhere: "3 Jan 2026, 2:05 PM", or 14:05 where Windows is set to 24 hours.</summary>
    public static string Moment(DateTime at) => at.ToString("d MMM yyyy") + ", " + at.ToString("t");

    public static string Day(DateTime at)
    {
        var days = (DateTime.Today - at.Date).Days;
        return (days == 0 ? "today" : days == 1 ? "yesterday" : at.ToString("d MMM")) + ", " + at.ToString("t");
    }
}
