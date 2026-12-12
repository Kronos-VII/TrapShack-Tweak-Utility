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

    /// <summary>PC Cleaner has finished looking: Home's "can be freed" figure follows.</summary>
    void ShowCleanSize(long total)
    {
        SetFigure(HomeCleanSize, HomeCleanUnit, CleanScan.Format(total));
        HomeCleanText.Text = total > 0 ? "Temporary files found" : "Nothing to clean right now";
        Highlight(HomeCleanGo, total >= WorthCleaning);
        _settings.LastCleanBytes = total; _settings.LastCleanAt = DateTime.Now; _settings.Save();
    }

    /// <summary>Home's big figures: the number large, its unit small beside it ("3.4" and "GB").</summary>
    static void SetFigure(System.Windows.Documents.Run number, System.Windows.Documents.Run unit, string text)
    {
        var at = text.LastIndexOf(' ');
        number.Text = at > 0 ? text[..at] : text;
        unit.Text = at > 0 ? "\u00a0\u00a0" + text[(at + 1)..] : "";
    }

    /// <summary>The Drivers figure on Home: what the last check found, at once, then the quiet check's answer.</summary>
    void ShowHomeDrivers()
    {
        var n = _driversPage?.UpdateCount;
        if (n is { } fresh && fresh != _settings.LastDriverCount && !CheckMode) { _settings.LastDriverCount = fresh; _settings.Save(); }
        if (n == null && _settings.LastDriverCount >= 0) n = _settings.LastDriverCount;
        var scanning = _driversPage?.Scanning == true;
        SetFigure(HomeDrvCount, HomeDrvUnit, n == null ? "\u2014" : n == 1 ? "1 update" : $"{n} updates");
        HomeDrvText.Text = scanning ? "Scanning for new drivers now" : n == null ? "Not checked yet" : n == 0 ? "Your drivers are up to date" : "Newer drivers for this PC";
        HomeDrvGoText.Text = n > 0 ? "Review updates" : n == null ? "Scan now" : "Open Drivers";
        Highlight(HomeDrvGo, n > 0);
    }

    /// <summary>The Startup figure on Home: the time the programs that open with Windows added to the last start.</summary>
    void ShowHomeStartup()
    {
        if (_startupPage?.Added is { } now && !CheckMode && (now.Ms, now.Slow, now.On) != (_settings.LastBootMs, _settings.LastBootSlow, _settings.LastBootOn))
        {
            (_settings.LastBootMs, _settings.LastBootSlow, _settings.LastBootOn) = (now.Ms, now.Slow, now.On);
            _settings.Save();
        }
        var a = _startupPage?.Added ?? (_settings.LastBootMs, _settings.LastBootSlow, _settings.LastBootOn);
        if (a.Ms < 0) return;
        SetFigure(HomeBootTime, HomeBootUnit, a.Ms >= 1000 ? $"{a.Ms / 1000.0:0.0} s" : $"{a.Ms} ms");
        HomeBootText.Text = a.Slow > 0 ? (a.Slow == 1 ? "1 app slows" : $"{a.Slow} apps slow") + " down startup"
                          : a.On == 0 ? "Nothing starts with Windows" : "Added by " + Words.Count(a.On, "app");
        Highlight(HomeBootGo, a.Slow > 0);
    }

    /// <summary>From here the cleaner's card stands out: a few MB are back within the hour.</summary>
    const long WorthCleaning = 1L << 30;

    /// <summary>The button on a Home card lights up when there is something to do there.</summary>
    static void Highlight(System.Windows.Controls.Border button, bool on)
    {
        button.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, on ? "AccentPillBrush" : "Ink_0DFFFFFF");
        button.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, on ? "AccentEdgeBrush" : "Ink_1CFFFFFF");
    }

    /// <summary>The Storage chip: free space on the drive Windows is on. Hidden if it can't be read.</summary>
    void ShowStorageChip()
    {
        try
        {
            var d = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory)!);
            var gb = d.TotalFreeSpace / (1024.0 * 1024 * 1024);
            LiveDiskValue.Text = gb >= 1000 ? (gb / 1024).ToString("0.0") : gb.ToString("0");
            LiveDiskUnit.Text = gb >= 1000 ? "TB free" : "GB free";
            LiveDiskBar.Value = 1 - (double)d.TotalFreeSpace / d.TotalSize;
            ChipDisk.ToolTip = $"Drive {d.Name.TrimEnd('\\')}  \u00b7  {CleanScan.Format(d.TotalSize - d.TotalFreeSpace)} used of {CleanScan.Format(d.TotalSize)}";
            ChipDisk.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { Log.Error("Free space: " + ex.Message); ChipDisk.Visibility = Visibility.Collapsed; }
    }
}
