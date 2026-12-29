using System.Text.Json.Serialization;

namespace TrapShack.Core;

public enum HuntKind { Test, Found, NotHere, Unsure }

/// <summary>What comes next: which groups have to be off, and what for.</summary>
/// <param name="Off">Places in <see cref="CauseHunt.Groups"/> that are off; every other group is on.</param>
/// <param name="From">The groups that can still be behind it: from here…</param>
/// <param name="To">…up to, not including, here.</param>
public sealed record HuntStep(HuntKind Kind, List<int> Off, int From, int To, bool Confirms = false, int RoundsLeft = 0);

/// <summary>
/// Finds the settings that cause a problem. The first round switches all of them off: if the problem stays, it isn't one of
/// them, and nobody has to look any further. After that every answer halves what is left. A setting is only named once the
/// problem was gone with just that one off, so when it takes several to cause it, each of them is found.
/// Everything follows from the answers alone, so the search survives a restart and the last answer can be taken back.
/// </summary>
public sealed class CauseHunt
{
    /// <summary>More separate causes than this isn't believable: then the problem comes and goes by itself.</summary>
    public const int MostCauses = 4;

    /// <summary>The settings, by id. Those in one group share something in Windows and can only be switched together.</summary>
    public List<List<string>> Groups { get; set; } = new();
    /// <summary>One per round: true when the problem was gone.</summary>
    public List<bool> Answers { get; set; } = new();
    /// <summary>On, changed by TrapShack, but not something that can be switched off and on again.</summary>
    public List<string> Untested { get; set; } = new();
    /// <summary>When this round's settings were all in place. Null while that isn't so: the PC went off halfway, or one couldn't be switched.</summary>
    public DateTime? SetAt { get; set; }
    /// <summary>What was switched for this round only counts after a restart.</summary>
    public bool NeedsRestart { get; set; }
    /// <summary>One line about this round, when there is something to say.</summary>
    public string? Note { get; set; }

    public IEnumerable<string> All() => Groups.SelectMany(g => g);
    public HashSet<string> OffNow() => Next().Off.SelectMany(i => Groups[i]).ToHashSet();
    [JsonIgnore] public int Round => Answers.Count + 1;
    [JsonIgnore] public bool Over => Next().Kind != HuntKind.Test;
    public bool WaitsForRestart(DateTime? now = null, long? running = null) => NeedsRestart && SetAt is { } at && !Age.BeforeRestart(at, now, running);

    static int Halvings(int n) { var r = 0; while (n > 1) { n = (n + 1) / 2; r++; } return r; }

    /// <summary>How many rounds a search usually takes: all off, the halvings, and one with only the setting that was found off.</summary>
    public static int Rounds(int groups) => groups <= 1 ? groups : 2 + Halvings(groups);

    public HuntStep Next()
    {
        var n = Groups.Count;
        if (n == 0) return new(HuntKind.NotHere, new(), 0, 0);
        if (Answers.Count == 0) return new(HuntKind.Test, Enumerable.Range(0, n).ToList(), 0, n, false, Rounds(n));
        if (!Answers[0]) return new(HuntKind.NotHere, new(), 0, 0);

        // With the causes found so far and the first `gone` groups off the problem is gone; with only the first `there` of them it is still there.
        var found = new List<int>();
        int there = 0, gone = n, at = 1;
        while (true)
        {
            while (gone - there > 1)
            {
                var half = (there + gone) / 2;
                if (at == Answers.Count) return new(HuntKind.Test, Enumerable.Range(0, half).Concat(found).ToList(), there, gone, false, Halvings(gone - there) + 1);
                if (Answers[at++]) gone = half; else there = half;
            }
            found.Insert(0, gone - 1);
            if (gone == 1) return new(HuntKind.Found, found, 0, 0);        // the round before was exactly this
            if (at == Answers.Count) return new(HuntKind.Test, found, gone - 1, gone, true, 1);
            if (Answers[at++]) return new(HuntKind.Found, found, 0, 0);
            if (found.Count == MostCauses) return new(HuntKind.Unsure, new(), 0, 0);
            (there, gone) = (0, gone - 1);                                  // there is another one, before it in the list
        }
    }

    // ------------------------------------------------------------------ which settings can be tested

