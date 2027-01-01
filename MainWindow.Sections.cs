using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;
using TrapShack.Tweaks;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>The sections of the open list of settings on Tweaks and Debloat: what their headers say, and applying one by itself.</summary>
public partial class MainWindow
{
    /// <summary>A section of the open list: its heading, how much of it is on, and its rows.</summary>
    public sealed class PaneGroup : SectionVM
    {
        /// <param name="tab">The tab it is on: a heading may be on two.</param>
        /// <param name="rows">The rows that show.</param>
        /// <param name="all">All the section has: a filter or a search leaves some out.</param>
        public PaneGroup(string tab, string title, List<object> rows, List<object>? all = null, string? about = null)
            : base(title, rows, SectionTexts.For(tab, title).Glyph, about ?? SectionTexts.For(tab, title).About)
        {
            (Tab, All) = (tab, all ?? rows);
            Key = $"{tab}|{title}";
            _settings = All.SelectMany(r => r switch { TweakVM v => new[] { v }, ChoiceVM c => c.Options.Select(o => o.Vm), _ => Enumerable.Empty<TweakVM>() }).ToHashSet();
        }

        static bool Pick(object row) => row switch { TweakVM v => v.V.Fit == Fit.Recommended, ChoiceVM c => c.Options.Any(o => o.IsPick), _ => false };
        List<object> _picks = new();
        internal const string PickWords = "Recommended for this PC", RestWords = "Optional, up to you";
        /// <summary>
        /// What is recommended first, then what is up to the person. A whole section says so with a few words over each part; a
        /// very short one, and what a search or a filter leaves, is only put in that order.
        /// </summary>
        public override List<object> Laid => _laid ??= Lay();
        List<object>? _laid;
        List<object> Lay()
        {
            _picks = Items.Where(Pick).ToList();
            _heads = Array.Empty<PartHead>();
            if (Title == SectionTexts.Missing || _picks.Count == 0 || _picks.Count == Items.Count) return Items;
            var rest = Items.Except(_picks).ToList();
            if (Items.Count < 4 || Items.Count < All.Count) return _picks.Concat(rest).ToList();
            _heads = new[] { new PartHead(PickWords, _picks), new PartHead(RestWords, rest) };
            return _picks.Prepend<object>(_heads[0]).Append(_heads[1]).Concat(rest).ToList();
        }

        PartHead[] _heads = Array.Empty<PartHead>();
        static List<TweakVM> Switches(IEnumerable<object> rows) => rows.OfType<TweakVM>().Where(v => v.FitKind != nameof(Fit.Unavailable) && !v.T.OneShot).ToList();

        readonly HashSet<TweakVM> _settings;
        public string Tab { get; }
        public List<object> Rows => Items;
        public List<object> All { get; }
        /// <summary>This section's settings and nothing else: what its own Apply button works on.</summary>
        public bool Has(TweakVM v) => _settings.Contains(v);

        /// <param name="left">How many of its recommended settings are still off.</param>
        /// <param name="recommended">How many it has.</param>
        /// <param name="unfit">How many are on that don't suit this PC and that TrapShack can put back.</param>
        /// <param name="cleanUps">How many of the ones left are one-time clean-ups.</param>
        public void Refresh(int left, int recommended, int unfit = 0, int cleanUps = 0)
        {
            // what is recommended can change while the app is open, for example when Windows keeps putting a setting back
            if (_laid != null && !_picks.SequenceEqual(Items.Where(Pick))) { _laid = null; Raise(nameof(Laid)); }
            var here = All.OfType<TweakVM>().Where(v => v.FitKind != nameof(Fit.Unavailable)).ToList();
            var switches = Switches(All);
            // what isn't on this PC is only counted: "1 of 1 on" with a full bar would say it is all done
            var absent = Title == SectionTexts.Missing;
            Figure = absent ? Words.Count(All.Count, "setting")
                : here.Count == 1 && All.Count == 1 ? "Runs once"
                : here.Count > 0 && here.Count == All.Count ? Words.Count(here.Count, "clean-up")
                : Words.Count(All.Count, "setting");
            // what is recommended and what is up to the person are two questions, so each has its own answer
            Picks = absent || recommended == 0 ? "" : PicksSay(left, cleanUps, here.Where(v => v.IsPick).All(v => v.T.OneShot) && !All.Any(r => r is ChoiceVM { HasPick: true }));
            PicksOn = Picks.Length > 0 && left == 0;
            var rest = All.Where(r => !Pick(r)).ToList(); var free = Switches(rest);
            Rest = absent || rest.Count == 0 ? "" : (free.Count > 0 ? $"{free.Count(v => v.IsOn)} of {free.Count}" : $"{rest.Count}") + (Title == SectionTexts.Danger ? free.Count > 0 ? " on" : rest.Count == 1 ? " setting" : " settings" : " optional");
            var clean = left > 0 && cleanUps == left;
            Todo = clean ? $"{left} to run" : left > 0 ? $"{left} recommended" : "";
            Act = left > 0 ? ApplyWords(left, cleanUps) : "";
            ActTip = clean ? $"Runs what is left under {Title}, and nothing else. You see the list first"
                : left > 0 ? $"Turns on what is recommended for this PC under {Title}, and nothing else" : "";
            Free = !absent && recommended == 0 && unfit == 0 && switches.Count > 0 && Title != SectionTexts.Danger;
            Done = left == 0 && recommended > 0 && unfit == 0;
            DoneSays = switches.Count > 0 ? "Recommended on" : "Done";
            // what is recommended comes first; once that is on, what doesn't suit this PC is next
            Warn = left == 0 && unfit > 0;
            if (!Warn) return;
            Todo = $"{unfit} not advised";
            Act = $"Switch off {unfit} not advised";
            ActTip = $"Puts back what doesn't suit this PC under {Title}, and nothing else. You see the list first";
        }
    }

