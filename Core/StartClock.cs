using System.Collections.Concurrent;
using System.Diagnostics;

namespace TrapShack.Core;

/// <summary>Times the parts of startup, for the "Opened" line in the log, so a slow start can be traced to its cause.</summary>
public static class StartClock
{
    static readonly ConcurrentQueue<string> Parts = new();

    /// <summary>Notes how long after the program started this point was reached.</summary>
    public static void Reached(string what) => Parts.Enqueue($"{what} at {SinceStart()} ms");

    public static void Time(string what, Action work)
    {
        var took = Stopwatch.StartNew();
        try { work(); }
        finally { Parts.Enqueue($"{what} took {took.ElapsedMilliseconds} ms"); }
    }

    /// <summary>Milliseconds since the program was started.</summary>
    public static long SinceStart()
    {
        try { return (long)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds; }
        catch { return -1; }
    }

    public static string Report() => string.Join(", ", Parts);
}
