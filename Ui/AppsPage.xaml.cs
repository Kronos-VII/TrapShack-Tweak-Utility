using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One entry in a page's category list (the same list style on every page).</summary>
public sealed class RailVM : Notify
{
    bool _sel;
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Glyph { get; init; } = "\uE71D";
    string _count = "";
    public string Count { get => _count; set { if (Set(ref _count, value)) Raise(nameof(CountText)); } }
    public string CountText => _count;
    public bool Selected { get => _sel; set => Set(ref _sel, value); }
}

/// <summary>The Install apps page: a section for each kind of app, with the newer versions first and the installed programs last.</summary>
public partial class AppsPage : UserControl, ISectionPage
{
    /// <summary>The kinds of app, in the order of the page: icon, and the one line about it.</summary>
    static readonly (string Name, string Glyph, string About)[] Groups =
    {
        ("Game launchers", "\uE7FC", "Steam, Epic, Battle.net and the rest"),
        ("Gaming tools", "\uEC4A", "Sensors, overclocking and recording"),
        ("Runtimes & dependencies", "\uE90F", "Files that games and apps need to start"),
        ("Browsers", "\uE774", "Chrome, Brave and Opera GX"),
        ("Communication", "\uE8BD", "Voice, chat and video calls"),
        ("Media", "play", "Music, video and sound editing"),
        ("Utilities", "wrench", "Archives, screenshots and remote control"),
        ("Creative & documents", "\uE790", "Pictures, 3D and office files"),
        ("Development", "\uE7F4", "Code editors, Git and Python"),
    };
    const string Runtimes = "Runtimes & dependencies";

    IPageHost? _host;
    readonly List<AppCardVM> _apps = new();
    readonly List<PairCardVM> _pairs = new();
    readonly SectionVM _list, _new, _gone, _more;
    readonly List<SectionVM> _sections = new();
    bool _building, _scanning, _working;
    DateTime _lastScan = DateTime.MinValue;

/// <summary>True once the first look at what is installed has finished.</summary>
    public bool Scanned { get; private set; }
    public int MissingGameRuntimes => _apps.Count(a => a.Def.Dep && a.Def.Game && !a.Installed);
    public event Action? ScanFinished;

