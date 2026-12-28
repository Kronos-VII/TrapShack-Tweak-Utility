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
    internal IReadOnlyList<PaneGroup> CheckGroups => _groups;
    internal Func<TweakVM, bool> CheckTabScope => TabScope();
    internal Func<TweakVM, bool> CheckPageScope => PageScope();
    internal void CheckPickTab(RailItem tab) => OnTabPicked(tab);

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
        yield return ("search", "Search");
        yield return ("search:", "Search - Recent");
        yield return ("search:dns", "Search - DNS");
        yield return ("search:update", "Search - Update");
        yield return ("debloat", "Debloat");
        foreach (var list in new[] { "Safe", "Advanced" }) yield return ("debloat:" + list, "Debloat - " + list);
        foreach (var key in PageDefs.AreaOrder) yield return (key, "Optimize - " + PageDefs.Get(key).Title);
        foreach (var list in new[] { "Start menu", "Taskbar & clock" }) yield return ("customize:" + list, "Customization - " + list);
        yield return ("winapps", "Debloat apps");
        yield return ("winapps:ticked", "Debloat apps - Ticked");
        yield return ("winapps:removed", "Debloat apps - Removed");
        yield return ("apps", "Apps");
        yield return ("apps:list", "Apps - All apps");
        yield return ("apps:file", "Apps - Loaded list");
        yield return ("apps:both", "Apps - Install and uninstall");
        yield return ("apps:remove", "Apps - Uninstall ticked");
        yield return ("apps:uninstall", "Apps - Uninstall");
        yield return ("apps:several", "Apps - Uninstall several");
        yield return ("apps:leftovers", "Apps - Left behind");
        yield return ("cleaner", "PC Cleaner");
        yield return ("cleaner:drive", "PC Cleaner - Drive space");
        yield return ("cleaner:files", "PC Cleaner - Biggest files");
        yield return ("drivers", "Drivers");
        yield return ("drivers:saved", "Drivers - Saved");
        yield return ("startup", "Startup apps");
        yield return ("temps", "Temperatures");
        yield return ("temps:driver", "Temperatures - driver missing");
        yield return ("temps:600", "Temperatures - 10 minutes");
        yield return ("temps:3600", "Temperatures - 1 hour");
        yield return ("system", "System info");
        yield return ("utilities", "Utilities");
        yield return ("utilities:trouble", "Utilities - Something stopped working");
        yield return ("utilities:mic", "Utilities - One problem");
        yield return ("utilities:dns", "Utilities - DNS speed");
        yield return ("restore", "Restore points");
        yield return ("restore:backups", "Restore points - Registry backups");
        yield return ("health", "PC Health");
        yield return ("health:history", "PC Health - History");
        yield return ("fps", "FPS check");
        foreach (var g in new[] { "mouse", "keys", "keys-No number pad", "keys-75%", "keys-65%", "keys-60%", "pad", "screen", "sound" }) yield return ("gear:" + g, "Test my gear - " + g);
        yield return ("apps:updates", "Apps - Updates");
        foreach (var s in SettingsSections) yield return ("settings:" + s.Key, "Settings - " + s.Key);
        yield return ("profile", "Settings - Loaded profile");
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

    internal List<Place> CheckPlaces() => PlaceSearch.All(_sys.IsLaptop, DebloatAppsPanel.Installed);
    internal bool CheckOnSearch => SearchPanel.IsVisible;

    /// <summary>Opens a page the same way clicking it in the menu does.</summary>
    internal void CheckOpen(string key)
    {
        if (key.StartsWith("customize:"))
        {
            SelectNav("customize");
            UpdateLayout();
            JumpTo(key["customize:".Length..]);
            return;
        }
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
        if (key == "profile") { ((IPageHost)this).GoTo("settings:Profiles"); ShowProfileExample(); return; }
        if (key == "search:") { SearchAllBox.Text = ""; SelectNav("search"); return; }
        if (key.StartsWith("search:")) { SearchAllBox.Text = key["search:".Length..]; SelectNav("search"); return; }
        if (key.StartsWith("settings:"))
        {
            if (_navByKey["settings"].IsChecked != true) _navByKey["settings"].IsChecked = true;
            CloseProfile(); ProfileNameBox.Text = ProfileAboutBox.Text = "";
            ShowSettingsSection(key["settings:".Length..]);
            return;
        }
        if (key == "health:history") { SelectNav("health"); HealthPanel.ShowExample("history"); return; }
        if (key == "drivers:saved") { SelectNav("drivers"); DriversPanel.ShowExample(); return; }
        if (key == "winapps:ticked") { SelectNav("winapps"); DebloatAppsPanel.ShowTickedExample(); return; }
        if (key == "winapps:removed") { SelectNav("winapps"); DebloatAppsPanel.ShowRemovedExample(); return; }
        if (key == "restore:backups") { SelectNav("restore"); RestorePanel.ShowBackupsExample(); return; }
        if (key == "health") { SelectNav("health"); HealthPanel.ShowExample("now"); return; }
        if (key.StartsWith("gear:")) { SelectNav("gear"); GearPanel.ShowExample(key["gear:".Length..]); return; }
        if (key.StartsWith("utilities:") && key != "utilities:dns") { SelectNav("utilities"); UtilitiesPanel.ShowTroubleExample(key == "utilities:trouble" ? null : key["utilities:".Length..]); return; }
        if (key == "temps:driver") { SelectNav("temps"); MonitorPanel.ShowExample(noDriver: true); return; }
        if (key.StartsWith("temps:")) { SelectNav("temps"); MonitorPanel.ShowExample(double.Parse(key["temps:".Length..])); return; }
        if (key == "utilities:dns") { SelectNav("utilities"); UtilitiesPanel.ShowDnsExample(); return; }
        if (key.StartsWith("cleaner:")) { SelectNav("cleaner"); CleanerPanel.ShowDriveExample(key == "cleaner:files"); return; }
        if (key == "apps:file") { SelectNav("apps"); AppsPanel.ExampleList(); return; }
        if (key is "apps:both" or "apps:remove") { SelectNav("apps"); AppsPanel.ExampleTicks(key == "apps:both"); return; }
        if (key == "apps:several") { SelectNav("apps"); AppsPanel.ShowUninstall(); AppsPanel.ExamplePrograms(picked: true); return; }
        if (key == "apps:leftovers") { SelectNav("apps"); AppsPanel.ShowUninstall(); AppsPanel.ExamplePrograms(true); return; }
        if (key is "apps:updates" or "apps:uninstall" or "apps:list") { ((IPageHost)this).GoTo(key); return; }
        SelectNav(key);
        if (key == "cleaner") CleanerPanel.ShowRules();
        if (key == "apps") _ = AppsPanel.CheckUpdatesAsync();   // the made-up updates, on the apps' own rows
        if (key == "winapps") DebloatAppsPanel.ShowAll();
        if (key == "restore") RestorePanel.ShowAllPoints();
        if (key == "temps" && !CheckMotion) MonitorPanel.ShowExample();
        if (key == "search") SearchAllBox.Text = "power";   // shows that search finds settings across every page
    }

    /// <summary>The Quick actions menu and the details of three settings, for the pictures. Nothing is pressed.</summary>
    internal IEnumerable<(string Name, FrameworkElement Panel)> CheckPanels()
    {
        UpdateQuickCounts();
        var menu = (FrameworkElement)QuickPop.Child;
        QuickPop.Child = null;
        _checkMenu = menu;
        yield return ("quick actions", menu);
        // the open drop-downs that have pictures
        foreach (var g in _vms.Where(v => v.PageKey == _cat && v.T.ChoiceGroup is { } name && ChoicePicture.Has(name)).GroupBy(v => v.T.ChoiceGroup!))
        {
            var row = new System.Windows.Controls.ContentPresenter { Content = new ChoiceVM(g.Key, g), ContentTemplate = (DataTemplate)FindResource("ChoiceRow") };
            row.ApplyTemplate();
            var grid = (System.Windows.Controls.Grid)((System.Windows.Controls.Border)System.Windows.Media.VisualTreeHelper.GetChild(row, 0)).Child;
            var pop = grid.Children.OfType<System.Windows.Controls.Primitives.Popup>().First();
            var list = (FrameworkElement)pop.Child;
            pop.Child = null; list.DataContext = row.Content;
            yield return ("options " + g.Key, list);
        }
        var i = 0;
        foreach (var v in _vms.Where(v => v.PageKey == _cat && !v.T.OneShot).OrderByDescending(v => v.T.Actions.Count).Take(1)
                     .Concat(_vms.Where(v => v.PageKey == _cat && v.T.RestartRequired).Take(1)).Concat(_vms.Where(v => v.PageKey == _cat && v.HasNote).Take(1)))
            yield return ($"details {++i}", new System.Windows.Controls.ContentPresenter { Content = v, ContentTemplate = (DataTemplate)FindResource("InfoPopupBody") });
    }

    /// <summary>Every heading and row of the open category, in the order they show, to read through.</summary>
    internal IEnumerable<string> CheckOutline()
    {
        foreach (var g in CategoryGroups(_page!, _rail.First(r => r.Key == _cat)))
        {
            yield return $"  [{g.Title}] {g.Rows.Count}";
            foreach (var r in g.Rows) yield return "     " + (r is ChoiceVM c ? "{" + c.Title + "}" : ((TweakVM)r).T.Title);
        }
    }

    FrameworkElement? _checkMenu;
    internal void CheckPanelsDone() => QuickPop.Child = _checkMenu;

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
            ApplyAllButton.ToolTip = ApplyAllNote(_vms.Where(v => InHomeSet(v) && !v.T.OneShot).Take(3).ToList()); ApplyAllButton.IsEnabled = true;
        }
        ReviewChoices.IsChecked = part == "recommendations";
        ResetSplash();
        RestartBar.BeginAnimation(OpacityProperty, null);
        switch (part)
        {
            case "picked":
                AppsPanel.PickBar.Visibility = Visibility.Visible; AppsPanel.PickText.Text = "3 apps ticked";
                AppsPanel.PickSub.Text = "EA app, Ubisoft Connect, Rockstar Games Launcher"; AppsPanel.InstallBtn.Content = "Install 3"; break;
            case "loading": StartupPanel.Loading.Visibility = Visibility.Visible; StartupPanel.Tiles.ItemsSource = null; break;
            case "removed": StartupPanel.ShowRemovedExample(); break;
            case "drivers": DriversPanel.ShowExample(); break;
            case "scanning": DriversPanel.ShowScanExample(true); break;
            case "splash": SetSplash("Reading what is already applied", 0.7); Splash.Visibility = Visibility.Visible; break;
            case "apply":
                Apply.Begin("Applying 42 recommended settings", new[] { ("Turn off background recording", ""), ("Turn off tips", "") }, true);
                Apply.SetConsole(true); Apply.StartStep(0); Apply.SetStepProgress(0.8, null); break;
            case "apply done": Apply.Finish("42 settings applied", "42 changed, 121 were already on, 14 can't be used on this PC.\nEvery change was read back from Windows.", 42, 0, false); Apply.Visibility = Visibility.Visible; break;
            case "restart":
                Apply.SetConsole(false);
                RestartTitle.Text = "Restart to finish"; foreach (var v in _vms.Where(v => v.T.RestartRequired).OrderByDescending(v => v.T.Title.Length).Take(5)) _restartIds.Add(v.T.Id);   // the longest names there are
                RestartSub.Text = RestartText(); _restartIds.Clear(); RestartNowBtn.IsEnabled = true;
                RestartBar.Opacity = 1; RestartBar.Visibility = Visibility.Visible; break;
            case "busy": BusyText.Text = "Creating a restore point"; BusySlide.X = 90; BusyOverlay.Visibility = Visibility.Visible; break;
            case "install":
                DriversPanel.PanelTitle.Text = "Installing drivers"; DriversPanel.PanelText.Text = "Keep the app open until this is done.";
                DriversPanel.StageText.Text = "Downloading: Realtek Audio"; DriversPanel.PercentText.Text = "38%"; DriversPanel.Bar.Level = 0.38;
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
