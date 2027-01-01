using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Ui;
using TrapShack.Ui.Drivers;

namespace TrapShack;

/// <summary>
/// The My PC and Tools pages. Each one is built the first time something needs it instead of with the window, so the
/// window appears sooner. <see cref="BackgroundStartAsync"/> quietly builds the rest after startup.
/// </summary>
public partial class MainWindow
{
    AppsPage? _appsPage;
    DebloatAppsPage? _debloatAppsPage;
    CleanerPage? _cleanerPage;
    UtilitiesPage? _utilitiesPage;
    StartupPage? _startupPage;
    CustomPage? _customPage;
    RestorePage? _restorePage;
    MonitorPage? _monitorPage;
    DriversPage? _driversPage;
    HealthPage? _healthPage;
    FpsPage? _fpsPage;
    TrapShack.Ui.Gear.GearPage? _gearPage;

    AppsPage AppsPanel => _appsPage ?? AddPage(_appsPage = new AppsPage(), p =>
    {
        p.Init(this);
        p.ScanFinished += () => { if (HomePanel.Visibility == Visibility.Visible) RefreshHome(); };
        p.Counted += (installed, all) => Tab("apps", $"{installed} installed", all > 0 ? (double)installed / all : -1);
    });
    internal DebloatAppsPage DebloatAppsPanel => _debloatAppsPage ?? AddPage(_debloatAppsPage = new DebloatAppsPage(), p => { p.Init(this); p.Counted += ShowWinAppsTab; p.Tabs.Picked += OnTabPicked; p.Tabs.ToolRun += OnRunNowClick; });
    CustomPage CustomPanel => _customPage ?? AddPage(_customPage = new CustomPage(), SetUpCustom);
    CleanerPage CleanerPanel => _cleanerPage ?? AddPage(_cleanerPage = new CleanerPage(), p => { p.Init(this); p.Measured += ShowCleanSize; });
    UtilitiesPage UtilitiesPanel => _utilitiesPage ?? AddPage(_utilitiesPage = new UtilitiesPage(), p => p.Init(this, _sys.IsLaptop));
    StartupPage StartupPanel => _startupPage ?? AddPage(_startupPage = new StartupPage(), p => p.Counted += ShowHomeStartup);
    RestorePage RestorePanel => _restorePage ?? AddPage(_restorePage = new RestorePage(), p => { p.Init(this); p.ListRead += ShowIdleStatus; p.ListRead += () => ShowRestoreTab(p.Newest); });
    MonitorPage MonitorPanel => _monitorPage ?? AddPage(_monitorPage = new MonitorPage(), p => { p.Init(_sys); p.Measured += WatchHeat; });
    DriversPage DriversPanel => _driversPage ?? AddPage(_driversPage = new DriversPage(), p => p.Counted += ShowHomeDrivers);

    HealthPage HealthPanel => _healthPage ?? AddPage(_healthPage = new HealthPage(), p => { p.Init(this); p.Scored += ShowHealthTab; });

    FpsPage FpsPanel => _fpsPage ?? AddPage(_fpsPage = new FpsPage(), p => { p.Init(this); p.Counted += ShowFpsTab; });

    TrapShack.Ui.Gear.GearPage GearPanel => _gearPage ?? AddPage(_gearPage = new TrapShack.Ui.Gear.GearPage(), p => p.Init(this));

    T AddPage<T>(T page, Action<T>? setUp = null) where T : UIElement
    {
        page.Visibility = Visibility.Collapsed;
        setUp?.Invoke(page);
        PageHost.Children.Add(page);
        return page;
    }

