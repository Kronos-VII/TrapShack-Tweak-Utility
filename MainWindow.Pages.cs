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
    });
    DebloatAppsPage DebloatAppsPanel => _debloatAppsPage ?? AddPage(_debloatAppsPage = new DebloatAppsPage(), p => p.Init(this));
    CleanerPage CleanerPanel => _cleanerPage ?? AddPage(_cleanerPage = new CleanerPage(), p => { p.Init(this); p.Measured += ShowCleanSize; });
    UtilitiesPage UtilitiesPanel => _utilitiesPage ?? AddPage(_utilitiesPage = new UtilitiesPage(), p => p.Init(this, _sys.IsLaptop));
    StartupPage StartupPanel => _startupPage ?? AddPage(_startupPage = new StartupPage(), p => p.Counted += ShowHomeStartup);
    RestorePage RestorePanel => _restorePage ?? AddPage(_restorePage = new RestorePage(), p => { p.Init(this); p.ListRead += ShowIdleStatus; });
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
        ShowLookNote();
    }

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
