using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>
/// Used only by the page check (Test everything.bat): it opens every page the way a click would, and saves a picture
/// of each. Normal use never sets <see cref="CheckMode"/>.
/// </summary>
public partial class MainWindow
{
    /// <summary>Every setting as the app shows it (with its verdict for this PC), for the Apply recommended checks.</summary>
    internal IReadOnlyList<TweakVM> CheckVms => _vms;

    /// <summary>True only during the page check: no welcome or "interrupted change" question at startup.</summary>
    public static bool CheckMode;

    /// <summary>The speed check times the pages as you see them, with their motion.</summary>
    internal static bool CheckMotion;

    /// <summary>Done once the window has finished its startup scan and shows Home.</summary>
    internal readonly TaskCompletionSource CheckReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Every page, in menu order, with the name used in the report and the picture's file name.</summary>
    internal static IEnumerable<(string Key, string Name)> CheckPages()
    {
        yield return ("home", "Home");
        yield return ("search", "Search settings");
        yield return ("debloat", "Debloat");
        foreach (var section in TrapShack.Tweaks.Catalog.DebloatLayout)
            yield return ("debloat:" + section.Section, "Debloat - " + section.Section);
        foreach (var key in PageDefs.AreaOrder) yield return (key, "Optimize - " + PageDefs.Get(key).Title);
        yield return ("winapps", "Debloat apps");
        yield return ("apps", "Apps");
        yield return ("cleaner", "PC Cleaner");
        yield return ("drivers", "Drivers");
        yield return ("startup", "Startup apps");
        yield return ("temps", "Temperatures");
        yield return ("system", "System info");
        yield return ("utilities", "Utilities");
        yield return ("restore", "Restore points");
        foreach (var s in SettingsSections) yield return ("settings:" + s.Key, "Settings - " + s.Key);
    }

    // Synchronize the preview controls without saving a test theme to the user's settings.
    internal void CheckLook(bool light, Color color)
    {
        if (!CheckMode) throw new InvalidOperationException("Preview mode is required.");
        var ready = _effectsReady;
        _effectsReady = false;
        try
        {
            LightCheck.IsChecked = light;
            TrapShack.Ui.ThemeMode.Apply(light);
            AccentTheme.Apply(color);
            BuildSwatches();
        }
        finally { _effectsReady = ready; }
    }

    /// <summary>Opens a page the same way clicking it in the menu does.</summary>
    internal void CheckOpen(string key)
    {
        if (key.StartsWith("debloat:"))
        {
            SelectNav("debloat");
            var category = key["debloat:".Length..];
            if (_rail.Any(r => r.Key == category))
            {
                _cat = category;
                ApplyPageView();
                TweakScroll.ScrollToTop();
            }
            else Console.WriteLine($"Unavailable on this machine: {category}");
            return;
        }
        if (key.StartsWith("settings:"))
        {
            if (_navByKey["settings"].IsChecked != true) _navByKey["settings"].IsChecked = true;
            ShowSettingsSection(key["settings:".Length..]);
            return;
        }
        SelectNav(key);
        if (key == "temps" && !CheckMotion) MonitorPanel.ShowExample();
        if (key == "search") SearchAllBox.Text = "power";   // shows that search finds settings across every page
    }

    /// <summary>Shows one of the parts that float over a page, with example text, for the pictures. Nothing is run.</summary>
    internal void CheckFloat(string? part)
    {
        Apply.Visibility = RestartBar.Visibility = BusyOverlay.Visibility = Splash.Visibility = DriversPanel.Overlay.Visibility = Visibility.Collapsed;
        DriversPanel.ShowScanExample(false);
        RefreshHome();
        if (part == "recommendations")
        {
            // the list only opens while something is left to apply
            HomeTodoTitle.Text = "3 pending"; HomeTodoMark.Glyph = "\uE945"; HomeTodoMark.Level = 0.98;
            HomeTodoList.ItemsSource = _vms.Where(v => InHomeSet(v) && !v.T.OneShot).Take(3).Select(v => new HomeTodo(PageDefs.Get(v.PageKey).Glyph, v.T.Title, TodoLine(v))).ToList();
            HomeAllOn.Visibility = Visibility.Collapsed;
            ReviewChoices.Visibility = ApplyAllButton.Visibility = Visibility.Visible;
            ApplyAllButton.Content = "Apply 3"; ApplyAllButton.IsEnabled = true;
        }
        ReviewChoices.IsChecked = part == "recommendations";
        ResetSplash();
        RestartBar.BeginAnimation(OpacityProperty, null);
        switch (part)
        {
            case "picked":
                AppsPanel.PickBar.Visibility = Visibility.Visible; AppsPanel.PickText.Text = "3 apps picked";
                AppsPanel.PickSub.Text = "EA app, Ubisoft Connect, Rockstar Games Launcher"; AppsPanel.InstallBtn.Content = "Install 3"; break;
            case "loading": StartupPanel.Loading.Visibility = Visibility.Visible; StartupPanel.Tiles.ItemsSource = null; break;
            case "drivers": DriversPanel.ShowExample(); break;
            case "scanning": DriversPanel.ShowScanExample(true); break;
            case "splash": SetSplash("Reading what is already applied", 0.7); Splash.Visibility = Visibility.Visible; break;
            case "apply":
                Apply.Begin("Applying 42 recommended settings", new[] { ("Turn off background recording", ""), ("Turn off tips", "") }, true);
                Apply.SetConsole(true); Apply.StartStep(0); Apply.SetStepProgress(0.8, null); break;
            case "apply done": Apply.Finish("42 settings applied", "42 changed, 121 were already on, 14 can't be used on this PC.\nEvery change was read back from Windows.", 42, 0, false); Apply.Visibility = Visibility.Visible; break;
            case "restart":
                Apply.SetConsole(false);
                RestartTitle.Text = "Restart to finish"; RestartSub.Text = "3 settings need a restart."; RestartNowBtn.IsEnabled = true;
                RestartBar.Opacity = 1; RestartBar.Visibility = Visibility.Visible; break;
            case "busy": BusyText.Text = "Creating a restore point"; BusySlide.X = 90; BusyOverlay.Visibility = Visibility.Visible; break;
            case "install":
                DriversPanel.PanelTitle.Text = "Installing drivers"; DriversPanel.PanelText.Text = "Keep the app open until this is done.";
                DriversPanel.StageText.Text = "Downloading: Realtek Audio"; DriversPanel.PercentText.Text = "38%"; DriversPanel.Bar.Value = 0.38;
                DriversPanel.Overlay.Visibility = Visibility.Visible; break;
        }
    }

    /// <summary>A picture of the whole window as it is now.</summary>
    internal void CheckPicture(string path)
    {
        var root = (FrameworkElement)Content;
        var dpi = VisualTreeHelper.GetDpi(this);
        var w = (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX);
        var h = (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY);
        if (w <= 0 || h <= 0) return;
        var bmp = new RenderTargetBitmap(w, h, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bmp.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var f = System.IO.File.Create(path);
        png.Save(f);
    }

    /// <summary>Closes without the "still working" question (a background scan may still be running).</summary>
    internal void CheckClose()
    {
        _closeConfirmed = true;
        StopSensors();
        _monitorPage?.Shutdown();
        Close();
    }
}
