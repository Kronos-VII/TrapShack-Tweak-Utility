namespace TrapShack.Core;

/// <summary>
/// How long ago something was. A PC whose clock was wrong for a while (an empty BIOS battery, a second Windows) has saved
/// moments that still lie ahead: those count as long ago, or nothing would be checked again until then.
/// </summary>
public static class Age
{
    public static bool Over(DateTime at, TimeSpan limit, DateTime? now = null)
    {
        var current = now ?? DateTime.Now;
        return at > current.AddMinutes(5) || current - at > limit;
    }

    /// <summary>The moment itself, or "never" when it lies ahead.</summary>
    public static DateTime Past(DateTime at, DateTime? now = null) => at > (now ?? DateTime.Now).AddMinutes(5) ? DateTime.MinValue : at;
}
