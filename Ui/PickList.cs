using TrapShack.Core;
using TrapShack.Tweaks;

namespace TrapShack.Ui;

/// <summary>One setting in the list you see before something is applied or undone, or one app or program before it is removed, with a tick.</summary>
public sealed class PickRow : Notify
{
    public PickRow(TweakVM vm, bool extra = false, string warn = "")
    {
        (_vm, Extra, _picked, Warn) = (vm, extra, !extra, warn);
        (Title, Sub, Tip) = (vm.Title, Words.Line(vm.Summary), vm.HasDetail ? vm.DetailText : null);
        if (extra) (Label, LabelKind) = (vm.Label, vm.LabelKind);
    }

    /// <summary>Something that isn't a setting: an app, a program, a repair, a cleaning rule.</summary>
    /// <param name="logo">What draws its logo: the app itself, or its brand mark. None for what has no logo.</param>
    /// <param name="figure">At the end of the row, like its size.</param>
    public PickRow(object item, object? logo, string title, string sub, string warn = "", string figure = "", string? tip = null)
    {
        (Item, Logo, _picked) = (item, logo, true);
        (Title, Sub, Warn, Tip) = (title, sub, warn, tip);
        (Label, LabelKind) = (figure, figure.Length > 0 ? "figure" : "");
    }

    readonly TweakVM? _vm;
    public TweakVM Vm => _vm ?? throw new InvalidOperationException("Not a setting");
    public object? Item { get; }
    public object? Logo { get; }
    public bool HasLogo => Logo != null;
    /// <summary>What deleting it frees.</summary>
    public long Bytes { get; init; }
    /// <summary>It runs once, instead of staying on.</summary>
    public bool Once => _vm?.T.OneShot == true;
    /// <summary>Not recommended for everyone: it starts unticked, and is only applied when you tick it.</summary>
    public bool Extra { get; }
    public string Title { get; }
    public string Sub { get; }
    /// <summary>What it costs, or what it does on this PC. A switch asks this before it turns on, so here it shows as soon as you tick it.</summary>
    public string Warn { get; }
    /// <summary>The one word its row has in the app: "Less protection", "Needs a browser", "Needs a restart".</summary>
    public string Label { get; } = "";
    public string LabelKind { get; } = "";
    public string LabelGlyph => _vm?.LabelGlyph ?? "";
    public string MarkWord => LabelKind == "figure" ? "" : Label;
    public string MarkSays => _vm == null ? "" : LabelKind == "warn" && Warn.Length > 0 ? Warn : _vm.MarkSays;
    public string MarkMore => _vm?.MarkMore ?? "";
    /// <summary>What its row doesn't say yet.</summary>
    public string? Tip { get; }
    /// <summary>The heading it is under in the app, when it is the first of several in a long section.</summary>
    public string Head { get; set; } = "";
    bool _headShown = true;
    public bool HeadShown { get => _headShown && Head.Length > 0; set { _headShown = value; Raise(); } }
    public Action<PickRow>? Changed { get; set; }

    bool _picked;
    public bool Picked { get => _picked; set { if (Set(ref _picked, value)) { Raise(nameof(Says)); Raise(nameof(Muted)); Changed?.Invoke(this); } } }
    /// <summary>Taken out of the recommended ones.</summary>
    public bool Muted => !Picked && !Extra;

    string _instead = "";
    /// <summary>Another tick this one took the place of.</summary>
    public string Instead { get => _instead; set { if (Set(ref _instead, value)) Raise(nameof(Says)); } }
    public string Says => Picked ? string.Join(" ", new[] { Instead, Warn }.Where(s => s.Length > 0)) : "";
    /// <summary>What a screen reader adds to its name.</summary>
    public string Reads => string.Join(" ", new[] { Label.Length > 0 ? Label + "." : "", Sub, Warn }.Where(s => s.Length > 0));
}

/// <summary>
/// A section of that list. Its own tick is for everything in it: ticked, empty, or a dash when only some are. Optional
/// settings and search results have no such tick: those are chosen one at a time.
/// </summary>
public sealed class PickGroup : Notify
{
    public PickGroup(string title, string glyph, string about, List<PickRow> rows, bool whole = true) { Title = title; Glyph = glyph; About = about.TrimEnd('.'); Rows = rows; Whole = whole; }

