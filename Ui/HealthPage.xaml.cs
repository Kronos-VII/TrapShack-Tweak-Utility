using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>A finding shown as one line: what it means and what to do open underneath.</summary>
public abstract class FindingRow : DetailRow
{
    protected Details About(string title, string measured, string button) => new(title, Line, new("Measured", measured), new(MeansTitle, Means), new("What to do", Steps), new("The button", button));

    public string Line { get; init; } = "";
    public string Means { get; init; } = "";
    public string Steps { get; init; } = "";
    public string MeansTitle { get; init; } = "Good to know";
    public bool HasLine => Line.Length > 0;
    public bool HasMeans => Means.Length > 0;
    public bool HasSteps => Steps.Length > 0;
    /// <summary>There is more to read than the line says, or something else to choose.</summary>
    public bool CanOpen => HasMeans || HasSteps || HasMore;
    protected virtual bool HasMore => false;
    bool _open;
    public bool Open { get => _open; set => Set(ref _open, value); }
}

/// <summary>One finding on the PC Health page, with its fix.</summary>
public sealed class HealthRowVM : FindingRow, IFindable
{
    string IFindable.Words => $"{Title} {Line} {Means} {Steps}";
    public override Details Details => About(Title, "", ButtonTip is { } tip && Found.Level != FoundLevel.Good ? tip + "." : "");
    public required Found Found { get; init; }
    /// <summary>Which check it came from, so only that one runs again after a fix.</summary>
    public int Part { get; init; }
    public string Title => Found.Title;
    /// <summary>What it takes off the score.</summary>
    public int Cost { get; init; }
    public bool HasCost => Cost > 0;
    public string CostText => $"\u2212{Words.Count(Cost, "point")}";
    protected override bool HasMore => HasSecond;
    /// <summary>The part of the PC it is about.</summary>
    public string Glyph { get; init; } = "info";
    /// <summary>"Fix" only where the button puts it right itself. One that leads somewhere says where.</summary>
    public string Button => Found.Do is not { } fix ? "" : fix.Kind == FixKind.Games ? "Fix"
        : fix.Kind == FixKind.Tool && UtilityCatalog.Tools.FirstOrDefault(t => t.Id == fix.Target) is { } tool ? UtilityCatalog.ButtonFor(tool) : fix.Label;
    public string? ButtonTip => Found.Do is not { } fix ? null : fix.Kind switch
    {
        FixKind.Tool => "Runs " + (UtilityCatalog.Tools.FirstOrDefault(t => t.Id == fix.Target)?.Title ?? "the repair") + ", then checks this again",
        FixKind.Games => "Sets them to High performance, after a registry backup",
        FixKind.Page => "Opens the page that can fix this. It's checked again when you come back",
        _ => "Opens Windows' own tool. It's checked again when you come back",
    };
    bool IsProblem => Found.Level == FoundLevel.Problem;
    public bool HasFix => Found.Do != null && IsProblem && Button == "Fix";
    public bool HasStep => Found.Do != null && Found.Level != FoundLevel.Good && !HasFix;
    /// <summary>A problem from Windows' log can be marked as solved; a note can be hidden. Anything else stays until it is really gone.</summary>
    public string Second => Found.Level is FoundLevel.Problem or FoundLevel.Note && Found.Logged ? "Solved" : Found.Level == FoundLevel.Note ? "Hide" : "";
    public string SecondText => Second == "Solved" ? "Mark as solved" : "Hide this note";
    public string SecondTip => Second == "Solved" ? "It comes back here if it happens again" : "Don't show this note again";
    public bool HasSecond => Second.Length > 0;
}

/// <summary>One line of the health history.</summary>
public sealed class PastRowVM : DetailRow, IFindable
{
    public override Details Details => new(Title, Sub, new("When", At.ToString("dddd d MMMM") + (Time.Length > 0 ? ", " + Time : "")), new("Before it", Before),
        new("Settings", Still, false, Settings.Select(s => s.Title).ToList()));

