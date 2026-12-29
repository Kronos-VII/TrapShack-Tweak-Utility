using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>What loading a profile would do on this PC.</summary>
/// <param name="Ready">Off here, and ticked for you.</param>
/// <param name="ReadFirst">Off here too, but each asks something before its own switch turns it on, so you tick it yourself.</param>
public sealed record ProfilePlan(List<TweakVM> Ready, List<TweakVM> ReadFirst, List<TweakVM> On, List<TweakVM> NotHere, int Unknown)
{
    public static ProfilePlan For(ProfileFile p, IReadOnlyList<TweakVM> all)
    {
        var ids = p.On.ToHashSet();
        var known = all.Where(v => !v.T.OneShot && ids.Contains(v.T.Id)).ToList();   // a one-time job is never started by a file
        var off = known.Where(v => !v.IsOn).ToList();
        var here = off.Where(v => v.V.Fit != Fit.Unavailable).ToList();
        return new(here.Where(v => !Careful(v)).ToList(), here.Where(Careful).ToList(), known.Where(v => v.IsOn).ToList(), off.Except(here).ToList(), ids.Count - known.Count);
    }

    /// <summary>The same settings that ask before their own switch turns them on.</summary>
    public static bool Careful(TweakVM vm) => vm.LabelKind == "warn" || vm.T.Risk == Risk.Advanced || vm.V.Fit != Fit.Recommended && vm.T.Confirm != null;

    /// <summary>"12 already on, 3 not for this PC, 1 this version doesn't know", or nothing.</summary>
    public string LeftOut => string.Join(", ", new[]
    {
        On.Count > 0 ? $"{On.Count} already on" : "", NotHere.Count > 0 ? $"{NotHere.Count} not for this PC" : "",
        Unknown > 0 ? $"{Unknown} this version doesn't know" : "",
    }.Where(s => s.Length > 0));
}
