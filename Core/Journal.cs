using System.IO;
using System.Text.Json;

namespace TrapShack.Core;

/// <summary>What TrapShack itself did on this PC, one line per action, for the health history. Kept for 60 days.</summary>
public static class Journal
{
    public const string Change = "change", Problem = "problem", Solved = "solved";

    /// <summary><paramref name="Kind"/>: a change, a problem PC Health found, or one that is gone again.</summary>
    /// <param name="Ids">The settings that were switched on, so they can be undone together. Null for anything else, and for lines from before this was kept.</param>
    public sealed record Entry(DateTime At, string Kind, string Title, string? Detail = null, string? Key = null, List<string>? Ids = null);

    const int Keep = 400;
    static readonly object Gate = new();
    static string File => Path.Combine(Log.Dir, "history.json");

    public static void Add(string kind, string title, string? detail = null, string? key = null, IEnumerable<string>? ids = null)
    {
        lock (Gate)
        {
            try
            {
                var all = Load();
                all.Add(new(DateTime.Now, kind, title, detail, key, ids?.ToList()));
                Directory.CreateDirectory(Log.Dir);
                SafeFile.Write(File, JsonSerializer.Serialize(all.Where(e => e.At > DateTime.Now.AddDays(-60)).TakeLast(Keep)));
            }
            catch (Exception ex) { Log.Error("Could not save the history: " + ex.Message); }   // never worth stopping anything for
        }
    }

    public static List<Entry> Read() { lock (Gate) return Load(); }

    static List<Entry> Load()
    {
        try { return System.IO.File.Exists(File) ? JsonSerializer.Deserialize<List<Entry>>(SafeFile.Read(File)) ?? new() : new(); }
        catch (Exception ex) { Log.Error("Could not read the history: " + ex.Message); return new(); }
    }
}