    string IFindable.Words => $"{Title} {Sub} {Before} {string.Join(" ", Settings.Select(s => s.Title))}";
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

/// <summary>PC Health: one score, what is wrong with a fix beside it, and the history of what changed before a problem.</summary>
public partial class HealthPage : UserControl, ISectionPage
{
    IPageHost? _host;
    bool _checking;
    readonly Dictionary<int, List<Found>> _found = new();
    readonly HashSet<int> _again = new();        // checks to repeat when you come back from fixing something
    readonly HashSet<string> _tried = new();     // problems a repair ran for
    string? _news;                               // what the last fix achieved
    List<Past>? _past;
    List<string> _unread = new();
    bool _readingPast;

    /// <summary>The score changed: the page's tab follows.</summary>
    public event Action? Scored;

    public SectionDeck Deck { get; }

    public HealthPage()
    {
        InitializeComponent();
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
        foreach (var s in new[] { SecFix, SecNotes, SecUnsure, SecGood, SecHistory }) s.Has = false;
        SecHistory.Figure = "Last 30 days";
        Deck.Keep(Search, SearchHint, NoneFound, SecFix, SecNotes, SecUnsure, SecGood, SecHistory);
        // Windows' logs are read once someone wants to see them, or searches the page
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Section.OpenProperty, typeof(Section)).AddValueChanged(SecHistory, (_, _) => { if (SecHistory.Open) _ = ReadPastAsync(); });
        Search.GotKeyboardFocus += (_, _) => _ = ReadPastAsync();
    }

    public void FocusSearch() => Search.Focus();

    public void Init(IPageHost host)
    {
        _host = host;
        Show();
        // back from a Windows tool: look again at what you went to fix
        host.Win.Activated += (_, _) => { if (IsVisible) _ = LoadAsync(); };
    }

    DiagnosisPart[] Parts => PcDiagnosis.Build(key => Age.Past(_host!.Cfg.HealthSolved.GetValueOrDefault(key, DateTime.MinValue)));

    // ------------------------------------------------------------------ checking

    readonly Dictionary<int, DateTime> _lookedAt = new();
    Task _running = Task.CompletedTask;
    bool _quiet;   // only looking again whether something is fixed by now: the page stays usable

    /// <summary>Checks when it is needed: everything the first time and after ten minutes, and otherwise whether what it found is still there.</summary>
    public async Task LoadAsync()
    {
        if (_host == null || _checking) return;
        if (MainWindow.CheckMode) { ShowExample(); return; }
        if (_found.Count == 0 || _host.Cfg.HealthAt is not { } at || Age.Over(at, TimeSpan.FromMinutes(10))) await CheckAsync(null, quiet: _found.Count > 0);
        else if (_again.Count > 0) await CheckAsync(_again.ToList());
        else if (_found.Where(p => p.Value.Any(f => f.Level != FoundLevel.Good) && Age.Over(_lookedAt.GetValueOrDefault(p.Key), TimeSpan.FromSeconds(20))).Select(p => p.Key).Order().ToList() is { Count: > 0 } open)
            await CheckAsync(open, quiet: true);
    }

    Task CheckAsync(List<int>? only, bool quiet = false) => _checking || _host == null ? Task.CompletedTask : _running = RunAsync(only, quiet);

    async Task RunAsync(List<int>? only, bool quiet)
    {
        _checking = true; _quiet = quiet; CheckBtn.IsEnabled = false;
        var parts = Parts;
        var todo = only ?? Enumerable.Range(0, parts.Length).ToList();
        if (only == null) { _news = null; _tried.Clear(); }
        _again.Clear();
        try
        {
            var firstTime = _found.Count == 0;
            if (!quiet && firstTime) Loading.Visibility = Visibility.Visible;
            // each part asks Windows something else, so a few are looked at side by side
            using var few = new SemaphoreSlim(4);
            var left = todo.ToList();
            void Say()
            {
                if (!quiet && left.Count > 0) StateLine.Text = $"Looking at {parts[left[0]].Name.ToLowerInvariant()}, {todo.Count - left.Count + 1} of {todo.Count}";
            }
            Say();
            await Task.WhenAll(todo.Select(async i =>
            {
                await few.WaitAsync();
                List<Found> found;
                try { found = await Task.Run(() => parts[i].Run(CancellationToken.None)); }
                finally { few.Release(); }
                _found[i] = found;
                _lookedAt[i] = DateTime.Now;
                left.Remove(i);
                Say();
            }));
            Remember(only == null);
        }
        catch (Exception ex) { Log.Error("PC Health: " + ex); }
        finally { _checking = false; CheckBtn.IsEnabled = true; Loading.Visibility = Visibility.Collapsed; }
        Show();
        if (SecHistory.Open) await ReadPastAsync();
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
        _past = null;
        await CheckAsync(null);
    }

