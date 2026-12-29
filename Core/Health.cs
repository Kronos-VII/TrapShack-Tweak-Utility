namespace TrapShack.Core;

/// <summary>Turns what the checks found into one score, and remembers what you marked as solved or don't want to see.</summary>
public static class Health
{
    /// <summary>
    /// What may be said once a tool ran well for something from Windows' log. A blue screen has more than one possible cause,
    /// so ruling one out never closes it; and a drive that was checked, or an update service that was reset, isn't a problem "repaired".
    /// </summary>
    public static (bool Closes, string Said) AfterTool(string key, string tool)
    {
        var did = tool switch { "chkdsk" => "The drive has no errors now", "wu-reset" => "Windows Update was reset, so try the update again", "repair-system" => "Windows' own files are fine now", _ => "Repaired" };
        return key.StartsWith("stop:") ? (false, did + ". The blue screen stays listed until you mark it as solved") : (true, did);
    }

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

    /// <summary>How many points each finding takes off, in the order given. Notes past the most they can take together cost nothing more.</summary>
    public static Dictionary<Found, int> Costs(IEnumerable<Found> found)
    {
        var costs = new Dictionary<Found, int>(ReferenceEqualityComparer.Instance);
        var notes = 0;
        foreach (var f in found)
        {
            var cost = f.Level == FoundLevel.Problem ? f.Serious ? SeriousCost : ProblemCost : f.Level == FoundLevel.Note ? Math.Min(NoteCost, MostForNotes - notes) : 0;
            if (f.Level == FoundLevel.Note) notes += cost;
            costs[f] = cost;
        }
        return costs;
    }

    public static string Word(IReadOnlyCollection<Found> found) =>
        found.Any(f => f.Level == FoundLevel.Problem && f.Serious) ? "Your files could be at risk"
        : found.Any(f => f.Level == FoundLevel.Problem) ? (found.Count(f => f.Level == FoundLevel.Problem) is var n && n == 1 ? "1 problem to fix" : $"{n} problems to fix")
        : found.Any(f => f.Level == FoundLevel.Note) ? "Healthy" : "Everything looks healthy";

    /// <summary>Most urgent first; within the same urgency in the order they were checked.</summary>
    public static List<Found> Sort(IEnumerable<Found> found) =>
        found.OrderBy(f => f.Level switch { FoundLevel.Problem => f.Serious ? 0 : 1, FoundLevel.Note => 2, FoundLevel.Unknown => 3, _ => 4 }).ToList();
}
