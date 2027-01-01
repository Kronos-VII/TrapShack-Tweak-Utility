using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One thing that can be ticked on Custom setup: a setting that is off, or a Windows app that is still installed.</summary>
public sealed class CustomRowVM : DetailRow
{
    /// <summary>The first two are what a button may tick. An app, and what has a real downside, is only ever ticked by hand.</summary>
    public enum Why { Recommended, Extra, Own, Careful }

    public CustomRowVM(TweakVM setting, string warn, ChoiceVM? choice = null, bool careful = false)
    {
        Choice = choice;
        (Setting, Warn, Title, Sub, Glyph) = (setting, warn, setting.Title, setting.Summary, setting.RowGlyph);
        // one that has something to read first is never among the ones ticked in one go
        Kind = setting.V.Fit == Fit.Recommended ? Why.Recommended : careful ? Why.Careful : warn.Length == 0 && Recommended.BestExtras.Contains(setting.T.Id) ? Why.Extra : Why.Own;
    }

    public CustomRowVM(WinAppVM app) => (App, Kind, Warn, Title, Sub, Glyph) = (app, Why.Own, "", app.Name, app.Desc, app.Glyph);

    public TweakVM? Setting { get; }
    /// <summary>The drop-down it is one option of.</summary>
    public ChoiceVM? Choice { get; }
    public WinAppVM? App { get; }

    public bool IsApp => App != null;
    public Why Kind { get; }
    public bool IsBest => Kind is Why.Recommended or Why.Extra;
    /// <summary>One of the big ones people come here for.</summary>
    public bool IsPopular => Setting != null && Recommended.Popular.Contains(Setting.T.Id);
    public string Title { get; }
    public string Sub { get; }
    public string Glyph { get; }
    /// <summary>What to read before turning it on. It shows as soon as it is ticked.</summary>
    public string Warn { get; }

    /// <summary>Its part of the section says what kind it is, so only what is different about it is on the row.</summary>
    public string Tag => Setting?.T.OneShot == true ? "Runs once" : _found != null ? _found.How switch { Suits.Fine => "Fine here", Suits.NoUse => "Not needed here", Suits.NotYet => "Not yet", _ => WarnWord }
        : !IsBest && Warn.Length > 0 ? WarnWord : "";
    /// <summary>What the downside is, in two or three words.</summary>
    string WarnWord => CautionWord.For(Warn) is var word && word != "Caution" ? word : "Has a downside";
    public string MarkKind => Setting?.T.OneShot == true || _found?.How == Suits.NoUse ? "info" : _found?.How == Suits.Fine ? "good" : "warn";
    public string MarkGlyph => Setting?.T.OneShot == true ? "play" : "";
    /// <summary>What the box of its mark says: what was found on this PC, else its downside.</summary>
    public string MarkSays => Setting?.T.OneShot == true ? "It does its job once when you press Apply, and doesn't stay on." : _found?.Says ?? Warn;
    public string MarkMore => _found != null && !Blocked || Setting?.T.OneShot == true ? Warn : "";
    /// <summary>The line under the row: what has to be done first, or what its tick took the place of.</summary>
    public string Line => Blocked ? (CautionWord.For(FoundSays) is var word && word != "Caution" ? word : "Not possible yet") : !Ticked ? "" : string.Join(" ", new[] { _instead, _found == null && !HasTag ? Warn : "" }.Where(s => s.Length > 0));
    public bool HasTag => Tag.Length > 0;

    Suited? _found;
    /// <summary>What was found on this PC about it. Something that has to be done first can't be ticked.</summary>
    public Suited? Found
    {
        get => _found;
        set
        {
            if (_found == value) return;
            _found = value;
            if (Blocked) Ticked = false;
            foreach (var n in new[] { nameof(Found), nameof(FoundSays), nameof(FoundHow), nameof(Tag), nameof(MarkKind), nameof(MarkGlyph), nameof(MarkSays), nameof(MarkMore), nameof(Line), nameof(HasTag), nameof(Blocked), nameof(CanTick), nameof(Step), nameof(Says), nameof(Reads) }) Raise(n);
        }
    }
    public string FoundSays => _found?.Says ?? "";
    public string FoundHow => _found?.How.ToString() ?? "";
    public bool Blocked => _found?.Blocks == true;
    public bool CanTick => !Blocked;
    /// <summary>The button in place of the tick box.</summary>
    public string Step => !Blocked ? "" : _found!.Go == "apps" ? "Get a browser" : "Check again";
    public bool IsRecommended => Kind == Why.Recommended;

