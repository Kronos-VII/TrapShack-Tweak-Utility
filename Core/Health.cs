namespace TrapShack.Core;

/// <summary>Turns what the checks found into one score, and remembers what you marked as solved or don't want to see.</summary>
public static class Health
{
    public const int SeriousCost = 35, ProblemCost = 15, NoteCost = 3, MostForNotes = 9;

    /// <summary>
    /// 100 minus something for each finding: 35 when data could be lost, 15 for any other problem, 3 for a note (9 at most
    /// for all notes together, so notes alone never look like a problem). A check Windows didn't answer costs nothing.
    /// </summary>
    public static int Score(IEnumerable<Found> found)
    {
        int problems = 0, notes = 0;
        foreach (var f in found)
        {
            if (f.Level == FoundLevel.Problem) problems += f.Serious ? SeriousCost : ProblemCost;
            else if (f.Level == FoundLevel.Note) notes += NoteCost;
        }
        return Math.Max(5, 100 - problems - Math.Min(notes, MostForNotes));
    }

    public static string Word(IReadOnlyCollection<Found> found) =>
        found.Any(f => f.Level == FoundLevel.Problem && f.Serious) ? "Act soon"
        : found.Any(f => f.Level == FoundLevel.Problem) ? "Needs attention"
        : found.Any(f => f.Level == FoundLevel.Note) ? "Healthy" : "Everything looks healthy";

    /// <summary>Most urgent first; within the same urgency in the order they were checked.</summary>
    public static List<Found> Sort(IEnumerable<Found> found) =>
        found.OrderBy(f => f.Level switch { FoundLevel.Problem => f.Serious ? 0 : 1, FoundLevel.Note => 2, FoundLevel.Unknown => 3, _ => 4 }).ToList();
}
