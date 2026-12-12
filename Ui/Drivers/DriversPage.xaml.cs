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
    bool _scanning, _loadedOnce, _showIgnored;
    TaskCompletionSource<bool>? _decision;
    bool _rebootWanted, _installedAny;

    /// <summary>True while drivers are being installed: the window must not close then.</summary>
    public bool IsInstalling { get; private set; }

    public DriversPage()
    {
        InitializeComponent();
        OffersList.ItemsSource = _offers;
    }

    // The page may be built (hidden) before anyone opens it, so it waits until it's actually shown.
    void OnLoaded(object sender, RoutedEventArgs e)
    {
        IsVisibleChanged -= OnShown;
        IsVisibleChanged += OnShown;
        if (IsVisible) StartFirstScan();
    }

    void OnShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) StartFirstScan();
    }

    void StartFirstScan()
    {
        if (_loadedOnce || TrapShack.MainWindow.CheckMode) return;   // the app's page check only looks at the page
        _loadedOnce = true;
        _ = ScanAsync(_prefetch);   // uses the quiet scan from startup when there is one, so the page is ready at once
    }

    void OnScan(object sender, RoutedEventArgs e) => _ = ScanAsync();

    Task<ScanResult>? _prefetch;

    /// <summary>
    /// The quiet scan the app starts a little after it opens, so the page is ready when you get to it. It only reads:
    /// it never touches the "no drivers from Windows Update" setting (if that's on, opening the page does the full check).
    /// </summary>
    public void Prefetch()
    {
        if (_prefetch != null || _loadedOnce || _scanning || IsInstalling || TrapShack.MainWindow.CheckMode) return;
        _prefetch = Task.Run(() => DriverScanner.ScanAsync(_ => { }, CancellationToken.None, liftPolicy: false));
        _ = CountWhenReady(_prefetch);
    }


    // ------------------------------------------------------------------------------------------ scan
    async Task ScanAsync(Task<ScanResult>? ready = null)
    {
        if (_scanning || IsInstalling) return;
        _scanning = true;
        ScanButton.IsEnabled = false;
        InstallButton.IsEnabled = false;
        ShowStatus(ready != null && !ready.IsCompleted ? "Finishing the scan" : "Starting the scan");
        try
        {
            ScanResult? res = null;
            if (ready != null)
            {
                try { res = await ready; }
                catch (Exception ex) { Log.Error("[Drivers] Background scan failed, scanning again: " + ex.Message); }
                // the quiet scan leaves Microsoft's drivers out when that setting is on, and goes stale after a while
                if (res != null && (res.PolicyBlocked || (DateTime.Now - res.ScannedAt).TotalMinutes > 30)) res = null;
            }
            _prefetch = null;
            res ??= await DriverScanner.ScanAsync(s => Dispatcher.InvokeAsync(() => ShowStatus(s)), CancellationToken.None);
            Show(res);
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Scan failed: " + ex);
            NotesList.ItemsSource = new[] { "The scan couldn't finish: " + ex.Message + " Try Scan again. If it keeps happening, restart the PC and scan once more." };
        }
        finally
        {
            _scanning = false;
            ScanButton.IsEnabled = true;
            ScanText.Text = "Scan again";
            HideStatus();
            UpdateSelection();
        }
    }

    /// <summary>Home's figure, ready before the page is opened.</summary>
    async Task CountWhenReady(Task<ScanResult> scan)
    {
        try
        {
            var found = (await scan).Offers.Count(o => !DriverPrefs.Ignored.Contains(o.IgnoreKey));
            if (_loadedOnce) return;   // the page has been opened since and counts for itself
            UpdateCount = found;
            Counted?.Invoke();
        }
        catch (Exception ex) { Log.Error("Driver count: " + ex.Message); }
    }

    void Show(ScanResult res)
    {
        _result = res;
        var pc = res.Pc;
        PcLabel.Text = pc.IsLaptop ? "LAPTOP" : pc.IsOemSystem ? "PC" : "MOTHERBOARD";
        PcValue.Text = pc.PcName;
        PcValue.ToolTip = $"{pc.PcName}\nBoard: {pc.BoardName}\nBIOS {pc.BiosVersion} {pc.BiosDate}";
        CpuValue.Text = Tidy(pc.Cpu);
        CpuValue.ToolTip = pc.Cpu;
        GpuValue.Text = pc.Gpus.Count > 0 ? string.Join(" + ", pc.Gpus.Select(Tidy)) : "Not detected";
        GpuValue.ToolTip = string.Join("\n", pc.Gpus);
        OsValue.Text = pc.Windows.Replace("Windows ", "Win ").Replace(" Pro", " Pro").Trim();
        OsValue.ToolTip = $"{pc.Windows}\nBuild {pc.WindowsBuild}";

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
        BoardLabel.Text = pc.IsLaptop ? "LAPTOP & BIOS" : pc.IsOemSystem ? "YOUR PC & BIOS" : "MOTHERBOARD & BIOS";
        SecBoard.Visibility = board.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        ShowPeripherals();

        var last = InstallHistory.Verify(pc);
        LastList.ItemsSource = last.Select(c => new LastVM(c)).ToList();
        LastWhen.Text = last.Count > 0 ? last[0].Entry.When.ToString("MMM d, h:mm tt") : "";
        SecLast.Visibility = last.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        UpToDateList.ItemsSource = res.UpToDate.Select(d => new DeviceVM(d)).ToList();
        UpToDateCount.Text = res.UpToDate.Count.ToString();

        EmptyState.Visibility = Visibility.Collapsed;
        Results.Visibility = Visibility.Visible;
        AllGoodSub.Text = res.WindowsUpdateOk
            ? "Microsoft and AMD have nothing newer for this PC right now."
            : "Microsoft's catalog couldn't be checked this time (see the note above).";
    }

    static string Tidy(string s) => s.Replace("(R)", "").Replace("(TM)", "").Replace("(tm)", "").Replace("  ", " ")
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

    void UpdateSelection()
    {
        var n = _offers.Count(o => o.IsSelected);
        InstallText.Text = n > 0 ? $"Install selected ({n})" : "Install selected";
        InstallButton.IsEnabled = n > 0 && !_scanning && !IsInstalling;
        SelectedText.Text = _result == null ? "Press Scan to start"
            : _offers.Count == 0 ? "Nothing to install"
            : $"{n} of {_offers.Count} selected";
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
        IgnoredOffersBox.Visibility = _showIgnoredOffers ? Visibility.Visible : Visibility.Collapsed;

        UpdateCount = _offers.Count;
        Counted?.Invoke();
        OfferCount.Text = _offers.Count > 0 ? _offers.Count.ToString() : "";
        AllGood.Visibility = _offers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SelectAll.Visibility = _offers.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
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
        PeriphCount.Text = active.Count > 0 ? active.Count.ToString() : "";
        PeriphNone.Visibility = active.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PeriphNone.Text = ignored.Count > 0 ? "Nothing to do here." : "All your gear has its software. Nothing to do here.";
        if (ignored.Count == 0) _showIgnored = false;
        ShowIgnored.Visibility = ignored.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowIgnored.Content = _showIgnored ? "Hide ignored" : $"Ignored ({ignored.Count})";
        IgnoredBox.Visibility = _showIgnored && ignored.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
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
    async void OnInstall(object sender, RoutedEventArgs e)
    {
        var picked = _offers.Where(o => o.IsSelected).ToList();
        if (picked.Count == 0 || _result == null || IsInstalling) return;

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
                AllGoodSub.Text = "Restart your PC to finish the drivers you just installed.";
            }
            InstallHistory.Save(results.Where(r => r.Ok).Select(r => r.Offer));

            var ok = results.Count(r => r.Ok);
            SetProgress(ok == results.Count ? "All done" : $"{ok} of {results.Count} installed", 1);
            PanelTitle.Text = ok == results.Count ? "Drivers installed" : ok == 0 ? "Nothing was installed" : "Partly installed";
            PanelText.Text = (ok < results.Count ? "Anything that didn't install was left exactly as it was. " : "")
                             + (reboot ? "Restart your PC to finish." : "No restart needed.");
            if (reboot)
            {
                if (await Ask("Restart later", "Restart now"))
                    Process.Start(new ProcessStartInfo(Shell.SystemTool("shutdown.exe"), "/r /t 5 /c \"TrapShack is restarting to finish driver updates.\"") { UseShellExecute = false, CreateNoWindow = true });
            }
            else await Ask(null, "Done");
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Install crashed: " + ex);
            PanelTitle.Text = "Something went wrong";
            PanelText.Text = ex.Message + "\nYour restore point and driver backups are kept.";
            await Ask(null, "Close");
        }
        finally
        {
            IsInstalling = false;
            Overlay.Visibility = Visibility.Collapsed;
            ScanButton.IsEnabled = true;
            // a fresh scan shows what changed; after a restart-needed install the list refreshes on the next start instead
            if (_installedAny && !_rebootWanted) _ = ScanAsync(); else UpdateSelection();
        }
    }

    /// <summary>Example rows for the pictures of this page; nothing is scanned or installed.</summary>
    internal void ShowExample()
    {
        EmptyState.Visibility = Visibility.Collapsed; Results.Visibility = Visibility.Visible;
        foreach (var part in new FrameworkElement[] { SecChipset, SecBoard, SecPeripherals }) part.Visibility = Visibility.Collapsed;
        _offers.Clear();
        _offers.Add(new OfferVM(new DriverOffer { DeviceName = "Realtek High Definition Audio", Category = "Audio", Provider = "Realtek", SizeBytes = 42_000_000, CurrentVersion = "6.0.9618.1",
            NewVersion = "6.0.9743.1", CurrentDate = new DateTime(2024, 2, 1), NewDate = new DateTime(2025, 6, 1), VerifiedBy = "Microsoft verified", Description = "Example notes from the maker." }) { ShowInfo = true });
        _offers.Add(new OfferVM(new DriverOffer { DeviceName = "Intel(R) Wi-Fi 6E AX211 160MHz", Category = "Network", Provider = "Intel", SizeBytes = 18_000_000, CurrentVersion = "22.200.0.6",
            NewVersion = "23.60.1.2", CurrentDate = new DateTime(2023, 1, 1), NewDate = new DateTime(2025, 3, 1), VerifiedBy = "Microsoft verified" }));
        OfferCount.Text = "2";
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
        Bar.Value = Math.Clamp(fraction, 0, 1);
        PercentText.Text = $"{Math.Round(Bar.Value * 100):0}%";
    }

    /// <summary>Shows the panel's buttons and waits. True = the main button.</summary>
    Task<bool> Ask(string? secondary, string primary)
    {
        _decision = new TaskCompletionSource<bool>();
        SecondaryButton.Content = secondary ?? "";
        SecondaryButton.Visibility = secondary == null ? Visibility.Collapsed : Visibility.Visible;
        PrimaryPanelButton.Content = primary;
        PanelButtons.Visibility = Visibility.Visible;
        return _decision.Task.ContinueWith(t => { Dispatcher.Invoke(() => PanelButtons.Visibility = Visibility.Collapsed); return t.Result; },
                                           TaskScheduler.FromCurrentSynchronizationContext());
    }

    void OnPanelPrimary(object sender, RoutedEventArgs e) => _decision?.TrySetResult(true);
    void OnPanelSecondary(object sender, RoutedEventArgs e) => _decision?.TrySetResult(false);

    // ------------------------------------------------------------------------------------------ status line
    void ShowStatus(string text)
    {
        StatusText.Text = text + "…";
        if (StatusRow.Visibility == Visibility.Visible) return;
        StatusRow.Visibility = Visibility.Visible;
        SpinnerTurn.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
    }

    void HideStatus()
    {
        StatusRow.Visibility = Visibility.Collapsed;
        SpinnerTurn.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
    }
}
