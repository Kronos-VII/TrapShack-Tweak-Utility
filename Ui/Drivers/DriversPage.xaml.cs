using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using TrapShack.Core;
using TrapShack.Core.Drivers;

namespace TrapShack.Ui.Drivers;

public partial class DriversPage : UserControl, ISectionPage
{
    readonly ObservableCollection<OfferVM> _offers = new();
    List<OfferVM> _allOffers = new();
    ScanResult? _result;
    bool _scanning;
    TaskCompletionSource<bool>? _decision;
    bool _rebootWanted, _installedAny;

    /// <summary>True while drivers are being installed: the window must not close then.</summary>
    public bool IsInstalling { get; private set; }
    /// <summary>The same, but not while the panel only waits for you: before anything has started, or when it is all done.</summary>
    public bool AtWork => IsInstalling && _decision is not { Task.IsCompleted: false };

    public SectionDeck Deck { get; }
    /// <summary>The sections a scan fills. The saved drivers are there without one.</summary>
    Section[] Scanned => new[] { SecOffers, SecMain, SecGraphics, SecChipset, SecBoard, SecPeripherals, SecUpToDate, SecLast, SecIgnored };
    public void FocusSearch() => Search.Focus();

    public DriversPage()
    {
        InitializeComponent();
        OffersList.ItemsSource = _offers;
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
        foreach (var s in Scanned) s.Has = false;
        SecSaved.Has = false;
        Deck.Keep(Search, SearchHint, NoneFound, SecOffers, SecMain, SecGraphics, SecChipset, SecBoard, SecPeripherals, SecUpToDate, SecSaved, SecLast, SecIgnored);
        if (!TrapShack.MainWindow.CheckMode) _cached = LoadLastAsync();
    }

    // The page may be built (hidden) before anyone opens it, so it waits until it's actually shown.
    void OnLoaded(object sender, RoutedEventArgs e)
    {
        IsVisibleChanged -= OnShown;
        IsVisibleChanged += OnShown;
        if (IsVisible) { StartFirstScan(); _ = ShowSavedAsync(); }
    }