    /// <summary>Builds the pages nothing has needed yet, each in a quiet moment, so opening one later is instant.</summary>
    async Task BuildRemainingPagesAsync()
    {
        foreach (var build in new Action[] { () => _ = DebloatAppsPanel, () => _ = CustomPanel, () => _ = UtilitiesPanel, () => _ = DriversPanel, () => _ = HealthPanel, () => _ = FpsPanel, () => _ = GearPanel })
            await Dispatcher.InvokeAsync(build, DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// Lays every page and every list of settings out once, out of sight, so the first time you open one is as quick as the
    /// next. Each piece waits for a moment in which the mouse and keyboard are still.
    /// </summary>
    async Task WarmPagesAsync()
    {
        long lastInput = 0;
        void Noted(object s, PreProcessInputEventArgs e) { if (e.StagingItem.Input is MouseEventArgs or KeyboardEventArgs) lastInput = Environment.TickCount64; }
        async Task Quietly(Action work)
        {
            for (var i = 0; i < 40 && Environment.TickCount64 - lastInput < 350; i++) await Task.Delay(120);
            await Dispatcher.InvokeAsync(work, DispatcherPriority.ApplicationIdle);
            await Task.Delay(30);
        }

        InputManager.Current.PreProcessInput += Noted;
        try
        {
            var width = Math.Max(600, PageHost.ActualWidth - 62);   // the room the rows will have
            foreach (var page in new[] { PageDefs.OptimizationsPage, PageDefs.Get("debloat") })
                foreach (var cat in BuildRail(page.Key, PageItems(page)))
                {
                    var key = $"{page.Key}|{cat.Key}";
                    if (_rowCache.ContainsKey(key)) continue;
                    await Quietly(() =>
                    {
                        if (_rowCache.ContainsKey(key)) return;   // opened meanwhile
                        var (list, _) = KeepRows(key, () => CategoryGroups(page, cat));
                        list.Measure(new Size(width, double.PositiveInfinity));
                        list.Arrange(new Rect(0, 0, width, list.DesiredSize.Height));   // and drawn, which is the larger part of opening it
                        list.Visibility = Visibility.Collapsed;
                    });
                }
            foreach (var page in new UIElement[] { TweakPanel, SystemPanel, SettingsPanel }.Concat(PageHost.Children.Cast<UIElement>()).ToList())
                await Quietly(() =>
                {
                    if (page.Visibility != Visibility.Collapsed) return;
                    page.Visibility = Visibility.Hidden;   // laid out, but not seen
                    UpdateLayout();
                    page.Visibility = Visibility.Collapsed;
                });
        }
        finally { InputManager.Current.PreProcessInput -= Noted; }
    }

    int _cleanUpsShown = -1;

    /// <summary>PC Cleaner has finished looking: the Dashboard's "Temporary files" line and the top bar follow.</summary>
    void ShowCleanSize(long total)
    {
        ShowCleanFigure(total);
        // a clean settles the clean-ups on Debloat and the Dashboard too
        var (left, before) = (CleanUpsLeft().Count, _cleanUpsShown);
        _cleanUpsShown = left;
        if (before >= 0 && left != before) RefreshViews();
        _settings.LastCleanBytes = total; _settings.LastCleanAt = DateTime.Now; _settings.Save();
        ShowTopValues();
    }

    void ShowCleanFigure(long total)
    {
        HomeCleanValue.Text = total > 0 ? CleanScan.Format(total) : "None";
        HomeCleanText.Text = total >= WorthCleaning ? "Safe to clear, from Windows and your apps" : total > 0 ? "A little to clear, nothing urgent" : "Nothing to clean right now";
        Highlight(HomeCleanTile, total >= WorthCleaning);
        Tab("cleaner", total > 0 ? CleanScan.Format(total) + " to clean" : "Nothing to clean", CleanLevel(total), total >= WorthCleaning);
        ShowLookNote();
    }

    /// <summary>The Drivers line on the Dashboard: what the last check found, at once, then the quiet check's answer.</summary>
    void ShowHomeDrivers()
    {
        var n = _driversPage?.UpdateCount;
        if (n is { } fresh && fresh != _settings.LastDriverCount && !CheckMode) { _settings.LastDriverCount = fresh; _settings.Save(); }
        if (n == null && _settings.LastDriverCount >= 0) n = _settings.LastDriverCount;
        var scanning = _driversPage?.Scanning == true;
        HomeDrvValue.Text = n == null ? "Check" : n == 0 ? "Up to date" : n == 1 ? "1 update" : $"{n} updates";
        HomeDrvText.Text = scanning ? "Looking for newer drivers now" : n == null ? "Not checked yet. It takes about a minute." : n == 0 ? "Up to date" : "Newer drivers from the maker";
        Highlight(HomeDrvTile, n > 0);
        var full = n == 0 && !scanning ? 1 : -1;   // a full ring when every driver is up to date
        Tab("drivers", scanning ? "Checking" : n == null ? "Not checked" : n == 0 ? "Up to date" : n == 1 ? "1 update" : $"{n} updates", full, !scanning && n > 0);
        ShowLookNote();
    }

    /// <summary>The Startup apps line on the Dashboard: the time the programs that open with Windows added to the last start.</summary>
    void ShowHomeStartup()
    {
        if (_startupPage?.Added is { } now && !CheckMode && (now.Ms, now.Slow, now.On) != (_settings.LastBootMs, _settings.LastBootSlow, _settings.LastBootOn))
        {
            (_settings.LastBootMs, _settings.LastBootSlow, _settings.LastBootOn) = (now.Ms, now.Slow, now.On);
            _settings.Save();
        }
        var a = _startupPage?.Added ?? (_settings.LastBootMs, _settings.LastBootSlow, _settings.LastBootOn);
        if (a.Ms < 0) return;
        var added = a.On == 0 || a.Ms <= 0 ? "" : a.Ms >= 1000 ? $"{a.Ms / 1000.0:0.0} s" : $"{a.Ms} ms";
        HomeBootValue.Text = added != "" ? added : a.On == 0 ? "None" : Words.Count(a.On, "app");
        HomeBootText.Text = a.Slow > 0 ? (a.Slow == 1 ? "1 app slows" : $"{a.Slow} apps slow") + " down the start of Windows"
                          : a.On == 0 ? "Nothing opens with Windows" : Words.Count(a.On, "app") + " open with Windows";
        Highlight(HomeBootTile, a.Slow > 0);
        var meter = a.On == 0 || a.Ms <= 0 ? 0 : Math.Clamp(a.Ms / 15000.0, 0.08, 1);   // a full meter at 15 seconds added
        Tab("startup", a.On == 0 ? "None" : added != "" ? added + " added" : Words.Count(a.On, "app"), meter, a.Slow > 0);
        ShowLookNote();
    }

    /// <summary>
    /// The figures on the Repair tools, Debloat apps and Restore points tabs. The last two are read quietly a little after
    /// start (reading only: the installed Windows apps and the list of restore points), then follow their pages.
    /// </summary>
    async Task PreloadTabFiguresAsync()
    {
        Tab("utilities", Words.Count(UtilityCatalog.Tools.Count(t => !t.LaptopOnly || _sys.IsLaptop), "tool"), -1);
        ShowHealthTab();
        ShowFpsTab();
        Tab("gear", "5 tests", -1);
        if (CheckMode) { HomeRestoreText.Text = "Open to see your restore points"; return; }
        await Task.Delay(TimeSpan.FromSeconds(12));
        try
        {
            var found = await Task.Run(() => WinAppCatalog.All.Count(d => Caches.AppxMatchesAny(d.Appx.Split('|'))));
            if (_debloatAppsPage == null) ShowWinAppsTab(found);
            var points = await Task.Run(RestorePoints.List);
            if (_restorePage == null) ShowRestoreTab(points.Count > 0 ? points[0].Created : null);
        }
        catch (Exception ex) { Log.Error("Tab figures: " + ex.Message); if (_restorePage == null) HomeRestoreText.Text = "Open to see your restore points"; }
    }

    /// <summary>Debloat apps: how many of the removable Windows apps are still installed.</summary>
    void ShowWinAppsTab(int found)
    {
        _winAppsFigure = found == 0 ? "All removed" : $"{found} installed";
        if (_open == "winapps") ShowWinAppsTabs();
        else if (_page?.Key == "debloat") PageTabs.Show(DebloatTabs(_rail, null));
    }

    /// <summary>PC Health's tab: the last score, its ring filled that far.</summary>
    void ShowHealthTab()
    {
        var old = !CheckMode && _settings.HealthAt is { } at && Age.BeforeRestart(at);
        var score = CheckMode ? 64 : old ? -1 : _settings.HealthScore;
        Tab("health", score < 0 ? "Not checked" : $"{score} / 100", score < 0 ? -1 : score / 100.0, CheckMode || !old && _settings.HealthOpen.Count > 0);
        HomeHealthValue.Text = score < 0 ? "Check" : $"{score} / 100";
        HomeHealthText.Text = old ? "Not checked since the PC restarted. It takes a few seconds." : score < 0 ? "Not checked yet. It takes a few seconds." : _settings.HealthOpen.Count > 0 ? Words.Count(_settings.HealthOpen.Count, "problem") + ": " + Words.Names(_settings.HealthOpen.Values) : "What is wrong with this PC, and a fix for each problem";
        Highlight(HomeHealthTile, !old && _settings.HealthOpen.Count > 0);
    }

    /// <summary>The FPS check's tab and its line on the Dashboard: how many things hold games back.</summary>
    void ShowFpsTab()
    {
        var old = !CheckMode && _settings.FpsAt is { } at && Age.BeforeRestart(at);
        var n = CheckMode ? 2 : old ? null : _settings.FpsCount;
        var word = n switch { null => "Not checked", < 0 => "Can't tell", 0 => "All good", _ => $"{n} to fix" };
        Tab("fps", word, n == 0 ? 1 : -1, n > 0);
        HomeFpsValue.Text = n == null ? "Check" : word;
        HomeFpsText.Text = n switch
        {
            null => old ? "Not checked since the PC restarted. It takes a few seconds." : "Not checked yet. It takes a few seconds.", < 0 => "This PC doesn't report enough to judge",
            0 => "Nothing is holding your games back", _ => "Holding your games back: " + (_settings.FpsNames.Count > 0 ? Words.Names(_settings.FpsNames) : Words.Count(n.Value, "finding") + " in the last check"),
        };
        Highlight(HomeFpsTile, n > 0);
    }

    void ShowRestoreTab(DateTime? newest)
    {
        var has = newest is { } t0 && t0 != DateTime.MinValue;
        var when = has ? newest!.Value.ToLocalTime() : default;
        Tab("restore", has ? "Newest " + Ago(when) : "None yet", -1);
        HomeRestoreText.Text = has ? "Newest made " + Ago(when) : "None yet. Make one before big changes.";
        HomeRestoreValue.Text = has ? Ago(when) is var ago && ago.Length > 0 ? char.ToUpper(ago[0]) + ago[1..] : "" : "None yet";
    }

    static string Ago(DateTime t)
    {
        var d = (DateTime.Now.Date - t.Date).Days;
        return d <= 0 ? "today" : d == 1 ? "yesterday" : d < 14 ? $"{d} days ago" : d < 60 ? $"{d / 7} weeks ago" : $"{d / 30} months ago";
    }

    /// <summary>How full the cleanup meter is: a full meter at 8 GB or more.</summary>
    static double CleanLevel(long bytes) => bytes <= 0 ? 0 : Math.Clamp(bytes / (8.0 * (1L << 30)), 0.08, 1);

    /// <summary>From here temporary files are worth a look: a few MB are back within the hour.</summary>
    const long WorthCleaning = 1L << 30;

    /// <summary>A line on the Dashboard whose icon sits in the accent has something to do.</summary>
    void Highlight(System.Windows.Controls.Border tile, bool on) => tile.Style = (Style)FindResource(on ? "DashTileAccent" : "DashTile");

    /// <summary>The maintenance summary: how many of its lines want attention.</summary>
    void ShowLookNote()
    {
        var n = new[] { HomeCleanTile, HomeDrvTile, HomeBootTile }.Count(t => ReferenceEquals(t.Style, FindResource("DashTileAccent")));
        HomeLookNote.Text = n == 0 ? "" : n == 1 ? "1 item to review" : $"{n} items to review";
    }
}