    public string Title { get; }
    public string Glyph { get; }
    public string About { get; }
    public List<PickRow> Rows { get; }
    public bool Whole { get; }
    /// <summary>Its rows are together in the app too, so a long one keeps the small headings.</summary>
    public bool Heads { get; init; } = true;
    /// <summary>What its rows are, for a screen reader.</summary>
    public string Unit { get; init; } = "setting";
    /// <summary>The small heading over the first of several sections that come from one page.</summary>
    public string Over { get; set; } = "";
    public int Count => Rows.Count(r => r.Picked);
    bool _first;
    public bool First { get => _first; set => Set(ref _first, value); }

    bool _open;
    public bool Open { get => _open; set => Set(ref _open, value); }

    /// <summary>A click on the dash ticks the rest.</summary>
    public bool? All
    {
        get => Count == Rows.Count ? true : Count == 0 ? false : null;
        set
        {
            var on = All != true;
            if (on && Rows.Any(r => r.Extra)) Open = true;   // what to read first is in view once it is ticked
            foreach (var r in Rows) r.Picked = on;
        }
    }

    /// <summary>"12", or "9 of 12" once some are left out; for optional ones how many you added.</summary>
    public string Figure => Bytes > 0 ? CleanScan.Format(Bytes) : Whole ? Count == Rows.Count ? $"{Rows.Count}" : $"{Count} of {Rows.Count}" : Hot && Count < Rows.Count ? $"{Count} of {Rows.Count} added" : $"{Rows.Count}";
    long Bytes => Rows.Where(r => r.Picked).Sum(r => r.Bytes);
    public bool Hot => !Whole && Rows.Any(r => r.Extra && r.Picked);
    /// <summary>What a screen reader says for its tick and for the line that opens it.</summary>
    public string Says => $"{Title}, {Count} of {Rows.Count} ticked";
    public string OpenSays => $"{Title}, {Words.Count(Rows.Count, Unit)}" + (Bytes > 0 ? $", {CleanScan.Format(Bytes)}" : "");

    public void Refresh() { Raise(nameof(All)); Raise(nameof(Figure)); Raise(nameof(Says)); Raise(nameof(Hot)); }
}

public static class PickList
{
    public const string CleanUps = "One-time clean-ups", Added = "Added by you", Security = "Security", Removes = "Removes apps";
    /// <summary>A list this short is open from the start.</summary>
    public const int Short = 12;

    /// <summary>
    /// The settings under the names they have in the app: by tab when they come from several, by section when they are all from
    /// one. What runs once is last, the way it is run.
    /// </summary>
    public static List<PickGroup> Of(IReadOnlyList<PickRow> rows)
    {
        var settings = rows.Where(r => !r.Vm.T.OneShot).OrderBy(r => Order(r.Vm)).ToList();
        var groups = settings.Select(r => Tab(r.Vm)).Distinct().Count() > 1
            ? settings.GroupBy(r => Tab(r.Vm)).Select(g => ByTab(g.Key, g.ToList(), true)).ToList()
            : BySection(settings, true);
        if (rows.Where(r => r.Vm.T.OneShot).ToList() is { Count: > 0 } once)
            groups.Add(new(CleanUps, SectionTexts.For("Safe", CleanUps).Glyph, "What they delete can't be brought back", once));
        if (rows.Count <= Short || groups.Count == 1) foreach (var g in groups) g.Open = true;
        return groups;
    }

    /// <summary>
    /// The optional ones: what lowers protection and what removes apps have a section each, on top, and the rest is by tab.
    /// Customization is nearly all optional, so it comes last, in the sections its own page has.
    /// </summary>
    /// <param name="whole">Each section has its own tick too: those of a loaded profile, which somebody chose together.</param>
    public static List<PickGroup> Extras(IReadOnlyList<PickRow> rows, bool whole = false)
    {
        var sorted = rows.OrderBy(r => Order(r.Vm)).ToList();
        if (sorted.Select(r => Tab(r.Vm)).Distinct().Count() == 1)
        {
            var one = BySection(sorted, whole);
            if (one.Count == 1 || rows.Count <= Short) foreach (var g in one) g.Open = true;
            return one;
        }
        return sorted.GroupBy(r => Shelf(r.Vm)).OrderBy(g => g.Key == Security ? 0 : g.Key == Removes ? 1 : g.Key == "debloat" ? 2 : g.Key == "customize" ? 4 : 3).SelectMany(g => Parts(g.Key, g.ToList(), whole)).ToList();
    }