    bool _ticked;
    public bool Ticked { get => _ticked; set { if (value && Blocked) { Raise(nameof(Ticked)); return; } if (Set(ref _ticked, value)) { if (!value) _instead = ""; Raise(nameof(Says)); Raise(nameof(Line)); Changed?.Invoke(this); } } }
    public Action<CustomRowVM>? Changed { get; set; }

    string _instead = "";
    /// <summary>Another tick this one took the place of.</summary>
    public string Instead { set { if (Set(ref _instead, value)) { Raise(nameof(Says)); Raise(nameof(Line)); } } }
    public string Says => Ticked ? string.Join(" ", new[] { _instead, _found == null ? Warn : "" }.Where(s => s.Length > 0)) : "";
    /// <summary>What a screen reader adds to its name.</summary>
    public string Reads => string.Join(" ", new[] { Kind switch { Why.Recommended => "Recommended.", Why.Extra => "Best extra.", _ => App != null ? "Safe to remove." : "" }, HasTag ? Tag + "." : "", Sub, FoundSays, Warn }.Where(s => s.Length > 0));

    public override Details Details => Setting != null ? Short(Setting.Details) : App!.Details;
    /// <summary>Everything listed here is still off and can be switched off again, and the card under it says so once for all of them.</summary>
    internal static Details Short(Details all) => new(all.Title, all.Text, all.Parts.Where(p => p.Head is not ("Right now" or "Restore")).ToArray());

    public bool Matches(string q) => Setting != null ? SettingSearch.Rank(Setting, q) < 4 : App!.Matches(q);
}

/// <summary>One option of a drop-down on Custom setup. Without a row it leaves things as they are.</summary>
public sealed class CustomOptionVM : Notify
{
    public CustomOptionVM(CustomChoiceVM parent, CustomRowVM? row) => (Parent, Row) = (parent, row);
    public CustomChoiceVM Parent { get; }
    public CustomRowVM? Row { get; }
    public string Label => Row?.Setting!.T.ChoiceLabel ?? CustomChoiceVM.Nothing;
    public bool IsPick => Row?.IsRecommended == true;
    public bool IsCurrent => Parent.Chosen == Row;
    public string Says => IsPick ? Label + ", recommended" : Label;
    internal void Refresh() => Raise(nameof(IsCurrent));
}

/// <summary>Settings of which only one can be on: one row with a drop-down, instead of a tick box for each.</summary>
public sealed class CustomChoiceVM : DetailRow
{
    public const string Nothing = "No change";
    readonly ChoiceVM _of;

    public CustomChoiceVM(ChoiceVM of, List<CustomRowVM> rows)
    {
        (_of, Rows) = (of, rows);
        Options = rows.Select(r => new CustomOptionVM(this, r)).Prepend(new(this, null)).ToList();
    }

    public List<CustomRowVM> Rows { get; }
    public List<CustomOptionVM> Options { get; }
    public string Title => _of.Title;
    public string Sub => _of.Sub;
    public string Glyph => _of.Glyph;
    public bool HasPicture => _of.HasPicture;
    public CustomRowVM? Chosen => Rows.FirstOrDefault(r => r.Ticked);
    public bool IsChosen => Chosen != null;
    public string SelectedLabel => Chosen?.Setting!.T.ChoiceLabel ?? Nothing;
    /// <summary>What the drawing shows: the option picked here, or how it is now.</summary>
    public string Pictured => Chosen?.Setting!.T.ChoiceLabel ?? _of.SelectedLabel;
    public string Says => Chosen?.Says ?? "";
    public string Line => Chosen?.Line ?? "";
    /// <summary>The downside of the option picked here.</summary>
    public string MarkWord => Chosen is { MarkKind: "warn" } c ? c.Tag : "";
    public string MarkSays => Chosen?.MarkSays ?? "";
    public CustomRowVM.Why Kind => Rows.Min(r => r.Kind);
    public override Details Details => CustomRowVM.Short(_of.Details);

