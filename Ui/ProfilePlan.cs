using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One setting out of a loaded profile, with a tick.</summary>
public sealed class ProfileRow : Notify
{
    public const string ReadFirst = "Read these first, they aren't ticked";

    public ProfileRow(TweakVM vm)
    {
        Vm = vm;
        // the same settings that ask before their own switch turns them on
        Careful = vm.LabelKind == "warn" || vm.T.Risk == Risk.Advanced || vm.V.Fit != Fit.Recommended && vm.T.Confirm != null;
        _picked = !Careful;
    }

    public TweakVM Vm { get; }
    public bool Careful { get; }
    public string Heading => Careful ? ReadFirst : Vm.PageTitle;
    public string Title => Vm.Title;
    public string Sub => Careful ? Vm.T.Confirm ?? Vm.Note ?? Vm.Summary : Vm.Summary;
    public string Glyph => Vm.RowGlyph;
    public Action? Changed { get; set; }

    bool _picked;
    public bool Picked { get => _picked; set { if (Set(ref _picked, value)) Changed?.Invoke(); } }
}

/// <summary>What loading a profile would do on this PC.</summary>
public sealed record ProfilePlan(List<ProfileRow> Rows, int AlreadyOn, List<TweakVM> NotHere, int Unknown)
{
    public static ProfilePlan For(ProfileFile p, IReadOnlyList<TweakVM> all)
    {
        var ids = p.On.ToHashSet();
        var known = all.Where(v => !v.T.OneShot && ids.Contains(v.T.Id)).ToList();   // a one-time job is never started by a file
        var off = known.Where(v => !v.IsOn).ToList();
        var here = off.Where(v => v.V.Fit != Fit.Unavailable).Select(v => new ProfileRow(v));
        var pages = new[] { "debloat" }.Concat(PageDefs.AreaOrder).ToList();
        return new(here.OrderBy(r => r.Careful ? -1 : pages.IndexOf(r.Vm.PageKey)).ToList(),
                   known.Count - off.Count, off.Where(v => v.V.Fit == Fit.Unavailable).ToList(), ids.Count - known.Count);
    }

    /// <summary>"12 already on, 3 not for this PC, 1 this version doesn't know", or nothing.</summary>
    public string LeftOut => string.Join(", ", new[]
    {
        AlreadyOn > 0 ? $"{AlreadyOn} already on" : "", NotHere.Count > 0 ? $"{NotHere.Count} not for this PC" : "",
        Unknown > 0 ? $"{Unknown} this version doesn't know" : "",
    }.Where(s => s.Length > 0));
}