    static List<PickGroup> Parts(string tab, List<PickRow> rows, bool whole)
    {
        if (tab != "customize" || rows.Count <= Short) return new() { ByTab(tab, rows, whole) };
        var parts = BySection(rows, whole);
        parts[0].Over = PageDefs.Get(tab).Title;
        return parts;
    }

    internal static string Shelf(TweakVM v) => v.PageKey == "privacy" && Heading(v) == Security ? Security
        : v.PageKey != "debloat" ? v.PageKey : v.T.Id == "browsers.edge-remove" || Heading(v) == Removes ? Removes : "debloat";

    internal static string Tab(TweakVM v) => v.PageKey == "debloat" ? Catalog.DebloatList(v.T.Id) : v.PageKey;
    internal static string Heading(TweakVM v) => v.PageKey == "debloat" ? Catalog.DebloatHeading(v.T.Id) : Catalog.PlaceOf(v.PageKey, v.T.Id)?.Heading ?? SectionTexts.More;

    /// <summary>The order of the app: the Tweaks tabs, then Debloat's two, each as its page has it.</summary>
    internal static (int, int, int) Order(TweakVM v) => v.PageKey == "debloat"
        ? (1, Tab(v) == "Safe" ? 0 : 1, Catalog.DebloatRank(v.T.Id))
        : (0, Array.IndexOf(PageDefs.AreaOrder, v.PageKey), Catalog.PlaceOf(v.PageKey, v.T.Id)?.Place ?? int.MaxValue);

    static PickGroup ByTab(string tab, List<PickRow> rows, bool whole)
    {
        // a long section keeps the small headings its page has
        if (rows.Count > Short && rows.Select(r => Heading(r.Vm)).Distinct().Count() > 1)
            for (var i = 0; i < rows.Count; i++)
                if (i == 0 || Heading(rows[i].Vm) != Heading(rows[i - 1].Vm)) rows[i].Head = Heading(rows[i].Vm);
        var (title, glyph, about) = About(tab, rows);
        return new(title, glyph, about, rows, whole);
    }

    /// <summary>What a tab's section is called in a list that has several tabs, its icon and what is in it.</summary>
    internal static (string Title, string Glyph, string About) About(string tab, IReadOnlyList<PickRow>? rows = null) => tab switch
        {
            "Safe" => ("Safe debloat", "\uEA18", "Extras, ads and tracking you won't miss"),
            "Advanced" => ("Advanced debloat", "\uE7BA", "Bigger changes. Worth reading first"),
            "debloat" => ("Debloat", PageDefs.Get(tab).Glyph, "Features and services not everyone wants gone"),
            Security => ("Security", "shield", rows != null && rows.Any(r => r.Vm.T.Id is "opt.no-memory-integrity" or "opt.no-virtualization-based-security")
                ? "VBS, Memory Integrity and more. Most of these lower protection" : "Most of these lower protection. Read each one first"),
            Removes => ("Remove apps", "\uE74D", Words.Names((rows ?? Array.Empty<PickRow>()).Select(r => r.Title.Replace("Uninstall ", "")))),
            "gaming" => (PageDefs.Get(tab).Title, PageDefs.Get(tab).Glyph, "Smoother games and quicker response"),
            _ => (PageDefs.Get(tab).Title, PageDefs.Get(tab).Glyph, PageDefs.Get(tab).Subtitle),
        };

    static List<PickGroup> BySection(List<PickRow> rows, bool whole) => rows.GroupBy(r => Heading(r.Vm)).Select(g =>
    {
        var (glyph, about) = SectionTexts.For(Tab(g.First().Vm), g.Key);
        return new PickGroup(g.Key, glyph, about, g.ToList(), whole);
    }).ToList();
}

/// <summary>The same list before Windows apps are removed: by what removing them means, the worst first.</summary>
public static class AppPicks
{
    public const string Gone = "Can't be brought back", Breaks = "Something stops working", Everyday = "Everyday Windows apps", Rest = "Easy to get back";