    public void Choose(CustomRowVM? row)
    {
        if (row != null) row.Ticked = true;
        else foreach (var r in Rows) r.Ticked = false;
    }

    /// <summary>Another option is ticked, or none.</summary>
    internal void Refresh()
    {
        Raise(nameof(SelectedLabel)); Raise(nameof(Pictured)); Raise(nameof(IsChosen)); Raise(nameof(Says)); Raise(nameof(Line)); Raise(nameof(MarkWord)); Raise(nameof(MarkSays));
        foreach (var o in Options) o.Refresh();
    }
}

/// <summary>Draws the tick of the card it is in. It can't be clicked or reached with Tab, and says what the card says.</summary>
public sealed class TickMark : CheckBox
{
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer : System.Windows.Automation.Peers.CheckBoxAutomationPeer
    {
        public Peer(CheckBox of) : base(of) { }
        protected override bool IsControlElementCore() => false;
        protected override bool IsContentElementCore() => false;
    }
}

/// <summary>What Custom setup needs from the window.</summary>
/// <param name="Shares">Only one of the two can be on.</param>
/// <param name="Apply">Applies the settings, then removes the apps.</param>
/// <param name="Go">Opens another page of the app.</param>
/// <param name="Save">Saves what is on and what is ticked as a profile, and says how that went; null when it was called off.</param>
public sealed record CustomHost(Func<TweakVM, TweakVM, bool> Shares, Func<List<TweakVM>, List<WinAppVM>, Task> Apply, Func<IReadOnlyList<TweakVM>, string?> Save, Action<string> Go);

/// <summary>
/// Everything that is still off, in one list, the options Apply recommended leaves out first of all: debloat, Windows apps, tweaks and
/// customization. Two cards tick what is recommended for this PC and the best of the rest in one go; an app, or a setting with a
/// real downside, is only ever ticked by hand, and one button applies it.
/// </summary>
public partial class CustomPage : UserControl, ISectionPage
{
    public const string Everything = "all", Debloat = "debloat", Apps = "apps", Tweaks = "tweaks", Look = "customize";
    static readonly (string Key, string Title, string Glyph)[] Areas =
    {
        (Everything, "Everything", "\uE9D5"), (Debloat, "Debloat", "\uE74D"), (Apps, "Windows apps", "\uE71D"), (Tweaks, "Tweaks", "\uE945"), (Look, "Customization", "\uE771"),
    };

    public const string MostWanted = "Most wanted";

    CustomHost? _host;
    List<CustomRowVM> _rows = new();
    readonly List<MainWindow.RailItem> _tabs;
    readonly Dictionary<string, List<SectionVM>> _made = new();
    /// <summary>For an option of a drop-down: the row it is in.</summary>
    readonly Dictionary<CustomRowVM, CustomChoiceVM> _choices = new();
    string _area = Everything, _show = "all";
    bool _many, _working;

    public CustomPage()
    {
        InitializeComponent();
        _tabs = Areas.Select(a => new MainWindow.RailItem { Key = a.Key, Title = a.Title, Glyph = a.Glyph, Selected = a.Key == Everything, Figure = "" }).ToList();
        Tabs.Show(_tabs);
        Tabs.Picked += r => Open(r.Key);
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
        PageList.AddHandler(Section.ActedEvent, new RoutedEventHandler(OnSectionButton));
    }

    public SectionDeck Deck { get; }
    public void Init(CustomHost host) => _host = host;
    public void FocusSearch() => Search.Focus();

    // for the tests
    internal IReadOnlyList<CustomRowVM> CheckRows => _rows;
    internal string CheckArea => _area;

    /// <summary>Which part of the page something is in.</summary>
    internal static string AreaOf(CustomRowVM r) => r.App != null ? Apps : r.Setting!.PageKey switch { "debloat" => Debloat, "customize" => Look, _ => Tweaks };

