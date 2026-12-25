using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One finding on the PC Health page, with its fix.</summary>
public sealed class HealthRowVM
{
    public required Found Found { get; init; }
    /// <summary>Which check it came from, so only that one runs again after a fix.</summary>
    public int Part { get; init; }
    public string Title => Found.Title;
    public string Sub { get; init; } = "";
    public bool HasSub => Sub.Length > 0;
    public string Glyph => Found.Level switch { FoundLevel.Problem => "warn", FoundLevel.Good => "tick", _ => "info" };
    /// <summary>"Fix" where TrapShack can do something about it; the name of the Windows tool where only that can.</summary>
    public string Button => Found.Do is not { } fix ? "" : IsProblem && fix.Kind != FixKind.Open ? "Fix" : fix.Label;
    public string? ButtonTip => Found.Do is not { } fix ? null : fix.Kind switch
    {
        FixKind.Tool => "Runs " + (UtilityCatalog.Tools.FirstOrDefault(t => t.Id == fix.Target)?.Title ?? "the repair") + ", then checks this again",
        FixKind.Games => "Sets them to High performance, after a registry backup",
        FixKind.Page => "Opens the page that can fix this. It's checked again when you come back",
        _ => "Opens Windows' own tool. It's checked again when you come back",
    };
    bool IsProblem => Found.Level == FoundLevel.Problem;
    public bool HasFix => Found.Do != null && IsProblem;
    public bool HasStep => Found.Do != null && Found.Level is FoundLevel.Note or FoundLevel.Unknown;
    /// <summary>A problem from Windows' log can be marked as solved; a note can be hidden. Anything else stays until it is really gone.</summary>
    public string Second => Found.Level is FoundLevel.Problem or FoundLevel.Note && Found.Logged ? "Solved" : Found.Level == FoundLevel.Note ? "Hide" : "";
    public string SecondTip => Second == "Solved" ? "It comes back here if it happens again" : "Don't show this note again";
    public bool HasSecond => Second.Length > 0;
}

/// <summary>One line of the health history.</summary>
public sealed class PastRowVM : Notify
{
    /// <param name="settings">The settings switched on together, with where each stands now. Empty when the line isn't about settings.</param>
    public PastRowVM(Past p, List<PastSetting>? settings = null)
    {
        At = p.At; Settings = settings ?? new();
        Still = Settings.Count == 0 ? "" : StillOn.Count == 0 ? "None of these can be undone here any more"
              : StillOn.Count == Settings.Count ? Settings.Count == 1 ? "Still on" : $"All {Settings.Count} are still on" : $"{StillOn.Count} of {Settings.Count} can still be undone";
        Title = p.Title; Sub = p.Detail ?? ""; Before = p.Before ?? ""; Time = p.DayOnly ? "" : p.At.ToString("t");
        Glyph = p.Kind switch { PastKind.Problem => "warn", PastKind.Solved => "tick", PastKind.Update => "windows", PastKind.Driver => "chip", PastKind.Program => "apps", _ => "\uE945" };
    }
    public string Title { get; }
    public string Sub { get; }
    public string Before { get; }
    public string Time { get; }
    public string Glyph { get; }
    public bool HasSub => Sub.Length > 0;
    public bool HasBefore => Before.Length > 0;

    public DateTime At { get; }
    public List<PastSetting> Settings { get; }
    public List<string> StillOn => Settings.Where(s => s.CanUndo).Select(s => s.Id).ToList();
    public string Still { get; }
    public bool CanOpen => Settings.Count > 0;
    public bool CanUndo => Settings.Any(s => s.CanUndo);
    public string UndoText => Settings.Count == 1 ? "Undo this" : "Undo these";
    bool _open;
    public bool Open { get => _open; set => Set(ref _open, value); }
}

/// <summary>One setting of a history line, and how it stands now.</summary>
public sealed record PastSetting(string Id, string Title, string State, bool CanUndo);

public sealed record HealthSectionVM(string Title, List<object> Items);

/// <summary>PC Health: one score, what is wrong with a fix beside it, and the history of what changed before a problem.</summary>
public partial class HealthPage : UserControl
{
    const string Now = "now", History = "history";

    IPageHost? _host;
    string _view = Now;
    bool _building, _checking;
    readonly Dictionary<int, List<Found>> _found = new();
    readonly HashSet<int> _again = new();        // checks to repeat when you come back from fixing something
    readonly HashSet<string> _tried = new();     // problems a repair ran for
    string? _news;                               // what the last fix achieved
    List<Past>? _past;
    List<string> _unread = new();
    bool _readingPast;

