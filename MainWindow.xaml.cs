using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TrapShack.Core;
using TrapShack.Tweaks;
using TrapShack.Ui;

namespace TrapShack;

public partial class MainWindow : Window, IPageHost
{
    readonly TweakEngine _engine = new();

    SystemInfo _sys = SystemInfo.Current;
    List<TweakVM> _vms = new();
    PageDef? _page;
    readonly Dictionary<RadioButton, string> _navKeys = new();
    readonly Dictionary<string, RadioButton> _navByKey = new();
    bool _loaded;
    bool _busy;
    bool _searching, _restartArmed;
    readonly HashSet<string> _restartIds = new();
    string? _restartNote;

    long _builtAfter, _xamlAfter;

    public MainWindow()
    {
        StartClock.Reached("window fields");
        if (CheckMode) (PcFacts.Pretend, PcFacts.Now) = (true, PcFacts.Example);   // pictures and tests show a made-up PC
        InitializeComponent();
        SetUpSections();
        _xamlAfter = SinceStart();
        // a small screen, or one scaled to 125% or 150%, can be smaller than the window's usual size: never open bigger than it
        var screen = SystemParameters.WorkArea;
        MinWidth = Math.Min(MinWidth, screen.Width);
        MinHeight = Math.Min(MinHeight, screen.Height);
        Width = Math.Min(Width, screen.Width);
        Height = Math.Min(Height, screen.Height);
        SourceInitialized += (_, _) => { WorkArea.Hook(this); _ownShape = WindowShape.Prepare(this); ShapeWindow(); };   // maximised = the screen minus the taskbar
        LocationChanged += (_, _) => ShapeWindow();   // snapped, or pulled away from the edge again
        Closing += OnWindowClosing;
        if (!CheckMode) WindowPlace.Keep(this, _settings);   // after the line above: a close that is called off saves nothing
        TaskbarProgress.Attach(this);
        SmoothScroll.Install();
        _ = new KeepGoing(this, () => _busy || _updateInstalling || _driversPage is { AtWork: true } || _cleanerPage is { Busy: true }, WaitWhy, () => _closeConfirmed = true);
        Action<string> cleanupDone = msg => Dispatcher.InvokeAsync(() => SetStatus(msg));
        DiskCleanup.Finished += cleanupDone;
        Closed += (_, _) => DiskCleanup.Finished -= cleanupDone;
        Closing += (_, e) => { if (!e.Cancel) Notice.Remove(new System.Windows.Interop.WindowInteropHelper(this).Handle); };   // no icon stays behind near the clock
        BuildNav();
        StartClock.Reached("menu");
        _effectsReady = false;
        StartAnimationCheck.IsChecked = _settings.StartAnimation;
        SmoothCheck.IsChecked = SmoothScroll.On = _settings.SmoothScrolling;
        LightCheck.IsChecked = _settings.LightTheme;
        HeatCheck.IsChecked = _settings.HeatWarning;
        TrapShack.Ui.ThemeMode.SetGround(_settings.Background);
        if (_settings.LightTheme) TrapShack.Ui.ThemeMode.Apply(true);   // after the window is built, so the terminal keeps its dark look
        _effectsReady = true;
        QuickPop.Closed += (_, _) => _quickClosed = DateTime.Now;
        foreach (var bar in ColorBars) { bar.State = _hsv; bar.Picking += OnAccentPicking; bar.Picked += OnAccentPicked; }
        Apply.SetConsole(_settings.ShowConsole);
        Apply.ConsoleToggled += on => { _settings.ShowConsole = on; _settings.Save(); };
        _builtAfter = SinceStart();
    }

    // =============================================================================================
    // Startup
    // =============================================================================================