    /// <summary>What can be ticked now. A tick stays on what is still there.</summary>
    internal void Fill(IEnumerable<CustomRowVM> rows)
    {
        var was = _rows.Where(r => r.Ticked).Select(KeyOf).ToHashSet();
        _rows = rows.ToList();
        _many = true;
        foreach (var r in _rows) if (r.Setting != null) r.Found = PcFacts.Now.About(r.Setting.T.Id);
        foreach (var r in _rows) { r.Ticked = was.Contains(KeyOf(r)); r.Changed = OnTick; }
        _many = false;
        _choices.Clear();
        foreach (var g in _rows.Where(r => r.Choice != null).GroupBy(r => r.Choice!)) { var one = new CustomChoiceVM(g.Key, g.ToList()); foreach (var r in g) _choices[r] = one; }
        _made.Clear();
        List();
    }

    /// <summary>Looks at this PC and puts what it found on the rows.</summary>
    public async Task LookAsync(bool again = false)
    {
        var facts = await PcFacts.ReadAsync(again);
        _many = true;
        foreach (var r in _rows) if (r.Setting != null) r.Found = facts.About(r.Setting.T.Id);
        _many = false;
        Count();
        Work.Refresh();
    }

    /// <summary>Something has to be done first, so coming back to the window is worth another look.</summary>
    internal bool Waits => _rows.Any(r => r.Blocked);

    async void OnStep(object sender, RoutedEventArgs e)
    {
        if (_working || ((FrameworkElement)sender).DataContext is not CustomRowVM { Found: { } found }) return;
        if (found.Go == "apps") { _host?.Go("apps"); return; }
        var button = (Button)sender;
        button.IsEnabled = false;
        try { await LookAsync(true); } finally { button.IsEnabled = true; }
    }

    /// <summary>The list has exactly these apps already.</summary>
    internal bool HasApps(List<WinAppVM> apps) => _rows.Where(r => r.App != null).Select(r => r.App).SequenceEqual(apps);

    static object KeyOf(CustomRowVM r) => r.App != null ? r.App.Def.Id : r.Setting!;

    public void Open(string area)
    {
        if (_area == area) return;
        _area = area;
        foreach (var t in _tabs) t.Selected = t.Key == area;
        List();
        PageList.ScrollToTop();
        Fx.Appear(PageList);
    }

    IEnumerable<CustomRowVM> InArea => _area == Everything ? _rows : _rows.Where(r => AreaOf(r) == _area);

    // ------------------------------------------------------------------ the list

    void List()
    {
        var q = Search.Text.Trim();
        var narrowed = q.Length > 0 || _show != "all";
        List<SectionVM> shown;
        if (!narrowed)
        {
            if (!_made.TryGetValue(_area, out shown!)) _made[_area] = shown = Sections(InArea.ToList(), _area);
        }
        else shown = Sections(InArea.Where(r => (q.Length == 0 || r.Matches(q)) && _show switch { "ticked" => r.Ticked, "rec" => r.IsRecommended, "extra" => r.Kind == CustomRowVM.Why.Extra, _ => true }).ToList(), _area);
        Rows.ItemsSource = shown;
        Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = q.Length > 0 ? $"Nothing matches \u201c{q}\u201d here." : _show == "ticked" ? "Nothing is ticked here yet." : _rows.Count == 0 || _show == "all" ? "Everything here is done already." : "Nothing like that is left here.";
        Empty.Action = q.Length > 0 ? "Clear search" : _show != "all" ? "Show all" : "";
        Cards.Visibility = _area == Apps ? Visibility.Collapsed : Visibility.Visible;   // which apps go is up to the person
        Deck.Use(_area, shown, narrowed);
        Count();
    }

