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

/// <summary>The Apps page: pick apps and runtimes, install them through winget, and see what is already installed.</summary>
public partial class AppsPage : UserControl
{
    static readonly string[] GroupOrder =
    {
        "Game launchers", "Gaming tools", "Runtimes & dependencies", "Communication", "Browsers", "Media", "Utilities", "Creative & documents", "Development",
    };

    IPageHost? _host;
    readonly List<AppCardVM> _apps = new();
    readonly List<PairCardVM> _pairs = new();
    readonly List<RailVM> _rail = new();
    string _group = "Game launchers";

    static string GlyphOf(string group) => group switch
    {
        "Game launchers" => "\uE7FC", "Gaming tools" => "\uE945", "Runtimes & dependencies" => "\uE950", "Communication" => "\uE8BD",
        "Browsers" => "\uE774", "Media" => "\uE8D6", "Utilities" => "\uE90F", "Creative & documents" => "\uE70F", "Development" => "\uE943", FileKey => "\uE8F1",
        _ => "\uE71D",
    };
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
    }

    public void Init(IPageHost host)
    {
        _host = host;
        var picks = new HashSet<string>(host.Cfg.AppPicks, StringComparer.OrdinalIgnoreCase);
        _building = true;
        foreach (var a in _apps) a.Selected = picks.Contains(a.Id);
        _building = false;
        host.Win.Activated += OnBackInFront;
        ThemeMode.Changed += () => { foreach (var art in _apps.Concat(_extra).Select(a => a.Art).Concat((_programs ?? new()).Select(p => p.Art))) art.Recolour(); };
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
    }

    // ------------------------------------------------------------------ selection

    void OnVmChanged(AppCardVM vm)
    {
        if (_building) return;
        SavePicks();
        UpdateStats();
        UpdateSectionCounters();
    }

    void SavePicks()
    {
        if (_host == null) return;
        _host.Cfg.AppPicks = _apps.Where(a => a.Selected && !a.Installed).Select(a => a.Id).ToList();
        _host.Cfg.Save();
    }

    List<AppCardVM> Picked => _apps.Concat(_extra).Where(a => a.Selected && !a.Installed).ToList();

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

    /// <summary>The small amber chip: picks every game runtime that is missing.</summary>
    void OnRuntimeChipClick(object sender, RoutedEventArgs e) => Pick(a => a.Def.Dep && a.Def.Game);

    void Pick(Func<AppCardVM, bool> which)
    {
        if (_working) return;
        _building = true;
        foreach (var a in _apps.Where(which)) if (a.CanSelect && !a.Installed) a.Selected = true;
        _building = false;
        SavePicks(); UpdateStats(); UpdateSectionCounters();
    }

    void OnClearPicks(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        if (_group == UninstallKey) { foreach (var v in Ticked) v.Selected = false; return; }
        _building = true;
        foreach (var a in _apps.Concat(_extra)) { a.Selected = false; a.Failed = false; a.Phase = ""; }
        _building = false;
        SavePicks(); UpdateStats(); UpdateSectionCounters();
    }

    // ------------------------------------------------------------------ view

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Rebuild();
    }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    public void FocusSearch() => Search.Focus();
    public void Find(string name) { if (_group is UninstallKey or UpdatesKey) _group = "Game launchers"; Search.Text = name; Scroller.ScrollToTop(); }

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r) return;
        if (r.Key == _group && Search.Text.Length == 0) return;
        _group = r.Key;
        if (Search.Text.Length > 0) { Search.Text = ""; return; }   // clearing the search rebuilds
        Rebuild(false);
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
        if (_group == UpdatesKey) _ = CheckUpdatesAsync();
        if (_group == UninstallKey) _ = LoadProgramsAsync();
    }

    void Rebuild(bool rail = true)
    {
        if (_host == null) return;
        var q = Search.Text.Trim();
        var pairIds = new HashSet<string>(_pairs.SelectMany(p => new[] { p.X64.Id, p.X86.Id }));

        // left rail: every group with how many of its apps are installed
        if (rail || _rail.Count == 0)
        {
            _rail.Clear();
            foreach (var g in GroupOrder)
                if (_apps.Any(a => a.Group == g)) _rail.Add(new RailVM { Key = g, Title = g switch { "Runtimes & dependencies" => "Runtimes", "Creative & documents" => "Creative", _ => g }, Glyph = GlyphOf(g) });
            _rail.Add(new RailVM { Key = "", Title = "All apps", Glyph = "\uE71D" });
            if (_fromFile.Count > 0) _rail.Add(new RailVM { Key = FileKey, Title = "From your list", Glyph = "\uE8F1" });
            _rail.Add(new RailVM { Key = UpdatesKey, Title = "Updates", Glyph = "\uE895" });
            _rail.Add(new RailVM { Key = UninstallKey, Title = "Uninstall", Glyph = "\uE74D" });
            UpdateRailCounts();
            _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;
        }
        var uninstall = _group == UninstallKey;   // the search box looks through its programs there
        var searching = q.Length > 0 && !uninstall;
        SearchHint.Text = uninstall ? "Search programs" : "Search apps";
        foreach (var r in _rail) r.Selected = !searching && r.Key == _group;
        var updates = !searching && _group == UpdatesKey;
        var everything = !searching && _group == "";
        StatLabel.Visibility = StatInstalled.Visibility = updates || uninstall || everything || !searching && _group == FileKey ? Visibility.Collapsed : Visibility.Visible;
        SaveListBtn.Visibility = LoadListBtn.Visibility = everything ? Visibility.Visible : Visibility.Collapsed;
        SortBtn.Visibility = KeepBtn.Visibility = RecycleBtn.Visibility = Visibility.Collapsed;
        UpdateAllBtn.Visibility = updates ? Visibility.Visible : Visibility.Collapsed;
        if (updates) { ShowUpdateRows(); return; }
        if (uninstall) { ShowProgramRows(); return; }
        UpdatesLoading.Visibility = Visibility.Collapsed;
        NoMatch.Glyph = "\uE721"; NoMatch.Text = "Nothing matches that."; NoMatch.Action = searching ? "Clear search" : "";

        var sections = new List<AppSectionVM>();
        if (!searching && _group == FileKey) sections.Add(new AppSectionVM { Title = "From your list", Items = _fromFile.Cast<object>().ToList(), Total = _fromFile.Count });
        foreach (var g in GroupOrder)
        {
            if (!searching && _group != "" && _group != g) continue;
            var items = new List<object>();
            var members = _apps.Where(a => a.Group == g).ToList();
            foreach (var a in members)
            {
                if (pairIds.Contains(a.Id))
                {
                    var pair = _pairs.First(p => p.X64 == a || p.X86 == a);
                    if (ReferenceEquals(pair.X64, a) && pair.Matches(q)) items.Add(pair);
                    continue;
                }
                if (a.Matches(q)) items.Add(a);
            }
            if (items.Count == 0) continue;
            if (!searching && _group == g && Scanned && Split(items) is { } parts) { sections.AddRange(parts); continue; }
            sections.Add(new AppSectionVM { Title = g, Items = items, Total = members.Count, ShowTitle = searching || _group == "" });
        }
        Pane.SetJoined(ListPart, sections.All(s => !s.ShowTitle));   // one list alone is a single panel with its strip
        Sections.ItemsSource = sections;
        NoMatch.Visibility = sections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdatePaneHeader();
        UpdateSectionCounters();
        UpdateStats();
    }

    /// <summary>One category in two parts: what you can still get, then what this PC has. Null when it is all one or the other.</summary>
    internal static List<AppSectionVM>? Split(List<object> items)
    {
        var here = items.Where(i => i is AppCardVM { Installed: true } or PairCardVM { AllInstalled: true }).ToList();
        if (here.Count == 0 || here.Count == items.Count) return null;
        AppSectionVM Part(string title, List<object> part) => new() { Title = title, Items = part, Total = part.Count, ShowTitle = true, Counter = part.Count.ToString(), Fixed = true };
        return new() { Part("Not on this PC yet", items.Except(here).ToList()), Part("On this PC", here) };
    }

    /// <summary>"installed / total" beside each category in the list.</summary>
    void UpdateRailCounts()
    {
        foreach (var a in _apps) a.Update = _updates?.FirstOrDefault(u => u.Id.Equals(a.Package, StringComparison.OrdinalIgnoreCase) && !IsSkipped(u));
        foreach (var r in _rail)
        {
            if (r.Key == UpdatesKey) { r.Count = OpenUpdates < 0 ? "" : OpenUpdates.ToString(); continue; }
            if (r.Key == UninstallKey) { r.Count = _programs == null ? "" : _programs.Count.ToString(); continue; }
            var apps = r.Key == FileKey ? _fromFile : _apps.Where(a => r.Key == "" || a.Group == r.Key).ToList();
            r.Count = Scanned ? $"{apps.Count(a => a.Installed)}/{apps.Count}" : apps.Count.ToString();
        }
    }

    /// <summary>The card above the list: the category, what it holds, and how much of it is installed.</summary>
    void UpdatePaneHeader()
    {
        var q = Search.Text.Trim();
        if (q.Length > 0)
        {
            PaneGlyph.Glyph = "\uE721";
            PaneTitle.Text = $"Results for \u201c{q}\u201d";
            var n = (Sections.ItemsSource as List<AppSectionVM>)?.Sum(x => x.Items.Count) ?? 0;
            PaneDesc.Text = Words.Line(n == 0 ? "Nothing matches." : $"{n} app{(n == 1 ? "" : "s")} found in every category");
            Chapter.Total(ChapterBig, n, "app", "apps");
            return;
        }
        var apps = _group == FileKey ? _fromFile : _apps.Where(a => _group == "" || a.Group == _group).ToList();
        PaneGlyph.Glyph = GlyphOf(_group);
        PaneTitle.Text = _group == "" ? "All apps" : _group == FileKey ? "From your list" : _group;
        PaneDesc.Text = Words.Line(_group switch
        {
            "Game launchers" => "Stores and launchers for your games",
            "Gaming tools" => "Benchmarks, monitoring, drivers and overlays",
            "Runtimes & dependencies" => "What games and programs need to start. Missing ones cause \u201cmissing .dll\u201d errors",
            "Communication" => "Chat, voice and video calls",
            "Browsers" => "Web browsers",
            "Media" => "Music, video and recording",
            "Utilities" => "Everyday tools for files, screenshots and remote help",
            "Creative & documents" => "Photo, 3D and office apps",
            FileKey => "What isn't on this PC yet is ticked. Untick what you don't want, then press Install",
            "Development" => "Code editors and developer tools",
            _ => "Every app TrapShack can install, by category",
        });
        var inst = apps.Count(a => a.Installed);
        if (Scanned) Chapter.Count(ChapterBig, inst, apps.Count, "installed"); else Chapter.Total(ChapterBig, apps.Count, "app", "apps");
    }

    void UpdateSectionCounters()
    {
        UpdateRailCounts();
        if (_group == UninstallKey || _group == UpdatesKey && Search.Text.Trim().Length == 0) return;   // its list keeps its own figures
        if (Sections.ItemsSource is List<AppSectionVM> && Search.Text.Trim().Length == 0) UpdatePaneHeader();
        if (Sections.ItemsSource is not List<AppSectionVM> list) return;
        foreach (var s in list.Where(s => !s.Fixed))
        {
            var apps = s.Items.SelectMany(i => i is PairCardVM p ? new[] { p.X64, p.X86 } : i is AppCardVM a ? new[] { a } : Array.Empty<AppCardVM>()).ToList();
            var inst = apps.Count(a => a.Installed);
            s.Counter = Scanned ? $"{inst} of {apps.Count} installed" : $"{apps.Count}";
        }
    }

    /// <summary>How many of the apps here are installed, for the page's tab.</summary>
    public event Action<int, int>? Counted;

    void UpdateStats()
    {
        var installed = _apps.Count(a => a.Installed);
        StatInstalled.Text = Scanned ? $"{installed} of {_apps.Count}" : "Checking…";
        if (Scanned) Counted?.Invoke(installed, _apps.Count);
        var picked = Picked.Count;
        var missing = MissingGameRuntimes;
        RuntimeChip.Visibility = Scanned && missing > 0 && _group is not (UpdatesKey or UninstallKey or FileKey) ? Visibility.Visible : Visibility.Collapsed;
        RuntimeChipText.Text = $"Tick {missing} missing game runtime{(missing == 1 ? "" : "s")}";
        RuntimeChip.ToolTip = "Games commonly need these. Missing ones can cause “missing .dll” errors. Click to tick them.";

        if (_group == UninstallKey)
        {
            var going = Ticked;
            InstallBtn.Visibility = Visibility.Collapsed;
            RemoveBtn.Visibility = Visibility.Visible;
            RemoveBtn.SetResourceReference(StyleProperty, "DestructiveButton");
            RemoveBtn.Margin = new Thickness(0);
            PickBar.Visibility = going.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PickText.Text = Words.Count(going.Count, "program") + " ticked";
            PickSub.Text = string.Join(", ", going.Take(5).Select(v => v.Name)) + (going.Count > 5 ? $" and {going.Count - 5} more" : "");
            RemoveBtn.Content = $"Uninstall {going.Count}";
            RemoveBtn.IsEnabled = !_working;
            return;
        }
        var failed = Picked.Count(a => a.Failed);
        var leaving = Leaving;
        PickBar.Visibility = picked + leaving.Count > 0 || _working && !_removing ? Visibility.Visible : Visibility.Collapsed;
        PickText.Text = picked > 0 && leaving.Count > 0 ? $"{picked} to install, {leaving.Count} to uninstall" : Words.Count(picked + leaving.Count, "app") + " ticked";
        InstallBtn.Visibility = picked > 0 || leaving.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveBtn.Visibility = leaving.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // beside Install it steps back, so the two can't be mixed up
        RemoveBtn.SetResourceReference(StyleProperty, picked > 0 ? "GhostButton" : "DestructiveButton");
        RemoveBtn.Margin = new Thickness(0, 0, picked > 0 ? 10 : 0, 0);
        RemoveBtn.Content = $"Uninstall {leaving.Count}";
        RemoveBtn.IsEnabled = !_working && WingetService.Available;
        PickSub.Text = failed > 0 ? $"{failed} didn't install last time. They are still ticked so you can try again."
            : string.Join(", ", Picked.Concat(leaving).Take(5).Select(a => a.Name)) + (picked + leaving.Count > 5 ? $" and {picked + leaving.Count - 5} more" : "");
        InstallBtn.Content = failed > 0 && failed == picked ? $"Retry {failed} failed" : $"Install {picked}";
        InstallBtn.IsEnabled = !_working && picked > 0 && WingetService.Available;
        InstallBtn.ToolTip = WingetService.Available ? null : "winget is not available on this PC";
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
        if (ok > 0 && _group is not (UninstallKey or UpdatesKey)) Rebuild(false);   // what is installed now moves to its own part
        UpdateSectionCounters();
        UpdateStats();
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
