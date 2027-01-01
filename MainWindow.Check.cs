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
        yield return ("home:pending", "Home - Pending");
        yield return ("search", "Search");
        yield return ("search:", "Search - Recent");
        yield return ("search:dns", "Search - DNS");
        yield return ("search:update", "Search - Update");
        yield return ("debloat", "Debloat");
        foreach (var list in new[] { "Safe", "Advanced" }) yield return ("debloat:" + list, "Debloat - " + list);
        foreach (var key in PageDefs.AreaOrder) yield return (key, "Optimize - " + PageDefs.Get(key).Title);
        foreach (var list in new[] { "Start menu", "Taskbar & clock" }) yield return ("customize:" + list, "Customization - " + list);
        yield return ("custom", "Custom setup");
        yield return ("custom:fresh", "Custom setup - Fresh PC");
        yield return ("custom:wanted", "Custom setup - Most wanted");
        yield return ("custom:all", "Custom setup - All open");
        yield return ("custom:apps", "Custom setup - Windows apps");
        yield return ("custom:ticked", "Custom setup - Ticked");
        yield return ("custom:tweaks", "Custom setup - Tweaks");
        yield return ("custom:customize", "Custom setup - Customization");
        yield return ("winapps", "Debloat apps");
        yield return ("winapps:ticked", "Debloat apps - Ticked");
        yield return ("winapps:removed", "Debloat apps - Removed");
        yield return ("winapps:safe", "Debloat apps - Safe ones");
        yield return ("apps", "Apps");
        yield return ("apps:list", "Apps - All apps");
        yield return ("apps:file", "Apps - Loaded list");
        yield return ("apps:both", "Apps - Install and uninstall");
        yield return ("apps:missing", "Apps - Not available");
        yield return ("apps:found", "Apps - Found by search");
        yield return ("apps:remove", "Apps - Uninstall ticked");
        yield return ("apps:uninstall", "Apps - Uninstall");
        yield return ("apps:several", "Apps - Uninstall several");
        yield return ("apps:leftovers", "Apps - Left behind");
        yield return ("cleaner", "PC Cleaner");
        yield return ("cleaner:drive", "PC Cleaner - Drive space");
        yield return ("cleaner:files", "PC Cleaner - Biggest files");
        yield return ("drivers", "Drivers");
        yield return ("drivers:saved", "Drivers - Saved");
        yield return ("drivers:none", "Drivers - Nothing newer");
        yield return ("cleaner:before", "PC Cleaner - Cleaned before");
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
        foreach (var at in new[] { "start", "round", "restart", "few", "found", "none" }) yield return ("hunt:" + at, "Utilities - Find the setting, " + at);
        yield return ("restore", "Restore points");
        yield return ("restore:backups", "Restore points - Registry backups");
        yield return ("health", "PC Health");
        yield return ("health:history", "PC Health - History");
        yield return ("fps", "FPS check");
        foreach (var g in new[] { "mouse", "keys", "keys-No number pad", "keys-75%", "keys-65%", "keys-60%", "pad", "screen", "sound" }) yield return ("gear:" + g, "Test my gear - " + g);
        yield return ("apps:updates", "Apps - Updates");
        yield return ("settings", "Settings");
        foreach (var s in SettingsSections) yield return ("settings:" + s, "Settings - " + s);
        yield return ("profile", "Settings - Profile to save");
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

    /// <summary>The sections of the page that is showing.</summary>
    internal SectionDeck? CheckDeckNow => TweakPanel.IsVisible ? _deck : SystemPanel.IsVisible ? _sysDeck : SettingsPanel.IsVisible ? _setDeck : PageHost.Children.OfType<ISectionPage>().FirstOrDefault(p => ((UIElement)p).IsVisible)?.Deck;

    /// <summary>Opens a page the same way clicking it in the menu does.</summary>
    internal void CheckOpen(string key)
    {
        // "drivers>Up to date": that section of the page, open; "drivers>*": all of them
        if (key.IndexOf('>') is var cut and > 0)
        {
            CheckOpen(key[..cut]);
            UpdateLayout();
            if (CheckDeckNow is not { } deck) return;
            if (key[(cut + 1)..] == "details")   // the panel at the right, opened with its button where the window has no room for it
            {
                foreach (var work in new[] { TweakWork, SysWork, SettingsWork }.Concat(PageHost.Children.OfType<FrameworkElement>().Select(p => p.FindName("Work") as Workspace).OfType<Workspace>())) if (work.IsVisible) work.Drawer = work.Folds;
                return;
            }
            deck.CloseAll();
            if (key[(cut + 1)..] is var which && which == "*") deck.OpenAll();
            else if (deck.Sections.FirstOrDefault(s => s.Shown && (s.Key == which || s.Key.EndsWith("|" + which))) is { } s) deck.GoTo(s.Key);
            else Console.WriteLine($"No section \"{which}\" on {key[..cut]}: {string.Join(", ", deck.Sections.Where(x => x.Shown).Select(x => x.Key))}");
            return;
        }
        if (key.EndsWith(":left"))   // as on a PC where some of what is recommended is off. Only what is shown changes
        {
            CheckOpen(key[..^5]);
            foreach (var v in StillOn().Where((_, i) => i % 3 == 0).ToList()) v.SetOn(false);
            RefreshListPage();
            return;
            IEnumerable<TweakVM> StillOn() => RecommendedSet(TabScope()).Where(v => v.IsOn);
        }
        if (key.StartsWith("customize:"))
        {
            SelectNav("customize");
            UpdateLayout();
            _deck.GoTo("customize|" + key["customize:".Length..]);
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
        if (key == "home:pending")   // as on a PC where nothing was done yet
        {
            SelectNav("home");
            HomeTodoTitle.Text = "231 pending"; HomeTodoMark.Glyph = "\uE945"; HomeTodoMark.Level = 0.1;
            HomeAllOn.Visibility = HomeCleanNote.Visibility = Visibility.Collapsed;
            ReviewChoices.Visibility = ApplyAllButton.Visibility = Visibility.Visible; ApplyAllButton.IsEnabled = true; ShowCustomWord();
            return;
        }
        if (key == "profile") { ((IPageHost)this).GoTo("settings:Profiles"); ShowProfileExample(); return; }
        if (key == "search:") { SearchAllBox.Text = ""; SelectNav("search"); return; }
        if (key.StartsWith("search:")) { SearchAllBox.Text = key["search:".Length..]; SelectNav("search"); return; }
        if (key.StartsWith("settings:"))
        {
            if (_navByKey["settings"].IsChecked != true) _navByKey["settings"].IsChecked = true;
            ProfileNameBox.Text = ProfileAboutBox.Text = "";
            UpdateLayout();
            _setDeck.CloseAll();
            ShowSettingsSection(key["settings:".Length..]);
            return;
        }
        if (key == "power:unfit") { CheckOpen("power"); foreach (var g in _groups.Take(1)) g.Refresh(0, 5, 3); return; }
        if (key == "health:history") { SelectNav("health"); HealthPanel.OpenHistory(); return; }
        if (key == "drivers:saved") { SelectNav("drivers"); DriversPanel.ShowExample(); return; }
        if (key == "drivers:none") { SelectNav("drivers"); DriversPanel.ShowExample(newer: false); return; }
        if (key == "cleaner:before") { (_settings.CleanedAt, _settings.CleanedBytes) = (DateTime.Today.AddDays(-9), 3_300_000_000); SelectNav("cleaner"); CleanerPanel.ShowLastClean(); return; }
        if (key.StartsWith("custom:")) { SelectNav("custom"); if (key is "custom:fresh" or "custom:apps" or "custom:wanted") CustomPanel.Fill(CustomRows(true)); CustomPanel.ShowExample(key["custom:".Length..]); return; }
        if (key == "winapps:ticked") { SelectNav("winapps"); DebloatAppsPanel.ShowTickedExample(); return; }
        if (key == "winapps:removed") { SelectNav("winapps"); DebloatAppsPanel.ShowRemovedExample(); return; }
        if (key == "restore:backups") { SelectNav("restore"); RestorePanel.ShowBackupsExample(); return; }
        if (key == "health") { SelectNav("health"); HealthPanel.ShowExample(); return; }
        if (key.StartsWith("gear:")) { SelectNav("gear"); GearPanel.ShowExample(key["gear:".Length..]); return; }
        if (key.StartsWith("utilities:") && key != "utilities:dns") { SelectNav("utilities"); UtilitiesPanel.ShowTroubleExample(key == "utilities:trouble" ? null : key["utilities:".Length..]); return; }
        if (key.StartsWith("hunt")) { SelectNav("utilities"); UtilitiesPanel.ShowHuntExample(key.Split(':')[^1]); return; }
        if (key == "temps:driver") { SelectNav("temps"); MonitorPanel.ShowExample(noDriver: true); return; }
        if (key.StartsWith("temps:")) { SelectNav("temps"); MonitorPanel.ShowExample(double.Parse(key["temps:".Length..])); return; }
        if (key == "utilities:dns") { SelectNav("utilities"); UtilitiesPanel.ShowDnsExample(); return; }
        if (key.StartsWith("cleaner:")) { SelectNav("cleaner"); CleanerPanel.ShowDriveExample(key == "cleaner:files"); return; }
        if (key == "apps:found") { SelectNav("apps"); AppsPanel.ExampleFound(); return; }
        if (key == "apps:missing") { SelectNav("apps"); AppsPanel.ExampleMissing(); return; }
        if (key == "winapps:safe") { SelectNav("winapps"); DebloatAppsPanel.ShowSafeExample(); return; }
        if (key == "apps:file") { SelectNav("apps"); AppsPanel.ExampleList(); return; }
        if (key is "apps:both" or "apps:remove") { SelectNav("apps"); AppsPanel.ExampleTicks(key == "apps:both"); return; }
        if (key == "apps:several") { SelectNav("apps"); AppsPanel.ShowUninstall(); AppsPanel.ExamplePrograms(picked: true); return; }
        if (key == "apps:leftovers") { SelectNav("apps"); AppsPanel.ShowUninstall(); AppsPanel.ExamplePrograms(true); return; }
        if (key is "apps:updates" or "apps:uninstall" or "apps:list") { ((IPageHost)this).GoTo(key); return; }
        SelectNav(key);
        if (key == "apps") _ = AppsPanel.CheckUpdatesAsync();   // the made-up updates, on the apps' own rows
        if (key == "restore") RestorePanel.ShowExample();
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

    internal IReadOnlyList<TweakVM> CheckAll => _vms;

    /// <summary>The question with ticks, the ways it can look: everything, a section open with some unticked, one tab, and an undo.</summary>
    internal IEnumerable<(string Name, Ui.PickWindow Window)> CheckPicks()
    {
        var all = _vms.Where(v => InHomeSet(v)).OrderBy(v => v.T.OneShot ? 1 : 0).ToList();
        // as if little of it had been done yet
        var shelf = ShelfFor(null, all) with { Optional = _vms.Where(v => !v.T.OneShot && !all.Contains(v) && v.V.Fit != Core.Fit.Unavailable && v.T.ChoiceLabel?.Contains("default", StringComparison.OrdinalIgnoreCase) != true).ToList() };
        yield return ("choose all", new(ApplyQuestion(all, false, true, shelf), all, shelf));
        var optional = new Ui.PickWindow(ApplyQuestion(all, false, false, shelf), all, shelf);
        optional.MoreKey.IsChecked = true;
        yield return ("choose optional", optional);
        var added = new Ui.PickWindow(ApplyQuestion(all, false, false, shelf), all, shelf);
        foreach (var r in added.CheckMore.Take(2).SelectMany(g => g.Rows).Where(r => r.Vm.T.Id is "opt.no-memory-integrity" or "opt.no-virtualization-based-security" or "browsers.edge-remove")) r.Picked = true;
        added.MoreKey.IsChecked = true;
        added.CheckMore[0].Open = true;
        yield return ("choose optional open", added);
        var longest = new Ui.PickWindow(ApplyQuestion(all, false, false, shelf), all, shelf);
        longest.MoreKey.IsChecked = true;
        longest.CheckMore[0].Open = true;
        yield return ("choose longest", longest);
        var mine = new Ui.PickWindow(ApplyQuestion(all, false, false, shelf), all, shelf);
        foreach (var r in mine.CheckMore.Take(2).SelectMany(g => g.Rows).Where(r => r.Vm.T.Id is "opt.no-memory-integrity" or "browsers.edge-remove")) r.Picked = true;
        mine.MoreKey.IsChecked = true; mine.ListKey.IsChecked = true;
        yield return ("choose added", mine);
        var find = new Ui.PickWindow(ApplyQuestion(all, false, false, shelf), all, shelf);
        find.FindBox.Text = "edge";
        yield return ("choose search", find);
        var none = new Ui.PickWindow(ApplyQuestion(all, false, false, shelf), all, shelf);
        none.FindBox.Text = "zebra";
        yield return ("choose search none", none);
        var done = new Ui.PickWindow(ApplyQuestion(new List<TweakVM>(), false, false, shelf), new List<TweakVM>(), shelf);
        yield return ("choose all on", done);
        var some = new Ui.PickWindow(ApplyQuestion(all, false, false), all);
        var first = some.CheckGroups[0];
        first.Open = true;
        first.Rows[1].Picked = first.Rows[3].Picked = false;
        some.CheckGroups[2].All = false;
        yield return ("choose some", some);
        var gaming = all.Where(v => v.PageKey == "gaming").ToList();
        yield return ("choose tab", new(ApplyQuestion(gaming, false, false), gaming));
        yield return ("choose few", new(ApplyQuestion(gaming.Take(3).ToList(), true, false), gaming.Take(3).ToList()));
        var once = all.Where(v => v.T.OneShot).ToList();
        yield return ("choose clean-ups", new(ApplyQuestion(once, false, false), once));
        // removing Windows apps: a few of every kind, and only ones that are easy to get back
        List<Ui.WinAppVM> Apps(Func<Ui.WinAppVM, bool> which, int n) => Core.WinAppCatalog.All.Where(d => d.Tier != Core.RemoveTier.Protected).Select(d => new Ui.WinAppVM(d)).Where(which).Take(n).ToList();
        var some3 = Apps(a => a.Def.Tier == Core.RemoveTier.Perm, 3).Concat(Apps(a => a.Def.Tier != Core.RemoveTier.Perm && a.HasWarning, 3)).Concat(Apps(a => a.Def.Tier == Core.RemoveTier.Core && !a.HasWarning, 2)).Concat(Apps(a => a.Def.Tier == Core.RemoveTier.Ok && !a.HasWarning, 5)).ToList();
        yield return ("choose apps", Ui.AppPicks.Window(some3));
        var programs = new (string Name, string Maker, double Gb)[] { ("NVIDIA Graphics Driver 581.1", "NVIDIA Corporation", 1.3), ("Microsoft Visual C++ 2015-2022 Redistributable (x64)", "Microsoft Corporation", 0.02), ("Malwarebytes", "Malwarebytes", 0.4), ("Example Racing Game", "Example Studios", 94.2), ("Discord", "Discord Inc.", 0.62), ("Old Toolbar", "Unknown Maker", 0) }
            .Select(p => new Ui.ProgramVM(new(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, p.Name, p.Name, p.Maker, "1.0", (long)(p.Gb * (1L << 30)), new DateTime(2026, 6, 1), null, null, "x", false))).ToList();
        yield return ("choose programs", Ui.ProgramPicks.Window(programs, new[] { "Example Editor" }));
        yield return ("choose store apps", Ui.ProgramPicks.Window(Core.AppCatalog.All.Where(a => a.Name is "Steam" or "Discord" or "Spotify" or "OBS Studio").Select(a => new Ui.AppCardVM(a)).ToList()));
        foreach (var (key, each) in new[] { ("choose profile", 2), ("choose profile few", 40) })
        {
            var file = ExampleProfile(each);
            var plan = Ui.ProfilePlan.For(file, _vms);
            yield return (key, new(ProfileQuestion(file, file.Name, plan), plan.Ready, ProfileShelf(plan)));
            if (each == 2)
            {
                var read = new Ui.PickWindow(ProfileQuestion(file, file.Name, plan), plan.Ready, ProfileShelf(plan));
                read.MoreKey.IsChecked = true; read.CheckMore[0].All = true;
                yield return ("choose profile read first", read);
            }
        }
        var updates = new (string Id, string Name, string From, string To, long Mb)[] { ("Discord.Discord", "Discord", "1.0.9180", "1.0.9201", 118), ("OBSProject.OBSStudio", "OBS Studio", "31.0.1", "32.0.2", 152), ("Valve.Steam", "Steam", "2.10.91.91", "3.0.0.1", 0), ("VideoLAN.VLC", "VLC media player", "3.0.20", "3.0.21", 43) }
            .Select(u => new Ui.UpdateVM(new(u.Id, u.Name, u.From, u.To, "winget"), false) { About = new(null, u.Mb << 20) }).ToList();
        yield return ("choose updates", Ui.UpdatePicks.Window(updates, u => u.Name == "Steam" ? "Its setup finished, but the old version is still there. Restart the app or the PC, or skip it." : ""));
        yield return ("choose repairs", Ui.RepairPicks.Window(ExampleFindings()));
        var programs2 = Ui.CleanerPage.CheckExample();
        yield return ("choose clean", Ui.CleanPicks.Window(programs2, "Brave and Steam"));
        var opened = Ui.CleanPicks.Window(programs2, "");
        opened.CheckGroups[0].Open = true;
        opened.CheckGroups[0].Rows[1].Picked = false;
        opened.CheckGroups[^1].All = false;
        yield return ("choose clean open", opened);
        yield return ("choose apps safe", Ui.AppPicks.Window(Apps(a => a.Def.Tier == Core.RemoveTier.Ok && !a.HasWarning, 4)));
    }

    internal static List<Core.TweakDoctor.Finding> ExampleFindings() => new (string Area, string Title, string Problem, bool Restart)[]
    {
        ("Services", "Windows Update is disabled", "Windows gets no security updates, and the Store can't install apps.", false),
        ("Boot settings", "Games are forced onto the slow HPET timer (useplatformclock)", "An old tip that lowers FPS and adds stutter on any modern PC.", true),
        ("Security", "The firewall is off (public networks)", "Other devices on a public Wi-Fi can reach this PC.", false),
        ("Performance", "SSD TRIM is switched off", "The drive slows down and wears faster over time.", false),
        ("Stability", "The page file is switched off", "Games and programs crash when memory runs out.", true),
    }.Select((f, i) => new Core.TweakDoctor.Finding("example." + i, f.Area, f.Title, f.Problem, "Puts it back to Windows' default", f.Restart, () => { }, () => false)).ToList();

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
            ApplyAllButton.ToolTip = ApplyAllNote(_vms.Where(v => InHomeSet(v) && !v.T.OneShot).Take(3).ToList()); ApplyAllButton.IsEnabled = true; ShowCustomWord();
        }
        ReviewChoices.IsChecked = part == "recommendations";
        ResetSplash();
        RestartBar.BeginAnimation(OpacityProperty, null);
        switch (part)
        {
            case "picked":
                AppsPanel.ExampleTicks(true); break;
            case "loading": StartupPanel.Loading.Visibility = Visibility.Visible; foreach (var l in new[] { StartupPanel.SlowList, StartupPanel.OnList, StartupPanel.OffList, StartupPanel.RemovedList }) ((Section)l.Parent).Visibility = Visibility.Collapsed; break;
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
                DriversPanel.StageText.Text = TrapShack.Ui.Drivers.DriversPage.StageOf("Realtek Audio", "Downloading from Microsoft", 1, 3); DriversPanel.PercentText.Text = "38%"; DriversPanel.Bar.Level = 0.38;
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
