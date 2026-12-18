using System.Windows;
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
    RestorePage? _restorePage;
    MonitorPage? _monitorPage;
    DriversPage? _driversPage;

    AppsPage AppsPanel => _appsPage ?? AddPage(_appsPage = new AppsPage(), p =>
    {
        p.Init(this);
        p.ScanFinished += () => { if (HomePanel.Visibility == Visibility.Visible) RefreshHome(); };
        p.Counted += (installed, all) => Tab("apps", $"{installed} of {all} installed", all > 0 ? (double)installed / all : -1);
    });
    DebloatAppsPage DebloatAppsPanel => _debloatAppsPage ?? AddPage(_debloatAppsPage = new DebloatAppsPage(), p => { p.Init(this); p.Counted += ShowWinAppsTab; });
    CleanerPage CleanerPanel => _cleanerPage ?? AddPage(_cleanerPage = new CleanerPage(), p => { p.Init(this); p.Measured += ShowCleanSize; });
    UtilitiesPage UtilitiesPanel => _utilitiesPage ?? AddPage(_utilitiesPage = new UtilitiesPage(), p => p.Init(this, _sys.IsLaptop));
    StartupPage StartupPanel => _startupPage ?? AddPage(_startupPage = new StartupPage(), p => p.Counted += ShowHomeStartup);
    RestorePage RestorePanel => _restorePage ?? AddPage(_restorePage = new RestorePage(), p => { p.Init(this); p.ListRead += ShowIdleStatus; p.ListRead += () => ShowRestoreTab(p.Newest); });
    MonitorPage MonitorPanel => _monitorPage ?? AddPage(_monitorPage = new MonitorPage(), p => p.Init(_sys));
    DriversPage DriversPanel => _driversPage ?? AddPage(_driversPage = new DriversPage(), p => p.Counted += ShowHomeDrivers);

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
        foreach (var build in new Action[] { () => _ = DebloatAppsPanel, () => _ = UtilitiesPanel, () => _ = DriversPanel })
            await Dispatcher.InvokeAsync(build, DispatcherPriority.ApplicationIdle);
    }

    /// <summary>PC Cleaner has finished looking: the Dashboard's "Temporary files" line and the top bar follow.</summary>
    void ShowCleanSize(long total)
    {
        ShowCleanFigure(total);
        _settings.LastCleanBytes = total; _settings.LastCleanAt = DateTime.Now; _settings.Save();
        ShowTopValues();
    }

    void ShowCleanFigure(long total)
    {
        HomeCleanValue.Text = total > 0 ? CleanScan.Format(total) : "";
        HomeCleanText.Text = total >= WorthCleaning ? "Safe to clear, from Windows and your apps" : total > 0 ? "A little to clear, nothing urgent" : "Nothing to clean right now";
        Highlight(HomeCleanTile, total >= WorthCleaning);
        HomeCleanMark.Level = CleanLevel(total);
        Tab("cleaner", total > 0 ? CleanScan.Format(total) + " to clean" : "Nothing to clean", CleanLevel(total));
        ShowLookNote();
    }

    /// <summary>The Drivers line on the Dashboard: what the last check found, at once, then the quiet check's answer.</summary>
    void ShowHomeDrivers()
    {
        var n = _driversPage?.UpdateCount;
        if (n is { } fresh && fresh != _settings.LastDriverCount && !CheckMode) { _settings.LastDriverCount = fresh; _settings.Save(); }
        if (n == null && _settings.LastDriverCount >= 0) n = _settings.LastDriverCount;
        var scanning = _driversPage?.Scanning == true;
        HomeDrvValue.Text = n == null ? "Check" : n == 0 ? "" : n == 1 ? "1 update" : $"{n} updates";
        HomeDrvText.Text = scanning ? "Looking for newer drivers now" : n == null ? "Not checked yet. It takes about a minute." : n == 0 ? "Up to date" : "Newer drivers from the maker";
        Highlight(HomeDrvTile, n > 0);
        HomeDrvMark.Level = n == 0 && !scanning ? 1 : -1;   // a full ring when every driver is up to date
        Tab("drivers", scanning ? "Checking" : n == null ? "Not checked" : n == 0 ? "Up to date" : n == 1 ? "1 update" : $"{n} updates", HomeDrvMark.Level);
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
        HomeBootValue.Text = a.On == 0 || a.Ms <= 0 ? "" : a.Ms >= 1000 ? $"{a.Ms / 1000.0:0.0} s" : $"{a.Ms} ms";
        HomeBootText.Text = a.Slow > 0 ? (a.Slow == 1 ? "1 app slows" : $"{a.Slow} apps slow") + " down the start of Windows"
                          : a.On == 0 ? "Nothing opens with Windows" : Words.Count(a.On, "app") + " open with Windows";
        Highlight(HomeBootTile, a.Slow > 0);
        HomeBootMark.Level = a.On == 0 || a.Ms <= 0 ? 0 : Math.Clamp(a.Ms / 15000.0, 0.08, 1);   // a full meter at 15 seconds added
        Tab("startup", a.On == 0 ? "None" : HomeBootValue.Text != "" ? HomeBootValue.Text + " added" : Words.Count(a.On, "app"), HomeBootMark.Level);
        ShowLookNote();
    }

    /// <summary>
    /// The figures on the Repair tools, Debloat apps and Restore points tabs. The last two are read quietly a little after
    /// start (reading only: the installed Windows apps and the list of restore points), then follow their pages.
    /// </summary>
    async Task PreloadTabFiguresAsync()
    {
        Tab("utilities", Words.Count(UtilityCatalog.Tools.Count(t => !t.LaptopOnly || _sys.IsLaptop), "tool"), -1);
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

    /// <summary>Debloat apps: how many of the removable Windows apps are still installed; the ring fills as they go.</summary>
    void ShowWinAppsTab(int found)
    {
        var all = WinAppCatalog.All.Length;
        Tab("winapps", found == 0 ? "All removed" : $"{found} installed", all > 0 ? 1 - (double)found / all : -1);
    }

    void ShowRestoreTab(DateTime? newest)
    {
        var has = newest is { } t0 && t0 != DateTime.MinValue;
        var when = has ? newest!.Value.ToLocalTime() : default;
        Tab("restore", has ? "Newest " + Ago(when) : "None yet", -1);
        // the Dashboard's line: a ring that empties as the newest point gets older
        HomeRestoreMark.Level = has ? Math.Clamp(1 - (DateTime.Now - when).TotalDays / 30, 0.04, 1) : -1;
        HomeRestoreText.Text = has ? "Newest made " + Ago(when) : "None yet. Make one before big changes.";
        HomeRestoreValue.Text = has ? "" : "Create";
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

    /// <summary>The note beside "Worth a look": how many of its lines want attention.</summary>
    void ShowLookNote()
    {
        var n = new[] { HomeCleanTile, HomeDrvTile, HomeBootTile }.Count(t => ReferenceEquals(t.Style, FindResource("DashTileAccent")));
        HomeLookNote.Text = n == 0 ? "Nothing urgent" : n == 1 ? "One thing to look at" : $"{Words.Number(n)} things to look at";
    }
}