    /// <summary>The score changed: the page's tab follows.</summary>
    public event Action? Scored;

    public HealthPage() => InitializeComponent();

    public void Init(IPageHost host)
    {
        _host = host;
        ShowRail();
        Show();
        // back from a Windows tool: look again at what you went to fix
        host.Win.Activated += (_, _) => { if (IsVisible && _again.Count > 0) _ = LoadAsync(); };
    }

    DiagnosisPart[] Parts => PcDiagnosis.Build(key => Age.Past(_host!.Cfg.HealthSolved.GetValueOrDefault(key, DateTime.MinValue)));

    // ------------------------------------------------------------------ checking

    /// <summary>Checks when it is needed: the first time, after ten minutes, and what you just went to fix.</summary>
    public async Task LoadAsync()
    {
        if (_host == null || _checking) return;
        if (MainWindow.CheckMode) { ShowExample(_view); return; }
        if (_found.Count == 0 || _host.Cfg.HealthAt is not { } at || Age.Over(at, TimeSpan.FromMinutes(10))) await CheckAsync(null);
        else if (_again.Count > 0) await CheckAsync(_again.ToList());
    }

    async Task CheckAsync(List<int>? only)
    {
        if (_checking || _host == null) return;
        _checking = true; CheckBtn.IsEnabled = false;
        var parts = Parts;
        var todo = only ?? Enumerable.Range(0, parts.Length).ToList();
        if (only == null) { _news = null; _tried.Clear(); }
        _again.Clear();
        try
        {
            var firstTime = _found.Count == 0;
            foreach (var (i, n) in todo.Select((i, n) => (i, n)))
            {
                if (_view == Now)
                {
                    if (firstTime) { Loading.Visibility = Visibility.Visible; Sections.ItemsSource = null; PaneTitle.Text = "Checking this PC"; ScorePill.Visibility = Visibility.Collapsed; Mark.Level = (double)n / todo.Count; }
                    PaneDesc.Text = $"Looking at: {parts[i].Name.ToLowerInvariant()}";
                }
                _found[i] = await Task.Run(() => parts[i].Run(CancellationToken.None));
            }
            Remember(only == null);
        }
        catch (Exception ex) { Log.Error("PC Health: " + ex); }
        finally { _checking = false; CheckBtn.IsEnabled = true; Loading.Visibility = Visibility.Collapsed; }
        Show();
    }

    IEnumerable<(int Part, Found Found)> Visible => _found.OrderBy(p => p.Key).SelectMany(p => p.Value.Select(f => (p.Key, f)))
        .Where(x => !(x.f.Level == FoundLevel.Note && _host!.Cfg.HealthIgnored.Contains(x.f.Key)));

