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

    /// <summary>
    /// True when Windows has started since then. A new BIOS setting, a part or a driver only counts after a restart, so what was
    /// read before it says nothing about now. (After a shutdown with Fast Startup Windows doesn't count itself as restarted.)
    /// </summary>
    public static bool BeforeRestart(DateTime at, DateTime? now = null, long? running = null) =>
        at < (now ?? DateTime.Now).AddMilliseconds(-(running ?? Environment.TickCount64));

    /// <summary>The moment itself, or "never" when it lies ahead.</summary>
    public static DateTime Past(DateTime at, DateTime? now = null) => at > (now ?? DateTime.Now).AddMinutes(5) ? DateTime.MinValue : at;
}
