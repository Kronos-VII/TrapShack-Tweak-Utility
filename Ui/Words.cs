namespace TrapShack.Ui;

/// <summary>Small wording helpers: "1 item" but "2 items", and "today, 3:02 PM".</summary>
public static class Words
{
    public static string Count(int n, string one, string? many = null) => $"{n:N0} {(n == 1 ? one : many ?? one + "s")}";

    public static string Day(DateTime at)
    {
        var days = (DateTime.Today - at.Date).Days;
        return (days == 0 ? "today" : days == 1 ? "yesterday" : at.ToString("d MMM")) + ", " + at.ToString("t");
    }
}