    async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ = Sensors.StartEarly();   // beside the checks below, so Home opens with temperatures
        var clock = Stopwatch.StartNew();
        var shownAfter = SinceStart();
        // Home's "can be freed" figure: the last result shows at once; a fresh scan runs first thing once the window is up.
        if (_settings.LastCleanBytes >= 0)
        {
            ShowCleanFigure(_settings.LastCleanBytes);
        }
        PlaySplash();
        var probeCached = false;
        var steps = new System.Text.StringBuilder();
        var slowChecks = new List<(string Id, long Ms)>();   // the slowest checks go into the log, to find what slows startup
        void Step(string name) { steps.Append($"{name} {clock.ElapsedMilliseconds} ms, "); }
        try
        {
            // the few checks that need PowerShell take seconds: start them now, alongside the scans below
            var slow = Task.Run(Catalog.WarmSlowChecks);
            SetSplash("Detecting your hardware", 0.14);
            await Task.Run(() => _sys = SystemInfo.Detect()); Step("hardware");

            SetSplash("Scanning apps, services and scheduled tasks", 0.45);
            // The slow hardware checks only change with Windows itself: on the same build, start with last run's answers
            // and re-read them quietly once the window is up.
            probeCached = _settings.ProbeKey == _sys.ProbeKeyNow;
            if (probeCached) _sys.UseCachedProbe(_settings.ProbeSsd, _settings.ProbeRecall, _settings.ProbeGpus);
            await Task.Run(() => Parallel.Invoke(
                () => { if (!probeCached) StartClock.Time("hardware details", () => _sys.ProbeSlow()); },
                () => StartClock.Time("task list", Caches.RefreshTasks),
                () => StartClock.Time("app list", Caches.RefreshAppx)));
            if (!probeCached) SaveProbe(); Step("apps and tasks");

            SetSplash($"Choosing settings for your {_sys.CpuBrand} processor and {GpuBrand}", 0.74);
            var tweaks = await Task.Run(() => Catalog.Build());
            _engine.All = tweaks;
            if (!CheckMode)
                try { _engine.AdoptRetired(Catalog.Retired, tweaks); }
                catch (Exception ex) { Log.Error("Moving merged settings' originals: " + ex.Message); }   // still saved where they were; tried again next start
            TweakVM.HasBattery = _sys.IsLaptop;
            CleanerEngine.HardDisk = _sys.SystemDriveIsSsd == false;
            _vms = tweaks.Select(t => new TweakVM(t, Judge(t))).ToList(); Step("settings list");

            TweakVM.HasBackup = _engine.HasBackup;
            PcDiagnosis.LeftToClean = () => _settings.LastCleanBytes;
            SetSplash("Reading what is already applied", 0.9);
            try { await slow; } catch (Exception ex) { Log.Error("Slow checks: " + ex.Message); }
            // What is ALREADY applied on this PC, whoever applied it.
            // read in parallel: each setting is checked on its own, so this is several times faster than one by one
            var states = await Task.Run(() => _vms.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount, 2, 8))
                                                  .Select(v =>
                                                  {
                                                      var took = Stopwatch.StartNew();
                                                      try { return _engine.IsApplied(v.T); } catch { return false; }
                                                      finally { lock (slowChecks) slowChecks.Add((v.T.Id, took.ElapsedMilliseconds)); }
                                                  }).ToList());
            for (var i = 0; i < _vms.Count; i++) _vms[i].SetOn(states[i]); Step("what is applied");
            BuildClashMap();
        }
        catch (Exception ex)
        {
            Log.Error("Startup scan failed: " + ex);
            Dialogs.Info(this, "Some settings couldn't be read", "TrapShack couldn't read the state of every setting on this PC. The ones it couldn't read are left alone. " +
                "Close TrapShack and open it again to have them read once more.\n\nThe error was: " + ex.Message);
        }

        if (Moves) await FinishSplashAsync();
        else
        {
            SetSplash("Ready", 1.0);
            var wait = 350 - (int)clock.ElapsedMilliseconds;   // only long enough not to flash on a very fast PC
            if (wait > 0) await Task.Delay(wait);
        }

        _loaded = true;
        HookHomeLive();
        StartSilentRecheck();
        PreloadSystemInfo();
        _ = PreloadTabFiguresAsync();
        _ = BackgroundStartAsync(probeCached);
        ShowStatusPc();
        ShowIdleStatus();
        FindImproved();
        UpdateImproved();
        UpdatePutBack();
        Navigate("home");
        FadeOutSplash();
        Log.Quiet($"Opened: code started after {App.CodeStartedAfter} ms, page layouts loaded after {_xamlAfter} ms, window built after {_builtAfter} ms, shown after {shownAfter} ms, ready after {SinceStart()} ms ({steps}probe {(probeCached ? "cached" : "read")}); graphics tier {RenderCapability.Tier >> 16}; parts: {StartClock.Report()}; slowest checks: " +
            string.Join(", ", slowChecks.OrderByDescending(x => x.Ms).Take(8).Select(x => $"{x.Id} {x.Ms} ms")));

        CheckReady.TrySetResult();
        if (CheckMode) return;   // the page check opens every page itself; no questions, and nothing written

        StartUpdateChecks();   // quiet background check; a popup only if a newer version is published
        if (_engine.State.LoadProblem is { } undoProblem) Dialogs.Info(this, "The undo file was damaged", undoProblem);
        if (Privileges.OtherSignedInUser() is { } signedIn && !_engine.State.Has("app.account-note/" + signedIn))
        {
            _engine.State.Set("app.account-note/" + signedIn, "1");   // said once, not at every start
            Dialogs.Info(this, "Running as another account",
                $"You're signed in as {signedIn}, but TrapShack is running as {Environment.UserName}. Personal settings (look, Explorer, games) would change for {Environment.UserName} only. " +
                "To tweak your own account, give it administrator rights first.");
        }
        await OfferToFinishInterruptedApplyAsync();
        // settings are off for a test: after the restart it asked for, the question is what you came back for
        if (_settings.Hunt is { } hunt && !(hunt.Over && hunt.SetAt != null)) ((IPageHost)this).GoTo("hunt");

        if (!_engine.State.Has("app.welcomed"))
        {
            _engine.State.Set("app.welcomed", DateTime.Now.ToString("o"));
            await Task.Delay(450);
            await ShowWelcomeAsync();
        }
    }

    /// <summary>
    /// Fail-safe: if the app or the PC stopped while a setting was being applied, that setting may be half-done.
    /// Offer to put it back the way it was (TrapShack saved the original values before it changed anything).
    /// </summary>
    async Task OfferToFinishInterruptedApplyAsync()
    {
        var id = _engine.State.Get(TweakEngine.PendingKey);
        if (string.IsNullOrEmpty(id)) return;
        var vm = _vms.FirstOrDefault(v => v.T.Id == id);
        var tweak = vm?.T ?? Catalog.Retired.FirstOrDefault(t => t.Id == id);   // it may have been merged into another one since
        if (tweak == null) { _engine.State.Remove(TweakEngine.PendingKey); return; }
        if (!Dialogs.Confirm(this, "A change was interrupted",
                $"TrapShack was closed while it was applying \u201c{tweak.Title}\u201d, so it may be only partly applied.\n\n" +
                "Put it back the way it was? (You can apply it again afterwards.)", "Put it back", "Leave it"))
        {
            _engine.State.Remove(TweakEngine.PendingKey);
            return;
        }
        var err = await Task.Run(() => { try { _engine.RevertSaved(tweak); LiveSettings.Tell(new[] { tweak }); return null; } catch (Exception ex) { Log.Error($"Put back {tweak.Id}: {ex}"); return PlainError.Say(ex); } });
        if (vm != null) vm.SetOn(await Task.Run(() => _engine.IsApplied(vm.T)));
        else _ = SilentRecheckAsync();
        _engine.State.Remove(TweakEngine.PendingKey);   // only now: closing the app on the question asks again next time
        if (err != null) Log.Error($"Undo of interrupted {id}: {err}");
        else Log.Info($"Interrupted {id} put back");
        RefreshViews();
    }

    static long SinceStart() => StartClock.SinceStart();

    /// <summary>
    /// Work that isn't needed to show the app, done once the window is up, a few jobs at a time so the first seconds stay
    /// smooth: PC Cleaner's quick look (Home's "can be freed"), the installed-apps scan, the slow hardware re-check (when
    /// cached), then the lists of the My PC pages. Opening a page earlier simply starts its own
    /// job straight away. Everything here only reads.
    /// </summary>
    async Task BackgroundStartAsync(bool probeCached)
    {
        // waits for one job, but never longer than a little while: a slow job must not hold up the ones after it
        static async Task One(Func<Task> job, int maxSeconds = 20)
        {
            try { await Task.WhenAny(job(), Task.Delay(TimeSpan.FromSeconds(maxSeconds))); }
            catch (Exception ex) { Log.Error("Background start: " + ex.Message); }
            await Task.Delay(150);   // a short breath between jobs
        }
        try
        {
            await Task.Delay(400);
            _newestUpdate = await Task.Run(HealthHistory.NewestUpdate);
            if (_putBack.Count > 0) UpdatePutBack();
            _ = DriversPanel;   // shows what the last check found, at once
            // read again every time the app opens: it takes a moment, and a BIOS setting or a part may have changed since
            await One(() => FpsPanel.LoadAsync(true), 60);
            await One(QuietCleanerScanAsync, 30);
            // these mostly wait for Windows, so they are read side by side and their pages fill in sooner
            var together = new List<Task> { One(() => AppsPanel.ScanAsync()) };
            if (probeCached)
                together.Add(One(async () =>
                {
                    var before = HardwareLine;
                    await Task.Run(() => _sys.ProbeSlow());
                    SaveProbe();
                    if (HardwareLine != before) ShowStatusPc();
                }));
            together.Add(One(() => StartupPanel.LoadAsync()));
            together.Add(One(() => RestorePanel.LoadAsync()));
            await Task.WhenAll(together);
            await One(BuildRemainingPagesAsync);
            await One(() => DebloatAppsPanel.LoadAsync());
            await One(WarmPagesAsync, 40);
            // the driver check asks Microsoft and AMD online, so it goes last
            await Task.Delay(500);
            DriversPanel.Prefetch();
            // the same for PC Health, so its score is never from before a repair or a restart
            await Task.WhenAll(One(() => HealthPanel.LoadAsync(), 60), One(() => AppsPanel.CheckUpdatesAsync(), 60));
        }
        catch (Exception ex) { Log.Error("Background start: " + ex.Message); }
    }

    void SaveProbe()
    {
        _settings.ProbeKey = _sys.ProbeKeyNow;
        _settings.ProbeSsd = _sys.SystemDriveIsSsd;
        _settings.ProbeRecall = _sys.RecallFeatureState;
        _settings.ProbeGpus = _sys.Gpus.ToList();
        _settings.Save();
    }

    /// <summary>Shown once, the first time the app runs.</summary>
    async Task ShowWelcomeAsync()
    {
        var pending = _vms.Count(v => InHomeSet(v) && !v.T.OneShot && !v.IsOn);   // the same count as Home's
        var locked = _vms.Count(v => v.V.Fit == Fit.Unavailable && !v.IsOn);
        var gpu = _sys.Gpus.Count > 0 ? string.Join(" + ", SystemInfo.CardsFirst(_sys.Gpus, g => g).Take(2)) : "Graphics not detected";

        var message =
            "We've scanned this PC and tailored everything to it:\n\n" +
            $"•  {_sys.OsName}\n" +
            $"•  {_sys.Cpu}\n" +
            $"•  {gpu}\n" +
            $"•  {_sys.RamGb:0.#} GB RAM, {_sys.Storage}, {_sys.DeviceType}\n\n" +
            (pending > 0
                ? $"{pending} recommended setting{(pending == 1 ? " is" : "s are")} ready for this PC."
                : "Everything recommended for this PC is already applied.") +
            (locked > 0
                ? $" {locked} other setting{(locked == 1 ? " doesn't" : "s don't")} suit it and {(locked == 1 ? "is" : "are")} locked, so you can't apply {(locked == 1 ? "it" : "them")} by mistake."
                : "") +
            "\n\nNothing has been changed, and nothing is ever applied until you switch it on or press an Apply button yourself. Every change can be switched off again.";

        Dialogs.Info(this, "Welcome to TrapShack Tweak Utility", message);
        await Task.CompletedTask;
    }

    // What this PC has taught the app about a setting (kept in state.json):
    const string ResetKey = "app.reset/";            // how many times Windows switched it back after TrapShack set it
    const string ResetNotedKey = "app.reset-noted/"; // the current switch-back has been counted
    const string KeepWindowsKey = "app.keep-windows/";// you pressed "Keep as is" for it
    const string CantKey = "app.cant/";               // this PC did not take it when it was applied (on which Windows build)
    const string RanKey = "app.ran/";                 // when a one-time action last ran

    /// <summary>
    /// Decides how well a tweak fits this PC. On top of the hardware checks: a setting that Windows keeps switching
    /// back on this PC, or one you chose to leave as Windows has it, is no longer part of Apply recommended (it can
    /// still be switched on by hand), so it doesn't keep coming back.
    /// </summary>
    Verdict Judge(Tweak t)
    {
        var v = JudgeCore(t);
        if (v.Fit != Fit.Recommended) return v;
        if (_engine.State.Has(KeepWindowsKey + t.Id))
            return Verdict.Opt("You chose to leave this as it is, so Apply recommended leaves it out. You can still use it yourself.");
        if (_engine.State.Get(CantKey + t.Id) == WindowsBuild)
            return Verdict.Opt("This PC didn't take this setting when it was applied, so Apply recommended leaves it out. You can still try its switch, and it is offered again after a big Windows update.");
        if (int.TryParse(_engine.State.Get(ResetKey + t.Id), out var resets) && resets >= 2)
            return Verdict.Opt("Windows switches this back by itself on this PC, so Apply recommended leaves it out. You can still switch it on.");
        return v;
    }

    static string WindowsBuild => Environment.OSVersion.Version.Build.ToString();

    /// <summary>
    /// After an apply: settings this PC refused, or that read as off again once everything was done, stop counting as
    /// recommended here. Home then says everything is on when everything this PC can take is on.
    /// </summary>
    int LeaveOutWhatThisPcCant(IEnumerable<TweakVM> tried)
    {
        if (!Privileges.IsAdmin) return 0;   // then it isn't the PC that refused
        var refused = tried.Where(v => !v.T.OneShot && !v.IsOn && v.V.Fit == Fit.Recommended).ToList();
        foreach (var v in refused)
        {
            _engine.State.Set(CantKey + v.T.Id, WindowsBuild);
            _engine.State.Remove(SeenOnKey + v.T.Id);
            v.SetVerdict(Judge(v.T));
            Log.Info($"Left out from now on: {v.T.Title}. This PC did not take it.");
        }
        return refused.Count;
    }

    /// <summary>True when a one-time action (Disk Cleanup, temporary files) has run here before. Apply recommended then leaves it alone.</summary>
    bool RanBefore(Tweak t) => _engine.State.Has(RanKey + t.Id);

    /// <summary>
    /// A one-time clean-up that has nothing left to ask for: it ran, or you have used PC Cleaner, which clears the same places
    /// and leaves what you unticked. (Disk Cleanup would delete that too, the shader cache included.) Its own Run button always works.
    /// </summary>
    bool CleanUpDone(Tweak t) => RanBefore(t) || t.Id is DiskCleanupId or "extra.delete-temp" && _settings.CleanedAt != null;

    /// <summary>The recommended clean-ups that haven't been done in any way yet.</summary>
    internal List<TweakVM> CleanUpsLeft() => StillToApply(null).Where(v => v.T.OneShot).ToList();

    Verdict JudgeCore(Tweak t)
    {
        if (!_sys.Supported)
            return Verdict.No("TrapShack needs Windows 10 (version 2004 or newer) or Windows 11.");
        if (!_engine.IsAvailable(t))
            return Verdict.No("Not present on this PC.");

        return Recommended.Judge(t, _sys);
    }

    /// <summary>
    /// The status line's hardware, for any mix: "AMD CPU, NVIDIA GPU", "Intel CPU, AMD GPU", "Intel CPU, Intel Arc GPU".
    /// The dedicated card wins over built-in graphics; a part that can't be identified is left out rather than guessed.
    /// </summary>
    string HardwareLine
    {
        get
        {
            var cpu = _sys.IsAmdCpu ? "AMD" : _sys.IsIntelCpu ? "Intel"
                    : _sys.Cpu.Contains("Snapdragon", StringComparison.OrdinalIgnoreCase) || _sys.Cpu.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase) ? "Snapdragon"
                    : null;
            string? gpu = _sys.HasNvidiaGpu ? "NVIDIA" : _sys.HasAmdDiscreteGpu ? "AMD" : _sys.HasIntelArcGpu ? "Intel Arc" : null;
            if (gpu == null)
                foreach (var g in _sys.Gpus)
                {
                    if (g.Contains("AMD", StringComparison.OrdinalIgnoreCase) || g.Contains("Radeon", StringComparison.OrdinalIgnoreCase)) { gpu = "AMD"; break; }
                    if (g.Contains("Intel", StringComparison.OrdinalIgnoreCase)) { gpu = "Intel"; break; }
                    if (g.Contains("Qualcomm", StringComparison.OrdinalIgnoreCase) || g.Contains("Adreno", StringComparison.OrdinalIgnoreCase)) { gpu = "Qualcomm"; break; }
                }
            var parts = new List<string>();
            if (cpu != null) parts.Add(cpu + " CPU");
            if (gpu != null) parts.Add(gpu + " GPU");
            return parts.Count > 0 ? string.Join(", ", parts) : _sys.DeviceType;
        }
    }

    string GpuBrand =>
        _sys.HasNvidiaGpu ? "NVIDIA graphics" :
        _sys.HasAmdDiscreteGpu ? "AMD Radeon graphics" :
        _sys.HasIntelArcGpu ? "Intel Arc graphics" :
        _sys.Gpus.Count > 0 ? "integrated graphics" : "unknown graphics";

    // =============================================================================================
    // Navigation
    // =============================================================================================

    void OnStatusPcClick(object sender, RoutedEventArgs e) => SelectNav("system");

    /// <summary>A section of the top menu: its pill, its row of tabs, and the page it opens on.</summary>
    sealed record NavSection(RadioButton Pill, string Main, FrameworkElement? Tabs);
    readonly List<NavSection> _sections = new();
    readonly Dictionary<string, NavSection?> _sectionOf = new();
    readonly Dictionary<UIElement, TabSlot?> _slots = new();
    string _open = "home";   // the page that is showing

    void BuildNav()
    {
        foreach (var (rb, key) in new[] { (NavHome, "home"), (NavSystem, "system"), (NavTemps, "temps"), (NavSearch, "search"), (NavSettings, "settings") })
        {
            _navKeys[rb] = key; _navByKey[key] = rb;
            rb.PreviewMouseLeftButtonDown += OnNavReclick;
        }
        // Tweaks and Debloat have their lists as tabs of their own (PageTabs), so they need no row of pages
        var debloat = new NavSection(TopDebloat, "debloat", null);
        _sections.Add(debloat);
        _sectionOf["debloat"] = _sectionOf["winapps"] = debloat;
        _sectionOf["custom"] = null;   // opened from the Dashboard: it belongs to every part of the app
        PageTabs.Picked += OnTabPicked; PageTabs.ToolRun += OnRunNowClick;
        // Optimize is one page: its areas are the list on the left, so it has no tabs
        var optimize = new NavSection(TopOptimize, "optimize", null);
        _sections.Add(optimize);
        foreach (var key in PageDefs.AreaOrder.Append("optimize")) _sectionOf[key] = optimize;
        // the everyday jobs, in the order they have always had: cleaning first, then drivers and startup apps
        Section(TopUtilities, ("cleaner", "PC Cleaner"), ("drivers", "Drivers"), ("startup", "Startup apps"), ("apps", "Install apps"), ("utilities", "Repair tools"), ("restore", "Restore points"), ("health", "PC Health"), ("fps", "FPS check"), ("gear", "Test my gear"));

        void Section(RadioButton pill, params (string Key, string Title)[] pages)
        {
            // the list at the left, like the one on Tweaks
            var row = new SideColumn();
            var tabs = new Border { Child = row };
            var section = new NavSection(pill, pages[0].Key, tabs);
            _sections.Add(section);
            foreach (var (key, title) in pages)
            {
                var rb = new RadioButton { Style = (Style)FindResource("SectionTab"), Content = title, GroupName = "tabs" };
                var (kind, glyph) = TabMarks.GetValueOrDefault(key, ("ring", "\uE10C"));
                Dest.SetKind(rb, kind); Dest.SetGlyph(rb, glyph);
                rb.Checked += OnNavChecked;
                rb.PreviewMouseLeftButtonDown += OnNavReclick;
                _navKeys[rb] = key; _navByKey[key] = rb; _sectionOf[key] = section;
                row.Children.Add(rb);
            }
        }
    }

    /// <summary>A section in the top menu opens on its main page; clicking the open section again goes back there.</summary>
    void OnSectionClick(object sender, RoutedEventArgs e)
    {
        if (_loaded && ((FrameworkElement)sender).Tag is string key) SelectNav(key);
    }

    /// <summary>Clicking Settings again takes you back to its start: every section closed.</summary>
    void OnNavReclick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_loaded || sender is not RadioButton rb || rb.IsChecked != true || !_navKeys.TryGetValue(rb, out var key)) return;
        if (key == "settings") { _setDeck.CloseAll(); ColourOpen.IsChecked = false; }
    }

    void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (!_loaded) return;
        if (_navKeys.TryGetValue((RadioButton)sender, out var key)) Navigate(key);
    }

    void SelectNav(string key)
    {
        if (!_navByKey.TryGetValue(key, out var rb)) { if (_sectionOf.ContainsKey(key)) Navigate(key); return; }   // Optimize and its areas
        if (rb.IsChecked == true) Navigate(key);
        else rb.IsChecked = true;
    }

    /// <summary>Lights up the page's own button and its section, and nothing else.</summary>
    void MarkNav(string key)
    {
        var on = _navByKey.GetValueOrDefault(key);
        foreach (var rb in _navKeys.Keys) if (rb != on && rb.IsChecked == true) rb.IsChecked = false;
        var section = _sectionOf.GetValueOrDefault(key);
        foreach (var s in _sections) s.Pill.IsChecked = s == section;
        if (on != null) on.IsChecked = true;
    }

    /// <summary>Moves the section's row of tabs under the title of the page that is showing.</summary>
    void PlaceTabs(UIElement page)
    {
        if (!_slots.TryGetValue(page, out var slot)) _slots[page] = slot = FindSlot(page);
        if (slot == null) return;
        var tabs = _sectionOf.GetValueOrDefault(_open)?.Tabs;
        if (ReferenceEquals(slot.Content, tabs)) return;
        var focused = tabs?.IsKeyboardFocusWithin == true;
        if (tabs?.Parent is TabSlot from) from.Content = null;
        slot.Content = tabs;
        if (focused) Dispatcher.BeginInvoke(() => _navByKey[_open].Focus(), DispatcherPriority.Input);   // keyboard users stay on the tabs

        static TabSlot? FindSlot(DependencyObject at)
        {
            if (at is TabSlot s) return s;
            foreach (var child in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>())
                if (FindSlot(child) is { } found) return found;
            return null;
        }
    }

    /// <summary>The size the app is drawn for; any other window shows it larger or smaller, in the same proportions.</summary>
    const double DrawnWidth = 1672, DrawnHeight = 941;

    bool _ownShape;
    bool? _filled;
    double _shapeZoom;

    /// <summary>Round corners in a window, square ones when it fills its place.</summary>
    void ShapeWindow()
    {
        if (!_ownShape) return;
        var filled = WindowShape.Filled(this);
        if (filled == _filled && _shapeZoom == ShellZoom.ScaleX) return;
        (_filled, _shapeZoom) = (filled, ShellZoom.ScaleX);
        var r = filled ? 0 : WindowShape.Radius;
        WindowFill.CornerRadius = SplashBack.CornerRadius = WindowEdge.CornerRadius = new CornerRadius(r);
        BusyFill.CornerRadius = new CornerRadius(r / ShellZoom.ScaleX);   // this one is inside what grows with the window
        WindowEdge.Visibility = filled ? Visibility.Collapsed : Visibility.Visible;
        if (filled) SetResourceReference(BackgroundProperty, "BgBrush"); else Background = Brushes.Transparent;
    }

    void OnRootResized(object sender, SizeChangedEventArgs e)
    {
        ResizeShell();
        ShapeWindow();
        if (_ownShape) Dispatcher.InvokeAsync(ShapeWindow, DispatcherPriority.Background);   // Windows can say "snapped" a moment after the size
    }

    void ResizeShell()
    {
        var fit = Math.Min(RootGrid.ActualWidth / DrawnWidth, RootGrid.ActualHeight / DrawnHeight);
        if (fit > 1) fit = 1 + (fit - 1) * 0.65;   // a big screen shows more as well as larger, so nothing looks blown up
        var zoom = Math.Round(Math.Clamp(fit, 0.75, 1.8), 3);
        if (zoom == ShellZoom.ScaleX) return;
        ShellZoom.ScaleX = ShellZoom.ScaleY = zoom;
        // in a small window the pages keep the size of their words and sit closer together instead
        var pages = new ScaleTransform(PageFit.Extra(zoom), PageFit.Extra(zoom));
        foreach (var p in new FrameworkElement[] { SystemPanel, SearchPanel, TweakPanel, SettingsPanel, PageHost }) p.LayoutTransform = pages;
        if (System.Windows.Shell.WindowChrome.GetWindowChrome(this) is { IsFrozen: false } chrome) chrome.CaptionHeight = 72 * zoom;
    }

    /// <summary>The lines behind the Dashboard belong to it, so they scroll along in a window too low for the whole page.</summary>
    void OnHomeScrolled(object sender, ScrollChangedEventArgs e) => PageBackdrop.Shift = HomePanel.VerticalOffset;

    /// <summary>Small windows get a tighter menu and panel, so nothing is cut off.</summary>
    void OnShellResized(object sender, SizeChangedEventArgs e)
    {
        var w = ShellGrid.ActualWidth;
        FitTopNav(w);
        var small = RootGrid.ActualWidth < PageFit.SmallBelow;
        foreach (var p in new FrameworkElement[] { SystemPanel, SearchPanel, TweakPanel, SettingsPanel, PageHost }) { PageFit.SetSmall(p, small); PageFit.SetNarrow(p, RootGrid.ActualWidth < 1180); }
        HomeOsTile.Visibility = w < 1320 ? Visibility.Collapsed : Visibility.Visible;   // a narrow window keeps four hardware boxes so none is cut
    }

    void FitTopNav(double w)
    {
        // the search box folds to its magnifier first; in a narrower window still, the places in the top bar sit closer
        NavBadge.SetCompact(NavSearch, w < 1640);
        NavSearch.Width = w < 1640 ? 50 : 236;
        NavBadge.SetCompact(TopNav, w < 1440);   // the keys move closer together before anything can be cut off
    }

    void OnHomeJump(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is string key) SelectNav(key);
    }

    /// <summary>Shows one panel and hides the others.</summary>
    void ShowPanel(UIElement panel)
    {
        var changed = panel.Visibility != Visibility.Visible;
        foreach (var p in new UIElement[] { HomePanel, SystemPanel, SearchPanel, TweakPanel, SettingsPanel }.Concat(PageHost.Children.Cast<UIElement>()))
            p.Visibility = ReferenceEquals(p, panel) ? Visibility.Visible : Visibility.Collapsed;
        PageBackdrop.Home = ReferenceEquals(panel, HomePanel);
        PageBackdrop.Shift = PageBackdrop.Home ? HomePanel.VerticalOffset : 0;
        PageBackdrop.Visibility = PageBackdrop.Home ? Visibility.Visible : Visibility.Collapsed;   // the other pages are plain, so nothing competes with their lists
        PlaceTabs(panel);
        if (changed) Fx.Appear(panel);
        // the page's live graphics fill up from empty as it opens, once per visit
        Dispatcher.BeginInvoke(() => { if (panel.Visibility == Visibility.Visible) LiveMark.Replay(panel); }, DispatcherPriority.Loaded);
    }

    void Navigate(string key)
    {
        Leaving();
        if (_open == "search" && key != "search") RememberSearch();
        if (_open != key || _navByKey.GetValueOrDefault(key)?.IsChecked != true) { _open = key; MarkNav(key); }
        UpdateNavCounts();
        StopSensors();
        _page = null;
        foreach (var v in _vms ?? new()) v.OnAdvancedTab = false;   // only Debloat's own tab says it for them
        switch (key)
        {
            case "home": ShowPanel(HomePanel); RefreshHome(); break;
            case "system": ShowSystem(); break;
            case "temps": ShowPanel(MonitorPanel); MonitorPanel.Show(); break;
            case "settings": ShowSettings(); break;
            case "apps": ShowPanel(AppsPanel); _ = AppsPanel.ScanAsync(); break;
            case "winapps": ShowWinAppsTabs(); ShowPanel(DebloatAppsPanel); _ = DebloatAppsPanel.LoadAsync(); break;
            case "custom": ShowPanel(CustomPanel); FillCustom(); break;
            case "cleaner": ShowPanel(CleanerPanel); _ = CleanerPanel.LoadAsync(); break;
            case "drivers": ShowPanel(DriversPanel); break;   // it scans by itself the first time it opens
            case "utilities": UtilitiesPanel.Reopened(); ShowPanel(UtilitiesPanel); break;
            case "startup": ShowPanel(StartupPanel); _ = StartupPanel.LoadAsync(); break;
            case "restore": ShowPanel(RestorePanel); _ = RestorePanel.LoadAsync(); break;
            case "health": ShowPanel(HealthPanel); _ = HealthPanel.LoadAsync(); break;
            case "fps": ShowPanel(FpsPanel); _ = FpsPanel.LoadAsync(); break;
            case "gear": ShowPanel(GearPanel); break;
            case "search": ShowPanel(SearchPanel); _places = null; RunGlobalSearch(); _ = Dispatcher.BeginInvoke(() => SearchAllBox.Focus(), DispatcherPriority.Input); break;
            case "optimize": ShowTweakPage(PageDefs.OptimizationsPage, _area); break;
            default:
                var pd = PageDefs.Get(key);
                if (pd.Section == PageDefs.Optimizations) ShowTweakPage(PageDefs.OptimizationsPage, key);
                else ShowTweakPage(pd);
                break;
        }
    }

    string _area = PageDefs.AreaOrder[0];   // the Optimize area last open

    /// <summary>The panel beside the list says what a bigger change means on this PC, as soon as that is known.</summary>
    async Task ReadFactsAsync()
    {
        var before = PcFacts.Now;
        if (!ReferenceEquals(await PcFacts.ReadAsync(), before)) TweakWork.Refresh();
    }

    /// <summary>A page of settings: Debloat or Optimize, with its categories on the left and the chosen one beside them.</summary>
    void ShowTweakPage(PageDef page, string? area = null)
    {
        _page = page;
        ShowPanel(TweakPanel);
        _ = ReadFactsAsync();
        TweakWork.SideTitle = area != null ? "Tweaks" : "Debloat";
        TweakSafety.Visibility = area != null ? Visibility.Collapsed : Visibility.Visible;
        _cat = area;
        _show = ShowAll;
        if (area != null) _area = area;
        SearchBox.Text = "";
        TweakScroll.ScrollToTop();

        ApplyPageView();
    }

    void OnSearchAllChanged(object sender, TextChangedEventArgs e) => RunGlobalSearch();

    List<Place>? _places;       // made once per visit to the search page
    string? _justSetting;

    void OnGoPlace(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is Place p) ((IPageHost)this).GoTo(p.Key);
    }

    /// <summary>Clicking the row does the same as its button.</summary>
    void OnPlaceRow(object sender, MouseButtonEventArgs e)
    {
        if (!e.Handled) OnGoPlace(sender, e);
    }

    /// <summary>Enter opens the result on top, unless that is a setting: a switch is never flipped by it.</summary>
    void OnSearchAllKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || SearchAllList.Items.Count == 0 || SearchAllList.Items[0] is not Place p) return;
        e.Handled = true;
        ((IPageHost)this).GoTo(p.Key);
    }

    void RunGlobalSearch()
    {
        if (SearchAllBox == null || _vms == null) return;
        var q = SearchAllBox.Text.Trim();
        SearchAllHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowSearches(q.Length == 0);
        if (q.Length < 2)
        {
            SearchAllList.ItemsSource = null;
            SearchAllNone.Visibility = Visibility.Collapsed;
            SearchKindBar.Visibility = Visibility.Collapsed;
            SearchAllCount.Text = "Type at least two letters to search every page, tool, app and setting.";
            return;
        }
        // PC Health's buttons look for one setting by its name, so they get just that one
        var places = q == _justSetting ? new() : PlaceSearch.Find(_places ??= PlaceSearch.All(_sys.IsLaptop, DebloatAppsPanel.Installed), q);
        var hits = _vms.Select(v => (Vm: v, Rank: SettingSearch.Rank(v, q))).Where(x => x.Rank < 4).OrderBy(x => x.Rank).Take(80).ToList();
        var hitsOn = hits.Count(x => x.Vm.IsOn);
        SearchAllNone.Visibility = hits.Count + places.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchAllCount.Text = hits.Count + places.Count == 0 ? "No results"
            : string.Join(". ", new[] { places.Count > 0 ? Words.Count(places.Count, "page, tool or app", "pages, tools and apps") : "",
                                           hits.Count > 0 ? $"{Words.Count(hits.Count, "setting")}, {hitsOn} on" : "" }.Where(t => t.Length > 0));
        ShowSearchKinds(places.Select(p => p.Place).ToList(), hits.Count);
        if (_searchKind != ShowAll)
        {
            places = places.Where(p => PlaceSearch.Part(p.Place.Kind) == _searchKind).ToList();
            if (_searchKind != PlaceSearch.Settings) hits = new();
        }
        var view = new ListCollectionView(PlaceSearch.Order(places, hits, q));
        view.GroupDescriptions.Add(new ResultGroups());
        SearchAllList.ItemsSource = view;
    }

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (_page == null) return;
        ApplyPageView();
    }

    // =============================================================================================
    // List pages (Debloat and every Optimizations page): categories on the left, the chosen one on the right
    // =============================================================================================

    /// <summary>One entry in a page's category list.</summary>
    public sealed class RailItem : Notify
    {
        public string Key { get; init; } = "";
        /// <summary>The name on the tab; a long one is shortened there and shown in full on the card (Name).</summary>
        public string Title { get; init; } = "";
        string? _name;
        public string Name { get => _name ?? Title; init => _name = value; }
        public string Glyph { get; init; } = "";
        public List<TweakVM> Items { get; init; } = new();
        /// <summary>What a tab that isn't a list of settings says under its name.</summary>
        public string? Figure { get; set; }
        bool _sel; string _count = "";
        public bool Selected { get => _sel; set => Set(ref _sel, value); }
        public string CountText { get => _count; private set => Set(ref _count, value); }
        /// <summary>Everything recommended on it is on.</summary>
        public bool PicksOn { get => _picksOn; set => Set(ref _picksOn, value); }
        bool _picksOn; string _left = "";
        /// <summary>How much of it isn't: "2 left".</summary>
        public string Left { get => _left; set { if (Set(ref _left, value)) Raise(nameof(Says)); } }
        /// <summary>The count as a screen reader says it.</summary>
        public string Says => CountText.Contains(" / ") ? CountText.Replace(" / ", " of ") + " on" + (PicksOn ? ", all recommended on" : Left.Length > 0 ? ", recommended " + Left : "") : CountText;
        public void Refresh()
        {
            // what this PC doesn't have can't be switched on, so it isn't counted as if it were left to do
            var sw = Items.Where(v => !v.T.OneShot && v.T.ChoiceGroup == null && v.FitKind != nameof(Fit.Unavailable)).ToList();
            var on = sw.Count(v => v.IsOn);
            CountText = Figure ?? (sw.Count == 0 ? Words.Count(Items.Count, "setting") : $"{on} / {sw.Count}");
        }
    }

    string? _cat;                          // the category shown on the current page
    List<RailItem> _rail = new();
    List<object> _rows = new();
    List<PaneGroup> _groups = new();

    /// <summary>The categories of a page, in their natural order, each with an icon.</summary>
    List<RailItem> BuildRail(string key, List<TweakVM> pageItems)
    {
        var list = new List<RailItem>();
        if (key == PageDefs.OptimizationsPage.Key)
        {
            foreach (var area in PageDefs.AreaOrder.Concat(PageDefs.All.Where(p => p.Section == PageDefs.Optimizations).Select(p => p.Key)).Distinct())
            {
                var items = pageItems.Where(v => v.PageKey == area).OrderBy(v => Catalog.PlaceOf(area, v.T.Id)?.Place ?? int.MaxValue).ToList();
                if (items.Count == 0) continue;
                var pd = PageDefs.Get(area);
                list.Add(new RailItem { Key = area, Title = pd.Title, Glyph = pd.Glyph, Items = items });
            }
            foreach (var r in list) Recount(r);
            return list;
        }
        if (key == "debloat")
        {
            // two lists: what you won't miss, and what can cost you something
            var safe = pageItems.Where(v => Catalog.DebloatList(v.T.Id) == "Safe").ToList();
            var advanced = pageItems.Where(v => Catalog.DebloatList(v.T.Id) == "Advanced").ToList();
            list.Add(new RailItem { Key = "Safe", Title = "Safe", Glyph = "\uEA18", Items = safe.OrderBy(v => Catalog.DebloatRank(v.T.Id)).ToList() });
            list.Add(new RailItem { Key = "Advanced", Title = "Advanced", Glyph = "\uE7BA", Items = advanced.OrderBy(v => Catalog.DebloatRank(v.T.Id)).ToList() });
            foreach (var r in list) Recount(r);
            return list;
        }
        foreach (var g in pageItems.Select(v => v.Group).Distinct())
        {
            if (list.Any(r => r.Key == g)) continue;
            var items = pageItems.Where(v => v.Group == g).ToList();
            list.Add(new RailItem { Key = g, Title = g, Glyph = TweakGlyph.ForGroup(g, items), Items = items });
        }
        foreach (var r in list) Recount(r);
        return list;
    }

    /// <summary>Rows for a set of settings: settings that share one Windows value become one drop-down row.</summary>
    static List<object> BuildRows(IEnumerable<TweakVM> items, Func<TweakVM, bool> hit, string q)
    {
        var all = items.ToList();
        var rows = new List<object>();
        var done = new HashSet<string>();
        foreach (var v in all)
        {
            var g = v.T.ChoiceGroup;
            if (g == null) { if (hit(v)) rows.Add(v); continue; }
            if (!done.Add(v.Group + "|" + g)) continue;
            var opts = all.Where(o => o.T.ChoiceGroup == g && o.Group == v.Group).ToList();
            if (q.Length == 0 || g.Contains(q, StringComparison.OrdinalIgnoreCase) || opts.Any(hit)) rows.Add(new ChoiceVM(g, opts));
        }
        return rows;
    }

    /// <summary>The same question for a row that is already made.</summary>
    static bool RowHits(object row, Func<TweakVM, bool> hit, string q) => row switch
    {
        TweakVM v => hit(v),
        ChoiceVM c => c.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Options.Any(o => hit(o.Vm)),
        _ => false,
    };

    bool IsOptimizations => _page?.Key == PageDefs.OptimizationsPage.Key;

    /// <summary>The settings a page holds (the Optimizations page holds every Optimizations area).</summary>
    List<TweakVM> PageItems(PageDef page) => page.Key == PageDefs.OptimizationsPage.Key
        ? _vms.Where(v => PageDefs.Get(v.PageKey).Section == PageDefs.Optimizations).ToList()
        : _vms.Where(v => v.PageKey == page.Key).ToList();

    void ApplyPageView()
    {
        if (_page == null || _vms == null) return;
        var q = SearchBox.Text.Trim();
        var key = _page.Key;
        var pageItems = PageItems(_page);
        _searching = q.Length > 0;

        _rail = BuildRail(key, pageItems);
        if (_cat == null || _rail.All(r => r.Key != _cat)) _cat = _rail.FirstOrDefault()?.Key;
        foreach (var r in _rail) r.Selected = !_searching && r.Key == _cat;
        NamePage();
        foreach (var v in _rail.Where(r => r.Key == "Advanced").SelectMany(r => r.Items)) v.OnAdvancedTab = !_searching;
        var tool = key == "debloat" ? DebloatToolRow : null;
        PageTabs.Show(key == "debloat" ? DebloatTabs(_rail, null) : _rail);

        bool Hit(TweakVM t) => SettingSearch.Hit(t, q);

        // searching looks through every tab of the page; otherwise only the chosen one shows
        var groups = new List<PaneGroup>();
        if (_searching)
        {
            foreach (var r in _rail)
            {
                // the sections as they are, with only the rows that match; with several tabs each says which one it is on
                foreach (var g in CategoryGroups(_page, r))
                    if (g.Rows.Where(row => RowHits(row, Hit, q)).ToList() is { Count: > 0 } rows)
                        groups.Add(new PaneGroup(g.Tab, g.Title, rows, g.All, "On the " + r.Name + " tab"));
            }
            if (tool != null && Hit(tool)) groups.Add(new PaneGroup("", SectionTexts.Tool, new() { tool }));
        }
        ShowRows($"{_page.Key}|{_cat}", _searching || _show != ShowAll, () => _searching ? groups : Only(CategoryGroups(_page, _rail.FirstOrDefault(r => r.Key == _cat)), _show));
        PanelEmpty.Text = _searching ? "Nothing matches that. Try another word." : _show == ShowOn ? "Nothing here is on yet." : _show == ShowOff ? "Everything here is on." : "Nothing here is recommended for every PC like this one. Pick what you like under All.";
        PanelEmpty.Action = _searching ? "Clear search" : _show == ShowAll ? "" : "Show all";
        PanelEmpty.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowBarText();
        ShowApplyButton();
    }

    /// <summary>The page is named after the list that is open, with its icon and what it is for.</summary>
    void NamePage()
    {
        if (_page == null || _rail.FirstOrDefault(r => r.Key == _cat) is not { } r) return;
        PageTitle.Header = r.Glyph;
        PageTitle.Content = r.Key switch { "Safe" => "Safe debloat", "Advanced" => "Advanced debloat", _ => r.Name };
        PageTitle.Tag = r.Key switch
        {
            "Safe" => "Things most people never miss. Each one says what it does.",
            "Advanced" => "These can cost you something you use. Read each one before you turn it on.",
            _ => PageDefs.All.FirstOrDefault(p => p.Key == r.Key)?.Subtitle ?? _page.Subtitle,
        };
    }

    /// <summary>The card at the right: how much of the open list is on, and whether anything recommended is left.</summary>
    void ShowStatusCard()
    {
        if (_page == null || _rail.FirstOrDefault(r => r.Key == _cat) is not { } tab) return;
        TweakStatus.Figure = tab.CountText;
        var toDo = StillToApply(TabScope());
        var picks = RecommendedSet(TabScope());
        TweakPickLine.Visibility = picks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TweakPickWords.Text = PicksSay(toDo.Count, toDo.Count(v => v.T.OneShot), picks.All(v => v.T.OneShot));
        TweakPickWords.SetResourceReference(TextBlock.ForegroundProperty, toDo.Count == 0 ? "TextBrush" : "AccentHotBrush");
        (TweakPickMark.Lit, TweakPickMark.Says) = (toDo.Count == 0, "This mark means recommended for this PC");
        var free = tab.Items.Where(v => !v.T.OneShot && v.T.ChoiceGroup == null && v.FitKind != nameof(Fit.Unavailable) && !v.IsPick).ToList();
        TweakRestLine.Visibility = free.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TweakRestWords.Text = $"{free.Count(v => v.IsOn)} of {free.Count} on";
        TweakStatus.Mark = picks.Count > 0 ? "" : "info";
        TweakStatus.Says = picks.Count > 0 ? "" : "Nothing here is recommended for everyone. Pick what you like.";
        TweakDetail.Hint = TweakHint(_vms.Where(TabScope()).ToList());
    }

    /// <summary>What is worth knowing about a list before one of its settings is picked.</summary>
    internal static string TweakHint(IReadOnlyCollection<TweakVM> list)
    {
        var (restart, ask) = (list.Count(v => v.T.RestartRequired), "Pick one to read what it does, what it costs and how to put it back.");
        return restart == 0 ? "Nothing here needs a restart. " + ask
            : restart == list.Count ? "These work after a restart. " + ask
            : "Some of these only work after a restart, and say so here. " + ask;
    }

    /// <summary>The lists of one category, in order, each with its small heading.</summary>
    List<PaneGroup> CategoryGroups(PageDef page, RailItem? cat)
    {
        var groups = new List<PaneGroup>();
        if (cat == null) return groups;
        if (page.Key == PageDefs.OptimizationsPage.Key)
        {
            // an area: its headings and settings in the order PageLayout.cs gives; one that has no place yet goes last
            var placed = cat.Items.Select(v => (Vm: v, At: Catalog.PlaceOf(cat.Key, v.T.Id) ?? ("More settings", int.MaxValue))).ToList();
            foreach (var g in placed.GroupBy(x => x.At.Item1))
            {
                var rows = BuildRows(g.Select(x => x.Vm), _ => true, "");
                if (rows.Count > 0) groups.Add(new PaneGroup(cat.Key, g.Key, rows));
            }
            groups = Tidy(cat.Key, groups);
        }
        else
        {
            // in the order of the list, under small headings; what this PC doesn't have comes last
            foreach (var g in cat.Items.OrderBy(v => Catalog.DebloatRank(v.T.Id)).GroupBy(v => v.V.Fit == Fit.Unavailable ? SectionTexts.Missing : Catalog.DebloatHeading(v.T.Id)).OrderBy(g => g.Key == SectionTexts.Missing))
            {
                var rows = BuildRows(g, _ => true, "");
                if (rows.Count > 0) groups.Add(new PaneGroup(cat.Key, g.Key, rows));
            }
        }
        return groups;
    }

    /// <summary>
    /// Keeps an area easy to read: what this PC doesn't have goes to the end under its own heading, and groups with a single
    /// setting share one list instead of a panel each. Nothing is left out.
    /// </summary>
    static List<PaneGroup> Tidy(string tab, List<PaneGroup> groups)
    {
        static bool Missing(object row) => row is TweakVM { FitKind: nameof(Fit.Unavailable) };
        var missing = groups.SelectMany(g => g.Rows).Where(r => Missing(r) && r is not TweakVM { T.HideWhenMissing: true }).ToList();
        var kept = groups.Select(g => g.Rows.Where(r => !Missing(r)).ToList() is var rows ? new PaneGroup(tab, g.Title, rows) : g)
                         .Where(g => g.Rows.Count > 0).ToList();
        var single = kept.Where(g => g.Rows.Count == 1).ToList();
        if (single.Count > 1)
        {
            kept.RemoveAll(single.Contains);
            var rows = single.SelectMany(g => g.Rows).ToList();
            kept.Add(new PaneGroup(tab, kept.Count == 0 ? SectionTexts.All : SectionTexts.More, rows));
        }
        if (missing.Count > 0) kept.Add(new PaneGroup(tab, SectionTexts.Missing, missing));
        return kept;
    }

    // Each category's rows are built once and kept (hidden while another category shows), so going back to a page is
    // instant instead of building every row again. Search results are built fresh each time.
    readonly Dictionary<string, (ItemsControl List, List<PaneGroup> Groups)> _rowCache = new();

    (ItemsControl List, List<PaneGroup> Groups) KeepRows(string key, Func<List<PaneGroup>> build)
    {
        if (_rowCache.TryGetValue(key, out var kept)) return kept;
        var groups = build();
        var list = new ItemsControl { ItemTemplate = TweakList.ItemTemplate, ItemsPanel = TweakList.ItemsPanel, Focusable = false, ItemsSource = groups };
        var host = (Panel)TweakList.Parent;
        host.Children.Insert(host.Children.IndexOf(TweakList), list);
        return _rowCache[key] = (list, groups);
    }

    /// <param name="some">A search or a filter: only what fits, all of it open, and made fresh.</param>
    void ShowRows(string key, bool some, Func<List<PaneGroup>> build)
    {
        ItemsControl show;
        List<PaneGroup> groups;
        if (some)
        {
            TweakList.ItemsSource = groups = build();
            show = TweakList;
        }
        else
        {
            (show, groups) = KeepRows(key, build);
            TweakList.ItemsSource = null;
            foreach (var c in groups.SelectMany(g => g.Rows).OfType<ChoiceVM>()) c.Refresh();   // may have changed while hidden
        }
        TweakList.Visibility = show == TweakList ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (list, _) in _rowCache.Values) list.Visibility = list == show ? Visibility.Visible : Visibility.Collapsed;
        _groups = groups;
        RefreshSections();   // may have changed while hidden
        _rows = groups.SelectMany(g => g.Rows).ToList();
        _deck.Use(key, groups, some);
        foreach (var b in ShowBox.Children.OfType<RadioButton>()) b.IsChecked = (string)b.Content == _show;
    }

    /// <summary>While you search, the bar over the list says what was found instead of naming the sections.</summary>
    void ShowBarText()
    {
        FoundText.Visibility = _searching ? Visibility.Visible : Visibility.Collapsed;
        FilterBox.Visibility = _searching ? Visibility.Collapsed : Visibility.Visible;
        if (_searching) FoundText.Text = _rows.Count == 0 ? $"Nothing on this page matches \u201c{SearchBox.Text.Trim()}\u201d" : $"{Words.Count(_rows.Count, "setting")} on this page for \u201c{SearchBox.Text.Trim()}\u201d";
    }

    /// <summary>The settings the tab that is open holds, whichever of the two pages it is on.</summary>
    Func<TweakVM, bool> TabScope()
    {
        var (key, cat) = (_page?.Key, _cat);
        if (IsOptimizations) return v => v.PageKey == cat;
        return v => v.PageKey == key && Catalog.DebloatList(v.T.Id) == cat;
    }

    /// <summary>What a press on Apply recommended would switch on or run in this scope, the same list it then works through.</summary>
    internal List<TweakVM> StillToApply(Func<TweakVM, bool>? scope) => RecommendedSet(scope).Where(v => !v.IsOn && !(v.T.OneShot && CleanUpDone(v.T))).ToList();

    /// <summary>The button at the top right: only the tab that is open, and how many settings it would turn on.</summary>
    void ShowApplyButton()
    {
        if (_page == null || _rail.FirstOrDefault(r => r.Key == _cat) is not { } tab) return;
        var toApply = StillToApply(TabScope());
        var (left, cleanUps) = (toApply.Count, toApply.Count(v => v.T.OneShot));
        ShowStatusCard();
        PageApplyBtn.Content = left > 0 ? ApplyWords(left, cleanUps) : RecommendedSet(TabScope()).Count > 0 ? "All recommended on" : "Nothing to recommend";
        PageApplyBtn.IsEnabled = left > 0;
        PageApplyBtn.Tag = left == 0 && RecommendedSet(TabScope()).Count > 0 ? "done" : null;   // a tick beside the words
        ShowPicks.Visibility = left > 0 || _show == ShowRecommended ? Visibility.Visible : Visibility.Collapsed;
        PageApplyBtn.ToolTip = left > 0 && cleanUps == left ? $"Every recommended setting under {tab.Name} is on. This runs the one-time clean-ups that are left." : left > 0 ? $"Turns on what is recommended for this PC under {tab.Name}. The other tabs are left alone." : $"There is nothing left to turn on under {tab.Name}";
    }

    // ---- Debloat's row of tabs: its two lists, the Windows apps, and a tool with its own button. The same row is on both of its pages

    string _winAppsFigure = "";
    TweakVM? DebloatToolRow => _vms.FirstOrDefault(v => v.T.Id == Catalog.DebloatTool);

    List<object> DebloatTabs(List<RailItem> lists, string? open)
    {
        var apps = new RailItem { Key = "winapps", Title = "Debloat apps", Glyph = PageDefs.Get("customize").Glyph, Figure = _winAppsFigure, Selected = open == "winapps" };
        apps.Refresh();
        var tabs = lists.Append<object>(apps).ToList();
        if (DebloatToolRow is { } tool) tabs.Add(tool);
        return tabs;
    }

    /// <summary>The row of tabs on the Debloat apps page.</summary>
    void ShowWinAppsTabs()
    {
        if (_vms == null || _vms.Count == 0) return;
        DebloatAppsPanel.Tabs.Show(DebloatTabs(BuildRail("debloat", PageItems(PageDefs.Get("debloat"))), "winapps"));
    }

    void OnTabPicked(RailItem r)
    {
        // Debloat's row is on two pages: a tab may lead to the other one
        if (r.Key == "winapps")
        {
            var byKey = PageTabs.IsKeyboardFocusWithin;
            SelectNav("winapps");
            if (byKey) DebloatAppsPanel.Tabs.FocusPicked();
            return;
        }
        if (_page == null)
        {
            var byKey = DebloatAppsPanel.Tabs.IsKeyboardFocusWithin;
            SelectNav("debloat");
            if (r.Key != _cat) { _cat = r.Key; ApplyPageView(); }
            if (byKey) PageTabs.FocusPicked();
            return;
        }
        if (r.Key == _cat && !_searching) return;
        if (r.Key != _cat) Leaving();
        _cat = r.Key;
        if (IsOptimizations) _area = r.Key;
        if (_searching) SearchBox.Text = "";   // re-runs the view
        else ApplyPageView();
        TweakScroll.ScrollToTop();
        Fx.Appear(TweakScroll);
    }

    async void OnCatRecommended(object sender, RoutedEventArgs e)
    {
        if (_page != null && _cat != null) await ApplyRecommendedAsync(TabScope(), more: true);
    }

    /// <summary>After any change: the counts in the category list, the drop-downs and the header follow.</summary>
    void RefreshListPage()
    {
        foreach (var r in _rail) Recount(r);
        foreach (var c in _rows.OfType<ChoiceVM>()) c.Refresh();
        RefreshSections();
        ShowApplyButton();
    }

    /// <summary>A drop-down option was picked: undo the option in effect (so "undo" later restores the true original), then apply the new one.</summary>
    async void OnChoicePick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not ChoiceOptionVM opt) return;
        var choice = opt.Parent;
        foreach (var p in FindPopups(sender as DependencyObject)) p.IsOpen = false;
        if (_busy || opt.IsCurrent && opt.Vm.IsOn) return;
        await ToggleAsync(opt.Vm, true);   // puts the option you had back first, once nothing can call it off any more
        // every option reads the same value, so re-read them all
        var states = await Task.Run(() => choice.Options.Select(o => _engine.IsApplied(o.Vm.T)).ToList());
        for (var i = 0; i < states.Count; i++) choice.Options[i].Vm.SetOn(states[i]);
        choice.Refresh();
        RefreshListPage();
    }

    static IEnumerable<System.Windows.Controls.Primitives.Popup> FindPopups(DependencyObject? d)
    {
        // the option buttons live inside a Popup; walk up the logical tree to close it
        while (d != null)
        {
            if (d is System.Windows.Controls.Primitives.Popup p) yield return p;
            d = LogicalTreeHelper.GetParent(d) ?? (d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : null);
        }
    }

    /// <summary>Alt+Left, Alt+Right and a keyboard's own Back and Forward keys (see MainWindow.Back.cs); Ctrl+F jumps to the search box of whichever page is showing one.</summary>
    void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (OnBackKey(e)) return;
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        // Ctrl+K: search every setting and page, from anywhere
        if (e.Key == Key.K) { e.Handled = true; SelectNav("search"); _ = Dispatcher.BeginInvoke(() => { SearchAllBox.Focus(); SearchAllBox.SelectAll(); }, DispatcherPriority.Input); return; }
        if (e.Key != Key.F) return;
        if (PageHost.Children.OfType<ISectionPage>().FirstOrDefault(p => ((UIElement)p).Visibility == Visibility.Visible) is { } page) { page.FocusSearch(); e.Handled = true; return; }
        TextBox? box = TweakPanel.Visibility == Visibility.Visible ? SearchBox
                     : SystemPanel.Visibility == Visibility.Visible ? SysSearch : SettingsPanel.Visibility == Visibility.Visible ? SetSearch
                     : SearchPanel.Visibility == Visibility.Visible ? SearchAllBox : null;
        e.Handled = true;
        if (box == null) { SelectNav("search"); return; }   // a page without a search of its own: search every setting
        box.Focus();
        box.SelectAll();
    }

    static (int RecDone, int RecTotal, int Default, int Custom, int Total) Stats(List<TweakVM> items)
    {
        items = items.Where(v => !v.T.OneShot && v.T.ChoiceGroup == null).ToList();
        var rec = items.Where(v => v.V.Fit == Fit.Recommended).ToList();
        return (rec.Count(v => v.IsOn), rec.Count, items.Count(v => !v.IsOn),
                items.Count(v => v.IsOn && v.V.Fit != Fit.Recommended), items.Count);
    }

    /// <summary>The small count on a tab: how many of its settings are switched on.</summary>
    void UpdateNavCounts()
    {
        if (_vms == null || _vms.Count == 0) return;
        foreach (var (rb, key) in _navKeys)
        {
            IEnumerable<TweakVM> set = key switch
            {
                "home" or "system" or "temps" or "search" or "settings" or "apps" or "winapps" or "custom" or "cleaner" or "utilities" or "startup" or "restore" or "drivers" or "health" or "fps" or "gear" => Enumerable.Empty<TweakVM>(),
                _ => _vms.Where(v => v.PageKey == key),
            };
            var n = set.Count(v => v.IsOn && !v.T.OneShot && v.T.ChoiceGroup == null);
            NavBadge.SetText(rb, n > 0 ? n.ToString() : "");
        }
        ShowTopValues();
    }

    /// <summary>The live graphic on each page tab: a ring with the page's icon, or a meter.</summary>
    static readonly Dictionary<string, (string Kind, string Glyph)> TabMarks = new()
    {
        ["cleaner"] = ("bars", "\uEA99"), ["drivers"] = ("ring", "\uE950"), ["startup"] = ("bars", "\uE7E8"),
        ["apps"] = ("ring", "\uE719"), ["utilities"] = ("ring", "wrench"), ["restore"] = ("ring", "\uE81C"), ["health"] = ("ring", "\uEA18"), ["fps"] = ("ring", "\uEC4A"), ["gear"] = ("ring", "\uE962"),
    };

    /// <summary>What a page tab shows under its name, and how far its graphic is filled.</summary>
    void Tab(string key, string value, double level, bool needs = false)
    {
        if (!_navByKey.TryGetValue(key, out var rb)) return;
        Dest.SetValue(rb, value);
        Dest.SetLevel(rb, level);
        Dest.SetNeeds(rb, needs);
    }

    /// <summary>What each place in the top bar shows under its name: what is there right now.</summary>
    void ShowTopValues()
    {
        bool Counts(TweakVM v) => !v.T.OneShot && v.T.ChoiceGroup == null;
        static double Share(int part, int all) => all == 0 ? -1 : (double)part / all;
        var homeSet = _vms.Count(v => InHomeSet(v) && !v.T.OneShot);
        var todo = _vms.Count(v => InHomeSet(v) && !v.T.OneShot && !v.IsOn);
        Dest.SetValue(NavHome, homeSet == 0 ? "Overview" : todo == 0 ? "All set" : $"{todo} to do");
        Dest.SetLevel(NavHome, Share(homeSet - todo, homeSet));   // the ring: how much of what is picked for this PC is on
        var tweaks = _vms.Count(v => Counts(v) && PageDefs.AreaOrder.Contains(v.PageKey));
        var tweaksOn = _vms.Count(v => Counts(v) && v.IsOn && PageDefs.AreaOrder.Contains(v.PageKey));
        Dest.SetValue(TopOptimize, $"{tweaksOn} on");
        Dest.SetLevel(TopOptimize, Share(tweaksOn, tweaks));
        // the same list as the page's own button, so the two never disagree
        var debloat = RecommendedSet(v => v.PageKey == "debloat").Count;
        var debloatLeft = StillToApply(v => v.PageKey == "debloat").Count;
        Dest.SetValue(TopDebloat, debloat == 0 ? "—" : debloatLeft == 0 ? "All done" : $"{debloatLeft} to go");
        Dest.SetLevel(TopDebloat, Share(debloat - debloatLeft, debloat));
        Dest.SetValue(TopUtilities, _settings.LastCleanBytes >= WorthCleaning ? CleanScan.Format(_settings.LastCleanBytes) : _settings.CleanedAt != null ? "Cleaned" : "Clean up");
        Dest.SetLevel(TopUtilities, CleanLevel(_settings.LastCleanBytes));   // the meter: how much is waiting to be cleaned
        // the Dashboard's rings: what is recommended for this PC, the very settings Apply All switches on. Between them they cover all of it.
        void Area(Button tile, LiveMark mark, TextBlock val, TextBlock percent, string name, params string[] pages)
        {
            var set = _vms.Where(v => InHomeSet(v) && !v.T.OneShot && pages.Contains(v.PageKey)).ToList();
            var on = set.Count(v => v.IsOn);
            mark.Level = set.Count == 0 ? 1 : Share(on, set.Count);   // nothing to recommend is nothing left to do
            percent.Text = on == set.Count ? "100%" : $"{Math.Floor(100 * mark.Level):0}%";
            val.Text = on == set.Count ? "All set" : $"{on} / {set.Count}";
            tile.ToolTip = set.Count == 0 ? $"{name}: nothing to change on this PC" : $"{name}: {on} of {set.Count} recommended settings are on";
            // opens the page that still has something to switch on
            tile.Tag = pages.FirstOrDefault(p => set.Any(v => v.PageKey == p && !v.IsOn)) ?? pages[0];
        }
        Area(HomeArea0, HomeArea0Mark, HomeArea0Val, HomeArea0Percent, "Gaming & Performance", "gaming");
        Area(HomeArea1, HomeArea1Mark, HomeArea1Val, HomeArea1Percent, "Privacy & Security", "privacy");
        Area(HomeArea2, HomeArea2Mark, HomeArea2Val, HomeArea2Percent, "Power, notifications, sound and updates", "power", "notifications", "sound", "updates");
        Area(HomeArea3, HomeArea3Mark, HomeArea3Val, HomeArea3Percent, "Debloat", "debloat");
        Dest.SetValue(NavSystem, CpuModel());
    }

    /// <summary>"AMD Ryzen 7 9800X3D 8-Core Processor" is "9800X3D" in the top bar: the part people know their processor by.</summary>
    string CpuModel()
    {
        if (_sys.IsVirtualMachine) return "Virtual PC";
        var words = ShortPart(_sys.Cpu).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var model = words.LastOrDefault(w => w.Any(char.IsDigit)) ?? words.LastOrDefault() ?? "";
        return model.Length is > 0 and <= 14 ? model : "This PC";
    }

    void RefreshViews()
    {
        UpdateNavCounts();
        UpdateImproved();
        UpdatePutBack();
        if (_page != null) { RefreshListPage(); }
        else RefreshHome();
        if (_open == "custom") FillCustom();
        ShowIdleStatus();
    }

    // =============================================================================================
    // Home
    // =============================================================================================

    // ---- Settings Windows changed back -----------------------------------------------------------
    // A setting TrapShack applied, that was seen working, and now reads as off again was changed outside TrapShack,
    // nearly always by a Windows update. Shown as one quiet card on Home, never as a pop-up.
    // "Seen working" matters: a setting Windows refused in the first place is reported when it is applied, not here.
    const string SeenOnKey = "app.seen-on/";
    // Settings an update of TrapShack improved: they were on, but now read as off until their new part is applied too.
    // The recommended ones are on the Dashboard's list like any other that is off, and the setting's own details say why it is
    // off. Nothing asks for the rest: they aren't recommended on this PC. (Raise the number when an update changes more of them.)
    const string ImprovedKey = "app.improved/4";
    static readonly string[] ImprovedNow =
    {
        "extra.hide-settings-home-page", "debloat.no-game-bar-pop-ups", "updates.delay-features",
        "opt.no-copilot-key", "opt.no-paint-image-creator", "opt.no-paint-cocreator",
        "opt.no-paint-generative-fill", "opt.no-paint-generative-erase", "opt.no-paint-background-removal",
        "opt.power.cpu-speed-up-point", "opt.power.cpu-slow-down-point",
        "opt.power.cpu-cores-awake", "opt.power.changing-wallpaper", "opt.power.screen-off",
        "opt.power.usb-hub-wait", "debloat.no-windows-ai-service", "extra.telemetry", "debloat.no-bing-copilot-windows-search", "debloat.no-network-asleep",
        "ai.copilot", "ai.recall-policy", "clean.store-search", "clean.start-recommended", "custom.classic-menu", "perf.startup-delay", "cz.hide-recent-files-start",
        "privacy.telemetry-tasks", "opt.no-recall-snapshots", "cz.icon-cache-size.large-4-096-icons", "cz.icon-cache-size.very-large", "opt.hide-all-windows-update-notifications",
    };
    List<TweakVM> _improved = new();

    /// <summary>At the first start after the update: which of the improved settings had been switched on with TrapShack.</summary>
    void FindImproved()
    {
        if (CheckMode || _engine.State.Has(ImprovedKey)) return;
        _engine.State.Set(ImprovedKey, string.Join(",", _vms.Where(v => ImprovedNow.Contains(v.T.Id) && !v.IsOn && _engine.HasBackup(v.T)).Select(v => v.T.Id)));
    }

    void UpdateImproved()
    {
        if (_busy) return;
        var ids = (_engine.State.Get(ImprovedKey) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        _improved = _vms.Where(v => ids.Contains(v.T.Id) && !v.IsOn && v.V.Fit != Fit.Unavailable && _engine.HasBackup(v.T)).ToList();
        var left = string.Join(",", ids.Where(id => _improved.Any(v => v.T.Id == id)));
        if (left != string.Join(",", ids)) _engine.State.Set(ImprovedKey, left);   // on again: from now on it is watched like any other
        TweakVM.NewValue = t => _improved.Any(v => v.T.Id == t.Id);
    }

    List<TweakVM> _putBack = new();
    const string ResetBuildKey = "app.reset-build/";
    string FullBuild => $"{_sys.Build}.{_sys.Ubr}";
    (string Name, DateTime At)? _newestUpdate;   // read once after the start; names the update on the card

    void UpdatePutBack()
    {
        if (_vms == null || _vms.Count == 0 || _busy) return;
        var found = new List<TweakVM>();
        var newlySeen = new List<string>();
        foreach (var v in _vms)
        {
            if (v.T.OneShot || v.T.Id == TrayIcons.SettingId) continue;   // a new program's tray icon starts hidden: that isn't Windows changing it back
            var seenKey = SeenOnKey + v.T.Id;
            if (v.IsOn)
            {
                if (_engine.State.Has(CantKey + v.T.Id)) { _engine.State.Remove(CantKey + v.T.Id); v.SetVerdict(Judge(v.T)); }   // it works after all (after a restart, say)
                if (!_engine.State.Has(seenKey) && _engine.HasBackup(v.T)) newlySeen.Add(seenKey);
                _engine.State.Remove(ResetNotedKey + v.T.Id);
                continue;
            }
            if (!_engine.State.Has(seenKey) || _engine.State.Has(KeepWindowsKey + v.T.Id)) continue;
            if (!_engine.HasBackup(v.T)) { _engine.State.Remove(seenKey); continue; }   // switched off in TrapShack: nothing to report
            if (v.V.Fit == Fit.Unavailable || _improved.Contains(v)) continue;
            // a setting that shares its Windows value with another one that is on was switched off on purpose
            if (_clash.TryGetValue(v.T.Id, out var cl) && cl.Any(o => o.IsOn)) continue;
            if (v.T.ChoiceGroup != null && _vms.Any(o => o != v && o.T.ChoiceGroup == v.T.ChoiceGroup && o.IsOn)) continue;

            // Windows switched it back. Counted once per time, with exactly what changed, for the log.
            if (!_engine.State.Has(ResetNotedKey + v.T.Id))
            {
                // counted per Windows version: after another update it is worth putting back again, twice on the same one means it won't hold here
                var sameBuild = _engine.State.Get(ResetBuildKey + v.T.Id) == FullBuild;
                var resets = (sameBuild && int.TryParse(_engine.State.Get(ResetKey + v.T.Id), out var n) ? n : 0) + 1;
                _engine.State.Set(ResetBuildKey + v.T.Id, FullBuild);
                _engine.State.Set(ResetKey + v.T.Id, resets.ToString());
                _engine.State.Set(ResetNotedKey + v.T.Id, "1");
                var parts = v.T.Actions.Where(a => { try { return a.IsApplicable() && !a.IsApplied(); } catch { return false; } })
                    .Select(a => { try { return $"{a.Describe()} (now: {a.TestState() ?? "not set"})"; } catch { return a.Describe(); } });
                Log.Info($"Windows changed {v.T.Id} back (time {resets}): {string.Join("; ", parts)}");
                Journal.Add(Journal.Change, "Windows changed a setting back: " + v.T.Title);
                if (resets >= 2)
                {
                    // it keeps happening on this PC, so stop offering it instead of nagging
                    _engine.State.Remove(seenKey);
                    v.SetVerdict(Judge(v.T));
                    continue;
                }
            }
            found.Add(v);
        }
        if (newlySeen.Count > 0) _engine.State.SetMany(newlySeen, "1");
        _putBack = found;
        PutBackCard.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (found.Count == 0) return;
        PutBackTitle.Text = found.Count == 1 ? "Windows changed one of your settings back" : $"Windows changed {found.Count} of your settings back";
        PutBackText.Text = string.Join(", ", found.Take(2).Select(v => v.T.Title)) + (found.Count > 2 ? $" and {found.Count - 2} more" : "") +
                           (_newestUpdate is { } u ? $". Last Windows update: {u.Name} on {u.At:d MMM}" : ". Usually after a Windows update");
        PutBackText.ToolTip = string.Join("\n", found.Select(v => v.T.Title));
    }

    async void OnPutBack(object sender, RoutedEventArgs e)
    {
        if (_putBack.Count == 0) return;
        await ApplyRecommendedAsync(null, _putBack.ToList(), putBack: true);
    }

    /// <summary>Leaves them as Windows has them now; the card only comes back for a setting that is switched on again and later reset.</summary>
    void OnKeepAsIs(object sender, RoutedEventArgs e)
    {
        foreach (var v in _putBack) KeepOut(v);
        RefreshViews();
    }

    /// <summary>Home: who this PC is, how far the recommended set has got, and what the cleaner, drivers and startup pages found.</summary>
    void RefreshHome()
    {
        var recommended = _vms.Where(v => InHomeSet(v) && !v.T.OneShot).ToList();
        var done = recommended.Count(v => v.IsOn);
        var pending = recommended.Count - done;

        var gaming = _sys.HasNvidiaGpu || _sys.HasAmdDiscreteGpu || _sys.HasIntelArcGpu;
        HomeLiveCard.ToolTip = _sys.IsVirtualMachine ? "Virtual machine" : (gaming, _sys.IsLaptop) switch
        {
            (true, true) => "Gaming laptop", (true, false) => "Gaming desktop", (false, true) => "Laptop", _ => "Desktop PC",
        };
        ShowHomeHardware();

        var allOn = recommended.Count > 0 && pending == 0;
        // what would help: the settings that are still off, by name, the most useful first
        var left = recommended.Where(v => !v.IsOn).OrderBy(v => v.PageKey == "debloat" ? 1 : 0).ToList();
        HomeTodoTitle.Text = recommended.Count == 0 ? "No changes"
            : allOn ? "All set" : $"{pending} pending";
        // everything is on, but a one-time clean-up hasn't been done: said once, quietly, under "All set"
        var cleanUps = allOn ? CleanUpsLeft().Count : 0;
        HomeCleanNote.Content = cleanUps > 0 ? $"{Words.Count(cleanUps, "clean-up")} left" : null;
        HomeCleanNote.Visibility = cleanUps > 0 ? Visibility.Visible : Visibility.Collapsed;
        HomeTodoTitle.ToolTip = pending > 0 ? $"{pending} recommended changes for this PC" : null;
        HomeTodoList.ItemsSource = left.Select(v => new HomeTodo(PageDefs.Get(v.PageKey).Glyph, v.T.Title, TodoLine(v))).ToList();
        ReviewChoices.Visibility = pending > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (pending == 0) ReviewChoices.IsChecked = false;
        HomeAllOn.Visibility = allOn ? Visibility.Visible : Visibility.Collapsed;
        HomeAllOn.ToolTip = $"All {recommended.Count} recommended debloat and tweak settings for this PC are on. Use Restore to put your own settings back.";
        HomeTodoMark.Level = recommended.Count == 0 ? -1 : (double)done / recommended.Count;
        HomeTodoMark.Glyph = pending == 0 ? "tick" : "\uE945";
        ApplyAllButton.ToolTip = ApplyAllNote(left);
        ApplyAllButton.IsEnabled = pending > 0;
        ApplyAllButton.Visibility = pending > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowCustomWord();
        ShowHomeDrivers();
        ShowHomeStartup();
    }

    /// <summary>What Apply All is about to do, for its info box.</summary>
    string ApplyAllNote(List<TweakVM> left)
    {
        var debloat = left.Count(v => v.PageKey == "debloat");
        var parts = new[] { debloat > 0 ? $"{debloat} debloat" : null, left.Count > debloat ? $"{left.Count - debloat} tweak" : null }.Where(x => x != null);
        var cleans = CleanUpsLeft().Count > 0;
        return $"Applies everything recommended for this PC in one go: {string.Join(" and ", parts)} setting{(left.Count == 1 ? "" : "s")} still to switch on" +
               (cleans ? ", plus a one-time clean-up of temporary files" : "") + ".\n\nYou see the full list first, your current settings are saved, and Restore puts them back.";
    }

    void OnHomeRestoreMenu(object sender, RoutedEventArgs e) => RestorePop.IsOpen = true;
    void OnHomeMakePoint(object sender, RoutedEventArgs e) { RestorePop.IsOpen = false; OnRestorePoint(sender, e); }
    void OnHomeUndoAll(object sender, RoutedEventArgs e) { RestorePop.IsOpen = false; OnRestoreEverything(sender, e); }
    void OnHomeOpenRestore(object sender, RoutedEventArgs e) { RestorePop.IsOpen = false; SelectNav("restore"); }

    /// <summary>One setting on the Dashboard's list of what would help: its page's icon, its name and one plain line.</summary>
    sealed record HomeTodo(string Glyph, string Title, string Line);

    /// <summary>The line under a setting on the Dashboard: its own short description, or what it is part of.</summary>
    static string TodoLine(TweakVM v)
    {
        var d = (v.T.Summary ?? "").Trim();
        var cut = d.IndexOfAny(new[] { '.', '\n' });
        if (cut > 0) d = d[..cut];
        return d.Length is > 0 and <= 110 ? d : PageDefs.Get(v.PageKey).Title;
    }

    /// <summary>"AMD Ryzen 7 9800X3D 8-Core Processor" is shown as "AMD Ryzen 7 9800X3D".</summary>
    internal static string ShortPart(string name) => System.Text.RegularExpressions.Regex.Replace(
        System.Text.RegularExpressions.Regex.Replace(name, @"\((R|TM|C)\)|\bCPU\b|@.*$|\b\d+-Core\b|\bProcessor\b|\bwith Radeon.*$", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase), @"\s+", " ").Trim();

    // =============================================================================================
    // One switch
    // =============================================================================================

    async void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        var button = (ToggleButton)sender;
        if (button.DataContext is not TweakVM vm) return;
        await ToggleAsync(vm, button.IsChecked == true);
    }

    async void OnRunNowClick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not TweakVM vm || _busy || DriversInstalling()) return;
        if (!Dialogs.Confirm(this, vm.T.Title, vm.T.Confirm ?? "Run this one-time action now?", "Run now")) return;
        HideRestartBar();
        _busy = true;
        vm.SetBusy(true);
        // single actions run quietly: the card's button is greyed out while it works, and only a problem pops up
        var error = await Task.Run(() => TryRun(vm.T));
        vm.SetBusy(false);
        _busy = false;
        if (error != null) Dialogs.Info(this, vm.T.Title + " didn't finish", error);
        SetStatus(error != null ? $"{vm.T.Title}: failed"
                : vm.T.Id == DiskCleanupId ? "Disk Cleanup is running quietly in the background. You can keep using the PC."
                : $"{vm.T.Title}: done");
    }

    string? TryRun(Tweak t)
    {
        if (!Privileges.IsAdmin && t.Actions.Any(a => a.NeedsAdmin)) return "TrapShack needs to run as administrator for this.";
        try
        {
            foreach (var a in t.Actions) a.Apply();
            // remembered, so Apply recommended never runs it a second time (its own button always does)
            _engine.State.Set(RanKey + t.Id, DateTime.UtcNow.ToString("o"));
            return null;
        }
        catch (Exception ex) { Log.Error($"Run {t.Id}: {ex}"); return ex.Message; }
    }

    /// <summary>For each setting, the other settings that write the same Windows value differently (they would undo each other).</summary>
    readonly Dictionary<string, List<TweakVM>> _clash = new();
    /// <summary>Settings that write the same Windows value and are both on with it: neither makes room for the other, but what changes one can change the other.</summary>
    readonly Dictionary<string, List<TweakVM>> _beside = new();

    void BuildClashMap()
    {
        _clash.Clear();
        _beside.Clear();
        var writes = new Dictionary<string, List<(TweakVM Vm, string Target, TweakAction By)>>();
        foreach (var v in _vms.Where(v => !v.T.OneShot && v.T.ChoiceGroup == null))
            foreach (var a in v.T.Actions)
            {
                var (key, target) = a switch
                {
                    RegistryAction r => (r.ValueKey, r.TargetText),
                    RegistryDeleteAction d => (d.ValueKey, "<removed>"),
                    _ => (null as string, null as string),
                };
                if (key == null) continue;
                if (!writes.TryGetValue(key, out var list)) writes[key] = list = new();
                list.Add((v, target!, a));
            }
        foreach (var list in writes.Values)
            foreach (var x in list)
                foreach (var y in list)
                    if (!ReferenceEquals(x.Vm, y.Vm) && x.Target != y.Target)
                    {
                        // one is also on with the other's value ("at most this much" and "none"): both stay on, whichever comes first
                        var both = x.By is RegistryAction one && y.By is RegistryAction two && (one.AlsoAccepts(two) || two.AlsoAccepts(one));
                        var map = both ? _beside : _clash;
                        if (!map.TryGetValue(x.Vm.T.Id, out var c)) map[x.Vm.T.Id] = c = new();
                        if (!c.Contains(y.Vm)) c.Add(y.Vm);
                    }
        foreach (var (id, list) in _beside) Log.Info($"On together with {id}: {string.Join(", ", list.Select(v => v.T.Id))}");
        foreach (var (id, list) in _clash) Log.Info($"Settings that share a value with {id}: {string.Join(", ", list.Select(v => v.T.Id))}");
    }

    /// <summary>
    /// While the Drivers page is installing, settings can't be changed: one of them ("drivers with Windows Update")
    /// is held open by the installer until it finishes, and two jobs at once could leave it set wrong.
    /// </summary>
    bool DriversInstalling()
    {
        if (_driversPage is not { IsInstalling: true }) return false;
        Dialogs.Info(this, "Drivers are installing", "Wait until the Drivers page has finished installing, then try again.");
        return true;
    }

    Task ToggleAsync(TweakVM vm, bool wantOn) => Changing(async () =>
    {
        try { await ToggleCoreAsync(vm, wantOn); }
        catch { vm.SetBusy(false); vm.SetOn(vm.IsOn); throw; }   // or its switch would stay grey
    });

    async Task ToggleCoreAsync(TweakVM vm, bool wantOn)
    {
        if (_busy) { vm.SetOn(vm.IsOn); return; }
        if (DriversInstalling()) { vm.SetOn(vm.IsOn); return; }

        // what it means on this PC, looked at now: a printer or another browser can have come since the page opened
        Suited? here = null;
        if (wantOn && PcFacts.Covers(vm.T.Id))
        {
            vm.SetBusy(true);
            try { here = (await PcFacts.ReadAsync(true)).About(vm.T.Id); } finally { vm.SetBusy(false); }
            if (_busy) { vm.SetOn(vm.IsOn); return; }
            if (here is { Blocks: true, Go: not "apps" }) { Dialogs.Info(this, "Not yet", here.Says); vm.SetOn(vm.IsOn); return; }
        }

        var clashing = wantOn && _clash.TryGetValue(vm.T.Id, out var cl) ? cl.Where(o => o.IsOn).ToList() : new List<TweakVM>();
        if (wantOn)
        {
            var parts = new List<string>();
            if (clashing.Count > 0)
                parts.Add("This changes the same Windows setting as " + string.Join(", ", clashing.Select(o => "\u201c" + o.T.Title + "\u201d")) +
                          ". To keep them from fighting, " + (clashing.Count == 1 ? "that one is" : "those are") + " switched off first.");
            if (here != null && (vm.T.Confirm != null || vm.V.Fit == Fit.Caution || here.Blocks)) parts.Add(here.Says);   // a setting that asks nothing keeps asking nothing
            if (vm.T.Confirm != null) parts.Add(vm.T.Confirm);
            if (vm.V.Fit == Fit.Caution && vm.V.Note != null) parts.Add("Heads-up for this PC: " + vm.V.Note);

            if (parts.Count > 0 || vm.T.Risk == Risk.Advanced)
            {
                var message = parts.Count > 0 ? string.Join("\n\n", parts) : vm.T.Summary + "\n\nThis is an advanced setting: it can change how Windows or some programs work.";
                if (!Dialogs.Confirm(this, vm.T.Title, message + "\n\nYou can switch it off again afterwards.", "Apply"))
                {
                    vm.SetOn(vm.IsOn);
                    return;
                }
            }
        }
        else
        {
            if (vm.T.StoreRestore)
            {
                Dialogs.Info(this, vm.T.Title,
                    "These apps were removed from Windows itself, so the only way back is the Microsoft Store. TrapShack will open it for you.");
                OpenStore();
                vm.SetOn(vm.IsOn);
                return;
            }

            if (!_engine.HasBackup(vm.T) &&
                !Dialogs.Confirm(this, vm.T.Title,
                    "TrapShack didn't make this change, so it has no backup of your original value. " +
                    "It will be set back to the normal Windows default.", "Restore default"))
            {
                vm.SetOn(vm.IsOn);
                return;
            }
        }

        if (wantOn && !await OfferRestorePointAsync())
        {
            vm.SetOn(vm.IsOn);
            return;
        }

        HideRestartBar();
        _busy = true;
        vm.SetBusy(true);

        // one switch runs quietly: the switch is greyed out while it works, and only a problem pops up
        string? error = null, hint = null;

        // settings that would undo this one are put back first, so only one of them is ever in effect
        var switchedOff = new List<TweakVM>();
        foreach (var o in wantOn ? Replaces(vm) : new())
        {
            if (error != null) break;
            error = (await Task.Run(() => TryRevert(o.T))).Error;
            if (error == null) switchedOff.Add(o);
            o.SetOn(await Task.Run(() => _engine.IsApplied(o.T)));
        }

        if (error == null)
            await Task.Run(() =>
            {
                try
                {
                    if (wantOn) _engine.Apply(vm.T);
                    else hint = _engine.Revert(vm.T);
                }
                catch (Exception ex)
                {
                    error = PlainError.Say(ex);
                    Log.Error($"{(wantOn ? "Apply" : "Revert")} {vm.T.Id}: {ex}");
                }
            });
        // it didn't work, so the ones that made room for it come back on
        if (wantOn && error != null)
            foreach (var o in switchedOff)
            {
                await Task.Run(() => TryApply(o.T));
                o.SetOn(await Task.Run(() => _engine.IsApplied(o.T)));
            }
        if (wantOn && error == null && !KeepsPicture(vm))
        {
            await Task.Run(() => TryRevert(vm.T));
            wantOn = false;
        }
        await Task.Run(() => LiveSettings.Tell(switchedOff.Select(o => o.T).Append(vm.T)));
        // read it back from Windows to be sure the change stuck
        var isOn = await Task.Run(() => _engine.IsApplied(vm.T));
        vm.SetOn(isOn);
        await ReadSharedAsync(new[] { vm });
        var verified = error == null && isOn == wantOn;

        vm.SetBusy(false);
        _busy = false;

        if (error != null)
            Dialogs.Info(this, wantOn ? "Nothing was changed" : "Couldn't switch it off completely",
                vm.T.Title + ":\n\n" + error + (wantOn ? "\n\nTrapShack put back anything it had already changed." : ""));
        else if (!verified && hint != null)
            Dialogs.Info(this, "Left as it was", vm.T.Title + ":\n\n" + hint);
        else if (!verified)
            Dialogs.Info(this, "Windows kept the old value", vm.T.Title +
                ":\n\nWindows accepted the change but the setting still reads as it did. A work policy or a security program may be holding it. Restart the PC and try once more; if it stays the same, it can't be changed on this PC.");

        if (error != null) SetStatus((wantOn ? "Not applied: " : "Not switched off completely: ") + vm.T.Title);
        else
        {
            SetStatus((wantOn ? "Applied: " : "Restored: ") + vm.T.Title);
            if (verified) Journal.Add(Journal.Change, (wantOn ? "Turned on: " : "Turned off: ") + vm.T.Title, ids: wantOn && !vm.T.OneShot ? new[] { vm.T.Id } : null);
            if (verified && wantOn) _engine.State.Remove(KeepWindowsKey + vm.T.Id);   // switched on on purpose
            foreach (var o in switchedOff) NoteRestart(o);
            if (verified) NoteRestart(vm);
        }
        RefreshViews();
        QueueRestartPrompt();
    }

    /// <summary>
    /// Applying never stops to ask. The refresh rate is the only change that touches the screen, and it only uses a rate the
    /// graphics driver lists for that screen, after the driver has accepted it in a test; undo puts the old rate back.
    /// </summary>
    static bool KeepsPicture(TweakVM vm) => true;

    static void OpenStore()
    {
        try { Process.Start(new ProcessStartInfo("ms-windows-store://home") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("Could not open the Store: " + ex.Message); }
    }

    // =============================================================================================
    // Batches: apply recommended / undo
    // =============================================================================================

    /// <summary>What Quick actions applies: every tab of the page. Customization is a matter of taste, so it is only applied from its own tab.</summary>
    Func<TweakVM, bool> PageScope()
    {
        if (IsOptimizations) return v => PageDefs.Get(v.PageKey).Section == PageDefs.Optimizations && v.PageKey != "customize";
        var key = _page?.Key; return v => v.PageKey == key;
    }

    /// <summary>What the Quick actions menu works on: the Optimize area that is open, or the whole Debloat page.</summary>
    Func<TweakVM, bool>? CurrentScope()
    {
        if (_page != null)
        {
            // on the Optimizations page, Quick actions work on the area you have open (Gaming, Power, Customization ...)
            if (IsOptimizations)
            {
                var area = _cat;
                return v => v.PageKey == area;
            }
            var key = _page.Key; return v => v.PageKey == key;
        }
        return null;
    }

    DateTime _quickClosed = DateTime.MinValue;
    const double QuickWidth = 420;

    void OnQuickActions(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement target) return;
        // Clicking the button while the menu is open closes it (the click-away already did); don't reopen it straight after.
        if (QuickPop.IsOpen || (DateTime.Now - _quickClosed).TotalMilliseconds < 250) { QuickPop.IsOpen = false; return; }
        UpdateQuickCounts();
        QuickPop.PlacementTarget = target;
        QuickPop.HorizontalOffset = target.ActualWidth - QuickWidth;   // right edges line up
        QuickPop.IsOpen = true;
    }

    /// <summary>The little counters on the Quick actions menu: recommended settings on, and settings changed from the default.</summary>
    void UpdateQuickCounts()
    {
        var scope = CurrentScope();
        var items = _vms.Where(v => !v.T.OneShot && v.T.ChoiceGroup == null && (scope == null || scope(v))).ToList();
        var st = Stats(_vms.Where(PageScope()).ToList());
        var changed = items.Count(v => v.IsOn);

        QuickScope.Text = _page?.Title ?? "";
        // Tweaks: the tab that is open. Debloat: both lists
        QuickResetName.Text = IsOptimizations ? "Undo this tab" : "Undo this page";
        System.Windows.Automation.AutomationProperties.SetName(QuickResetBtn, QuickResetName.Text);
        QuickApplyName.Text = IsOptimizations ? "Apply recommended on every tab" : "Apply recommended on both tabs";
        var where = IsOptimizations && _cat != null ? PageDefs.Get(_cat).Title + ": " : "";

        var allRec = st.RecTotal > 0 && st.RecDone == st.RecTotal;
        QuickApplyCount.Text = st.RecTotal == 0 ? "None" : allRec ? "All on" : $"{st.RecDone} / {st.RecTotal}";
        QuickApplyCount.SetResourceReference(TextBlock.ForegroundProperty, allRec ? "TextBrush" : "MutedBrush");
        QuickApplySub.Text = st.RecTotal == 0 ? "Nothing is recommended here"
                           : allRec ? "Everything recommended is already on"
                           : $"{st.RecTotal - st.RecDone} still to turn on for this PC" + (IsOptimizations ? ". Customization is left out" : "");
        QuickApplyBtn.IsEnabled = st.RecDone < st.RecTotal;

        QuickResetCount.Text = $"{changed} / {items.Count(v => v.IsOn || v.FitKind != nameof(Fit.Unavailable))}";   // what this PC doesn't have isn't counted, as on the page
        QuickResetSub.Text = where + (changed == 0 ? "nothing is switched on" : $"{Words.Count(changed, "setting")} would be undone");
        QuickResetBtn.IsEnabled = changed > 0;
    }

    void OnApplyAll(object sender, RoutedEventArgs e) => _ = ApplyRecommendedAsync(null, more: true);

    /// <summary>Quick actions, and Home once everything recommended is on: the same question as Apply All's, for every page.</summary>
    void OnChooseSettings(object sender, RoutedEventArgs e) { QuickPop.IsOpen = false; _ = ApplyRecommendedAsync(null, more: true); }

    /// <summary>
    /// Every setting Apply recommended stands for in a scope (null = Home), whether it's on already or not.
    /// The button applies the ones that are off; the tests use the same list, so they check exactly what it does.
    /// </summary>
    internal List<TweakVM> RecommendedSet(Func<TweakVM, bool>? scope)
    {
        // taste-only Customization picks are applied only from the Customization page itself
        var personalOk = scope != null && _vms.Where(scope).ToList() is { Count: > 0 } scoped && scoped.All(v => v.PageKey == "customize");
        return _vms.Where(v => scope == null ? InHomeSet(v)
                             : scope(v) && v.V.Fit == Fit.Recommended && (personalOk || (v.PageKey != "customize" && !Recommended.PersonalChoice.Contains(v.T.Id)))).ToList();
    }

    /// <summary>Home applies every recommended setting except the Customization page's: those only come from its own button.</summary>
    static bool InHomeSet(TweakVM v) => v.V.Fit == Fit.Recommended && v.PageKey != "customize" && !Recommended.PersonalChoice.Contains(v.T.Id);

    void OnHomeCleanUps(object sender, RoutedEventArgs e) => ((IPageHost)this).GoTo("debloat");
    void OnHomeClean(object sender, RoutedEventArgs e) => ((IPageHost)this).GoTo("cleaner");

    /// <summary>At startup the cleaner scans quietly (it only reads), so Home can show what a clean would free.</summary>
    async Task QuietCleanerScanAsync()
    {
        await Task.Yield();
        try { await CleanerPanel.ScanAsync(); }
        catch (Exception ex) { Log.Error("Background cleaner scan failed: " + ex.Message); }
        if (HomeCleanValue.Text == "") HomeCleanText.Text = "Open PC Cleaner and press Scan to see";
    }
    void OnApplyPage(object sender, RoutedEventArgs e) { QuickPop.IsOpen = false; _ = ApplyRecommendedAsync(PageScope(), more: true); }
    void OnUndoPage(object sender, RoutedEventArgs e) { QuickPop.IsOpen = false; _ = UndoAsync(CurrentScope(), toDefaults: true); }

    /// <param name="group">One group of a page: too small for a restore point of its own.</param>
    /// <param name="ticked">What was ticked on Custom setup, where the list itself was the question.</param>
    /// <param name="more">Everything else in the scope can be added in the question. Home, a tab and Quick actions have this; one section doesn't.</param>
    Task ApplyRecommendedAsync(Func<TweakVM, bool>? scope, List<TweakVM>? profile = null, bool putBack = false, string? profileName = null, bool more = false, List<TweakVM>? ticked = null) =>
        Changing(() => ApplyCoreAsync(scope, profile, putBack, profileName, more, ticked));

    async Task ApplyCoreAsync(Func<TweakVM, bool>? scope, List<TweakVM>? profile, bool putBack, string? profileName, bool more, List<TweakVM>? ticked)
    {
        if (_busy || DriversInstalling()) return;

        // Apply recommended makes a restore point the very first time only. Every run saves a registry backup, so undo always works.
        var bulk = profile == null && !putBack && !_settings.RestorePointAsked;
        // a loaded profile applies its own list (only settings that are off and allowed on this PC)
        var todo = profile != null
            ? profile.Where(v => !v.IsOn && v.CanToggle && !v.T.OneShot).ToList()
            : ticked != null ? ticked.Where(v => !v.IsOn && v.CanToggle).ToList()
            : StillToApply(scope);
        // settings first, one-time clean-ups after them, and Disk Cleanup last (it then carries on in the background)
        todo = todo.OrderBy(v => !v.T.OneShot ? 0 : v.T.Id == DiskCleanupId ? 2 : 1).ToList();
        var shelf = more ? ShelfFor(scope, todo) : null;
        if (todo.Count == 0 && shelf is not { Optional.Count: > 0 })
        {
            Dialogs.Info(this, "Nothing to apply", "Every recommended setting for this PC is already applied.");
            return;
        }

        // for the result at the end: what was left as it is, and why
        var already = ticked != null ? 0 : profile != null ? profile.Count(v => v.IsOn) : RecommendedSet(scope).Count(v => v.IsOn);
        var cantUse = profile != null || ticked != null ? new List<TweakVM>()
            : _vms.Where(v => v.V.Fit == Fit.Unavailable && !v.IsOn && (scope != null ? scope(v) : v.PageKey != "customize")).ToList();

        // the ones ticked in a profile were already chosen by you, so that button just does it
        List<TweakVM> forget = new(), added = new();
        if (ticked != null) added = todo.Where(v => v.V.Fit != Fit.Recommended).ToList();
        else if (profileName == null)
        {
            if (Dialogs.Choose(this, ApplyQuestion(todo, putBack, bulk, shelf), todo, shelf) is not { } picked) return;
            (todo, forget, added) = (picked.Settings.OrderBy(v => !v.T.OneShot ? 0 : v.T.Id == DiskCleanupId ? 2 : 1).ToList(), picked.Forget, picked.Added);
        }
        // what one of them replaces is put back first, as its own switch does
        var replaced = todo.SelectMany(Replaces).Distinct().Where(o => !todo.Contains(o)).ToList();
        var onlyCleanUps = todo.All(v => v.T.OneShot);

        HideRestartBar();
        _busy = true;
        var steps = new List<(string, string)> { ("Save a registry backup", "A .reg file of every value about to change") };
        if (bulk) steps.Add(("Create a restore point", "Windows System Restore"));
        // still to apply means BitLocker really is encrypting this drive, so the window says what happens
        steps.AddRange(todo.Select(v => (v.T.Title, v.T.Id == "clean.bitlocker"
            ? "Your drive is decrypted in the background. The PC stays usable; it can take an hour or more."
            : v.Summary)));
        var firstRow = steps.Count - todo.Count;
        Apply.Begin(putBack ? "Turning your settings back on" : profileName != null ? $"Turning on \u201c{profileName}\u201d" : onlyCleanUps ? todo.Count == 1 ? "Running the clean-up" : "Running the clean-ups" : added.Count > 0 || ticked != null ? "Applying your settings" : "Applying recommended settings", steps, true);

        // no backup, no changes: the registry backup has to succeed
        Apply.StartStep(0);
        var backupError = await Task.Run(() =>
        {
            try { RegBackup.Create(todo.Concat(replaced).Select(v => v.T), putBack ? "before turning back on" : "before applying"); return null; }
            catch (Exception ex) { Log.Error("Registry backup: " + ex); return PlainError.Say(ex); }
        });
        if (backupError != null)
        {
            Apply.EndStep(0);
            Apply.Dismiss();
            _busy = false;
            Dialogs.Info(this, "Nothing was changed", "The registry backup couldn't be saved, so TrapShack stopped before changing anything.\n\n" + backupError);
            return;
        }
        Apply.EndStep(0);
        _applies++;
        foreach (var v in forget) KeepOut(v);

        // Windows may refuse a restore point. The registry backup and the undo file still protect everything, so this never asks.
        if (bulk)
        {
            Apply.StartStep(1);
            _settings.RestorePointAsked = true;   // only now: a run that stopped before this point gets another try
            _settings.Save();
            var (ok, message) = await Task.Run(() => RestorePoint.Create(turnOn: true));
            // the console in the apply window shows this
            Log.Info(ok ? "Restore point created" : "Windows skipped the restore point. The registry backup and the undo file still protect you. (" + message + ")");
            Apply.EndStep(1);
        }

        var ran = 0;
        var worked = new HashSet<TweakVM>();
        var errors = new Dictionary<TweakVM, string>();
        for (var i = 0; i < todo.Count; i++)
        {
            if (Apply.CancelRequested) break;
            var vm = todo[i];
            var row = i + firstRow;   // after the backup steps
            Apply.StartStep(row);

            var (room, error) = await MakeRoomAsync(vm);
            error ??= await Task.Run(() => vm.T.OneShot ? TryRun(vm.T) : TryApply(vm.T));
            if (error != null) await GiveBackAsync(room);
            else foreach (var o in room) NoteRestart(o);
            ran++;
            if (error != null)
            {
                errors[vm] = error;
                Apply.EndStep(row);
                continue;
            }

            if (!KeepsPicture(vm))
            {
                await Task.Run(() => TryRevert(vm.T));
                _engine.State.Set(KeepWindowsKey + vm.T.Id, "1");
                vm.SetOn(false);
                vm.SetVerdict(Judge(vm.T));
                Log.Info("The screens went back to the refresh rate they had.");
                Apply.EndStep(row);
                continue;
            }

            if (vm.T.OneShot) worked.Add(vm);
            else
            {
                vm.SetOn(await Task.Run(() => _engine.IsApplied(vm.T)));
                if (vm.IsOn) worked.Add(vm);
            }
            Apply.EndStep(row);
        }

        var cancelled = Apply.CancelRequested && ran < todo.Count;
        // once everything is done, read it all back again: one setting can undo part of another
        var tried = todo.Take(ran).Where(v => !v.T.OneShot).ToList();
        var now = await Task.Run(() => tried.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(v => { try { return _engine.IsApplied(v.T); } catch { return v.IsOn; } }).ToList());
        for (var i = 0; i < tried.Count; i++) if (tried[i].IsOn != now[i]) tried[i].SetOn(now[i]);
        await ReadSharedAsync(tried);
        await Task.Run(() => LiveSettings.Tell(tried.Concat(replaced).Select(v => v.T)));
        // what counts is how each one is now, not how it was right after its own turn
        var problems = new List<string>();
        var overruled = new HashSet<TweakVM>();
        foreach (var v in todo.Take(ran))
        {
            var error = errors.GetValueOrDefault(v);
            if (v.T.OneShot ? worked.Contains(v) : v.IsOn && error == null) { worked.Add(v); NoteRestart(v); continue; }
            var over = error != null ? null : tried.FirstOrDefault(o => o != v && o.IsOn && Shares(v, o));
            if (over != null) overruled.Add(v);
            else if (error == null && _engine.State.Has(KeepWindowsKey + v.T.Id)) continue;   // the screens went back to the refresh rate they had
            problems.Add($"{v.T.Title}: " + (error ?? (over != null ? $"changes the same Windows setting as \u201c{over.T.Title}\u201d, which is on now"
                : worked.Contains(v) ? "was on for a moment, then something switched it off again" : "Windows still reports the old value")));
            worked.Remove(v);
        }
        int good = worked.Count, failed = problems.Count;
        var cleanupStarted = worked.Any(v => v.T.Id == DiskCleanupId);
        var decrypting = worked.Any(v => v.T.Id == "clean.bitlocker");
        var leftOut = LeaveOutWhatThisPcCant(tried.Where(v => !overruled.Contains(v)));
        foreach (var v in cantUse) Log.Info($"Left out: {v.T.Title}. {v.V.Note ?? "Not on this PC"}");   // the console shows why
        var note = (onlyCleanUps ? $"{good} of {todo.Count} done" : $"{good} changed") + (failed > 0 ? $", {failed} couldn't be {(onlyCleanUps ? "run" : "applied")}" : "") + (cancelled ? $", {todo.Count - ran} not reached" : "") +
                   (onlyCleanUps ? "" : already > 0 ? $", {already} {(already == 1 ? "was" : "were")} already on" : "") + (cantUse.Count > 0 && !onlyCleanUps ? $", {cantUse.Count} can't be used on this PC" : "") + ".";
        if (failed > 0) note += "\n" + string.Join("\n", problems.Take(3)) + (problems.Count > 3 ? $"\n…and {problems.Count - 3} more, listed in the console." : "");
        if (leftOut > 0) note += $"\n{(leftOut == 1 ? "That setting doesn't" : $"{leftOut} settings don't")} work on this PC, so Apply recommended leaves {(leftOut == 1 ? "it" : "them")} out from now on.";
        if (onlyCleanUps) note += cleanupStarted ? "\nDisk Cleanup keeps running quietly in the background." : "";
        else if (failed == 0 && leftOut == 0) note += cancelled ? "\nWhat was already applied stays on." : "\nEvery change was read back from Windows.";
        if (good > 0)
        {
            _engine.State.Set(LastAppliedKey, DateTime.Now.ToString("o"));
            // settings are turned on, clean-ups are run: the timeline says which it was
            var (settings, cleaned) = (worked.Count(v => !v.T.OneShot), worked.Count(v => v.T.OneShot));
            if (settings > 0) Journal.Add(Journal.Change, $"TrapShack turned on {Words.Count(settings, "setting")}", NameSome(tried.Where(v => v.IsOn)), ids: tried.Where(v => v.IsOn).Select(v => v.T.Id));
            else Journal.Add(Journal.Change, $"TrapShack ran {Words.Count(cleaned, "clean-up")}", NameSome(worked));
        }
        if (decrypting) note += "\nBitLocker: your drive is being decrypted in the background. Keep using the PC; it can take an hour or more.";

        Apply.Finish(cancelled ? "Stopped early" : failed > 0 && leftOut < failed ? onlyCleanUps ? $"{Words.Count(failed, "clean-up")} couldn't be run" : $"{Words.Count(failed, "setting")} couldn't be applied" : failed > 0 ? "Everything this PC can use is on" : onlyCleanUps ? Words.Count(good, "clean-up") + (cleanupStarted ? " started" : " done") : Words.Count(good, "setting") + " applied",
            note.Trim(), good, failed, autoClose: !cancelled && failed == 0 && !decrypting);
        await Apply.WaitClosedAsync();
        _busy = false;
        RefreshViews();
        SetStatus((putBack ? $"Turned {good} of {todo.Count} settings back on" : profileName != null ? $"Turned on {good} of {todo.Count} settings from the profile" : onlyCleanUps ? $"Ran {good} of {Words.Count(todo.Count, "clean-up")}" : $"Applied {good} of {todo.Count} {(added.Count > 0 || ticked != null ? "" : "recommended ")}settings") +
                  (cleanupStarted ? ". Disk Cleanup keeps running quietly in the background." : ""));
        QueueRestartPrompt();
    }

    /// <summary>What the question before an apply says around its list.</summary>
    internal PickText ApplyQuestion(IReadOnlyList<TweakVM> todo, bool putBack, bool restorePoint, PickShelf? shelf = null)
    {
        var (one, cleanUps) = (todo.Count == 1, todo.Count(v => v.T.OneShot));
        if (shelf is { Optional.Count: > 0 })
            return new("Choose what to apply",
                todo.Count == 0 ? "Everything recommended for this PC is on. Add anything else you want: search for it, or look under Optional."
                    : $"{(one ? "What is ticked was" : "The ticked ones were")} chosen for this PC ({_sys.OsName}, {_sys.CpuBrand} CPU, {GpuBrand}). Untick what you don't want, and add anything else you do.",
                (restorePoint ? "A registry backup and a restore point are made first." : "A registry backup is made first.") + " Settings can be switched off again unless one says it can't.", "Apply", true, TakesPlace);
        if (cleanUps == todo.Count)
            return new(one ? "Run this clean-up?" : "Run these clean-ups?", $"{(one ? "It runs" : "Each one runs")} once, and your settings stay as they are.",
                $"The files {(one ? "it removes" : "they remove")} can't be brought back.{(restorePoint ? " A restore point is made first." : "")}", "Run", !one);
        var foot = (restorePoint ? "A registry backup and a restore point are made first" : "A registry backup is made first") + ", and every setting can be switched off again." +
                   (cleanUps > 0 ? $" What the clean-up{(cleanUps == 1 ? " deletes" : "s delete")} can't be brought back." : "");
        return putBack
            ? new("Turn your settings back on", $"Windows changed {(one ? "this setting" : "these settings")} back after TrapShack set {(one ? "it" : "them")}, usually after a Windows update. TrapShack will set {(one ? "it" : "them")} again.{(one ? "" : " Untick any you don't want.")}", foot, "Turn on", !one, TakesPlace)
            : new("Apply recommended settings", $"{(one ? "This one was" : "These were")} chosen for this PC ({_sys.OsName}, {_sys.CpuBrand} CPU, {GpuBrand}).{(one ? "" : " Untick anything you don't want.")}", foot, "Apply", !one, TakesPlace);
    }

    /// <summary>
    /// What can be added to an apply: everything in the scope that is off, can be used on this PC and isn't in the list yet.
    /// One-time jobs keep their own Run button, and Windows' own choice of a drop-down is what undo is for.
    /// </summary>
    internal PickShelf ShelfFor(Func<TweakVM, bool>? scope, IReadOnlyCollection<TweakVM> listed)
    {
        var rest = _vms.Where(v => (scope == null || scope(v)) && !v.T.OneShot && !listed.Contains(v)).ToList();
        static bool Default(TweakVM v) => v.T.ChoiceLabel is { } label && label.Contains("default", StringComparison.OrdinalIgnoreCase);
        return new(rest.Where(v => !v.IsOn && v.CanToggle && !Default(v)).ToList(), AskFirst, Shares, rest.Where(v => v.IsOn && !Default(v)).ToList(), rest.Where(v => !v.IsOn && !v.CanToggle).ToList(), SaveTicks);
    }

    /// <summary>The settings that are on now and would undo this one: the same Windows value, or another option of its drop-down.</summary>
    List<TweakVM> Replaces(TweakVM vm) => (_clash.TryGetValue(vm.T.Id, out var same) ? same : new List<TweakVM>()).Where(o => o.IsOn)
        .Concat(vm.T.ChoiceGroup == null ? Enumerable.Empty<TweakVM>() : _vms.Where(o => o != vm && o.T.ChoiceGroup == vm.T.ChoiceGroup && o.IsOn && _engine.HasBackup(o.T))).ToList();

    /// <summary>A recommended one that would switch off something you have on says so.</summary>
    string TakesPlace(TweakVM vm) => Replaces(vm) is { Count: > 0 } on ? $"Takes the place of {Words.Names(on.Select(o => "\u201c" + o.T.Title + "\u201d"))}, which {(on.Count == 1 ? "is" : "are")} on now." : "";

    /// <summary>What a switch asks before it turns on, for the list where you tick it instead.</summary>
    string AskFirst(TweakVM vm)
    {
        var parts = new List<string>();
        if (vm.T.ChoiceGroup == null && Replaces(vm) is { Count: > 0 } on)
            parts.Add($"This changes the same Windows setting as {Words.Names(on.Select(o => "\u201c" + o.T.Title + "\u201d"))}, so {(on.Count == 1 ? "that one is" : "those are")} switched off first.");
        if (vm.T.Confirm != null) parts.Add(vm.T.Confirm.Replace(" Continue?", ""));
        if (vm.V.Fit == Fit.Caution && vm.V.Note != null && vm.V.Note != vm.T.Confirm) parts.Add(vm.V.Note);
        if (parts.Count == 0 && vm.T.Risk == Risk.Advanced) parts.Add("An advanced setting: it can change how Windows or some programs work.");
        return string.Join(" ", parts.Select(Words.Line));
    }

    /// <summary>Puts back what would undo this setting, so only one of them is ever in effect. With an error nothing else should be changed.</summary>
    async Task<(List<TweakVM> SwitchedOff, string? Error)> MakeRoomAsync(TweakVM vm)
    {
        var switchedOff = new List<TweakVM>();
        foreach (var o in Replaces(vm))
        {
            var error = (await Task.Run(() => TryRevert(o.T))).Error;
            if (error == null) switchedOff.Add(o);
            o.SetOn(await Task.Run(() => _engine.IsApplied(o.T)));
            if (error != null) return (switchedOff, error);
        }
        return (switchedOff, null);
    }

    /// <summary>Other settings can read the same Windows value as the ones that changed: the other options of a drop-down, or one it took the place of. Their switches follow.</summary>
    async Task ReadSharedAsync(IReadOnlyCollection<TweakVM> changed)
    {
        foreach (var o in _vms.Concat(changed.SelectMany(v => _clash.GetValueOrDefault(v.T.Id) ?? new())).Distinct().Where(o => !changed.Contains(o) && changed.Any(v => Shares(v, o) || _beside.TryGetValue(v.T.Id, out var beside) && beside.Contains(o))).ToList())
            o.SetOn(await Task.Run(() => _engine.IsApplied(o.T)));
    }

    /// <summary>It didn't work, so the ones that made room for it come back on.</summary>
    async Task GiveBackAsync(List<TweakVM> switchedOff)
    {
        foreach (var o in switchedOff)
        {
            await Task.Run(() => TryApply(o.T));
            o.SetOn(await Task.Run(() => _engine.IsApplied(o.T)));
        }
    }

    /// <summary>You chose to leave it out: it stays as it is, and Apply recommended stops offering it.</summary>
    void KeepOut(TweakVM v)
    {
        _engine.State.Remove(SeenOnKey + v.T.Id);
        _engine.State.Set(KeepWindowsKey + v.T.Id, "1");
        v.SetVerdict(Judge(v.T));
    }

    /// <summary>Two settings that write the same Windows value differently, or two choices of one drop-down: only one can be on.</summary>
    bool Shares(TweakVM a, TweakVM b) =>
        a.T.ChoiceGroup != null && a.T.ChoiceGroup == b.T.ChoiceGroup || _clash.TryGetValue(a.T.Id, out var others) && others.Contains(b);

    /// <summary>"Turn off tips, Dark mode and 10 more".</summary>
    static string NameSome(IEnumerable<TweakVM> settings)
    {
        var names = settings.Select(v => v.T.Title).ToList();
        return string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" and {names.Count - 3} more" : "");
    }

    const string LastAppliedKey = "app.last-applied";
    const string DiskCleanupId = "extra.disk-cleanup";

    /// <summary>LeftAsItWas: the setting was already like this before TrapShack, so undoing it rightly changes nothing.</summary>
    (string? Error, bool LeftAsItWas) TryRevert(Tweak t)
    {
        try { return (null, _engine.Revert(t) != null); }
        catch (Exception ex) { Log.Error($"Revert {t.Id}: {ex}"); return (PlainError.Say(ex), false); }
    }

    string? TryApply(Tweak t)
    {
        // switched on on purpose: a "Keep as is" from before no longer applies
        _engine.State.Remove(KeepWindowsKey + t.Id);
        try { _engine.Apply(t); return null; }
        catch (Exception ex)
        {
            Log.Error($"Apply {t.Id}: {ex}");
            return PlainError.Say(ex);
        }
    }

    Task UndoAsync(Func<TweakVM, bool>? scope, bool toDefaults) => Changing(() => UndoCoreAsync(scope, toDefaults));

    async Task UndoCoreAsync(Func<TweakVM, bool>? scope, bool toDefaults)
    {
        if (_busy || DriversInstalling()) return;

        var candidates = _vms.Where(v => (scope == null || scope(v)) && !v.T.OneShot && (v.IsOn ? toDefaults || _engine.HasBackup(v.T) : !toDefaults && _engine.HasBackup(v.T))).ToList();
        // what is on goes first: where two settings share one Windows value, the older original then has the last word
        var todo = candidates.Where(v => !v.T.StoreRestore).OrderByDescending(v => v.IsOn).ToList();
        var storeOnly = candidates.Count - todo.Count;

        if (todo.Count == 0)
        {
            Dialogs.Info(this, "Nothing to undo",
                storeOnly > 0
                    ? "The only changes left were removed apps, which can only be reinstalled from the Microsoft Store."
                    : toDefaults ? "Nothing here is switched on." : "TrapShack hasn't changed anything here yet.");
            return;
        }

        var several = todo.Count > 1;   // one switch keeps its own value, and goes back on with a click
        var foot = ((several ? "A registry backup of how they are now is made first. Restore points can put it back, except for power and scheduled task settings." : "") + (storeOnly > 0 ? $" {storeOnly} removed-app change{(storeOnly == 1 ? "" : "s")} can't be undone here. Reinstall those from the Microsoft Store." : "")).Trim();
        var (these, they) = several ? ("These go", "them") : ("This goes", "it");

        if (Dialogs.Choose(this, new("Undo changes",
                (toDefaults
                    ? $"{these} back to how {(several ? "they were" : "it was")} before TrapShack changed {they}, or to the Windows default if TrapShack never touched {they}."
                    : $"{these} back exactly as {(several ? "they were" : "it was")} before.") + (several ? " Untick any you want to keep." : ""), foot, "Undo"), todo) is not { } picked)
            return;
        todo = picked.Settings;

        HideRestartBar();
        _busy = true;
        var steps = todo.Select(v => (v.T.Title, v.Summary)).ToList();
        if (several) steps.Insert(0, ("Save a registry backup", "A .reg file of every value about to change"));
        Apply.Begin("Undoing your changes", steps, true);

        if (several)
        {
            Apply.StartStep(0);
            var backupError = await Task.Run(() =>
            {
                try { RegBackup.Create(todo.Select(v => v.T), RegBackup.UndoLabel); return null; }
                catch (Exception ex) { Log.Error("Registry backup: " + ex); return PlainError.Say(ex); }
            });
            Apply.EndStep(0);
            // a full drive must not keep anyone from undoing, so here it is a question
            if (backupError != null)
            {
                Apply.Dismiss();
                if (!Dialogs.Confirm(this, "Undo without a backup?", "The registry backup of how your settings are now couldn't be made.\n\n" + backupError, "Undo anyway", "Cancel"))
                {
                    _busy = false;
                    return;
                }
                several = false;
                Apply.Begin("Undoing your changes", steps.Skip(1).ToList(), true);
            }
        }
        var firstRow = several ? 1 : 0;   // after the backup

        int restored = 0, failed = 0, ranCount = 0;
        var problems = new List<string>();
        for (var i = 0; i < todo.Count; i++)
        {
            if (Apply.CancelRequested) break;
            var vm = todo[i];
            Apply.StartStep(i + firstRow);

            var (error, leftAsItWas) = await Task.Run(() => TryRevert(vm.T));
            ranCount++;

            var isOn = await Task.Run(() => _engine.IsApplied(vm.T));
            vm.SetOn(isOn);
            if (error == null && (!isOn || leftAsItWas))
            {
                restored++;
                if (!isOn) NoteRestart(vm);
                Apply.EndStep(i + firstRow);
            }
            else
            {
                failed++;
                problems.Add($"{vm.T.Title}: {error ?? "Windows still reports the changed value"}");
                Apply.EndStep(i + firstRow);
            }
        }

        await ReadSharedAsync(todo.Take(ranCount).ToList());
        await Task.Run(() => LiveSettings.Tell(todo.Take(ranCount).Select(v => v.T)));
        var stopped = Apply.CancelRequested && ranCount < todo.Count;
        var note = $"{restored} put back" + (failed > 0 ? $", {failed} couldn't be put back" : "") + (stopped ? $", {todo.Count - ranCount} not reached" : "") + ".";
        if (failed > 0) note += "\n" + string.Join("\n", problems.Take(3)) + (problems.Count > 3 ? $"\n…and {problems.Count - 3} more, listed in the console." : "");
        else if (!stopped) note += "\nEverything was read back from Windows.";

        Apply.Finish(stopped ? "Stopped early" : failed > 0 ? $"{Words.Count(failed, "setting")} couldn't be put back" : Words.Count(restored, "setting") + " put back",
            note.Trim(), restored, failed, autoClose: !stopped && failed == 0);
        await Apply.WaitClosedAsync();
        _busy = false;
        RefreshViews();
        SetStatus($"Restored {Words.Count(restored, "setting")}");
        if (restored > 0) Journal.Add(Journal.Change, $"TrapShack put {Words.Count(restored, "setting")} back", NameSome(todo.Take(ranCount).Where(v => !v.IsOn)));
        QueueRestartPrompt();
    }

    /// <summary>Home's Restore button: everything TrapShack changed goes back; with nothing to undo, it opens the Restore page.</summary>
    void OnRestoreEverything(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (((IPageHost)this).UndoCount > 0) { _ = UndoAsync(null, toDefaults: false); return; }
        if (Dialogs.Confirm(this, "Nothing to restore",
                "TrapShack hasn't changed any settings that still need putting back.\n\nYou can also go back to a Windows restore point or a saved registry backup.", "Show them", "Close"))
            SelectNav("restore");
    }

    async void OnRestorePoint(object sender, RoutedEventArgs e)
    {
        if (_busy || DriversInstalling()) return;
        _busy = true;
        ShowBusy("Creating a restore point…");
        var (ok, message) = await Task.Run(() => RestorePoint.Create(turnOn: true));
        _busy = false;
        HideBusy();
        Dialogs.Info(this, ok ? "Restore point created" : "No restore point",
            ok ? "If anything ever goes wrong you can roll back from Windows' System Restore."
               : "Windows couldn't create one:\n\n" + message);
    }

    // =============================================================================================
    // Window chrome
    // =============================================================================================

    void ShowBusy(string text)
    {
        BusyText.Text = text;
        TaskbarProgress.Show("busy", -1);
        BusyOverlay.Visibility = Visibility.Visible;
        BusySlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-130, 520, TimeSpan.FromSeconds(1.3)) { RepeatBehavior = RepeatBehavior.Forever });
    }
    void SetBusyText(string text) => BusyText.Text = text;
    void HideBusy()
    {
        BusyOverlay.Visibility = Visibility.Collapsed;
        TaskbarProgress.End("busy");
        BusySlide.BeginAnimation(TranslateTransform.XProperty, null);   // a hidden endless animation still costs a frame every 16 ms
    }
    DispatcherTimer? _statusTimer;

    /// <summary>A short message in the status line (what was just applied). After a few seconds the line goes back to what can be undone.</summary>
    void SetStatus(string text)
    {
        if (_statusTimer == null)
        {
            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _statusTimer.Tick += (_, _) => { _statusTimer.Stop(); ShowIdleStatus(); };
        }
        _statusTimer.Stop(); _statusTimer.Start();
        StatusText.Text = text;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
    }

    /// <summary>The quiet status line: whether the originals are saved, and the newest restore point.</summary>
    void ShowIdleStatus()
    {
        if (_statusTimer?.IsEnabled == true || _vms.Count == 0) return;   // a message is still showing
        // nothing standing there between changes: the line only speaks for a few seconds after something was done
        StatusText.Text = "";
    }

    /// <summary>The right end of the status line: the detected processor and graphics. Clicking it opens System info.</summary>
    void ShowStatusPc() => StatusPc.Content = HardwareLine == _sys.DeviceType ? HardwareLine : $"{HardwareLine}, {_sys.DeviceType}";

    void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    void OnClose(object sender, RoutedEventArgs e)
    {
        Close();   // OnWindowClosing decides, the same as for Alt+F4 and the taskbar
    }

    int _changing;

    /// <summary>
    /// Runs work that changes settings. The window can't be closed meanwhile, and if something unexpected goes wrong
    /// the app is released again instead of staying busy forever.
    /// </summary>
    async Task Changing(Func<Task> work)
    {
        _changing++;
        try { await work(); }
        catch (Exception ex)
        {
            Log.Error("Unexpected: " + ex);
            _busy = false;
            Apply.Dismiss();
            RefreshViews();
            Dialogs.Info(this, "The change stopped partway", "TrapShack ran into an error and stopped. Settings that had already changed show as on, and each can be switched off again.\n\n" + PlainError.Say(ex));
        }
        finally { _changing--; }
    }

    bool _closeConfirmed;

    /// <summary>Shown by Windows when you sign out or shut down in the middle of something. Null when it can go ahead.</summary>
    string? WaitWhy() => _driversPage is { AtWork: true } ? "Drivers are being installed. This takes a few minutes."
                       : _busy ? "TrapShack is still making changes to this PC. Restarting now could leave one half-done." : null;

    /// <summary>Alt+F4 and the taskbar's Close go through here too: never close silently while something is being applied.</summary>
    void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // a driver install is never cut off: Windows could be left with a half-installed driver
        if (_driversPage is { AtWork: true })
        {
            e.Cancel = true;
            Dialogs.Info(this, "Drivers are installing", "TrapShack can close once the driver install has finished. It only takes a few minutes.");
            return;
        }
        // and neither is an apply or undo: a setting could be left half-done
        if (_changing > 0 && _busy)
        {
            e.Cancel = true;
            Dialogs.Info(this, "TrapShack is still working", "TrapShack can close once it has finished changing settings. To stop early, press Stop in the progress panel.");
            return;
        }
        if (_closeConfirmed || !(_busy || _cleanerPage is { Busy: true })) return;
        var cleaning = _cleanerPage is { Busy: true };
        if (!Dialogs.Confirm(this, cleaning ? "PC Cleaner is still running" : "TrapShack is still working",
                cleaning ? "Closing now stops it. What it has already cleaned stays cleaned, and everything else is left alone."
                         : "An install, uninstall or repair is still running. Closing now could leave it half-finished.",
                "Close anyway", "Wait"))
        { e.Cancel = true; return; }
        StopSensors();
        _monitorPage?.Shutdown();
    }

    // =============================================================================================
    // Restart prompt and the one-time restore point question
    // =============================================================================================

    /// <summary>
    /// A setting that counts after a restart was switched, on or off. Switched back before that restart, nothing is
    /// waiting for one any more: Windows is still running the way it was.
    /// </summary>
    void NoteRestart(TweakVM vm)
    {
        if ((vm.T.RestartRequired || vm.T.SignOutRequired) && !_restartIds.Remove(vm.T.Id)) _restartIds.Add(vm.T.Id);
    }

    /// <summary>How many settings are waiting for the restart and one by name; all of them when the mouse rests on the line.</summary>
    string RestartText()
    {
        var names = _vms.Where(v => _restartIds.Contains(v.T.Id)).Select(v => v.T.Title).ToList();
        RestartSub.ToolTip = names.Count > 1 ? string.Join("\n", names.Take(25)) + (names.Count > 25 ? $"\n…and {names.Count - 25} more" : "") : null;
        return (names.Count == 0 ? "Your changes take effect after a restart." : names.Count == 1 ? $"\u201c{names[0]}\u201d takes effect after a restart."
             : $"{names.Count} settings take effect after a restart, including \u201c{names[0]}\u201d.") + " Save your work first.";
    }

    /// <summary>
    /// Shows the restart prompt only after every queued change has finished and the progress panel has had a moment
    /// on screen, so nobody clicks it by accident while work is still running.
    /// </summary>
    async void QueueRestartPrompt()
    {
        if (_busy || _restartIds.Count == 0) return;
        await Task.Delay(1600);
        if (_busy || _restartIds.Count == 0 || _driversPage is { IsInstalling: true }) return;

        Apply.Dismiss();
        _restartArmed = false;
        RestartTitle.Text = "Restart to finish";
        RestartSub.Text = _restartNote ?? RestartText();
        RestartLaterBtn.Content = "Later";
        RestartNowBtn.Content = "Restart now";
        RestartNowBtn.IsEnabled = false;
        RestartBar.Visibility = Visibility.Visible;
        RestartBar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));

        await Task.Delay(1800);   // the button stays greyed out for a moment
        if (!_busy && RestartBar.Visibility == Visibility.Visible) RestartNowBtn.IsEnabled = true;
    }

    // ---- IPageHost: what the Apps pages use ----
    Window IPageHost.Win => this;
    Settings IPageHost.Cfg => _settings;
    ProgressDock IPageHost.Dock => Apply;
    /// <summary>Something is being changed, here or on the Drivers page. The pages only ask when you want to start something.</summary>
    bool IPageHost.Busy
    {
        get
        {
            if (_busy || _driversPage is not { IsInstalling: true }) return _busy;
            SetStatus("Drivers are installing. You can start this once they're done.");
            return true;
        }
        set => _busy = value;
    }

    void IPageHost.GoTo(string page)
    {
        // "find:" and a setting's name: the search page with just that setting
        var (kind, what) = page.IndexOf(':') is var at and > 0 ? (page[..at], page[(at + 1)..]) : (page, "");
        switch (kind)
        {
            case "find": _justSetting = what.Trim(); SearchAllBox.Text = what; SelectNav("search"); break;
            case "settings" when what == "heat": SelectNav("settings"); ShowSettingsSection("Safety", RowHeat); break;
            case "settings" when what != "": SelectNav("settings"); ShowSettingsSection(what, what switch { "Safety" => RowQuestion, "Updates" => RowUpdate, _ => null }); break;
            case "tool": SelectNav("utilities"); UtilitiesPanel.PointAt(what); break;
            case "hunt": SelectNav("utilities"); UtilitiesPanel.OpenHunt(); break;
            case "trouble": SelectNav("utilities"); UtilitiesPanel.OpenTrouble(what); break;
            case "wintool": UtilitiesPanel.OpenWinTool(what); break;
            case "app": SelectNav("apps"); AppsPanel.PointAt(what); break;
            case "winapp": SelectNav("winapps"); DebloatAppsPanel.PointAt(what); break;
            case "winapps" when what == "removed": SelectNav("winapps"); DebloatAppsPanel.ShowRemoved(); break;
            case "restore" when what == "backups": SelectNav("restore"); RestorePanel.ShowBackups(); break;
            case "health" when what == "history": SelectNav("health"); HealthPanel.OpenHistory(); break;
            case "apps" when what == "uninstall": SelectNav("apps"); AppsPanel.ShowUninstall(); break;
            case "apps" when what == "list": SelectNav("apps"); AppsPanel.ShowList(); break;
            case "cleaner" when what == "": SelectNav("cleaner"); break;
            case "cleaner" when what == "drive": SelectNav("cleaner"); CleanerPanel.ShowDrive(); break;
            case "apps" when what == "updates": SelectNav("apps"); AppsPanel.ShowUpdates(); break;
            default: SelectNav(page); break;
        }
    }

    Task<bool?> IPageHost.RunTool(string id) => UtilitiesPanel.RunAsync(id);

    IReadOnlyList<TweakVM> IPageHost.AllSettings => _vms;

    async Task IPageHost.SwitchAsync(TweakVM setting, bool on)
    {
        await ToggleAsync(setting, on);
        // options of one drop-down read the same value, so the others may have changed with it
        if (setting.T.ChoiceGroup is not { } group) return;
        var options = _vms.Where(v => v.T.ChoiceGroup == group).ToList();
        var states = await Task.Run(() => options.Select(o => _engine.IsApplied(o.T)).ToList());
        for (var i = 0; i < options.Count; i++) options[i].SetOn(states[i]);
        RefreshListPage();
    }

    void IPageHost.SuggestRestart(string text)
    {
        RestartSub.ToolTip = null;
        _restartNote = text;
        _restartIds.Add("apps.removed");
        QueueRestartPrompt();
    }

    void HideRestartBar()
    {
        _restartNote = null;
        _restartIds.Remove("apps.removed");
        RestartBar.BeginAnimation(OpacityProperty, null);
        RestartBar.Opacity = 0;
        RestartBar.Visibility = Visibility.Collapsed;
        _restartArmed = false;
    }

    void OnRestartLater(object sender, RoutedEventArgs e)
    {
        if (_restartArmed)
        {
            if (_restartIds.Count == 0) { HideRestartBar(); return; }
            // Backed out of the "are you sure" step: go back to the first state.
            _restartArmed = false;
            RestartSub.Text = _restartNote ?? RestartText();
            RestartLaterBtn.Content = "Later";
            RestartNowBtn.Content = "Restart now";
            return;
        }
        HideRestartBar();
    }

    // The shortcut can only open the confirmation step. A second click on
    // the shortcut must never act as confirmation.
    void OnHomeRestart(object sender, RoutedEventArgs e)
    {
        if (_busy || DriversInstalling() || RestartBar.IsVisible || _restartArmed) return;
        RestartTitle.Text = "Restart Windows?";
        RestartBar.BeginAnimation(OpacityProperty, null);
        RestartBar.Opacity = 1;
        RestartBar.Visibility = Visibility.Visible;
        OnRestartNow(sender, e);
        RestartSub.Text = "Save your work. Confirm to restart Windows in 10 seconds.";
        RestartLaterBtn.Focus();
    }

    async void OnRestartNow(object sender, RoutedEventArgs e)
    {
        if (_busy || DriversInstalling()) return;   // a restart with a countdown closes every program by force
        if (!_restartArmed)
        {
            _restartArmed = true;
            RestartSub.Text = "Windows will restart in 10 seconds. Anything unsaved will be lost.";
            RestartLaterBtn.Content = "Cancel";
            RestartNowBtn.Content = "Yes, restart";
            RestartNowBtn.IsEnabled = false;
            await Task.Delay(900);
            if (_restartArmed) RestartNowBtn.IsEnabled = true;
            return;
        }
        HideRestartBar();
        Restarting.Now("finishing your changes");
    }

    /// <summary>
    /// Asked once, before the very first change. Either answer is remembered, so this never nags.
    /// Returns false only if the window was closed in a way that should cancel the change.
    /// </summary>
    async Task<bool> OfferRestorePointAsync()
    {
        if (_settings.RestorePointAsked) return true;
        _settings.RestorePointAsked = true;
        _settings.Save();

        if (!Dialogs.Confirm(this, "Create a restore point first?",
                "It takes about 20 seconds and lets you roll Windows back if anything misbehaves. You will only be asked this once.",
                "Create restore point", "Skip"))
            return true;

        HideRestartBar();
        _busy = true;
        Apply.Begin("Creating a restore point",
            new List<(string, string)> { ("Windows is saving a rollback point", "Windows System Restore") }, false);
        Apply.StartStep(0);
        var (ok, message) = await Task.Run(() => RestorePoint.Create(turnOn: true));
        Apply.EndStep(0);
        if (ok) Apply.Finish("Restore point created", "Windows saved a rollback point.", 1, 0, autoClose: true);
        else Apply.Finish("No restore point", "Windows couldn't create one: " + message, 0, 1, autoClose: false);
        _busy = false;
        return true;
    }

    bool _effectsReady;

    void OnStartAnimationToggled(object sender, RoutedEventArgs e)
    {
        if (!_effectsReady) return;
        _settings.StartAnimation = StartAnimationCheck.IsChecked == true; _settings.Save();
    }

    void OnSmoothToggled(object sender, RoutedEventArgs e)
    {
        if (!_effectsReady) return;
        _settings.SmoothScrolling = SmoothScroll.On = SmoothCheck.IsChecked == true; _settings.Save();
    }

    void OnLightToggled(object sender, RoutedEventArgs e)
    {
        if (!_effectsReady) return;
        var on = LightCheck.IsChecked == true;
        _settings.LightTheme = on; _settings.Save();
        TrapShack.Ui.ThemeMode.Apply(on);
        BuildSwatches();
    }

    void OnStateChanged(object? sender, EventArgs e)
    {
        var max = WindowState == WindowState.Maximized;
        RootGrid.Margin = max ? new Thickness(7) : new Thickness(0);
        ShapeWindow();
        MaxIcon.Data = Geometry.Parse(max ? "M1.5,3.5 H8.5 V10.5 H1.5 Z M3.5,3.5 V1.5 H10.5 V8.5 H8.5" : "M1.5,1.5 H10.5 V10.5 H1.5 Z");
        MaxButton.ToolTip = max ? "Restore" : "Maximize";
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, (string)MaxButton.ToolTip);
    }

    // =============================================================================================
    // System info (live sensors) and accent colour
    // =============================================================================================

    readonly Settings _settings = Settings.Load();

    Task<List<InfoSection>>? _infoTask;
    DateTime _infoAt;
    bool _infoAgain;

    /// <summary>Reads hardware details and starts the sensors quietly after startup, so System info opens instantly.</summary>
    void PreloadSystemInfo()
    {
        _infoAt = DateTime.Now;
        _infoTask ??= Task.Run(() => HardwareInfo.Collect(_sys));   // the sensors start a few seconds later (BackgroundStartAsync)
    }

    async void ShowSystem()
    {
        ShowPanel(SystemPanel);
        ShowSystemGauges();

        // Details were read in the background at startup, so they show at once; sensors were started then too.
        _infoTask ??= Task.Run(() => HardwareInfo.Collect(_sys));
        if (!_infoTask.IsCompleted && _specsOf == null) SysLoading.Visibility = Visibility.Visible;
        try { ShowSpecs(_info = await _infoTask); }   // read already: shows before the page is drawn
        catch (Exception ex) { Log.Error("System info failed: " + ex.Message); }
        if (!CheckMode && DateTime.Now - _infoAt > TimeSpan.FromMinutes(1)) await ReadSystemAgainAsync();
    }

    /// <summary>A driver, the screen or the network can have changed since: read quietly, and the cards stay as they are when nothing did.</summary>
    async Task ReadSystemAgainAsync()
    {
        if (_infoAgain) return;
        _infoAgain = true;
        try
        {
            var now = await Task.Run(() => HardwareInfo.Collect(_sys));
            if (now.Count < 2) return;   // Windows didn't answer: what is shown stays
            _infoAt = DateTime.Now;
            if (_info != null && HardwareInfo.Same(_info, now))
            {
                foreach (var (old, fresh) in _info.Zip(now)) if (old.Gauge is { } g && fresh.Gauge is { } f) { g.Level = f.Level; g.Text = f.Text; }
                return;
            }
            _infoTask = Task.FromResult(now);
            ShowSpecs(_info = now);
        }
        catch (Exception ex) { Log.Error("System info: " + ex.Message); }
        finally { _infoAgain = false; }
    }

    // ---- Copy specs ---------------------------------------------------------------------------------
    List<InfoSection>? _info;
    int _copyStamp;

    async void OnCopySpecs(object sender, RoutedEventArgs e)
    {
        if (_info == null) return;
        var text = SpecsText(_info);
        var ok = await CopyAsync(text);
        CopySpecsIcon.Glyph = ok ? "\uE73E" : "\uE783"; CopySpecsIcon.Visibility = Visibility.Visible;
        CopySpecsText.Text = ok ? "Copied" : "Couldn't copy";
        var stamp = ++_copyStamp;
        await Task.Delay(2000);
        if (stamp != _copyStamp) return;
        CopySpecsIcon.Visibility = Visibility.Collapsed;
        CopySpecsText.Text = "Copy specs";
    }

    /// <summary>
    /// The PC's specs as a short block for Discord (a code block keeps the columns lined up there).
    /// Leaves out the PC name, addresses and DNS: only what helps someone answer a question about the hardware.
    /// </summary>
    string SpecsText(List<InfoSection> info)
    {
        InfoSection? Sec(string title) => info.FirstOrDefault(x => x.Title == title);
        static string Row(InfoSection? sec, string label) => sec?.Rows.FirstOrDefault(r => r.Label == label)?.Value ?? "";
        static string Join(params string[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

        var lines = new List<(string Label, string Value)>();
        lines.Add(("OS", Join($"{_sys.OsName} {_sys.DisplayVersion}".Trim(), _sys.Build > 0 ? $"build {_sys.Build}.{_sys.Ubr}" : "")));

        var cpu = Sec("Processor");
        lines.Add(("CPU", Join(cpu?.Sub ?? _sys.Cpu, Row(cpu, "Cores").Replace(", ", " / "))));

        var gpus = info.Where(x => x.Title.StartsWith("Graphics")).ToList();
        foreach (var g in gpus)
            lines.Add((gpus.Count > 1 ? "GPU " + (gpus.IndexOf(g) + 1) : "GPU", Join(g.Sub, Row(g, "VRAM"), Row(g, "Driver").Length > 0 ? "driver " + Row(g, "Driver") : "")));

        var ram = Sec("Memory");
        var ramDetail = Join(Row(ram, "Modules"), Row(ram, "Speed"), Row(ram, "Maker"));
        lines.Add(("RAM", $"{Math.Round(_sys.RamGb):0} GB" + (ramDetail.Length > 0 ? $" ({ramDetail})" : "")));

        var board = Sec("Motherboard");
        if (board != null)
        {
            var maker = System.Text.RegularExpressions.Regex.Match(Row(board, "Maker"), @"^[\p{L}\p{N}]+").Value;
            var name = board.Sub.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? board.Sub : $"{maker} {board.Sub}".Trim();
            lines.Add(("Board", Join(name, Row(board, "BIOS").Length > 0 ? "BIOS " + Row(board, "BIOS") : "")));
        }

        var disks = Sec("Storage")?.Rows ?? new List<InfoRow>();
        for (var i = 0; i < disks.Count; i++)
        {
            var parts = disks[i].Value.Split('\n');
            // "Healthy" is the normal case; anything else is worth passing on
            var facts = parts.Length > 1 ? string.Join(", ", parts[1].Split(", ").Where(f => f != "Healthy")) : "";
            lines.Add((i == 0 ? "Storage" : "", parts[0] + (facts.Length > 0 ? $" ({facts})" : "")));
        }

        var screens = Sec("Screens")?.Rows ?? new List<InfoRow>();
        foreach (var s in screens) lines.Add((s.Label, s.Value.Replace("\n", ", ")));
        var first = screens.Count > 0 ? null : gpus.FirstOrDefault(g => Row(g, "Display").Length > 0);   // a laptop's screen often hangs on the other one
        if (first != null && Row(first, "Display").Length > 0)
            lines.Add(("Display", Row(first, "Display") + (Row(first, "Refresh rate").Length > 0 ? " at " + Row(first, "Refresh rate") : "")));

        var width = lines.Max(l => l.Label.Length) + 2;
        var body = string.Join("\n", lines.Where(l => l.Value.Length > 0).Select(l => l.Label.PadRight(width) + l.Value));
        return "```\n" + body + "\n```";
    }

    static string FormatUptime(TimeSpan t) =>
        t.TotalDays >= 1 ? $"{(int)t.TotalDays} d {t.Hours} h" : t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{t.Minutes} min";

    // ---------- updates ----------
    UpdateInfo? _update;

    /// <summary>Where releases are published. Kept in code only; the Settings page just shows a GitHub mark and the button.</summary>
    internal const string UpdateRepo = "Kronos-VII/TrapShack-Tweak-Utility";

    void ShowUpdateSetting()
    {
        // the GitHub mark, drawn in the theme's text colour
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/Brand/github.png");
            if (Application.GetResourceStream(uri) != null)
            {
                GitHubMark.OpacityMask = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(uri)) { Stretch = Stretch.Uniform };
                GitHubMark.Visibility = Visibility.Visible;
                GitHubGlyph.Visibility = Visibility.Collapsed;
            }
        }
        catch { /* no mark: the icon stays */ }
    }

    async void OnCheckUpdate(object sender, RoutedEventArgs e)
    {
        UpdCheck.IsEnabled = false;
        UpdInstall.Visibility = Visibility.Collapsed;
        UpdStatus.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        UpdStatus.Text = "Checking GitHub…";
        try
        {
            _update = await Updater.CheckAsync(UpdateRepo);
            if (_update == null)
            {
                UpdStatus.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                UpdStatus.Text = "You're up to date.";
                SayUpdates("Up to date");
            }
            else
            {
                UpdStatus.SetResourceReference(TextBlock.ForegroundProperty, "AmberBrush");
                UpdStatus.Text = "A new version is ready to install.";
                SayUpdates("New version ready", true);
                UpdInstall.Visibility = Visibility.Visible;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Update check failed: " + ex);
            UpdStatus.Text = ex is HttpRequestException ? "Could not reach GitHub. Check your internet connection." : PlainError.Say(ex);
        }
        finally { UpdCheck.IsEnabled = true; }
    }

    async void OnInstallUpdate(object sender, RoutedEventArgs e)
    {
        if (_update == null) return;
        if (!Dialogs.Confirm(this, "Update TrapShack", "TrapShack will download the new version, close, and open again by itself. Your settings and undo data are kept.", "Update now", "Not now")) return;
        await InstallUpdateAsync();
    }

    void StopSensors() => _monitorPage?.Hide();

    readonly HsvState _hsv = new();
    /// <summary>The bars and the code show once asked for, and while a search may be looking for one of them.</summary>
    void ShowColourRows() => ColourRows.Visibility = ColourOpen.IsChecked == true || SetSearch.Text.Trim().Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    void OnColourOpen(object sender, RoutedEventArgs e) => ShowColourRows();
    void OnCustomColour(object sender, MouseButtonEventArgs e) => ColourOpen.IsChecked = ColourOpen.IsChecked != true;
    ColorBar[] ColorBars => new[] { HueBar, RichBar, BrightBar };

    /// <summary>Puts the colour bars, the code and the quick colours on the accent in use.</summary>
    void BuildSwatches()
    {
        if (SwatchRow.Children.Count == 0)
            foreach (var (name, hex) in AccentTheme.Swatches)
            {
                AccentTheme.TryParse(hex, out var c);
                var key = new RadioButton { Content = name, Tag = hex, Background = new SolidColorBrush(c), GroupName = "quick colour", Style = (Style)FindResource("SwatchKey") };
                key.Click += (_, _) => SetAccent(hex);
                SwatchRow.Children.Add(key);
            }
        ShowGrounds();
        _hsv.Set(AccentTheme.Current);
        ShowAccent(AccentTheme.Current);
        AccentHexNote.Text = "Type a code and press Enter.";
    }

    /// <summary>The backgrounds of the dark look, with the one in use marked. The light theme has its own, so they wait there.</summary>
    void ShowGrounds()
    {
        if (GroundRow.Children.Count == 0)
            foreach (var (ground, name) in Grounds.All)
            {
                var key = new RadioButton { Content = name, Tag = ground, GroupName = "background", Style = (Style)FindResource("GroundKey") };
                key.Click += (_, _) =>
                {
                    TrapShack.Ui.ThemeMode.SetGround(ground);
                    _settings.Background = ground; _settings.Save();
                    ShowAccent(AccentTheme.Current);
                    ShowGrounds();
                    GroundDrop.IsChecked = false;
                };
                GroundRow.Children.Add(key);
            }
        var light = TrapShack.Ui.ThemeMode.IsLight;
        foreach (RadioButton key in GroundRow.Children) { key.IsChecked = (string)key.Tag == TrapShack.Ui.ThemeMode.Ground; key.IsEnabled = !light; }
        GroundDrop.IsEnabled = !light;
        GroundDrop.Content = Grounds.All.First(g => g.Key == TrapShack.Ui.ThemeMode.Ground).Name;
        GroundNote.Text = light ? "These are for the dark look. Turn off Light theme to use them." : "How dark the app is behind everything. Pure black suits an OLED screen.";
    }

    void ShowAccent(Color c)
    {
        var code = AccentTheme.ToHex(c);
        AccentHex.Text = code;
        HueVal.Text = $"{_hsv.H:0}°"; RichVal.Text = $"{_hsv.S * 100:0} %"; BrightVal.Text = $"{_hsv.V * 100:0} %";
        foreach (RadioButton key in SwatchRow.Children) key.IsChecked = code.Equals((string)key.Tag, StringComparison.OrdinalIgnoreCase);
        SetAppearance.Figure = LookFigure();
        foreach (var bar in ColorBars) bar.Redraw();
    }

    /// <summary>While a bar is being dragged: recolour the whole app live.</summary>
    void OnAccentPicking()
    {
        AccentTheme.Apply(_hsv.Color);
        ShowAccent(_hsv.Color);
    }

    void OnAccentPicked() => SaveAccent(_hsv.Color);

    void SetAccent(string hex)
    {
        if (!AccentTheme.TryParse(hex, out var c))
        {
            AccentHexNote.Text = "Use six digits, like #E50920.";
            return;
        }
        _hsv.Set(c);
        AccentTheme.Apply(c);
        ShowAccent(c);
        SaveAccent(c);
    }

    void SaveAccent(Color c)
    {
        _settings.Accent = AccentTheme.ToHex(c); _settings.Save();
        AccentHexNote.Text = "Saved";
    }

    void ShowRestorePointSetting() =>
        RpSettingNote.Text = _settings.RestorePointAsked
            ? "TrapShack asks once, before your first change, whether to create a restore point. That question has been answered."
            : "TrapShack will ask once, before your first change, whether to create a restore point.";

    /// <summary>When the last restore point and the last registry backup were made, read off the screen's thread.</summary>
    async Task ShowSafetyAsync()
    {
        if (CheckMode)
        {
            var example = new RestorePointInfo(1, "TrapShack - before changes", DateTime.Today.AddDays(-2).AddHours(19.2).ToUniversalTime(), "Made by hand");
            SetSafety.Figure = PointFigure(true, example);
            SafetyPoint.Text = SayPoint(true, example, 6);
            SafetyBackup.Text = SayBackup(new() { new("", DateTime.Today.AddHours(10.4), "before applying") }, 214);
            return;
        }
        try
        {
            var (on, points, backups, values) = await Task.Run(() =>
            {
                var b = RegBackup.List();
                return (RestorePoints.IsEnabled(), RestorePoints.List().OrderByDescending(p => p.Created).ToList(), b, b.Count > 0 ? RegBackup.Count(b[0].Path) : 0);
            });
            SetSafety.Figure = PointFigure(on, points.FirstOrDefault());
            SafetyPoint.Text = Words.Line(SayPoint(on, points.FirstOrDefault(), points.Count));
            SafetyBackup.Text = Words.Line(SayBackup(backups, values));
        }
        catch (Exception ex) { Log.Error("Safety: " + ex.Message); SafetyPoint.Text = SafetyBackup.Text = "This couldn't be read just now."; }
    }

    internal static string SayPoint(bool on, RestorePointInfo? newest, int count) =>
        !on ? "System Restore is off, so Windows keeps none. You can turn it on under Restore points."
        : newest == null ? "None yet. Windows makes them before updates, and you can make one yourself."
        : (newest.Created == DateTime.MinValue ? "" : $"Made {Words.Day(newest.Created.ToLocalTime())}: ") + new RestoreVM(newest).Description + (count > 1 ? $". Windows keeps {count} of them" : "");

    internal static string SayBackup(List<RegBackupFile> all, int values) =>
        all.Count == 0 ? "None yet. TrapShack saves one by itself before it changes anything."
        : $"Made {Words.Day(all[0].Made)}: {RegBackup.Title(all[0].Name)}" + (values > 0 ? $", {Words.Count(values, "registry value")}" : "");

    void OnSafetyPoints(object sender, RoutedEventArgs e) => ((IPageHost)this).GoTo("restore");
    void OnSafetyBackups(object sender, RoutedEventArgs e) => ((IPageHost)this).GoTo("restore:backups");

    void OnAskRestorePointAgain(object sender, RoutedEventArgs e)
    {
        _settings.RestorePointAsked = false;
        _settings.Save();
        ShowRestorePointSetting();
    }

    void OnAccentHexKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) SetAccent(AccentHex.Text);
    }

    void OnAccentHexLost(object sender, RoutedEventArgs e)
    {
        if (AccentTheme.TryParse(AccentHex.Text, out var c) && AccentTheme.ToHex(c) != _settings.Accent) SetAccent(AccentHex.Text);
    }

    // =============================================================================================
    // Silent re-check: keeps every switch matching what Windows really has, with no UI noise.
    // =============================================================================================

    DispatcherTimer? _recheckTimer;
    DateTime _lastCheck = DateTime.MinValue;
    DateTime _lastDeepCheck = DateTime.Now;
    bool _rechecking;

    void StartSilentRecheck()
    {
        _recheckTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _recheckTimer.Tick += (_, _) => _ = SilentRecheckAsync();
        _recheckTimer.Start();
        Activated += (_, _) => _ = SilentRecheckAsync();
    }

    Task IPageHost.UndoAsync(IReadOnlyCollection<string> ids) => UndoAsync(v => v.IsOn && ids.Contains(v.T.Id), toDefaults: false);

    int IPageHost.UndoCount => _vms.Count(v => !v.T.OneShot && !v.T.StoreRestore && _engine.HasBackup(v.T));
    Task IPageHost.UndoEverythingAsync() => UndoAsync(null, toDefaults: false);

    bool IPageHost.CanUndo(TweakVM v) => v.IsOn && !v.T.OneShot && !v.T.StoreRestore && _engine.HasBackup(v.T);

    void IPageHost.AppComesBack(IReadOnlyCollection<string> packages)
    {
        foreach (var v in _vms.Where(v => v.T.Actions.OfType<AppxAction>().Any(a => a.Patterns.Any(p => packages.Contains(p, StringComparer.OrdinalIgnoreCase)))))
        {
            _engine.State.Set(KeepWindowsKey + v.T.Id, "1");   // so it isn't put back or recommended behind your back
            v.SetVerdict(Judge(v.T));
        }
    }

    async Task IPageHost.PutBackDoneAsync()
    {
        var vms = _vms.Where(v => !v.T.OneShot).ToList();
        var now = await Task.Run(() => vms.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(v => { try { return _engine.IsApplied(v.T); } catch { return v.IsOn; } }).ToList());
        var turned = vms.Where((v, i) => v.IsOn != now[i]).Select(v => v.T).ToList();
        await Task.Run(() => LiveSettings.Tell(turned));
        for (var i = 0; i < vms.Count; i++)
        {
            if (vms[i].IsOn != now[i]) vms[i].SetOn(now[i]);
            if (!now[i]) _engine.State.Remove(SeenOnKey + vms[i].T.Id);   // not "Windows changed it back": you did
        }
        RefreshViews();
    }

    void IPageHost.RecheckNow() { _lastCheck = DateTime.MinValue; _ = SilentRecheckAsync(); }

    async Task SilentRecheckAsync()
    {
        // Never while something is being changed, and never more than about once every 20 seconds.
        if (_busy || _rechecking || !_loaded || _vms.Count == 0) return;
        // Nothing at all while the app is in the background (a game has focus, or it is minimised): it re-checks the
        // moment you switch back to it.
        if (!IsActive || WindowState == WindowState.Minimized) return;
        if ((DateTime.Now - _lastCheck).TotalSeconds < 20) return;
        _rechecking = true;
        try
        {
            var deep = (DateTime.Now - _lastDeepCheck).TotalMinutes >= 10;
            var vms = _vms.ToList();
            var states = await Task.Run(() =>
            {
                if (deep) { try { Caches.RefreshTasks(); Caches.RefreshAppx(); } catch (Exception ex) { Log.Error("Cache refresh: " + ex.Message); } }
                return vms.Select(v => { try { return (bool?)_engine.IsApplied(v.T); } catch { return null; } }).ToList();
            });
            if (deep) _lastDeepCheck = DateTime.Now;
            if (_busy) return;   // something started while we were reading: those results may be stale

            var changed = false;
            for (var i = 0; i < vms.Count; i++)
            {
                if (states[i] is bool on && on != vms[i].IsOn && !vms[i].T.OneShot) { vms[i].SetOn(on); changed = true; }
            }
            _lastCheck = DateTime.Now;
            if (changed) RefreshViews();
        }
        catch (Exception ex) { Log.Error("Silent re-check failed: " + ex.Message); }
        finally { _rechecking = false; }
    }
}