    void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) { StartFirstScan(); _ = ShowSavedAsync(); }
    }

    /// <summary>The page opens with what the last check found. It only scans by itself when there is nothing to show, or when that is days old.</summary>
    async void StartFirstScan()
    {
        if (_opening || TrapShack.MainWindow.CheckMode) return;   // the app's page check only looks at the page
        _opening = true;
        try
        {
            await (_cached ??= LoadLastAsync());
            if (!IsVisible) return;
            if (_result == null || Age.Over(_result.ScannedAt, TimeSpan.FromDays(3))) await ScanAsync(_result == null ? _prefetch : null);
            else ShowChecked();
        }
        finally { _opening = false; }
    }

    bool _opening;
    /// <summary>What is showing came from an earlier run. Installing scans again first.</summary>
    bool _fromLast;
    Task? _cached;

    async Task LoadLastAsync()
    {
        var last = await Task.Run(LastScan.Load);
        if (last == null || _result != null || _scanning) return;
        Show(last);
        _fromLast = true;
    }

    void OnScan(object sender, RoutedEventArgs e) => _ = ScanAsync();

    /// <summary>Before the first scan the page says what a scan does, and Scan is its main button; afterwards Install is.</summary>
    void ShowEmpty(bool show)
    {
        EmptyState.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ScanButton.SetResourceReference(StyleProperty, show ? "RecommendButton" : "PageButton");
    }

    Task<ScanResult>? _prefetch;

    /// <summary>
    /// The quiet check the app makes a little after it opens, so what the page shows is current without anyone waiting. It
    /// only reads: it never touches the "no drivers from Windows Update" setting. With that on it can't ask Microsoft, so
    /// the last full scan stays.
    /// </summary>
    public void Prefetch()
    {
        if (_prefetch != null || _scanning || IsInstalling || TrapShack.MainWindow.CheckMode) return;
        if (_result != null && !_fromLast) return;
        _prefetch = Task.Run(() => DriverScanner.ScanAsync(_ => { }, CancellationToken.None, liftPolicy: false, read: ShowNow));
        _ = TakeQuietlyAsync(_prefetch);
    }

    async Task TakeQuietlyAsync(Task<ScanResult> quiet)
    {
        try
        {
            var res = await quiet;
            await (_cached ??= LoadLastAsync());
            if (_scanning || IsInstalling || _result != null && !_fromLast) return;
            if (res.PolicyBlocked || !res.WindowsUpdateOk)
            {
                // Microsoft couldn't be asked, but what is installed now was read: a driver you updated yourself leaves the list
                if (_result != null && _fromLast && LastScan.DropInstalled(_result, res.Pc) > 0) Keep(_result, again: true);
                return;
            }
            Keep(res);
        }
        catch (Exception ex) { Log.Error("[Drivers] Quiet check: " + ex.Message); }
    }

    /// <summary>Shows a fresh scan and remembers it. Drivers you had unticked stay unticked.</summary>
    void Keep(ScanResult res, bool again = false)
    {
        var off = _offers.Where(o => !o.IsSelected).Select(o => o.Offer.Id).ToHashSet();
        Show(res);
        _fromLast = again;
        foreach (var o in _offers) if (off.Contains(o.Offer.Id)) o.IsSelected = false;
        _ = Task.Run(() => LastScan.Save(res));
    }

    // ------------------------------------------------------------------------------------------ scan
    async Task ScanAsync(Task<ScanResult>? ready = null)
    {
        if (_scanning || IsInstalling) return;
        _scanning = true;
        ScanButton.IsEnabled = false;
        InstallButton.IsEnabled = false;
        SavedList.IsEnabled = false;
        ScanButton.Content = "Scanning…";
        ShowEmpty(false);
        ShowStatus("Reading your hardware");
        Counted?.Invoke();
        try
        {
            ScanResult? res = null;
            if (ready != null)
            {
                ShowStatus("Checking Microsoft's driver catalog");
                try { res = await ready; }
                catch (Exception ex) { Log.Error("[Drivers] Background scan failed, scanning again: " + ex.Message); }
                // the quiet check leaves Microsoft's drivers out when that setting is on
                if (res != null && (res.PolicyBlocked || (DateTime.Now - res.ScannedAt).TotalMinutes > 30)) res = null;
            }
            res ??= await DriverScanner.ScanAsync(s => Dispatcher.InvokeAsync(() => { if (_scanning) ShowStatus(s); }), CancellationToken.None, read: ShowNow);
            Keep(res);
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Scan failed: " + ex);
            NotesList.ItemsSource = new[] { "The scan couldn't finish. " + PlainError.Say(ex) + " Try Scan again. If it keeps happening, restart the PC and scan once more." };
            if (_result == null) ShowEmpty(true);
        }
        finally
        {
            _scanning = false;
            ScanButton.IsEnabled = SavedList.IsEnabled = true;
            ScanButton.Content = "Scan again";
            HideStatus();
            UpdateSelection();
            ShowChecked();
            Counted?.Invoke();
        }
    }

    /// <summary>The drivers in use, as soon as they are read. Only until there is a result, which says more.</summary>
    void ShowNow(PcProfile pc) => Dispatcher.InvokeAsync(() =>
    {
        if (_result != null) return;
        ShowMain(DriverScanner.InUse(pc));
        Deck.Fit();
    });

    public bool Scanning => _scanning;

    /// <summary>"Just now", "3 hours ago": when what is showing was found.</summary>
    void ShowChecked()
    {
        if (_result == null) return;
        CheckedText.Text = "Last checked " + Words.Day(_result.ScannedAt);
        ScanButton.Content = "Scan again";
    }

    /// <summary>The PC's main parts as the app read them when it started. A scan replaces this with what it finds.</summary>
    internal static PcProfile FromSystem(SystemInfo s)
    {
        static string Bios(string name) => RegUtil.ReadString(Microsoft.Win32.RegistryHive.LocalMachine, @"HARDWARE\DESCRIPTION\System\BIOS", name)?.Trim() ?? "";
        return new PcProfile
        {
            Maker = Bios("SystemManufacturer"), Model = PcDetect.Pick(Bios("SystemFamily"), Bios("SystemVersion"), Bios("SystemProductName")),
            BoardMaker = Bios("BaseBoardManufacturer"), BoardModel = Bios("BaseBoardProduct"), BiosVersion = Bios("BIOSVersion"),
            Cpu = s.Cpu, Gpus = s.Gpus.ToList(), IsLaptop = s.IsLaptop, Windows = (s.OsName + " " + s.DisplayVersion).Trim(), WindowsBuild = s.Build > 0 ? $"{s.Build}.{s.Ubr}" : "",
        };
    }

    /// <summary>What the PC runs on, with versions and ages.</summary>
    void ShowMain(IEnumerable<DeviceInfo> drivers)
    {
        var main = drivers.Take(MostMain).ToList();
        MainList.ItemsSource = main.Select(d => new DeviceVM(d)).ToList();
        SecMain.Figure = Words.Count(main.Count, "part");
        SecMain.Has = main.Count > 0;
    }

    void Show(ScanResult res)
    {
        _result = res;
        var pc = res.Pc;
        _allOffers = res.Offers.Select(o => new OfferVM(o)).ToList();
        RefreshOffers();
        NotesList.ItemsSource = res.Notes;

        var graphics = res.Tools.Where(t => t.Kind == ToolKind.Graphics).Select(t => new ToolVM(t)).ToList();
        GraphicsList.ItemsSource = graphics;
        SecGraphics.Has = graphics.Count > 0;
        SecGraphics.Figure = graphics.Count > 0 ? Tidy(res.Tools.First(t => t.Kind == ToolKind.Graphics).Title) : "";

        var chipset = res.Tools.Where(t => t.Kind == ToolKind.Chipset).Select(t => new ToolVM(t)).ToList();
        ChipsetList.ItemsSource = chipset;
        SecChipset.Has = chipset.Count > 0;
        SecChipset.Figure = Words.Count(chipset.Count, "to look at", "to look at");

        var board = res.Tools.Where(t => t.Kind is ToolKind.Motherboard or ToolKind.Laptop).Select(t => new ToolVM(t)).ToList();
        BoardList.ItemsSource = board;
        SecBoard.Title = pc.IsLaptop ? "Laptop & BIOS" : pc.IsOemSystem ? "Your PC & BIOS" : "Motherboard & BIOS";
        SecBoard.Has = board.Count > 0;
        SecBoard.Figure = pc.PcName;

        ShowPeripherals();

        var last = InstallHistory.Verify(pc);
        LastList.ItemsSource = last.Select(c => new LastVM(c)).ToList();
        ShowLast(last.Count > 0 ? last[0].Entry.When : null);

        // the ones with an update stand above, with both versions
        var main = DriverScanner.InUse(pc).Where(d => res.Offers.All(o => !o.Id.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase) || o.Id.Length == 0));
        ShowMain(main);

        UpToDateList.ItemsSource = res.UpToDate.Select(d => new DeviceVM(d)).ToList();
        SecUpToDate.Figure = Words.Count(res.UpToDate.Count, "driver");
        SecUpToDate.Has = res.UpToDate.Count > 0;

        ShowEmpty(false);
        Deck.Fit();
        if (IsVisible) _ = ShowSavedAsync();
        ShowChecked();
        AllGoodSub.Text = res.WindowsUpdateOk
            ? "Microsoft and AMD have nothing newer for this PC right now."
            : "Microsoft's catalog couldn't be checked this time (see the note at the top).";
    }

    const int MostMain = 8;

    void ShowLast(DateTime? when)
    {
        var rows = LastList.Items.OfType<LastVM>().ToList();
        SecLast.Has = when != null && rows.Count > 0;
        LastWhen.Text = when is { } at ? "Installed " + Words.Day(at) : "";
        var bad = rows.Count(r => r.State == "bad");
        (SecLast.Figure, SecLast.Hot) = bad > 0 ? ($"{bad} not in use", true) : rows.Any(r => r.State == "wait") ? ("After a restart", false) : ("In use", false);
    }

    static string Tidy(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+(\d+-Core Processor|CPU\s*@.*)$", "").Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Replace("  ", " ")
                                     .Replace(" with Radeon Graphics", "").Replace("NVIDIA GeForce ", "").Trim();

    void OnOfferChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OfferVM.IsSelected)) UpdateSelection();
    }

    void OnSelectAll(object sender, RoutedEventArgs e)
    {
        var on = SelectAll.IsChecked == true;
        foreach (var o in _offers) o.IsSelected = on;
    }

    void OnAllWords(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.Handled) return;
        SelectAll.IsChecked = SelectAll.IsChecked != true;
        OnSelectAll(sender, e);
    }

    void UpdateSelection()
    {
        var n = _offers.Count(o => o.IsSelected);
        InstallButton.Content = n > 0 ? $"Install {Words.Count(n, "update")}" : _result != null && _offers.Count == 0 ? "Nothing to install" : "Install updates";
        InstallButton.IsEnabled = n > 0 && !_scanning && !IsInstalling;
        if (_offers.Count > 0) SelectAll.IsChecked = n == _offers.Count ? true : n == 0 ? false : (bool?)null;
    }

    // ------------------------------------------------------------------------------------------ driver updates
    /// <summary>Splits the offers into the list and the ones you chose to ignore.</summary>
    /// <summary>How many driver updates are waiting (ignored ones left out), or null before the first check. Home shows it.</summary>
    public int? UpdateCount { get; private set; }
    public event Action? Counted;

    void RefreshOffers()
    {
        foreach (var o in _offers) o.PropertyChanged -= OnOfferChanged;
        _offers.Clear();
        var ignored = new List<OfferVM>();
        foreach (var vm in _allOffers)
        {
            if (DriverPrefs.Ignored.Contains(vm.Offer.IgnoreKey)) { ignored.Add(vm); continue; }
            vm.PropertyChanged += OnOfferChanged;
            _offers.Add(vm);
        }
        IgnoredOffersList.ItemsSource = ignored;

        UpdateCount = _offers.Count;
        Counted?.Invoke();
        (SecOffers.Figure, SecOffers.Hot, SecOffers.Has) = (_offers.Count > 0 ? Words.Count(_offers.Count, "update") : "None", _offers.Count > 0, true);
        AllGood.Visibility = _offers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AllPart.Visibility = _offers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        AllTick.Visibility = _offers.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        ShowIgnoredFigure();
        UpdateSelection();
    }

    /// <summary>What you chose to ignore, updates and gear, in one section. It is only there while there is something in it.</summary>
    void ShowIgnoredFigure()
    {
        var n = IgnoredOffersList.Items.Count + IgnoredList.Items.Count;
        SecIgnored.Has = n > 0;
        SecIgnored.Figure = $"{n} ignored";
        IgnoredList.Visibility = IgnoredList.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Deck.Fit();
    }

    void OnIgnoreOffer(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not OfferVM o || IsInstalling) return;
        DriverPrefs.SetIgnored(o.Offer.IgnoreKey, true);
        RefreshOffers();
    }

    void OnUnignoreOffer(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not OfferVM o) return;
        o.IsSelected = true;
        DriverPrefs.SetIgnored(o.Offer.IgnoreKey, false);
        RefreshOffers();
    }

    void OnOfferInfo(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is OfferVM o) AppFinder.OpenUrl(o.Offer.InfoUrl);
    }

    // ------------------------------------------------------------------------------------------ peripherals
    /// <summary>Only gear whose software is missing and that you haven't ignored. Installed apps aren't shown: nothing to do there.</summary>
    void ShowPeripherals()
    {
        if (_result == null) return;
        var missing = _result.Tools.Where(t => t.Kind == ToolKind.Peripheral && t.NeedsApp).ToList();
        var active = missing.Where(t => !DriverPrefs.Ignored.Contains(t.Key)).Select(t => new ToolVM(t)).ToList();
        var ignored = missing.Where(t => DriverPrefs.Ignored.Contains(t.Key)).Select(t => new ToolVM(t)).ToList();

        PeripheralList.ItemsSource = active;
        IgnoredList.ItemsSource = ignored;
        (SecPeripherals.Figure, SecPeripherals.Hot) = (active.Count > 0 ? $"{active.Count} missing" : "All set", false);
        PeriphNone.Visibility = active.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PeriphNoneText.Text = ignored.Count > 0 ? "Nothing to do here." : "All your gear has its software. Nothing to do here.";
        // nothing at all to show: the whole section stays out of the way
        SecPeripherals.Has = missing.Count > 0;
        ShowIgnoredFigure();
    }

    void OnDismissLast(object sender, RoutedEventArgs e)
    {
        InstallHistory.Clear();
        SecLast.Has = false;
        Deck.Fit();
    }

    void OnIgnore(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ToolVM t) return;
        DriverPrefs.SetIgnored(t.Tool.Key, true);
        ShowPeripherals();
    }

    void OnUnignore(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ToolVM t) return;
        DriverPrefs.SetIgnored(t.Tool.Key, false);
        ShowPeripherals();
    }

    // ------------------------------------------------------------------------------------------ maker apps
    void OnOpenApp(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ToolVM t && t.Tool.App != null && !AppFinder.Launch(t.Tool.App) && t.Tool.Url.Length > 0)
            AppFinder.OpenUrl(t.Tool.Url);
    }

    void OnOpenUrl(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ToolVM t) AppFinder.OpenUrl(t.Tool.Url);
    }

    // ------------------------------------------------------------------------------------------ install
    /// <summary>Two jobs that change Windows never run at the same time.</summary>
    bool AppIsBusy()
    {
        if (Window.GetWindow(this) is not IPageHost { Busy: true } host) return false;
        Dialogs.Info(host.Win, "TrapShack is still working", "Wait until it has finished what it is doing, then try again.");
        return true;
    }

    async void OnInstall(object sender, RoutedEventArgs e)
    {
        var picked = _offers.Where(o => o.IsSelected).ToList();
        if (picked.Count == 0 || _result == null || IsInstalling) return;
        if (_fromLast)
        {
            // the list is from an earlier run: check it first, then install what is still on offer
            var want = picked.Select(o => o.Offer.Id).ToHashSet();
            await ScanAsync();
            if (_fromLast || _result == null) return;   // the scan couldn't finish, and the page says why
            foreach (var o in _offers) o.IsSelected = want.Contains(o.Offer.Id);
            picked = _offers.Where(o => o.IsSelected).ToList();
            if (picked.Count == 0) return;
        }

        if (AppIsBusy()) return;
        IsInstalling = true;
        InstallButton.IsEnabled = false;
        ScanButton.IsEnabled = false;
        _rebootWanted = false;
        _installedAny = false;
        foreach (var o in picked) { o.Status = ""; o.StatusText = "Waiting"; }
        InstallList.ItemsSource = picked;
        OpenPanel("Getting ready", "Checking that everything is safe to go.");
        SetProgress("Safety checks", 0);

        try
        {
            // 1. safety checks
            var checks = await PreFlight.RunAsync(_result.Pc);
            var blocked = checks.Where(c => c.Blocking && !c.Ok).ToList();
            if (blocked.Count > 0)
            {
                foreach (var o in picked) o.StatusText = "Not started";
                PanelTitle.Text = "Not installed yet"; PanelMark.State = WorkState.Warn;
                PanelText.Text = string.Join("\n", blocked.Select(c => c.Message));
                ProgressBlock.Visibility = Visibility.Collapsed;
                await Ask(null, "Close");
                return;
            }

            // 2. restore point
            SetProgress("Creating a System Restore point", 0.01);
            PanelText.Text = "A restore point lets you put the whole PC back exactly as it is now.";
            var rp = await Task.Run(DriverInstaller.CreateRestorePoint);
            if (!rp.Ok)
            {
                PanelTitle.Text = "No restore point"; PanelMark.State = WorkState.Ask;
                PanelText.Text = "Windows couldn't create a restore point: " + rp.Message +
                                 (picked.Any(p => p.Offer.Source == OfferSource.AmdChipset)
                                     ? "\n\nOther drivers are still backed up before they're replaced, but AMD's chipset package isn't. Install anyway?"
                                     : "\n\nEach driver is still backed up before it's replaced. Install anyway?");
                ProgressBlock.Visibility = Visibility.Collapsed;
                if (!await Ask("Cancel", "Install anyway")) { foreach (var o in picked) o.StatusText = "Not started"; return; }
                ProgressBlock.Visibility = Visibility.Visible;
            }

            // 3. install, one at a time
            PanelTitle.Text = "Installing drivers"; PanelMark.State = WorkState.Busy;
            PanelText.Text = "Keep the app open and leave the PC on. Your screen or network may blink for a moment while a driver switches over.";
            OfferVM? current = null;
            var (results, reboot) = await DriverInstaller.InstallAsync(picked.Select(p => p.Offer).ToList(), step =>
                Dispatcher.InvokeAsync(() =>
                {
                    var vm = picked.FirstOrDefault(p => ReferenceEquals(p.Offer, step.Offer));
                    if (step.Finished is { } f && vm != null)
                    {
                        vm.Status = f.Ok ? "Done" : "Failed";
                        vm.StatusText = f.Message;
                    }
                    else if (vm != null && vm != current)
                    {
                        current = vm;
                        vm.Status = "Installing";
                    }
                    if (vm != null && vm.Status == "Installing") vm.StatusText = step.Stage;
                    SetProgress(StageOf(step.Device, step.Stage, vm == null ? 0 : picked.IndexOf(vm) + 1, picked.Count), step.Fraction);
                }), _result.PolicyLifted);

            await Dispatcher.InvokeAsync(() => { });   // let the last progress update land
            foreach (var r in results)
            {
                var vm = picked.First(p => ReferenceEquals(p.Offer, r.Offer));
                vm.Status = r.Ok ? "Done" : "Failed";
                vm.StatusText = r.Message;
            }
            _rebootWanted = reboot;
            _installedAny = results.Any(r => r.Ok);
            if (reboot)
            {
                // already installed, just waiting for the restart: not offered a second time
                _allOffers.RemoveAll(v => results.Any(r => r.Ok && ReferenceEquals(r.Offer, v.Offer)));
                RefreshOffers();
                _result.Offers.RemoveAll(o => results.Any(r => r.Ok && ReferenceEquals(r.Offer, o)));
                LastScan.Save(_result);   // the next start doesn't offer them again
                AllGoodSub.Text = "Restart your PC to finish the drivers you just installed.";
            }
            InstallHistory.Save(results.Where(r => r.Ok).Select(r => r.Offer));
            if (_installedAny) Journal.Add(Journal.Change, $"TrapShack installed {Words.Count(results.Count(r => r.Ok), "driver")}", string.Join(", ", picked.Where(p => results.Any(r => r.Ok && ReferenceEquals(r.Offer, p.Offer))).Select(p => p.Offer.DeviceName).Distinct().Take(5)));

            var ok = results.Count(r => r.Ok);
            SetProgress(ok == results.Count ? "All done" : $"{ok} of {results.Count} installed", 1);
            TaskbarProgress.End("drivers", ok == results.Count);
            PanelMark.State = ok == results.Count ? WorkState.Good : WorkState.Warn;
            PanelTitle.Text = ok == results.Count ? "Drivers installed" : ok == 0 ? "No drivers were installed" : $"{ok} of {results.Count} drivers installed";
            PanelText.Text = (ok < results.Count ? "Not installed, and left exactly as before: " + Words.Names(results.Where(r => !r.Ok).Select(r => r.Offer.DeviceName)) + ". " : "")
                             + (reboot ? "Restart your PC to finish. " + Restarting.SaveFirst : "No restart needed.");
            if (reboot)
            {
                if (await Ask("Restart later", "Restart now"))
                    Restarting.Now("finishing your driver updates");
            }
            else await Ask(null, "Done");
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Install crashed: " + ex);
            TaskbarProgress.End("drivers", good: false);
            PanelTitle.Text = "The driver install stopped"; PanelMark.State = WorkState.Warn;
            PanelText.Text = PlainError.Say(ex) + "\nAny restore point and driver backups already made are kept. Scan again to see which drivers are installed.";
            await Ask(null, "Close");
        }
        finally
        {
            IsInstalling = false;
            TaskbarProgress.End("drivers", good: false);   // only when it ended without saying how
            Overlay.Visibility = Visibility.Collapsed;
            ScanButton.IsEnabled = true;
            // a fresh scan shows what changed; after a restart-needed install the list refreshes on the next start instead
            if (_installedAny && !_rebootWanted) _ = ScanAsync(); else UpdateSelection();
        }
    }

    // ------------------------------------------------------------------------------------------ going back to a saved driver
    PcProfile? _savedPc;
    int _savedRun;

    /// <summary>Needs no scan and no internet: a new network driver that doesn't work is just when you want the old one back.</summary>
    async Task ShowSavedAsync()
    {
        if (TrapShack.MainWindow.CheckMode) return;
        var run = ++_savedRun;
        try
        {
            var (pc, rows) = await Task.Run(() =>
            {
                var saved = SavedDrivers.List();
                if (saved.Count == 0) return (null, new List<SavedVM>());
                var now = PcDetect.Read();   // which drivers are in use this moment, not at the last scan
                return ((PcProfile?)now, saved.Select(s =>
                {
                    try { return new SavedVM(s, SavedDrivers.Find(System.IO.File.ReadAllText(s.Inf), s.InstanceId, now.Devices)?.Device); }
                    catch (Exception ex) { Log.Error("[Drivers] Saved driver: " + ex.Message); return null; }
                }).OfType<SavedVM>().OrderBy(s => s.HasState).ToList());
            });
            if (run != _savedRun) return;   // a newer reading is on its way
            _savedPc = pc;
            ShowSaved(rows);
        }
        catch (Exception ex) { Log.Error("[Drivers] Saved drivers: " + ex.Message); }
    }

    void ShowSaved(List<SavedVM> rows)
    {
        SavedList.ItemsSource = rows;
        SecSaved.Figure = $"{rows.Count} saved";
        SecSaved.Has = rows.Count > 0;
        Deck.Fit();
    }

    async void OnPutBack(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not SavedVM row || _savedPc == null || IsInstalling || _scanning || AppIsBusy()) return;
        IsInstalling = true;
        InstallButton.IsEnabled = ScanButton.IsEnabled = false;
        InstallList.ItemsSource = null;
        var window = new System.Windows.Interop.WindowInteropHelper(Window.GetWindow(this)!).Handle;
        SavedDrivers.Outcome? done = null;
        try
        {
            OpenPanel("Go back to the saved driver?", $"{row.Name}\nFrom version {row.Now} to {row.Saved.Version}" + (row.Saved.Date is { } d ? $" from {d:MMMM yyyy}" : "") +
                      ".\n\nA restore point and a copy of the driver you have now are made first.");
            ProgressBlock.Visibility = Visibility.Collapsed;
            PanelMark.State = WorkState.Ask;
            if (!await Ask("Cancel", "Put back")) return;

            PanelTitle.Text = "Putting the saved driver back"; PanelMark.State = WorkState.Busy;
            PanelText.Text = "Keep the app open and leave the PC on. Your screen, sound or network may stop for a moment while the driver switches over.";
            ProgressBlock.Visibility = Visibility.Visible;
            SetProgress("Safety checks", 0);
            // nothing is downloaded, so the internet and Windows Update don't matter here
            var blocked = (await PreFlight.RunAsync(_savedPc)).Where(c => c.Blocking && !c.Ok && c.Name is not ("Internet" or "Windows Update service")).ToList();
            if (blocked.Count > 0)
            {
                PanelTitle.Text = "Nothing was changed yet"; PanelMark.State = WorkState.Warn;
                PanelText.Text = string.Join("\n", blocked.Select(c => c.Message));
                ProgressBlock.Visibility = Visibility.Collapsed;
                await Ask(null, "Close");
                return;
            }

            SetProgress("Creating a System Restore point", 0.03);
            var rp = await Task.Run(DriverInstaller.CreateRestorePoint);
            if (!rp.Ok)
            {
                var (title, text) = (PanelTitle.Text, PanelText.Text);
                PanelTitle.Text = "No restore point"; PanelMark.State = WorkState.Ask;
                PanelText.Text = "Windows couldn't create a restore point: " + rp.Message + "\n\nThe driver you have now is still copied first. Go on anyway?";
                ProgressBlock.Visibility = Visibility.Collapsed;
                if (!await Ask("Cancel", "Go on")) return;
                (PanelTitle.Text, PanelText.Text) = (title, text); PanelMark.State = WorkState.Busy;
                ProgressBlock.Visibility = Visibility.Visible;
            }

            done = await Task.Run(() => SavedDrivers.PutBack(row.Saved, (s, f) => Dispatcher.InvokeAsync(() => SetProgress(s, f)), window));
            await Dispatcher.InvokeAsync(() => { });   // let the last progress update land
            SetProgress(done.Ok ? "All done" : "Not put back", 1);
            if (done.Ok && done.Device is { } device)
            {
                DriverPrefs.SetIgnored("driver:" + device.InstanceId, true);   // or the next scan would offer the same new driver again
                InstallHistory.Forget(device.InstanceId);
                Journal.Add(Journal.Change, "Older driver put back: " + row.Name, $"Version {row.Saved.Version}");
            }
            TaskbarProgress.End("drivers", done.Ok);
            PanelMark.State = done.Ok ? WorkState.Good : WorkState.Warn;
            PanelTitle.Text = done.Ok ? "The saved driver is back" : "The driver wasn't put back";
            PanelText.Text = done.Message + (done.Ok ? "\n\nTrapShack won't offer the newer one again: it is under Ignored. Windows Update can still install it by itself." : "") + (done.Reboot ? "\n\nRestart your PC to finish. " + Restarting.SaveFirst : "");
            if (!done.Reboot) await Ask(null, "Done");
            else if (await Ask("Restart later", "Restart now"))
                Restarting.Now("finishing the driver change");
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Putting back crashed: " + ex);
            TaskbarProgress.End("drivers", good: false);
            PanelTitle.Text = "Putting the driver back stopped"; PanelMark.State = WorkState.Warn;
            PanelText.Text = PlainError.Say(ex) + "\nAny restore point and driver backups already made are kept. Scan again to see which drivers are installed.";
            ProgressBlock.Visibility = Visibility.Collapsed;
            await Ask(null, "Close");
        }
        finally
        {
            IsInstalling = false;
            TaskbarProgress.End("drivers", good: false);   // only when it ended without saying how
            Overlay.Visibility = Visibility.Collapsed;
            ScanButton.IsEnabled = true;
            if (done is { Ok: true, Reboot: false }) _ = ScanAsync(); else { UpdateSelection(); _ = ShowSavedAsync(); }
        }
    }

    /// <summary>Example rows for the pictures of this page; nothing is scanned or installed.</summary>
    internal void ShowExample(bool newer = true)
    {
        MakerTool Maker(ToolKind kind, string title, string detail, string app, string button) => new() { Kind = kind, Title = title, Detail = detail, AppName = app, Url = "https://example.com", UrlLabel = button };
        DeviceInfo Device(string name, string cls, string by, string version, int year, int month) => new() { Name = name, Class = cls, DriverProvider = by, DriverVersion = version, DriverDate = new DateTime(year, month, 1) };
        var here = FromSystem(SystemInfo.Current);
        here.Devices = new() { Device("NVIDIA GeForce RTX 5070 Ti", "display", "NVIDIA", "32.0.16.1062", DateTime.Today.Year, 1), Device("Realtek PCIe 2.5GbE Family Controller", "net", "Realtek", "10.77.1104.2025", 2025, 11),
            Device("Intel(R) Wireless Bluetooth(R)", "bluetooth", "Intel", "23.60.0.1", 2025, 3), Device("Standard NVM Express Controller", "scsiadapter", "Microsoft", "10.0.26100.1", 2006, 6) };
        var example = new ScanResult
        {
            Pc = here, WindowsUpdateOk = true, ScannedAt = DateTime.Now,
            Offers =
            {
                new DriverOffer { DeviceName = "Realtek High Definition Audio", Category = "Audio", Provider = "Realtek", SizeBytes = 42_000_000, CurrentVersion = "6.0.9618.1", NewVersion = "6.0.9743.1",
                    CurrentDate = new DateTime(2024, 2, 1), NewDate = new DateTime(2025, 6, 1), VerifiedBy = "Microsoft verified", Description = "Example notes from the maker.", InfoUrl = "https://example.com" },
                new DriverOffer { DeviceName = "Intel(R) Wi-Fi 6E AX211 160MHz", Category = "Network", Provider = "Intel", SizeBytes = 18_000_000, CurrentVersion = "22.200.0.6", NewVersion = "23.60.1.2",
                    CurrentDate = new DateTime(2023, 1, 1), NewDate = new DateTime(2025, 3, 1), VerifiedBy = "Microsoft verified" },
                new DriverOffer { DeviceName = "AMD chipset drivers", Category = "Chipset", Provider = "AMD", SizeBytes = 71_000_000, CurrentVersion = "7.02.13.148", NewVersion = "7.06.04.129",
                    CurrentDate = new DateTime(2025, 2, 1), NewDate = new DateTime(2025, 6, 1), VerifiedBy = "Signed by AMD" },
            },
            Tools =
            {
                Maker(ToolKind.Graphics, "NVIDIA GeForce RTX 5070 Ti", "Driver 610.62 from Dec 2025. The NVIDIA App checks for newer ones. TrapShack never installs graphics drivers from Windows Update.", "NVIDIA App", "Get the NVIDIA App"),
                Maker(ToolKind.Motherboard, "Example B850 board", "BIOS 1.20 from Mar 2025. BIOS updates come from the board's maker only.", "", "Open support page"),
                Maker(ToolKind.Peripheral, "Example mouse", "Its software sets the buttons, lights and polling rate.", "Example app", "Get the app"),
            },
            UpToDate =
            {
                Device("Realtek PCIe 2.5GbE Family Controller", "net", "Realtek", "10.77.1104.2025", 2025, 11), Device("Standard NVM Express Controller", "scsiadapter", "Microsoft", "10.0.26100.1", 2006, 6),
                Device("Intel(R) Wireless Bluetooth(R)", "bluetooth", "Intel", "23.60.0.1", 2025, 3),
            },
        };
        if (!newer) example.Offers.Clear();
        Show(example);
        if (newer) _offers[0].ShowInfo = true;
        LastList.ItemsSource = new[] { new LastVM(new(new("", "AMD chipset", "", "7.02.13.148", "7.06.04.129", null, DateTime.Now), true, "In use")) };
        ShowLast(DateTime.Now);
        SavedDriver Old(string name, string version, int year, int month, int daysAgo) => new("", DateTime.Today.AddDays(-daysAgo), name, "", version, new DateTime(year, month, 1), "");
        DeviceInfo Now(string version, string cls) => new() { DriverVersion = version, Class = cls };
        ShowSaved(new() { new(Old("Realtek PCIe 2.5GbE Family Controller", "10.68.815.2023", 2023, 8, 12), Now("10.77.1104.2025", "net")),
                          new(Old("Intel(R) Wireless Bluetooth(R)", "22.200.0.2", 2023, 1, 40), Now("23.60.0.1", "bluetooth")),
                          new(Old("Logitech USB camera", "1.4.4.0", 2022, 5, 71), null) });
        UpdateSelection();
    }

    void OpenPanel(string title, string text)
    {
        PanelTitle.Text = title;
        PanelText.Text = text;
        PanelMark.State = WorkState.Busy;
        ProgressBlock.Visibility = Visibility.Visible;
        PanelButtons.Visibility = Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
    }

    /// <summary>"1 of 3: Realtek Audio, downloading from Microsoft". Without the count when there is only one.</summary>
    internal static string StageOf(string device, string stage, int at, int of) =>
        (of > 1 && at > 0 ? $"{at} of {of}: " : "") + device + (stage.Length > 0 ? ", " + char.ToLowerInvariant(stage[0]) + stage[1..] : "");

    void SetProgress(string stage, double fraction)
    {
        StageText.Text = stage;
        Bar.Level = Math.Clamp(fraction, 0, 1);
        if (IsInstalling) TaskbarProgress.Show("drivers", Bar.Level);
        PercentText.Text = $"{Math.Round(Bar.Level * 100):0}%";
    }

    /// <summary>Shows the panel's buttons and waits. True = the main button.</summary>
    Task<bool> Ask(string? secondary, string primary)
    {
        _decision = new TaskCompletionSource<bool>();
        SecondaryButton.Content = secondary ?? "";
        SecondaryButton.Visibility = secondary == null ? Visibility.Collapsed : Visibility.Visible;
        PrimaryPanelButton.Content = primary;
        PanelButtons.Visibility = Visibility.Visible;
        // for the keyboard: the careful answer first, not what the panel covers
        _ = Dispatcher.BeginInvoke(() => (secondary == null ? PrimaryPanelButton : SecondaryButton).Focus(), System.Windows.Threading.DispatcherPriority.Input);
        return _decision.Task.ContinueWith(t => { Dispatcher.Invoke(() => PanelButtons.Visibility = Visibility.Collapsed); return t.Result; },
                                           TaskScheduler.FromCurrentSynchronizationContext());
    }

    void OnPanelPrimary(object sender, RoutedEventArgs e) => _decision?.TrySetResult(true);
    void OnPanelSecondary(object sender, RoutedEventArgs e) => _decision?.TrySetResult(false);

    // ------------------------------------------------------------------------------------------ status line
    void ShowStatus(string text)
    {
        StatusText.Text = text + "…";
        // the four parts of a scan; asking Microsoft takes by far the longest, so the bar keeps moving through it
        var (from, to, seconds) = text.StartsWith("Reading") ? (0.03, 0.15, 4.0) : text.StartsWith("Checking") ? (0.15, 0.82, 45.0)
                                : text.StartsWith("Comparing") ? (0.84, 0.9, 2.0) : (0.9, 0.98, 4.0);
        ScanBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty,
            new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        if (StatusRow.Visibility == Visibility.Visible) return;
        StatusRow.Visibility = Visibility.Visible;
        SpinnerTurn.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    void HideStatus()
    {
        StatusRow.Visibility = Visibility.Collapsed;
        SpinnerTurn.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
        ScanBar.BeginAnimation(System.Windows.Controls.Primitives.RangeBase.ValueProperty, null);
    }

    /// <summary>The scanning panel for the pictures of this page; nothing is scanned.</summary>
    internal void ShowScanExample(bool on)
    {
        if (on)
        {
            DeviceInfo Now(string name, string cls, string by, string version, int year) => new() { Name = name, Class = cls, DriverProvider = by, DriverVersion = version, DriverDate = new DateTime(year, 3, 1) };
            ShowMain(new[] { Now("NVIDIA GeForce RTX 5070 Ti", "display", "NVIDIA", "32.0.16.1062", 2026), Now("Realtek PCIe 2.5GbE Family Controller", "net", "Realtek", "10.77.1104.2025", 2025),
                Now("Intel(R) Wireless Bluetooth(R)", "bluetooth", "Intel", "23.60.0.1", 2025), Now("Realtek High Definition Audio", "media", "Realtek", "6.0.9743.1", 2025),
                Now("Standard NVM Express Controller", "scsiadapter", "Microsoft", "10.0.26100.1", 2006) });
            Deck.Fit();
            ShowEmpty(false); ScanButton.Content = "Scanning\u2026"; ShowStatus("Checking Microsoft's driver catalog");
        }
        else { HideStatus(); ScanButton.Content = _result == null ? "Scan" : "Scan again"; if (_result == null) { SecMain.Has = false; Deck.Fit(); } }
    }
}
