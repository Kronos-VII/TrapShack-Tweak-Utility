using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using TrapShack.Core;
using TrapShack.Core.Drivers;

namespace TrapShack.Ui.Drivers;

public partial class DriversPage : UserControl
{
    readonly ObservableCollection<OfferVM> _offers = new();
    List<OfferVM> _allOffers = new();
    bool _showIgnoredOffers;
    ScanResult? _result;
    bool _scanning, _showIgnored;
    TaskCompletionSource<bool>? _decision;
    bool _rebootWanted, _installedAny;

    /// <summary>True while drivers are being installed: the window must not close then.</summary>
    public bool IsInstalling { get; private set; }
    /// <summary>The same, but not while the panel only waits for you: before anything has started, or when it is all done.</summary>
    public bool AtWork => IsInstalling && _decision is not { Task.IsCompleted: false };

    public DriversPage()
    {
        InitializeComponent();
        OffersList.ItemsSource = _offers;
        ShowPc(FromSystem(SystemInfo.Current));   // what the app already knows, so nothing is blank before the first scan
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
        ScanText.Text = "Scanning…";
        EmptyState.Visibility = Visibility.Collapsed;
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
            NotesList.ItemsSource = new[] { "The scan couldn't finish: " + ex.Message + " Try Scan again. If it keeps happening, restart the PC and scan once more." };
            if (_result == null) EmptyState.Visibility = Visibility.Visible;
        }
        finally
        {
            _scanning = false;
            ScanButton.IsEnabled = SavedList.IsEnabled = true;
            ScanText.Text = "Scan again";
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
        ShowPc(pc);
        var now = DriverScanner.InUse(pc);
        NowList.ItemsSource = now.Select(d => new DeviceVM(d)).ToList();
        NowPart.Visibility = now.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    });

    public bool Scanning => _scanning;

    /// <summary>"Just now", "3 hours ago": when what is showing was found.</summary>
    void ShowChecked()
    {
        if (_result == null) return;
        var ago = DateTime.Now - _result.ScannedAt;
        CheckedValue.Text = ago.TotalMinutes < 2 ? "Just now" : ago.TotalMinutes < 60 ? $"{(int)ago.TotalMinutes} min ago"
                          : ago.TotalHours < 24 ? Words.Count((int)ago.TotalHours, "hour") + " ago" : Words.Count((int)ago.TotalDays, "day") + " ago";
        CheckedValue.ToolTip = Words.Day(_result.ScannedAt);
        CheckedMark.Level = UpdateCount == 0 ? 1 : -1;
        ScanText.Text = "Scan again";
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

    void ShowPc(PcProfile pc)
    {
        PcLabel.Text = pc.IsLaptop ? "Laptop" : pc.IsOemSystem ? "PC" : "Motherboard";
        PcValue.Text = pc.PcName;
        PcValue.ToolTip = $"{pc.PcName}\nBoard: {pc.BoardName}\nBIOS {pc.BiosVersion} {pc.BiosDate}";
        CpuValue.Text = Tidy(pc.Cpu);
        CpuValue.ToolTip = pc.Cpu;
        GpuValue.Text = pc.Gpus.Count > 0 ? string.Join(" + ", pc.Gpus.Select(Tidy)) : "Not detected";
        GpuValue.ToolTip = string.Join("\n", pc.Gpus);
        OsValue.Text = pc.Windows.Replace("Windows ", "Win ").Replace(" Pro", " Pro").Trim();
        OsValue.ToolTip = $"{pc.Windows}\nBuild {pc.WindowsBuild}";
    }

    void Show(ScanResult res)
    {
        _result = res;
        var pc = res.Pc;
        ShowPc(pc);

        _allOffers = res.Offers.Select(o => new OfferVM(o)).ToList();
        RefreshOffers();
        NotesList.ItemsSource = res.Notes;

        var graphics = res.Tools.Where(t => t.Kind == ToolKind.Graphics).Select(t => new ToolVM(t)).ToList();
        GraphicsList.ItemsSource = graphics;
        SecGraphics.Visibility = graphics.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var chipset = res.Tools.Where(t => t.Kind == ToolKind.Chipset).Select(t => new ToolVM(t)).ToList();
        ChipsetList.ItemsSource = chipset;
        SecChipset.Visibility = chipset.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var board = res.Tools.Where(t => t.Kind is ToolKind.Motherboard or ToolKind.Laptop).Select(t => new ToolVM(t)).ToList();
        BoardList.ItemsSource = board;
        BoardHead.Header = pc.IsLaptop ? "Laptop & BIOS" : pc.IsOemSystem ? "Your PC & BIOS" : "Motherboard & BIOS";
        SecBoard.Visibility = board.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        ShowPeripherals();

        var last = InstallHistory.Verify(pc);
        LastList.ItemsSource = last.Select(c => new LastVM(c)).ToList();
        LastHead.Tag = last.Count > 0 ? $"{last[0].Entry.When:d MMM}, {last[0].Entry.When:t}" : null;
        SecLast.Visibility = last.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        // the ones with an update stand above, with both versions
        var main = DriverScanner.InUse(pc).Where(d => res.Offers.All(o => !o.Id.Equals(d.InstanceId, StringComparison.OrdinalIgnoreCase) || o.Id.Length == 0)).Take(MostMain).ToList();
        MainList.ItemsSource = main.Select(d => new DeviceVM(d)).ToList();
        MainHead.Tag = main.Count.ToString();
        SecMain.Visibility = main.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        UpToDateList.ItemsSource = res.UpToDate.Select(d => new DeviceVM(d)).ToList();
        UpToDateToggle.Tag = res.UpToDate.Count.ToString();
        SecUpToDate.Visibility = res.UpToDate.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        EmptyState.Visibility = NowPart.Visibility = Visibility.Collapsed;
        Results.Visibility = Visibility.Visible;
        if (IsVisible) _ = ShowSavedAsync();
        ShowChecked();
        AllGoodSub.Text = res.WindowsUpdateOk
            ? "Microsoft and AMD have nothing newer for this PC right now."
            : "Microsoft's catalog couldn't be checked this time (see the note above).";
    }

    const int MostMain = 8;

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
        InstallBar.Visibility = _offers.Count > 0 || IsInstalling ? Visibility.Visible : Visibility.Collapsed;   // nothing found, nothing to press
        InstallText.Text = n > 0 ? $"Install {n}" : "Install";
        InstallButton.IsEnabled = n > 0 && !_scanning && !IsInstalling;
        SelectedText.Text = _result == null ? _scanning ? "Scanning for new drivers" : "No scan yet"
            : _offers.Count == 0 ? "Nothing to install"
            : $"{n} of {_offers.Count} ticked";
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
        if (ignored.Count == 0) _showIgnoredOffers = false;
        ShowIgnoredOffers.Visibility = ignored.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowIgnoredOffers.Content = _showIgnoredOffers ? "Hide ignored" : $"Ignored ({ignored.Count})";
        IgnoredOffersList.Visibility = _showIgnoredOffers ? Visibility.Visible : Visibility.Collapsed;

        UpdateCount = _offers.Count;
        Counted?.Invoke();
        OfferHead.Tag = _offers.Count > 0 ? _offers.Count.ToString() : null;
        AllGood.Visibility = _offers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AllPart.Visibility = _offers.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        UpdateSelection();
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

    void OnToggleIgnoredOffers(object sender, RoutedEventArgs e)
    {
        _showIgnoredOffers = !_showIgnoredOffers;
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
        PeriphHead.Tag = active.Count > 0 ? active.Count.ToString() : null;
        PeriphNone.Visibility = active.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PeriphNoneText.Text = ignored.Count > 0 ? "Nothing to do here." : "All your gear has its software. Nothing to do here.";
        if (ignored.Count == 0) _showIgnored = false;
        ShowIgnored.Visibility = ignored.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowIgnored.Content = _showIgnored ? "Hide ignored" : $"Ignored ({ignored.Count})";
        IgnoredList.Visibility = _showIgnored && ignored.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // nothing at all to show: the whole section stays out of the way
        SecPeripherals.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnDismissLast(object sender, RoutedEventArgs e)
    {
        InstallHistory.Clear();
        SecLast.Visibility = Visibility.Collapsed;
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

    void OnToggleIgnored(object sender, RoutedEventArgs e)
    {
        _showIgnored = !_showIgnored;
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
                PanelTitle.Text = "Not installed yet";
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
                PanelTitle.Text = "No restore point";
                PanelText.Text = "Windows couldn't create a restore point: " + rp.Message +
                                 (picked.Any(p => p.Offer.Source == OfferSource.AmdChipset)
                                     ? "\n\nOther drivers are still backed up before they're replaced, but AMD's chipset package isn't. Install anyway?"
                                     : "\n\nEach driver is still backed up before it's replaced. Install anyway?");
                ProgressBlock.Visibility = Visibility.Collapsed;
                if (!await Ask("Cancel", "Install anyway")) { foreach (var o in picked) o.StatusText = "Not started"; return; }
                ProgressBlock.Visibility = Visibility.Visible;
            }

            // 3. install, one at a time
            PanelTitle.Text = "Installing drivers";
            PanelText.Text = "Please leave the PC on. Your screen or network may blink for a moment while a driver switches over.";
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
                    SetProgress($"{step.Device}: {step.Stage}", step.Fraction);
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
            PanelTitle.Text = "The driver install stopped";
            PanelText.Text = "TrapShack ran into an error: " + ex.Message + "\nYour restore point and driver backups are kept.";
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
        SavedToggle.Tag = rows.Count.ToString();
        SecSaved.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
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
            if (!await Ask("Cancel", "Put back")) return;

            PanelTitle.Text = "Putting the saved driver back";
            PanelText.Text = "Please leave the PC on. Your screen, sound or network may stop for a moment while the driver switches over.";
            ProgressBlock.Visibility = Visibility.Visible;
            SetProgress("Safety checks", 0);
            // nothing is downloaded, so the internet and Windows Update don't matter here
            var blocked = (await PreFlight.RunAsync(_savedPc)).Where(c => c.Blocking && !c.Ok && c.Name is not ("Internet" or "Windows Update service")).ToList();
            if (blocked.Count > 0)
            {
                PanelTitle.Text = "Nothing was changed yet";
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
                PanelTitle.Text = "No restore point";
                PanelText.Text = "Windows couldn't create a restore point: " + rp.Message + "\n\nThe driver you have now is still copied first. Go on anyway?";
                ProgressBlock.Visibility = Visibility.Collapsed;
                if (!await Ask("Cancel", "Go on")) return;
                (PanelTitle.Text, PanelText.Text) = (title, text);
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
            PanelTitle.Text = "Putting the driver back stopped";
            PanelText.Text = "TrapShack ran into an error: " + ex.Message + "\nYour restore point and driver backups are kept.";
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
    internal void ShowExample()
    {
        MakerTool Maker(ToolKind kind, string title, string detail, string app, string button) => new() { Kind = kind, Title = title, Detail = detail, AppName = app, Url = "https://example.com", UrlLabel = button };
        DeviceInfo Device(string name, string cls, string by, string version, int year, int month) => new() { Name = name, Class = cls, DriverProvider = by, DriverVersion = version, DriverDate = new DateTime(year, month, 1) };
        var here = FromSystem(SystemInfo.Current);
        here.Devices = new() { Device("NVIDIA GeForce RTX 5070 Ti", "display", "NVIDIA", "32.0.16.1062", DateTime.Today.Year, 1), Device("Realtek PCIe 2.5GbE Family Controller", "net", "Realtek", "10.77.1104.2025", 2025, 11),
            Device("Intel(R) Wireless Bluetooth(R)", "bluetooth", "Intel", "23.60.0.1", 2025, 3), Device("Standard NVM Express Controller", "scsiadapter", "Microsoft", "10.0.26100.1", 2006, 6) };
        Show(new ScanResult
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
        });
        _offers[0].ShowInfo = true; UpToDateToggle.IsChecked = true;
        LastList.ItemsSource = new[] { new LastVM(new(new("", "AMD chipset", "", "7.02.13.148", "7.06.04.129", null, DateTime.Now), true, "In use")) };
        LastHead.Tag = "today"; SecLast.Visibility = Visibility.Visible;
        SavedDriver Old(string name, string version, int year, int month, int daysAgo) => new("", DateTime.Today.AddDays(-daysAgo), name, "", version, new DateTime(year, month, 1), "");
        DeviceInfo Now(string version, string cls) => new() { DriverVersion = version, Class = cls };
        ShowSaved(new() { new(Old("Realtek PCIe 2.5GbE Family Controller", "10.68.815.2023", 2023, 8, 12), Now("10.77.1104.2025", "net")),
                          new(Old("Intel(R) Wireless Bluetooth(R)", "22.200.0.2", 2023, 1, 40), Now("23.60.0.1", "bluetooth")),
                          new(Old("Logitech USB camera", "1.4.4.0", 2022, 5, 71), null) });
        SavedToggle.IsChecked = true;
        UpdateSelection();
    }

    void OpenPanel(string title, string text)
    {
        PanelTitle.Text = title;
        PanelText.Text = text;
        ProgressBlock.Visibility = Visibility.Visible;
        PanelButtons.Visibility = Visibility.Collapsed;
        Overlay.Visibility = Visibility.Visible;
    }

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
            NowList.ItemsSource = new[] { Now("NVIDIA GeForce RTX 5070 Ti", "display", "NVIDIA", "32.0.16.1062", 2026), Now("Realtek PCIe 2.5GbE Family Controller", "net", "Realtek", "10.77.1104.2025", 2025),
                Now("Intel(R) Wireless Bluetooth(R)", "bluetooth", "Intel", "23.60.0.1", 2025), Now("Realtek High Definition Audio", "media", "Realtek", "6.0.9743.1", 2025),
                Now("Standard NVM Express Controller", "scsiadapter", "Microsoft", "10.0.26100.1", 2006) }.Select(d => new DeviceVM(d)).ToList();
            NowPart.Visibility = Visibility.Visible;
            EmptyState.Visibility = Visibility.Collapsed; ScanText.Text = "Scanning\u2026"; ShowStatus("Checking Microsoft's driver catalog");
        }
        else { HideStatus(); ScanText.Text = "Scan"; NowPart.Visibility = Visibility.Collapsed; }
    }
}