    public AppsPage()
    {
        InitializeComponent();
        foreach (var d in AppCatalog.All)
        {
            var vm = new AppCardVM(d);
            vm.Changed = OnVmChanged;
            _apps.Add(vm);
        }
        // 64-bit and 32-bit builds of the same Visual C++ runtime become one card.
        foreach (var a64 in _apps.Where(a => a.Def.Dep && a.Id.StartsWith("microsoft-vcredist-") && a.Id.EndsWith("-x64")))
        {
            var a86 = _apps.FirstOrDefault(a => a.Id == a64.Id[..^4] + "-x86");
            if (a86 != null) _pairs.Add(new PairCardVM(a64, a86));
        }

        _sections.Add(_list = new(ListKey, new(), "\uE8F1", "Save the apps this PC has, or install the ones from a saved list"));
        _sections.Add(_new = new(UpdatesKey, new(), "update", "Newer versions of the programs you have"));
        foreach (var (name, glyph, about) in Groups) _sections.Add(new(name, new(), glyph, about));
        _sections.Add(_more = new(MoreKey, new(), "\uE721", "From Windows' package list, not checked by TrapShack"));
        _sections.Add(_gone = new(UninstallKey, new(), "\uE74D", "Remove a program and what it leaves behind") { Extra = _programTools });
        // what they show is only looked up once someone wants to see it
        // once it is open: reading the list again rebuilds the sections, and in the middle of opening that would close this one
        void Opened(SectionVM s, Func<Task> read) => s.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SectionVM.Open) && s.Open) Dispatcher.BeginInvoke(() => { if (s.Open) _ = read(); }); };
        Opened(_new, () => CheckUpdatesAsync());
        Opened(_gone, LoadProgramsAsync);
        PageList.AddHandler(Section.ActedEvent, new RoutedEventHandler(OnSectionButton));
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
    }

    public SectionDeck Deck { get; }

    public void Init(IPageHost host)
    {
        _host = host;
        var picks = new HashSet<string>(host.Cfg.AppPicks, StringComparer.OrdinalIgnoreCase);
        _building = true;
        foreach (var a in _apps) a.Selected = picks.Contains(a.Id);
        _building = false;
        host.Win.Activated += OnBackInFront;
        ThemeMode.Changed += () => { foreach (var art in Every.Select(a => a.Art).Concat((_programs ?? new()).Select(p => p.Art))) art.Recolour(); };
        Rebuild();
    }

    // ------------------------------------------------------------------ scanning

    /// <summary>Installed apps with no logo of their own get the program's real icon instead of a letter tile.</summary>
    async Task LoadRealIconsAsync()
    {
        foreach (var a in _apps.Where(x => x.Installed && x.Art.NeedsRealIcon && x.Art.RealIcon == null).ToList())
        {
            var img = await Task.Run(() => ShellIcon.For(WingetService.IconPath(a.Def)));
            if (img != null) a.Art.UseRealIcon(img);
        }
    }

    /// <summary>Looks at what is installed. Safe to call often; it never runs twice at once.</summary>
    public async Task ScanAsync(bool force = false)
    {
        if (_scanning || _working) return;
        if (!force && Scanned && (DateTime.Now - _lastScan).TotalSeconds < 45) { UpdateStats(); return; }
        _scanning = true;
        try
        {
            var found = await Task.Run(WingetService.DetectInstalled);
            _building = true;
            foreach (var a in _apps) a.Installed = found.Contains(a.Id);
            LookAtFound();
            _building = false;
            Scanned = true; _lastScan = DateTime.Now;
            SavePicks();
        }
        catch (Exception ex) { Log.Error("App scan failed: " + ex.Message); _building = false; }
        finally { _scanning = false; }
        WingetNotice.Visibility = WingetService.Available ? Visibility.Collapsed : Visibility.Visible;
        Rebuild();
        ScanFinished?.Invoke();
        _ = LoadRealIconsAsync();
        _ = LookWhatIsOfferedAsync();
    }

    DateTime _askedOffered;
    HashSet<string>? _notOffered;

    /// <summary>Marks the apps Windows' package list doesn't have right now, before anyone ticks them. Takes two seconds, in the background, at most twice an hour.</summary>
    async Task LookWhatIsOfferedAsync()
    {
        if (MainWindow.CheckMode || (DateTime.Now - _askedOffered).TotalMinutes < 30) return;
        _askedOffered = DateTime.Now;
        try { if (await Task.Run(() => WingetService.NotOffered(AppCatalog.All)) is { } gone && !_working) { _notOffered = gone; MarkMissing(); } }
        catch (Exception ex) { Log.Error("Which apps are offered: " + ex.Message); }
    }

    void MarkMissing() { if (_notOffered is { } gone) foreach (var a in _apps) a.Missing = gone.Contains(a.Def.Winget); }

    /// <summary>Made-up: two apps the list doesn't have, one of them with a website.</summary>
    internal void ExampleMissing()
    {
        var page = _apps.First(a => a.Page != null);
        _notOffered = new(StringComparer.OrdinalIgnoreCase) { page.Def.Winget, _apps.First(a => a.Group == page.Group && a.Page == null && !a.Installed).Def.Winget };
        MarkMissing(); Deck.GoTo(page.Group);
    }

    void OnOpenPage(object sender, RoutedEventArgs e)
    {
        if (!MainWindow.CheckMode && ((FrameworkElement)sender).DataContext is AppCardVM { Page: { } page }) CommandRunner.Open(page);
    }

    // ------------------------------------------------------------------ selection

    void OnVmChanged(AppCardVM vm)
    {
        Keep(vm);
        if (_building) return;
        SavePicks();
        UpdateStats();
    }

    void SavePicks()
    {
        if (_host == null) return;
        _host.Cfg.AppPicks = _apps.Where(a => a.Selected && !a.Installed).Select(a => a.Id).ToList();
        _host.Cfg.Save();
    }

    List<AppCardVM> Picked => Every.Where(a => a.Selected && !a.Installed).ToList();

    void OnCardClick(object sender, MouseButtonEventArgs e)
    {
        if (_working) return;
        if (((FrameworkElement)sender).DataContext is AppCardVM vm && vm.CanSelect) vm.Selected = !vm.Selected;
    }

    /// <summary>A runtime with two builds: ticks the ones that can be, or unticks them when they all were.</summary>
    void OnPairClick(object sender, MouseButtonEventArgs e)
    {
        if (_working || ((FrameworkElement)sender).DataContext is not PairCardVM pair) return;
        var able = new[] { pair.X64, pair.X86 }.Where(a => a.CanSelect && !a.Installed).ToList();
        var on = able.Any(a => !a.Selected);
        foreach (var a in able) a.Selected = on;
    }

    /// <summary>The button in the header of an open section: ticks every game runtime that is missing, or updates the apps.</summary>
    void OnSectionButton(object sender, RoutedEventArgs e)
    {
        if ((e.OriginalSource as Section)?.DataContext is not SectionVM s) return;
        if (ReferenceEquals(s, _new)) OnUpdateAll(sender, e);
        else if (s.Title == Runtimes) Pick(a => a.Def.Dep && a.Def.Game);
    }

    void Pick(Func<AppCardVM, bool> which)
    {
        if (_working) return;
        _building = true;
        foreach (var a in _apps.Where(which)) if (a.CanSelect && !a.Installed) a.Selected = true;
        _building = false;
        SavePicks(); UpdateStats();
    }

    void OnClearPicks(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _building = true;
        foreach (var v in Ticked) v.Selected = false;
        foreach (var a in Every) { a.Selected = false; a.Failed = false; a.Phase = ""; }
        _building = false;
        SavePicks(); UpdateStats();
    }

    // ------------------------------------------------------------------ view

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (Search.Text.Trim().Length >= 2) _ = ReadEverythingAsync();
        Rebuild();
        PageList.ScrollToTop();
    }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    public void FocusSearch() => Search.Focus();

    /// <summary>Opens an app's section with its row in view and lit for a moment.</summary>
    public void PointAt(string id)
    {
        if (_apps.FirstOrDefault(a => a.Id == id) is not { } app) return;
        if (Search.Text.Length > 0) Search.Text = "";
        SectionDeck.Mark(Deck.GoTo(app.Group, RowOf(app)));
    }

    /// <summary>The row an app is on: its own, or the one it shares with its other build.</summary>
    object RowOf(AppCardVM app) => _pairs.FirstOrDefault(p => p.X64 == app || p.X86 == app) as object ?? app;

    /// <summary>What this PC has comes first, and the rest keeps its order.</summary>
    internal static List<object> HereFirst(IEnumerable<object> rows) => rows.OrderBy(r => r is AppCardVM { Installed: true } or PairCardVM { AllInstalled: true } ? 0 : 1).ToList();

    /// <summary>The rows of a section, or the ones of it a search is about.</summary>
    List<object> RowsOf(SectionVM s, string q)
    {
        var all = q.Length == 0 || s.Title.Contains(q, StringComparison.OrdinalIgnoreCase);
        if (ReferenceEquals(s, _list)) return !_listShown ? new() : all ? ListRows() : _fromFile.Where(a => a.Matches(q)).ToList<object>();
        if (ReferenceEquals(s, _new)) return all ? UpdateRows() : UpdateRows().Where(r => r is UpdateVM u && u.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        if (ReferenceEquals(s, _more)) return MoreRows(q);
        if (ReferenceEquals(s, _gone)) return all ? ProgramRows("") : ProgramRows(q);
        var rows = _apps.Where(a => a.Group == s.Title).Select(RowOf).Distinct();
        return HereFirst(all ? rows : rows.Where(r => r is PairCardVM p ? p.Matches(q) : ((AppCardVM)r).Matches(q)));
    }

    void Rebuild()
    {
        if (_host == null) return;
        var q = Search.Text.Trim();
        foreach (var s in _sections) if (RowsOf(s, q) is var rows && !rows.SequenceEqual(s.Items)) s.Items = rows;
        var shown = _sections.Where(s => s.Items.Count > 0).ToList();
        if (Rows.ItemsSource is not List<SectionVM> now || !now.SequenceEqual(shown)) Rows.ItemsSource = shown;
        NoMatch.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Deck.Use("", shown, q.Length > 0);
        UpdateStats();
    }

    /// <summary>"4 of 9 installed" in the header of every section.</summary>
    void UpdateFigures()
    {
        foreach (var a in _apps) a.Update = _updates?.FirstOrDefault(u => u.Id.Equals(a.Package, StringComparison.OrdinalIgnoreCase) && !IsSkipped(u));
        foreach (var s in _sections)
        {
            if (ReferenceEquals(s, _new) || ReferenceEquals(s, _gone) || ReferenceEquals(s, _more)) continue;
            var apps = ReferenceEquals(s, _list) ? _fromFile : _apps.Where(a => a.Group == s.Title).ToList();
            var here = apps.Count(a => a.Installed);
            s.Figure = apps.Count == 0 ? "" : !Scanned ? Words.Count(apps.Count, "app") : here == 0 ? "None installed" : $"{here} of {apps.Count} installed";
            if (s.Title != Runtimes) continue;
            var missing = Scanned ? _apps.Count(a => a.Def.Dep && a.Def.Game && !a.Installed && !a.Selected) : 0;
            s.Todo = missing > 0 ? $"{missing} missing" : "";
            s.Act = missing > 0 ? $"Tick {missing} missing" : "";
            s.ActTip = "Games commonly need these. Missing ones can cause “missing .dll” errors";
        }
        _new.Figure = _updates == null ? _checkingUpdates ? "Checking" : "Not checked" : OpenUpdates == 0 ? "Up to date" : Words.Count(OpenUpdates, "update");
        _new.Hot = OpenUpdates > 0;
        _new.ActMain = OpenUpdates > 1;
        _new.Act = _working || _checkingUpdates || !WingetService.Available ? "" : OpenUpdates > 1 ? $"Update all {OpenUpdates}" : OpenUpdates == 1 ? "" : "Check again";
        _gone.Figure = _programs == null ? "" : Words.Count(_programs.Count, "program");
    }

    /// <summary>How many of the apps here are installed, for the page's tab.</summary>
    public event Action<int, int>? Counted;

    void UpdateStats()
    {
        UpdateFigures();
        if (Scanned) Counted?.Invoke(_apps.Count(a => a.Installed), _apps.Count);
        var picked = Picked;
        var going = Leaving.Select(a => a.Name).Concat(Ticked.Select(v => v.Name)).ToList();
        var failed = picked.Count(a => a.Failed);
        var names = picked.Select(a => a.Name).Concat(going).ToList();

        ClearBtn.Visibility = names.Count > 0 && !_working ? Visibility.Visible : Visibility.Collapsed;
        BarLine.Text = failed > 0 ? $"{Words.Count(failed, "app")} didn't install last time. Still ticked, so you can try again."
            : names.Count > 0 ? (picked.Count > 0 && going.Count > 0 ? $"{picked.Count} to install, {going.Count} to uninstall: " : "Ticked: ") + Words.Names(names, 6) + "."
            : "Apps come straight from their makers.";
        var have = _apps.Count(a => a.Installed);
        Installed.Figure = Scanned ? $"{have} / {_apps.Count}" : "\u2013";
        Installed.Level = Scanned && _apps.Count > 0 ? (double)have / _apps.Count : -1;
        Installed.Mark = OpenUpdates > 0 ? "update" : _updates != null ? "tick" : "";
        Installed.Says = !Scanned ? "Looking at what is installed\u2026" : OpenUpdates > 0 ? $"{Words.Count(OpenUpdates, "update")} ready" : _updates != null ? "Everything is up to date" : "";
        Chosen.Text = names.Count == 0 ? "Nothing is ticked. Tick apps to install, or to uninstall what you have, several at once."
            : string.Join("\n", new[] { picked.Count > 0 ? "To install: " + Words.Names(picked.Select(a => a.Name), 8) + "." : "", going.Count > 0 ? "To uninstall: " + Words.Names(going, 8) + "." : "" }.Where(s => s.Length > 0));
        RemoveBtn.Visibility = going.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveBtn.Content = $"Uninstall {going.Count}";
        RemoveBtn.IsEnabled = !_working;
        InstallBtn.Content = failed > 0 && failed == picked.Count ? $"Retry {failed} failed" : picked.Count > 0 ? $"Install {Words.Count(picked.Count, "app")}" : "Install apps";
        InstallBtn.IsEnabled = !_working && picked.Count > 0 && WingetService.Available;
        InstallBtn.ToolTip = !WingetService.Available ? "winget is not available on this PC" : picked.Count == 0 ? "Tick the apps you want first" : null;
    }

    // ------------------------------------------------------------------ installing

    async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy) return;
        var queue = Picked;
        if (queue.Count == 0) return;
        if (!WingetService.Available)
        {
            Dialogs.Info(_host.Win, "Installing isn't available",
                "Windows' package manager (winget) wasn't found on this PC. Open the Microsoft Store, update “App Installer”, then reopen TrapShack.");
            return;
        }

        _working = true; _host.Busy = true;
        foreach (var a in queue) { a.Failed = false; a.Phase = "Waiting"; a.Busy = true; }
        UpdateStats();

        var dock = _host.Dock;
        dock.Begin(queue.Count == 1 ? $"Installing {queue[0].Name}" : $"Installing {queue.Count} apps",
            queue.Select(a => (a.Name, a.Package)).ToList(), true);

        using var cts = new CancellationTokenSource();
        var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        watch.Tick += (_, _) => { if (dock.CancelRequested) cts.Cancel(); };
        watch.Start();

        int ok = 0, bad = 0, stopped = 0;
        var reasons = new List<string>();
        var waiting = new List<string>();   // installed, but only usable after a restart
        try
        {
            await Task.Run(WingetService.RefreshSources);
            for (var i = 0; i < queue.Count; i++)
            {
                var a = queue[i];
                if (cts.IsCancellationRequested) { a.Phase = ""; a.Busy = false; stopped++; continue; }
                dock.StartStep(i, a.Name);
                a.Phase = "Starting…";
                var progress = new Progress<DlProgress>(p => ShowProgress(dock, a, p));
                var res = await WingetService.InstallAsync(a.Def, progress, cts.Token);
                a.Busy = false;
                if (res.Ok)
                {
                    ok++; a.Phase = ""; a.Failed = false;
                    a.Installed = true;            // also un-ticks it
                    if (res.Restart) waiting.Add(a.Name);
                    dock.EndStep(i);
                }
                else if (res.Cancelled) { stopped++; a.Phase = ""; dock.EndStep(i); }
                else
                {
                    bad++; a.Failed = true; a.Phase = res.Message;
                    var why = res.Message;
                    if (why == WingetService.NotListed && WingetService.OwnPages.TryGetValue(a.Def.Id, out var page) && CommandRunner.Open(page))
                        why += " Its own website is open in your browser, so you can get it there.";
                    reasons.Add($"{a.Name}: {why}");
                    dock.EndStep(i);
                }
            }
        }
        catch (Exception ex) { Log.Error("Install run failed: " + ex); bad++; reasons.Add("TrapShack ran into an error and stopped: " + ex.Message); }
        finally
        {
            watch.Stop();
            foreach (var a in queue) { a.Busy = false; if (a.Phase is "Waiting" or "Starting…") a.Phase = ""; }
            _working = false; _host.Busy = false;
        }

        var added = queue.Where(a => a.Installed).Select(a => a.Name).ToList();
        if (added.Count > 0) Journal.Add(Journal.Change, added.Count == 1 ? $"{added[0]} installed" : $"TrapShack installed {added.Count} apps", added.Count == 1 ? null : string.Join(", ", added.Take(6)) + (added.Count > 6 ? $" and {added.Count - 6} more" : ""));
        var note = bad == 0 && stopped == 0 ? (ok == 1 ? added[0] + " is installed." : $"All {ok} apps are installed.")
            : bad > 0 ? $"{ok} installed, {bad} didn't. They stay ticked so you can retry.\n" + string.Join("\n", reasons.Take(3)) + (reasons.Count > 3 ? $"\n…and {reasons.Count - 3} more, shown in the list." : "")
            : $"{ok} installed, the rest were stopped.";
        dock.Finish(ok > 0 && bad == 0 ? "Done" : bad > 0 ? (ok > 0 ? $"{ok} of {queue.Count} apps installed" : queue.Count == 1 ? "Couldn't install " + queue[0].Name : "None of the apps could be installed") : "Stopped", note, ok, bad, bad == 0);

        SavePicks();
        Rebuild();   // what is installed now moves up
        ScanFinished?.Invoke();
        if (waiting.Count > 0) _host.SuggestRestart(NeedRestart(waiting));
    }

    static void ShowProgress(ProgressDock dock, AppCardVM a, DlProgress p)
    {
        switch (p.Phase)
        {
            case "Downloading":
                var pct = (int)Math.Round(p.Fraction * 100);
                var line = p.Total > 0 ? $"{WingetService.FormatPair(p.Done, p.Total)}, {pct}%" : $"{pct}%";
                a.Phase = $"Downloading  {pct}%";
                dock.SetStepProgress(p.Fraction * 0.8, line);
                break;
            case "Verified": a.Phase = "Checking download"; dock.SetStepProgress(0.85, "Checking the download"); break;
            case "Installing": a.Phase = "Installing…"; dock.SetStepProgress(0.92, "Installing…"); break;
            case "Retrying…": a.Phase = "Trying again…"; dock.SetStepProgress(0.02, "Trying again…"); break;
            default: a.Phase = p.Phase; dock.SetStepProgress(0.03, p.Phase); break;
        }
    }

}
