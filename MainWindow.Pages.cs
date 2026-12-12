using System.Windows;
using System.Windows.Controls;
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
    StartupPage StartupPanel => _startupPage ?? AddPage(_startupPage = new StartupPage());
    RestorePage RestorePanel => _restorePage ?? AddPage(_restorePage = new RestorePage(), p => p.Init(this));
    MonitorPage MonitorPanel => _monitorPage ?? AddPage(_monitorPage = new MonitorPage(), p => p.Init(_sys));
    DriversPage DriversPanel => _driversPage ?? AddPage(_driversPage = new DriversPage());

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
        HomeCleanSize.Text = CleanScan.Format(total);
        HomeCleanText.Text = total > 0 ? "Temporary files and caches the PC Cleaner found. Nothing is deleted until you press Clean." : "Nothing to clean right now.";
        _settings.LastCleanBytes = total; _settings.LastCleanAt = DateTime.Now; _settings.Save();
    }
}