    public static List<PickGroup> Groups(IReadOnlyList<WinAppVM> apps)
    {
        // every consequence is in view: only the harmless ones may start closed
        var groups = apps.GroupBy(Kind).OrderBy(g => g.Key).Select(g =>
        {
            var (title, glyph, about) = g.Key switch
            {
                0 => (Gone, "warn", "The Microsoft Store no longer offers them"),
                1 => (Breaks, "wrench", "Read what goes with each one"),
                2 => (Everyday, "start", "Most people keep these. The Microsoft Store has them"),
                _ => (Rest, "tick", "The Microsoft Store can put them back"),
            };
            return new PickGroup(title, glyph, about, g.Select(a => new PickRow(a, a, a.Name, a.Desc, WinAppCatalog.LossOf(a.Def) is { } loss ? Words.Line(loss) : "")).ToList()) { Unit = "app", Open = g.Key < 3 || apps.Count <= PickList.Short };
        }).ToList();
        if (groups.Count == 1) groups[0].Open = true;
        return groups;
    }

    static int Kind(WinAppVM a) => a.Def.Tier == RemoveTier.Perm ? 0 : a.HasWarning ? 1 : a.Def.Tier == RemoveTier.Core ? 2 : 3;

    public static PickWindow Window(IReadOnlyList<WinAppVM> apps) => new(Question(apps), Groups(apps));

    public static PickText Question(IReadOnlyList<WinAppVM> apps)
    {
        var risky = apps.Any(a => Kind(a) < 3);
        return new(risky ? "Check before removing" : "Remove these apps?", "What is ticked will be removed from this PC. Untick anything you want to keep.",
            risky ? "A restore point doesn't bring removed apps back. Only continue if you're sure." : "You can get them back here later, under Removed.", "Remove");
    }
}

/// <summary>The same list before programs are uninstalled. What other things need, or what protects the PC, is on top with a word of warning.</summary>
public static class ProgramPicks
{
    public const string Usual = "Programs";

    public static PickWindow Window(IReadOnlyList<ProgramVM> programs, IReadOnlyList<string> lost)
    {
        var groups = programs.GroupBy(v => v.Program.Kind).OrderBy(g => Rank(g.Key)).Select(g =>
        {
            var (title, glyph, about) = g.Key switch
            {
                ProgramKind.Driver => ("Drivers and device software", "chip", "A part of your PC may stop working properly"),
                ProgramKind.Security => ("Protection", "shield", "Windows' own protection takes over after a restart"),
                ProgramKind.Runtime => ("Needed by other programs", "wrench", "Games and programs may not start without them"),
                _ => (Usual, "apps", "Each one's own uninstaller removes it"),
            };
            var rows = g.Select(v => new PickRow(v, v.Art, v.Name, v.Line, Programs.Caution(g.Key), v.SizeText, v.Tip)).ToList();
            return new PickGroup(title, glyph, about, rows) { Unit = "program", Open = g.Key != ProgramKind.Ordinary || programs.Count <= PickList.Short };
        }).ToList();
        if (groups.Count == 1) groups[0].Open = true;
        return new(new("Uninstall these programs?", "What is ticked will be uninstalled from this PC. Untick anything you want to keep." +
                (lost.Count > 0 ? $"\n\nSkipped, because {(lost.Count == 1 ? "its own uninstaller is" : "their own uninstallers are")} missing: {Words.Names(lost, 5)}." : ""),
            "They go one after another. Follow the steps in each one's own window, and if one offers to restart the PC, choose later. After that, you choose what happens to folders they left behind.", "Uninstall"), groups);
    }

    /// <summary>Apps out of the lists of Install apps, which Windows' package manager removes.</summary>
    public static PickWindow Window(IReadOnlyList<AppCardVM> apps)
    {
        var all = new PickGroup("Apps", "apps", "You can install them again from this page", apps.Select(a => new PickRow(a, a.Art, a.Name, a.Desc)).ToList()) { Unit = "app", Open = true };
        return new(new("Uninstall these apps?", "What is ticked will be uninstalled from this PC. Untick anything you want to keep.",
            "They go one after another. An app that is open may be closed, so save your work first.", "Uninstall"), new List<PickGroup> { all });
    }