    /// <summary>All of it by part of the app; one part by the sections its own page has. What runs once comes last.</summary>
    List<SectionVM> Sections(List<CustomRowVM> rows, string area)
    {
        var list = new List<SectionVM>();
        void Add(string title, string glyph, string about, List<CustomRowVM> own, bool mixed = false)
        {
            if (own.Count == 0) return;
            about = about.TrimEnd('.');
            var lines = own.Select(LineOf).Distinct().ToList();
            var items = new List<object>();
            // what is worth ticking comes first, under a few words that say so; a section with nothing like that needs no words
            var parts = lines.GroupBy(l => mixed ? CustomRowVM.Why.Own : KindOf(l)).OrderBy(g => g.Key).ToList();
            foreach (var g in parts)
            {
                if (!mixed && own[0].App == null && own[0].Setting?.T.OneShot != true && (parts.Count > 1 || g.Key != CustomRowVM.Why.Own))
                    items.Add(new PartHead(g.Key switch { CustomRowVM.Why.Recommended => "Recommended for this PC", CustomRowVM.Why.Extra => "Best extras", CustomRowVM.Why.Careful => "Bigger changes, read these first", _ => "Optional, up to you" }, g.ToList()));
                items.AddRange(g);
            }
            list.Add(new(title, items, glyph, about));
        }

        var settings = rows.Where(r => r.Setting is { T.OneShot: false }).OrderBy(r => PickList.Order(r.Setting!)).ToList();
        void ByTab(IEnumerable<CustomRowVM> some)
        {
            foreach (var g in some.GroupBy(r => PickList.Tab(r.Setting!))) { var (title, glyph, about) = PickList.About(g.Key); Add(title, glyph, about, g.ToList()); }
        }
        void BySection(IEnumerable<CustomRowVM> some)
        {
            foreach (var g in some.GroupBy(r => PickList.Heading(r.Setting!))) { var (glyph, about) = SectionTexts.For(PickList.Tab(g.First().Setting!), g.Key); Add(g.Key, glyph, about, g.ToList()); }
        }
        if (area is Debloat or Look) BySection(settings);
        else
        {
            if (area == Everything)
            {
                // the big ones have a place of their own on top; in their own part of the page they are where they belong
                var big = settings.Where(r => r.IsPopular).OrderBy(r => Recommended.Popular.IndexOf(r.Setting!.T.Id)).ToList();
                Add(MostWanted, "\uE734", "The big ones Apply recommended leaves up to you", big, true);
                settings = settings.Except(big).ToList();
            }
            ByTab(settings.Where(r => AreaOf(r) == Debloat));
            Add("Windows apps", "\uE71D", "Safe to remove. The Microsoft Store can put them back", rows.Where(r => r.App != null).ToList());
            ByTab(settings.Where(r => AreaOf(r) != Debloat));
        }
        Add(PickList.CleanUps, SectionTexts.For("Safe", PickList.CleanUps).Glyph, "What they delete can't be brought back", rows.Where(r => r.Setting?.T.OneShot == true).ToList());
        return list;
    }

    object LineOf(CustomRowVM r) => _choices.TryGetValue(r, out var choice) ? choice : r;
    static CustomRowVM.Why KindOf(object line) => line is CustomChoiceVM c ? c.Kind : ((CustomRowVM)line).Kind;
    static bool TickedOn(object line) => line is CustomChoiceVM c ? c.IsChosen : line is CustomRowVM { Ticked: true };
    /// <summary>The rows on the screen: a drop-down is one, whatever it has to choose from.</summary>
    int Lines(IEnumerable<CustomRowVM> rows) => rows.Select(LineOf).Distinct().Count();
    static IEnumerable<CustomRowVM> Of(SectionVM s) => s.Items.SelectMany(i => i is CustomChoiceVM c ? c.Rows : i is CustomRowVM r ? new List<CustomRowVM> { r } : new());
    /// <summary>For the tests: every row on the page, those inside a drop-down too.</summary>
    internal List<CustomRowVM> CheckLaid => Deck.Sections.Cast<SectionVM>().SelectMany(Of).ToList();

    // ------------------------------------------------------------------ ticking

    void OnTick(CustomRowVM r)
    {
        // two settings for the same thing: the one ticked last counts
        if (r.Ticked && r.Setting != null && _host != null)
        {
            var loses = _rows.Where(o => o != r && o.Ticked && o.Setting != null && _host.Shares(r.Setting, o.Setting)).ToList();
            var was = _many;
            _many = true;
            foreach (var o in loses) o.Ticked = false;
            _many = was;
            // another option of the same drop-down is no news
            loses.RemoveAll(o => o.Choice != null && o.Choice == r.Choice);
            r.Instead = loses.Count > 0 ? $"Takes the place of {Words.Names(loses.Select(o => $"\u201c{o.Title}\u201d"))}, which is unticked now." : "";
        }
        if (!_many) Count();
    }