    /// <summary>Saves the score, and writes into the history which problems are new and which are gone.</summary>
    void Remember(bool full)
    {
        var cfg = _host!.Cfg;
        var all = Visible.Select(x => x.Found).ToList();
        // what comes from Windows' log is in the history by itself
        var open = all.Where(f => f.Level == FoundLevel.Problem && !f.Logged).GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.First().Title);
        var unsure = all.Any(f => f.Level == FoundLevel.Unknown);
        foreach (var (key, title) in open.Where(o => !cfg.HealthOpen.ContainsKey(o.Key)))
            Journal.Add(Journal.Problem, title, "Found by PC Health.", cfg.HealthAt == null ? null : key);   // without a check before, when it began isn't known
        foreach (var (key, title) in cfg.HealthOpen.Where(o => !open.ContainsKey(o.Key)).ToList())
        {
            if (unsure) open[key] = title;   // it may only be missing because Windows didn't answer
            else Journal.Add(Journal.Solved, "No longer a problem: " + title, null, key);
        }
        cfg.HealthOpen = open;
        cfg.HealthScore = Health.Score(all);
        if (full) cfg.HealthAt = DateTime.Now;
        // marks from long ago no longer matter: the log only goes back 90 days
        foreach (var old in cfg.HealthSolved.Where(s => s.Value < DateTime.Now.AddDays(-91)).Select(s => s.Key).ToList()) cfg.HealthSolved.Remove(old);
        cfg.Save();
        _past = null;
        Scored?.Invoke();
    }

    async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (_view == History) { _past = null; await ShowHistoryAsync(); return; }
        await CheckAsync(null);
    }

    // ------------------------------------------------------------------ fixing

    async void OnFix(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy || _checking || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not HealthRowVM { Found: { Do: { } fix } f } row) return;
        switch (fix.Kind)
        {
            case FixKind.Games:
                await FpsPage.FixGamesAsync(_host);
                await CheckAsync(new() { row.Part });
                return;
            case FixKind.Page:
                _again.Add(row.Part);
                _host.GoTo(fix.Target);
                return;
            case FixKind.Open:
                if (CommandRunner.Open(fix.Target)) _again.Add(row.Part);
                else Dialogs.Info(_host.Win, f.Title, "Windows couldn't open this. " + f.Fix);
                return;
        }
        var worked = await _host.RunTool(fix.Target);
        if (worked == null) { _again.Add(row.Part); return; }   // stopped, declined, or it opened a window of its own
        _tried.Add(f.Key);
        if (worked == true && f.Logged) { _host.Cfg.HealthSolved[f.Key] = DateTime.Now; _host.Cfg.Save(); }
        await CheckAsync(new() { row.Part });
        var gone = Visible.All(x => x.Found.Key != f.Key) && !_found[row.Part].Any(x => x.Level == FoundLevel.Unknown);
        if (gone && f.Logged) Journal.Add(Journal.Solved, "Repaired: " + f.Title, null, f.Key);
        _news = gone ? (f.Logged ? "Repaired. It comes back here if it happens again: " : "Fixed: ") + f.Title : "Not fixed yet: " + f.Title;
        Show();
    }

    void OnSecond(object sender, RoutedEventArgs e)
    {
        if (_host == null || _checking || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not HealthRowVM row) return;
        var cfg = _host.Cfg;
        if (row.Second == "Solved")
        {
            cfg.HealthSolved[row.Found.Key] = DateTime.Now;
            cfg.Save();
            Journal.Add(Journal.Solved, "Marked as solved: " + row.Title, null, row.Found.Key);
            _ = CheckAsync(new() { row.Part });
            return;
        }
        if (!cfg.HealthIgnored.Contains(row.Found.Key)) cfg.HealthIgnored.Add(row.Found.Key);
        Remember(false);
        Show();
    }

    void OnShowHidden(object sender, RoutedEventArgs e)
    {
        if (_host == null || _checking) return;
        _host.Cfg.HealthIgnored.Clear();
        Remember(false);
        Show();
    }

    // ------------------------------------------------------------------ showing

    void ShowRail()
    {
        _building = true;
        Rail.ItemsSource = new List<RailVM>
        {
            new() { Key = Now, Title = "Health", Glyph = "\uEA18", Selected = _view == Now },
            new() { Key = History, Title = "History", Glyph = "\uE81C", Selected = _view == History },
        };
        _building = false;
    }

    public void OpenHistory()
    {
        _view = History;
        ShowRail();
        if (MainWindow.CheckMode) ShowExample(_view); else Show();
    }

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r || r.Key == _view) return;
        _view = r.Key;
        if (MainWindow.CheckMode) ShowExample(_view); else Show();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    void Show()
    {
        if (_host == null) return;
        if (_view == History) { _ = ShowHistoryAsync(); return; }
        Empty.Visibility = Visibility.Collapsed;
        var hidden = _found.Values.SelectMany(f => f).Count(f => f.Level == FoundLevel.Note && _host.Cfg.HealthIgnored.Contains(f.Key));
        if (_found.Count > 0) ShowFound(Visible.ToList(), hidden, _host.Cfg.HealthAt);
        else { PaneTitle.Text = "Not checked yet"; PaneDesc.Text = "Takes a few seconds and changes nothing."; ScorePill.Visibility = Visibility.Collapsed; Mark.Level = -1; Mark.Glyph = "\uEA18"; Sections.ItemsSource = null; HiddenLine.Visibility = Visibility.Collapsed; }
        if (_checking && _found.Count == 0) Loading.Visibility = Visibility.Visible;
        Foot.Text = $"The score starts at 100. A problem takes off {Health.ProblemCost}, one that can lose your files {Health.SeriousCost}, and a note {Health.NoteCost}. " +
                    "It comes from what Windows and your hardware report, going back 30 days. For a deeper look at Windows' own files, run Diagnose my PC under Repair tools.";
    }

    void ShowFound(List<(int Part, Found Found)> all, int hidden, DateTime? at)
    {
        var found = all.Select(x => x.Found).ToList();
        var score = Health.Score(found);
        Mark.Glyph = "\uEA18"; Mark.Level = score / 100.0;
        PaneTitle.Text = Health.Word(found);
        var problems = found.Count(f => f.Level == FoundLevel.Problem);
        var notes = found.Count(f => f.Level == FoundLevel.Note);
        PaneDesc.Text = _news ?? (problems == 0 && notes == 0 ? "Nothing needs your attention"
            : string.Join(" and ", new[] { problems > 0 ? Words.Count(problems, "problem") : null, notes > 0 ? Words.Count(notes, "note") : null }.Where(x => x != null))) +
            (at is { } t ? $". Checked {Words.Day(t)}" : "");
        ScorePill.Visibility = Visibility.Visible; ScorePill.Tag = problems == 0 ? "tick" : "list";
        ScoreText.Text = $"{score} of 100";

        var order = Health.Sort(found);
        object Row(Found f)
        {
            var still = _tried.Contains(f.Key) && f.Level == FoundLevel.Problem ? "Still there after the repair. " : "";
            return new HealthRowVM { Found = f, Part = all.First(x => ReferenceEquals(x.Found, f)).Part, Sub = still + string.Join(" ", new[] { f.Detail, f.Fix }.Where(x => !string.IsNullOrEmpty(x))) };
        }
        var sections = new List<HealthSectionVM>();
        void Section(string title, FoundLevel level)
        {
            var rows = order.Where(f => f.Level == level).Select(Row).ToList();
            if (rows.Count > 0) sections.Add(new(title, rows));
        }
        Section("Needs fixing", FoundLevel.Problem);
        Section("Worth knowing", FoundLevel.Note);
        Section("Couldn't be checked", FoundLevel.Unknown);
        // what is fine takes one row, however much of it there is
        var good = order.Where(f => f.Level == FoundLevel.Good).ToList();
        if (good.Count > 0)
            sections.Add(new("In good shape", new() { new HealthRowVM { Found = Found.Good($"{good.Count} of {Math.Max(good.Count, _found.Count)} checks found nothing wrong"), Sub = string.Join(". ", good.Select(f => f.Title)) + "." } }));
        Sections.ItemsSource = sections;
        HiddenLine.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        HiddenText.Text = hidden == 1 ? "1 note is hidden" : $"{hidden} notes are hidden";
    }

    async Task ShowHistoryAsync()
    {
        HiddenLine.Visibility = ScorePill.Visibility = Visibility.Collapsed;
        Mark.Glyph = "\uE81C"; Mark.Level = -1;
        PaneTitle.Text = "Health history";
        PaneDesc.Text = "Problems and changes side by side, from the last 30 days";
        Foot.Text = "From Windows' own logs and what TrapShack did. A change shortly before a problem is a good place to look first, but it isn't proof.";
        if (_past == null)
        {
            Sections.ItemsSource = null; Empty.Visibility = Visibility.Collapsed; Loading.Visibility = Visibility.Visible;
            if (_readingPast) return;
            _readingPast = true;
            try { _past = await Task.Run(() => HealthHistory.Read(out _unread)); }
            finally { _readingPast = false; }
        }
        if (_view != History) return;   // you went back meanwhile
        Loading.Visibility = Visibility.Collapsed;
        ShowPast(_past, _unread);
    }

    DateTime _openAt;   // the line you had open, so it is still open after undoing it

    List<PastSetting> SettingsOf(Past p)
    {
        if (p.Ids is not { Count: > 0 } ids || _host == null) return new();
        var all = _host.AllSettings.ToDictionary(v => v.T.Id);
        return ids.Distinct().Where(all.ContainsKey).Select(id => all[id]).Select(v => new PastSetting(v.T.Id, v.T.Title,
            !v.IsOn ? "Off now" : v.T.StoreRestore ? "Removed an app" : _host.CanUndo(v) ? "On" : "On, can't be undone here", _host.CanUndo(v))).ToList();
    }

    void OnPastClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is PastRowVM { CanOpen: true } row) row.Open = !row.Open;
    }

    async void OnUndoPast(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not PastRowVM { CanUndo: true } row || _host == null || _host.Busy) return;
        var ids = row.StillOn;
        await _host.UndoAsync(ids);
        if (_host.AllSettings.Where(v => ids.Contains(v.T.Id)).All(_host.CanUndo)) return;   // you changed your mind
        _openAt = row.At; _past = null;
        if (_view == History) await ShowHistoryAsync();
    }

    void ShowPast(List<Past> past, List<string> unread, Func<Past, List<PastSetting>?>? settings = null)
    {
        Sections.ItemsSource = past.GroupBy(p => p.At.Date).Select(g => new HealthSectionVM(Day(g.Key), g.Select(p => (object)new PastRowVM(p, settings?.Invoke(p) ?? SettingsOf(p)) { Open = p.At == _openAt }).ToList())).ToList();
        var problems = past.Count(p => p.Kind == PastKind.Problem);
        PaneDesc.Text = $"{(problems == 0 ? "No problems" : Words.Count(problems, "problem"))} and {Words.Count(past.Count(p => p.Kind is not (PastKind.Problem or PastKind.Solved)), "change")} in the last 30 days" +
                        (unread.Count > 0 ? $". Couldn't read: {string.Join(", ", unread)}" : "");
        Empty.Text = "Nothing was recorded in the last 30 days.";
        Empty.Visibility = past.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    static string Day(DateTime d) => d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(-1) ? "Yesterday" : d.ToString("dddd, d MMMM");

    // ------------------------------------------------------------------ for the pictures

    /// <summary>Made-up findings, so a picture of the page never shows anything from a real PC.</summary>
    internal void ShowExample(string view)
    {
        _view = view; ShowRail();
        Loading.Visibility = Empty.Visibility = Visibility.Collapsed;
        if (view == History)
        {
            var d = DateTime.Today;
            _openAt = d.AddDays(-2).AddHours(11);
            Mark.Glyph = "\uE81C"; Mark.Level = -1; ScorePill.Visibility = HiddenLine.Visibility = Visibility.Collapsed; PaneTitle.Text = "Health history";
            ShowPast(HealthHistory.Arrange(new Past[]
            {
                new(d.AddHours(9.2), PastKind.Solved, "x", "No longer a problem: Network controller isn't working (code 28)"),
                new(d.AddDays(-1).AddHours(20.4), PastKind.Problem, "stop", "Blue screen twice (code 0x116)", "This usually points at the graphics card or its driver."),
                new(d.AddDays(-1).AddHours(18), PastKind.Driver, "d", "NVIDIA driver changed", "NVIDIA GeForce RTX 5070 Ti: 32.0.16.1047 to 32.0.16.1062"),
                new(d.AddDays(-2).AddHours(11), PastKind.TrapShack, "t", "TrapShack turned on 6 settings", "Turn off background recording, Turn off tips and 4 more"),
                new(d.AddDays(-2), PastKind.Program, "p", "3 programs installed or updated", "7-Zip, Git, PowerShell", true),
                new(d.AddDays(-9).AddHours(8), PastKind.Update, "u", "Windows Update: KB5137299"),
            }, d.AddDays(-30)), new(), p => p.Key != "t" ? null : new()
            {
                new("a", "Turn off background recording", "On", true), new("b", "Turn off tips", "On", true), new("c", "Show file extensions", "Off now", false),
                new("d", "Turn off the advertising ID", "On", true), new("e", "Turn off activity history", "On", true), new("f", "Turn off mouse acceleration", "On", true),
            });
            Foot.Text = "From Windows' own logs and what TrapShack did. A change shortly before a problem is a good place to look first, but it isn't proof.";
            return;
        }
        Show();
        var list = new List<Found>();
        list.AddRange(PcDiagnosis.Devices(new() { ("Network controller", 28) }));
        list.AddRange(PcDiagnosis.Crashes(new() { new(1001, DateTime.Now.AddDays(-1), new() { "0x00000116 (0x0)" }) }, new(), new(), new()));
        list.AddRange(PcDiagnosis.Space(new() { ("C:", 17L << 30, 900L << 30) }, "C:"));
        list.AddRange(FullSpeed.Screens(new() { new("x", 2560, 1440, 60, 165) }, false)!);
        list.AddRange(new[] { "Both drives report good health", "No hardware errors in the last 30 days", "No failed updates", "The services Windows needs are running", "No harmful tweaks from other tools", "Antivirus and firewall are on", "Windows' own files are healthy" }.Select(Found.Good));
        for (var i = 0; i < 11; i++) _found[i] = new();
        ShowFound(list.Select(f => (0, f)).ToList(), 1, DateTime.Now);
        _found.Clear();
    }
}