    static int Rank(ProgramKind kind) => kind switch { ProgramKind.Driver => 0, ProgramKind.Security => 1, ProgramKind.Runtime => 2, _ => 3 };
}

/// <summary>The same list before several apps are updated, to leave one out this time without skipping it for good.</summary>
public static class UpdatePicks
{
    /// <param name="failed">What went wrong with an app the last time, or nothing.</param>
    public static PickWindow Window(IReadOnlyList<UpdateVM> apps, Func<UpdateVM, string> failed)
    {
        var rows = apps.Select(a => new PickRow(a.Update, a.Art, a.Name, a.Versions, failed(a) is { Length: > 0 } why ? "Last time: " + why : "", a.Size.Trim())).ToList();
        return new(new("Update these apps?", "What is ticked gets its newest version. What you untick stays as it is, and is offered again next time.",
            "They go one after another. An app that is open may be closed while it updates, so save your work first.", "Update"),
            new List<PickGroup> { new("Apps", "apps", "From the version you have to the newest one", rows) { Unit = "app", Open = true } });
    }
}

/// <summary>The same list before harmful tweaks are repaired: by what they touch, each with the harm it does.</summary>
public static class RepairPicks
{
    public static PickWindow Window(IReadOnlyList<TweakDoctor.Finding> found)
    {
        var groups = found.GroupBy(f => f.Area).OrderBy(g => g.Key == "Security" ? 0 : 1).Select(g =>
        {
            var (glyph, about) = g.Key switch
            {
                "Security" => ("shield", "Protection that is switched off"),
                "Services" => ("wrench", "Parts of Windows that can't start"),
                "Boot settings" => ("start", "How Windows starts"),
                "Performance" => ("gpu", "Makes the PC slower, not faster"),
                "Stability" => ("warn", "Can lead to crashes"),
                "Windows Update" => ("update", "Keeps Windows from updating"),
                _ => ("warn", "Stops something from working"),
            };
            return new PickGroup(g.Key, glyph, about, g.Select(f => new PickRow(f, null, f.Title, Words.Line(f.Problem), "", f.Restart ? "Needs a restart" : "", f.Fix)).ToList()) { Unit = "problem", Open = true };
        }).ToList();
        return new(new("Repair these?", "What is ticked goes back to Windows' own default. Untick anything you changed on purpose.",
            "A restore point is made first. Nothing else is changed.", "Repair"), groups);
    }
}

/// <summary>The same list before a clean: what each program's rules free, the most first.</summary>
public static class CleanPicks
{
    /// <param name="open">The programs that are open now and have files on the list, or nothing.</param>
    public static PickWindow Window(IReadOnlyList<CleanCategoryVM> programs, string open)
    {
        var groups = programs.Select(p => (Of: p, Rules: p.Rules.Where(r => r.Checked && r.HasFound).OrderByDescending(r => r.Bytes).ToList())).Where(p => p.Rules.Count > 0)
            .OrderByDescending(p => p.Rules.Sum(r => r.Bytes)).Select(p => new PickGroup(p.Of.Title, p.Of.Glyph, p.Of.About, p.Rules.Select(Row).ToList()) { Unit = "rule" }).ToList();
        if (groups.Count == 1 || groups.Sum(g => g.Rows.Count) <= PickList.Short) foreach (var g in groups) g.Open = true;
        return new(new("Clean this PC?", "What is ticked will be deleted, and can't be brought back. Untick anything you want to keep.", Foot(open), "Clean"), groups);
    }

    /// <summary>One that starts unticked and that you ticked yourself says once more what it costs.</summary>
    static PickRow Row(CleanRuleVM r) => new(r, null, r.Name, r.Sub,
        !r.Rule.StartsUnticked ? "" : r.Rule.ShaderCache ? "Games rebuild it, and may stutter for a while." : "These logs show why a PC crashed.", r.SizeText) { Bytes = r.Bytes };

    public static string Foot(string open) => open.Length > 0 ? $"Open right now: {open}. Close {(open.Contains(" and ") ? "them" : "it")} first for a full clean. Files in use are skipped." : "Files that a running program is using are skipped.";
}