    void TickAll(IEnumerable<CustomRowVM> rows, bool on)
    {
        _many = true;
        foreach (var r in rows.ToList()) r.Ticked = on;
        _many = false;
        if (_show == "ticked") List(); else Count();
    }

    /// <summary>The button in a section's header: its best ones, or none of it.</summary>
    void OnSectionButton(object sender, RoutedEventArgs e)
    {
        if (!_working && (e.OriginalSource as FrameworkElement)?.DataContext is SectionVM s) TickSection(s);
    }

    internal void CheckSection(SectionVM s) => TickSection(s);
    void TickSection(SectionVM s)
    {
        var best = Of(s).Where(r => r.IsBest).ToList();
        if (best.Any(r => !r.Ticked)) TickAll(best, true); else TickAll(Of(s), false);
    }

    void OnOption(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not CustomOptionVM o) return;
        if (Pop is { } open) open.IsOpen = false;
        if (!_working) o.Parent.Choose(o.Row);
    }
    System.Windows.Controls.Primitives.Popup? Pop;
    void OnPopOpened(object sender, EventArgs e) => Pop = (System.Windows.Controls.Primitives.Popup)sender;

    void OnCard(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        var rows = InArea.Where(r => r.Kind == (sender == RecCard ? CustomRowVM.Why.Recommended : CustomRowVM.Why.Extra)).ToList();
        TickAll(rows, rows.Any(r => !r.Ticked));
    }

    void OnClear(object sender, RoutedEventArgs e) { if (!_working) TickAll(_rows, false); }

    void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (!_working && !e.Handled && ((FrameworkElement)sender).DataContext is CustomRowVM r) r.Ticked = !r.Ticked;
    }

    void Count()
    {
        var ticked = _rows.Where(r => r.Ticked).ToList();
        foreach (var t in _tabs)
        {
            var own = _rows.Where(r => t.Key == Everything || AreaOf(r) == t.Key).ToList();
            var (n, all) = (own.Count(r => r.Ticked), Lines(own));
            t.Figure = all == 0 ? "All done" : n > 0 ? $"{n} of {all} ticked" : $"{all} to pick from";
            t.Refresh();
        }
        foreach (var s in Rows.ItemsSource as List<SectionVM> ?? new())
        {
            var (own, lines) = (Of(s).ToList(), s.Items.Where(i => i is not PartHead).ToList());
            var (n, all) = (own.Count(r => r.Ticked), lines.Count);
            (s.Figure, s.Hot) = (n > 0 ? $"{n} of {all} ticked" : Words.Count(all, own.Any(r => r.App != null) ? "app" : own.Any(r => r.Setting?.T.OneShot == true) ? "clean-up" : "setting"), n > 0);
            var best = own.Where(r => r.IsBest).ToList();
            s.Act = best.Any(r => !r.Ticked) ? best.Count == all ? "Tick all" : "Tick the best" : n > 0 ? "Untick all" : "";
            s.ActTip = best.Any(r => !r.Ticked) ? $"Ticks {(best.Count == all ? "all of these" : "what is recommended here and the best extras")}. Nothing changes until you press Apply." : "";
            foreach (var h in s.Items.OfType<PartHead>()) h.Count = h.Rows.Count(TickedOn) is > 0 and var on ? $"{on} of {h.Rows.Count} ticked" : h.Rows.Count.ToString();
            foreach (var c in s.Items.OfType<CustomChoiceVM>()) c.Refresh();
        }
        Card(RecCard, CustomRowVM.Why.Recommended, "All of these are on already");
        Card(ExtraCard, CustomRowVM.Why.Extra, _area == Debloat ? "Look under Tweaks and Customization" : "You have all of these already");

        var (apps, settings) = (ticked.Count(r => r.App != null), ticked.Count(r => r.App == null));
        Chosen.Figure = ticked.Count.ToString();
        var restart = ticked.Any(r => r.App != null || r.Setting!.T.RestartRequired);
        Chosen.Mark = ticked.Count == 0 ? "" : restart ? "again" : "tick";
        Chosen.Says = ticked.Count == 0 ? "Start with \u201cAll recommended\u201d, or tick what you want." : restart ? "Some of these need a restart to finish." : "None of these needs a restart.";
        var shares = Areas.Skip(1).Select(a => (a.Title, N: ticked.Count(r => AreaOf(r) == a.Key))).Where(x => x.N > 0)
            .Select(x => new ShareLine(x.Title, x.N.ToString(), (double)x.N / ticked.Count)).ToList();
        Chosen.Lines = shares.Count > 1 ? shares : null;   // one line would say the figure again
        ClearBtn.Visibility = ticked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var (says, more) = Noticed.For(ticked.Where(r => r.Setting != null).Select(r => r.Setting!.T.Id).ToList());
        if (apps > 0) says.Insert(0, $"{(apps == 1 ? "1 app is" : $"{apps} apps are")} removed.");
        if (more > 0 && says.Count > 0) says.Add($"And {Words.Count(more, "smaller change")}.");
        NoticeList.ItemsSource = says;
        Notice.Visibility = says.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SaveBtn.IsEnabled = !_working && settings > 0;
        ApplyBtn.Content = ticked.Count == 0 ? "Apply" : $"Apply {ticked.Count}";
        ApplyBtn.IsEnabled = !_working && ticked.Count > 0;
        ApplyBtn.ToolTip = ticked.Count == 0 ? "Tick what you want first"
            : string.Join(", then ", new[] { settings > 0 ? $"applies {Words.Count(settings, "setting")}" : "", apps > 0 ? $"removes {Words.Count(apps, "app")}" : "" }.Where(s => s.Length > 0)) is var does ? char.ToUpper(does[0]) + does[1..] + "." : null;
    }

    void Card(CheckBox card, CustomRowVM.Why kind, string none)
    {
        var own = InArea.Where(r => r.Kind == kind).ToList();
        var n = own.Count(r => r.Ticked);
        card.IsChecked = own.Count == 0 || n == 0 ? false : n == own.Count ? true : null;
        card.IsEnabled = own.Count > 0 && !_working;
        var what = kind == CustomRowVM.Why.Recommended ? $"{own.Count} picked for this PC" : $"{Words.Count(own.Count, "safe setting")} most people like";
        var says = own.Count == 0 ? none : n > 0 ? $"{n} of {own.Count} ticked" : what;
        card.Tag = says;
        System.Windows.Automation.AutomationProperties.SetHelpText(card, says);
    }

    // ------------------------------------------------------------------ search, filter, apply, save

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        List();
        PageList.ScrollToTop();
    }

    void OnShow(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not string show || show == _show) return;
        _show = show;
        List();
        PageList.ScrollToTop();
    }

    void OnEmptyAct(object sender, RoutedEventArgs e)
    {
        if (Search.Text.Length > 0) { Search.Text = ""; return; }
        ShowAll.IsChecked = true;
        _show = "all";
        List();
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        if (_host?.Save(_rows.Where(r => r.Ticked && r.Setting != null).Select(r => r.Setting!).ToList()) is { } says) SavedText.Text = says;
        SavedText.Visibility = SavedText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    async void OnApply(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working) return;
        var ticked = _rows.Where(r => r.Ticked).ToList();
        if (ticked.Count == 0) return;
        _working = true;
        Count();
        try { await _host.Apply(ticked.Where(r => r.Setting != null).Select(r => r.Setting!).ToList(), ticked.Where(r => r.App != null).Select(r => r.App!).ToList()); }
        finally { _working = false; Count(); }
    }

    /// <summary>For the pictures: both cards ticked, or a few by hand.</summary>
    internal void ShowExample(string which)
    {
        TickAll(_rows, false);
        if (which == "wanted") { Deck.CloseAll(); if (Deck.Sections[0] is SectionVM top) { ((ISection)top).Open = true; foreach (var r in Of(top).Take(2)) r.Ticked = true; } }
        else if (which is "ticked" or "fresh") TickAll(_rows.Where(r => r.IsBest), true);
        else if (which == "all") Deck.OpenAll();
        else { Open(which); TickAll(InArea.Take(3).Concat(InArea.Where(r => r.Warn.Length > 0).Take(1)), true); }
    }
}