    /// <summary>How much of what is recommended is left, in two words. Clean-ups are run, settings are on.</summary>
    internal static string PicksSay(int left, int cleanUps, bool onlyCleanUps) => left == 0 ? onlyCleanUps ? "All done" : "All on" : left == cleanUps ? $"{left} to run" : $"{left} left";

    /// <summary>A tab at the left: its count, and a lit mark once everything recommended on it is on.</summary>
    void Recount(RailItem tab)
    {
        tab.Refresh();
        if (tab.Figure != null) return;
        var own = tab.Items.ToHashSet();
        var left = StillToApply(own.Contains);
        tab.Left = left.Count > 0 ? PicksSay(left.Count, left.Count(v => v.T.OneShot), false) : "";
        tab.PicksOn = left.Count == 0 && RecommendedSet(own.Contains).Count > 0;
    }

    /// <summary>What an apply button says: clean-ups are run, settings are applied.</summary>
    internal static string ApplyWords(int left, int cleanUps) => left == cleanUps ? $"Run {Words.Count(left, "clean-up")}" : $"Apply {left} recommended";

    SectionDeck _deck = null!;

    void SetUpSections()
    {
        _deck = new SectionDeck(TweakScroll, OpenAllBtn);
        TweakWork.Follow(_deck);
        TweakScroll.AddHandler(Section.ActedEvent, new RoutedEventHandler(OnSectionApply));
        _sysDeck = new SectionDeck(SysScroll, SysOpenAll);
        _setDeck = new SectionDeck(SettingsScroll, SetOpenAll);
        SetProfiles.Figure = "Save and load";
        RecentHead.Content = new RowHead("Recent profiles");
        SetSearch.TextChanged += (_, _) => ShowColourRows();   // before the search looks at the rows
        _setDeck.Keep(SetSearch, SetSearchHint, SetNone, SetAppearance, SetProfiles, SetSafety, SetUpdates);
        _ = new SectionRail(SysRail, _sysDeck, SysScroll);
        _ = new SectionRail(SetRail, _setDeck, SettingsScroll);
    }

    /// <summary>
    /// On, though it doesn't suit this PC's parts, and changed by TrapShack, so it can be put back. A trade-off you chose
    /// (less protection, no camera) keeps the label on its row but isn't counted, and neither is a value Windows came with.
    /// </summary>
    bool NotAdvised(TweakVM v) => v.IsOn && !v.T.OneShot && !v.T.StoreRestore && v.V.Fit == Fit.Caution && CautionWord.AboutThisPc(v.V.Note) && _engine.HasBackup(v.T);

    void RefreshSections()
    {
        foreach (var v in _vms.Where(v => v.T.OneShot)) v.Ran = CleanUpDone(v.T);
        foreach (var g in _groups)
        {
            var left = StillToApply(g.Has);
            g.Refresh(left.Count, RecommendedSet(g.Has).Count, _vms.Count(v => g.Has(v) && NotAdvised(v)), left.Count(v => v.T.OneShot));
        }
    }

    /// <summary>"Apply 2 recommended" in an open section: the same as the button at the top right, for this section alone. "Switch off 1 not advised" puts those back.</summary>
    async void OnSectionApply(object sender, RoutedEventArgs e)
    {
        if ((e.OriginalSource as Section)?.DataContext is not PaneGroup g) return;
        if (g.Warn) await UndoAsync(v => g.Has(v) && NotAdvised(v), toDefaults: false);
        else await ApplyRecommendedAsync(g.Has);
    }

    /// <summary>Opens a setting where it lives: its tab, its section, its row.</summary>
    internal void ShowSetting(TweakVM v)
    {
        var debloat = v.PageKey == "debloat";
        SelectNav(v.PageKey);
        if (debloat && Catalog.DebloatList(v.T.Id) is { } list && list != _cat) { _cat = list; ApplyPageView(); }
        TweakPanel.UpdateLayout();
        if (_groups.FirstOrDefault(g => g.Has(v)) is not { } group) return;
        var item = group.Rows.FirstOrDefault(r => ReferenceEquals(r, v) || r is ChoiceVM c && c.Options.Any(o => ReferenceEquals(o.Vm, v)));
        if (item != null) SectionDeck.Mark(_deck.GoTo(group.Key, item));
    }
}