    // ------------------------------------------------------------------ fixing

    async void OnFix(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy || _checking && !_quiet || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not HealthRowVM { Found: { Do: { } fix } f } row) return;
        // clicking into the window also looks again; the click still counts. Only opening something needs no waiting
        if (_checking && fix.Kind is not (FixKind.Page or FixKind.Open)) await _running;
        if (_host.Busy || _checking && !_quiet) return;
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
        var (closes, said) = Health.AfterTool(f.Key, fix.Target);
        if (worked == true && f.Logged && !closes) { _news = said; await CheckAsync(new() { row.Part }); return; }
        _tried.Add(f.Key);
        if (worked == true && f.Logged) { _host.Cfg.HealthSolved[f.Key] = DateTime.Now; _host.Cfg.Save(); }
        await CheckAsync(new() { row.Part });
        var gone = Visible.All(x => x.Found.Key != f.Key) && !_found[row.Part].Any(x => x.Level == FoundLevel.Unknown);
        if (gone && f.Logged) Journal.Add(Journal.Solved, $"{said}: {f.Title}", null, f.Key);
        _news = gone ? (f.Logged ? said + ". It comes back here if it happens again: " : "Fixed: ") + f.Title : "Not fixed yet: " + f.Title;
        Show();
    }

    async void OnSecond(object sender, RoutedEventArgs e)
    {
        if (_host == null || _checking && !_quiet || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not HealthRowVM row) return;
        if (_checking) await _running;
        if (_checking) return;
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

    /// <summary>Something else in the app leads to the history.</summary>
    public void OpenHistory()
    {
        if (MainWindow.CheckMode) ShowExample();
        SecHistory.Has = true;
        Deck.Fit();
        Deck.GoTo(nameof(SecHistory));
    }

    static string GlyphOf(string part) => part switch
    {
        "Drives" or "Free space" => "drive", "Crashes" => "monitor", "Hardware errors" or "Devices and drivers" => "chip", "Full speed" => "\uEC4A", "Windows Update" => "update",
        "Windows services" => "\uE713", "Harmful tweaks" => "wrench", "Protection" => "shield", "Windows image" => "start", _ => "\uE945",
    };

    void Show()
    {
        if (_host == null) return;
        if (_found.Count == 0)
        {
            StateLine.Text = _checking ? "Checking this PC" : "Not checked yet";
            if (_checking) Loading.Visibility = Visibility.Visible;
            return;
        }
        var hidden = _found.Values.SelectMany(f => f).Count(f => f.Level == FoundLevel.Note && _host.Cfg.HealthIgnored.Contains(f.Key));
        ShowFound(Visible.ToList(), hidden, _host.Cfg.HealthAt);
    }

    string _looks = "";

    void ShowFound(List<(int Part, Found Found)> all, int hidden, DateTime? at)
    {
        var found = all.Select(x => x.Found).ToList();
        var parts = Parts;
        // what the last fix did comes first; then how the PC is, the score and when it was checked
        StateLine.Text = (_news ?? Health.Word(found)) + ".";   // the score and when it was read are on the cards under it
        StateLine.ToolTip = $"The score starts at 100. A problem takes off {Health.ProblemCost}, one that can lose your files {Health.SeriousCost}, and a note {Health.NoteCost}. It looks at what Windows and your hardware reported in the last 30 days.";

        var order = Health.Sort(found);
        var costs = Health.Costs(order);
        HealthRowVM Row(Found f)
        {
            var still = _tried.Contains(f.Key) && f.Level == FoundLevel.Problem ? "Still there after the repair. " : "";
            var part = all.First(x => ReferenceEquals(x.Found, f)).Part;
            return new() { Found = f, Part = part, Glyph = GlyphOf(part < parts.Length ? parts[part].Name : ""), Cost = costs[f], Line = still + f.Line, Means = f.Rest, Steps = f.Steps };
        }
        var groups = new[] { (SecFix, FixList, FoundLevel.Problem), (SecNotes, NoteList, FoundLevel.Note), (SecUnsure, UnsureList, FoundLevel.Unknown), (SecGood, GoodList, FoundLevel.Good) }
            .Select(g => (Section: g.Item1, List: g.Item2, Rows: order.Where(f => f.Level == g.Item3).Select(Row).ToList())).ToList();
        var looks = string.Join("\n", groups.SelectMany(g => g.Rows.Select(r => $"{g.Section.Title}|{r.Found.Key}|{r.Title}|{r.Cost}|{r.Line}|{r.Means}|{r.Steps}")));
        foreach (var (section, list, rows) in groups)
        {
            if (looks != _looks || list.ItemsSource == null) list.ItemsSource = rows;   // nothing new: the rows aren't made again
            section.Has = rows.Count > 0;
        }
        _looks = looks;
        var (fix, notes) = (groups[0].Rows.Count, groups[1].Rows.Count);
        (SecFix.Figure, SecFix.Hot) = ($"{fix} to fix", true);
        SecNotes.Figure = notes > 0 ? Words.Count(notes, "note") : $"{hidden} hidden";
        SecNotes.Has = notes + hidden > 0;
        SecUnsure.Figure = Words.Count(groups[2].Rows.Count, "check");
        SecGood.Figure = Words.Count(groups[3].Rows.Count, "check");
        var score = Health.Score(found);
        (StatScore.Figure, StatScore.Says) = ($"{score} / 100", at is { } day ? "Checked " + Words.Day(day) : "Checked just now");
        (StatFix.Figure, StatFix.Says) = (fix.ToString(), fix == 0 ? "No problems found" : "Each one has a next step");
        (StatNotes.Figure, StatNotes.Says) = (notes.ToString(), hidden > 0 ? $"{hidden} hidden" : notes == 0 ? "Nothing to note" : "Not broken");
        (StatGood.Figure, StatGood.Says) = (groups[3].Rows.Count.ToString(), groups[2].Rows.Count is > 0 and var unsure ? $"{unsure} couldn't be checked" : "Checks in good shape");
        ScoreNote.Text = StateLine.ToolTip as string ?? "";
        HiddenLine.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        HiddenText.Text = hidden == 1 ? "1 note is hidden" : $"{hidden} notes are hidden";
        SecHistory.Has = true;
        Deck.Fit();
    }

    /// <summary>Reads Windows' logs for the history, once, and again after something here changed.</summary>
    async Task ReadPastAsync()
    {
        if (_host == null || MainWindow.CheckMode || _readingPast) return;
        if (_past == null)
        {
            if (PastList.ItemsSource == null) PastLine.Text = "Reading Windows' logs\u2026";
            _readingPast = true;
            try { _past = await Task.Run(() => HealthHistory.Read(out _unread)); }
            catch (Exception ex) { Log.Error("Health history: " + ex.Message); PastLine.Text = "Windows' logs couldn't be read. Press Check again to try once more."; return; }
            finally { _readingPast = false; }
        }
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

    void OnRowClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FindingRow { CanOpen: true } row && !Work.ShowsDetails) row.Open = !row.Open;
    }

    async void OnUndoPast(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not PastRowVM { CanUndo: true } row || _host == null || _host.Busy) return;
        var ids = row.StillOn;
        await _host.UndoAsync(ids);
        if (_host.AllSettings.Where(v => ids.Contains(v.T.Id)).All(_host.CanUndo)) return;   // you changed your mind
        _openAt = row.At; _past = null;
        await ReadPastAsync();
    }

    string _pastView = "all";
    Action? _pastAgain;

    /// <summary>Which lines each of the three buttons shows. A problem that went away belongs to the problems.</summary>
    public static bool InPast(string view, PastKind kind) => view switch
    {
        "problems" => kind is PastKind.Problem or PastKind.Solved,
        "changes" => kind is not (PastKind.Problem or PastKind.Solved),
        _ => true,
    };

    void OnPastTab(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || (string)((FrameworkElement)sender).Tag == _pastView) return;
        _pastView = (string)((FrameworkElement)sender).Tag;
        _pastAgain?.Invoke();
        Fx.Appear(PastList);
    }

    void ShowPast(List<Past> past, List<string> unread, Func<Past, List<PastSetting>?>? settings = null)
    {
        _pastAgain = () => ShowPast(past, unread, settings);
        var shown = past.Where(p => InPast(_pastView, p.Kind)).ToList();
        PastList.ItemsSource = shown.GroupBy(p => p.At.Date).SelectMany(g =>
        {
            var lines = g.Select(p => (object)new PastRowVM(p, settings?.Invoke(p) ?? SettingsOf(p)) { Open = p.At == _openAt }).ToList();
            return lines.Prepend(new RowHead(Day(g.Key), null, lines));
        }).ToList();
        var problems = past.Count(p => p.Kind == PastKind.Problem);
        PastLine.Text = shown.Count == 0 ? _pastView switch { "problems" => "No problems in the last 30 days.", "changes" => "Nothing was changed in the last 30 days.", _ => "Nothing was recorded in the last 30 days." }
            : $"{(problems == 0 ? "No problems" : Words.Count(problems, "problem"))} and {Words.Count(past.Count(p => p.Kind is not (PastKind.Problem or PastKind.Solved)), "change")}. A change shortly before a problem is a good place to look first, but it isn't proof." +
              (unread.Count > 0 ? $" Couldn't read: {string.Join(", ", unread)}." : "");
        Deck.Fit();
    }

    static string Day(DateTime d) => d == DateTime.Today ? "Today" : d == DateTime.Today.AddDays(-1) ? "Yesterday" : d.ToString("dddd, d MMMM");

    // ------------------------------------------------------------------ for the pictures

    /// <summary>Made-up findings, so a picture of the page never shows anything from a real PC.</summary>
    internal void ShowExample()
    {
        Loading.Visibility = Visibility.Collapsed;
        var d = DateTime.Today;
        _openAt = d.AddDays(-2).AddHours(11);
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
        var parts = Parts.Select(p => p.Name).ToList();
        var list = new List<(int, Found)>();
        void Add(string part, params Found[] found) => list.AddRange(found.Select(f => (parts.IndexOf(part), f)));
        Add("Devices and drivers", PcDiagnosis.Devices(new() { ("Network controller", 28) }).ToArray());
        Add("Crashes", PcDiagnosis.Crashes(new() { new(1001, DateTime.Now.AddDays(-1), new() { "0x00000116 (0x0)" }) }, new(), new(), new()).ToArray());
        Add("Free space", PcDiagnosis.Space(new() { ("C:", 17L << 30, 900L << 30) }, "C:").ToArray());
        Add("Full speed", FullSpeed.Screens(new() { new("x", 2560, 1440, 60, 165) }, false)!.ToArray());
        foreach (var (part, line) in new[] { ("Drives", "Both drives report good health"), ("Hardware errors", "No hardware errors in the last 30 days"), ("Windows Update", "No failed updates"),
            ("Windows services", "The services Windows needs are running"), ("Harmful tweaks", "No harmful tweaks from other tools"), ("Protection", "Antivirus and firewall are on"), ("Windows image", "Windows' own files are healthy") })
            Add(part, Found.Good(line));
        ShowFound(list, 1, DateTime.Now);
        if (FixList.Items.OfType<HealthRowVM>().LastOrDefault() is { } open) open.Open = true;   // one open, so the picture shows both
    }
}