    /// <summary>Switching these off and on again takes very long, downloads something, or loses something.</summary>
    static readonly HashSet<string> NotBackAndForth = new(StringComparer.Ordinal)
    {
        "clean.bitlocker",                 // decrypts and encrypts the drive
        "debloat.onedrive", "browsers.edge-remove",   // uninstall and install again
        "ai.recall-feature", "clean.reserved-storage",   // Windows takes minutes and a restart for each
        "opt.keep-system-restore-on",      // switching it off deletes the restore points
    };

    public static bool CanTest(Tweak t) => !t.OneShot && !t.StoreRestore && !NotBackAndForth.Contains(t.Id) && !t.Actions.Any(a => a is AppxAction);

    public static bool AsksRestart(Tweak t) => t.RestartRequired || t.SignOutRequired || t.Actions.OfType<ServiceAction>().Any();

    /// <summary>What a part writes to, so settings that share it stay together. Null: only this setting does that.</summary>
    static string? Spot(TweakAction a) => a switch
    {
        RegistryAction r => r.ValueKey,
        RegistryDeleteAction d => d.ValueKey,
        RegistryKeyAction k => $"key {k.Hive}\\{k.Path}".ToLowerInvariant(),
        ServiceAction s => "service " + s.ServiceName.ToLowerInvariant(),
        PowerCfgAction p => $"power {p.Subgroup}/{p.Setting}".ToLowerInvariant(),
        CustomAction => null,
        _ => a.Describe(),
    };

    /// <summary>
    /// A new search. Settings that share a Windows value form one group. What counts straight away comes first, so once
    /// the search has narrowed down to those no more restarts are needed.
    /// </summary>
    public static CauseHunt Start(IEnumerable<Tweak> settings, IEnumerable<string> untested)
    {
        var groups = new List<List<Tweak>>();
        var where = new Dictionary<string, List<Tweak>>(StringComparer.Ordinal);
        foreach (var t in settings)
        {
            var spots = t.Actions.Select(Spot).OfType<string>().Distinct().ToList();
            var mine = new List<Tweak>();
            foreach (var other in spots.Select(s => where.GetValueOrDefault(s)).OfType<List<Tweak>>().Distinct().ToList())
            {
                mine.AddRange(other);
                groups.Remove(other);
                foreach (var s in where.Where(w => w.Value == other).Select(w => w.Key).ToList()) where[s] = mine;
            }
            mine.Add(t);
            groups.Add(mine);
            foreach (var s in spots) where[s] = mine;
        }
        return new()
        {
            Groups = groups.OrderBy(g => g.Any(AsksRestart)).Select(g => g.Select(t => t.Id).ToList()).ToList(),
            Untested = untested.ToList(),
        };
    }

    /// <summary>Only before the first answer: this one stayed on when it was switched off, so it can't be tested, or isn't TrapShack's doing.</summary>
    public void LeaveOut(string id)
    {
        if (Answers.Count > 0) throw new InvalidOperationException("The search has already started.");
        foreach (var g in Groups) g.Remove(id);
        Groups.RemoveAll(g => g.Count == 0);
        Untested.Add(id);
    }

    // ------------------------------------------------------------------ switching

    const string PowerPlan = "gaming.ultimate-power";

    /// <summary>
    /// What to switch to get from how it is to how this round needs it, in order. The power settings live inside the power
    /// plan: when that is switched they come off before it and go back on after it, or they would stay behind in the old plan.
    /// </summary>
    public static List<(Tweak Setting, bool On)> Steps(IReadOnlyList<Tweak> settings, IReadOnlySet<string> off, IReadOnlySet<string> onNow)
    {
        var down = settings.Where(t => onNow.Contains(t.Id) && off.Contains(t.Id)).ToList();
        var up = settings.Where(t => !onNow.Contains(t.Id) && !off.Contains(t.Id)).ToList();
        if (down.Concat(up).Any(t => t.Id == PowerPlan))
        {
            var stay = settings.Where(t => t.Id != PowerPlan && InPlan(t) && onNow.Contains(t.Id) && !off.Contains(t.Id)).ToList();
            down.AddRange(stay);
            up.AddRange(stay);
        }
        static bool InPlan(Tweak t) => t.Actions.Any(a => a is PowerCfgAction);
        // off: the power settings first and the plan after them; on: the other way round
        return down.OrderBy(t => t.Id == PowerPlan ? 1 : InPlan(t) ? 0 : 2).Select(t => (t, false))
            .Concat(up.OrderBy(t => t.Id == PowerPlan ? 0 : 1).Select(t => (t, true))).ToList();
    }
}
