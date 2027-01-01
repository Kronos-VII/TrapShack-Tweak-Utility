using System.Windows;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One app with a newer version, as a row.</summary>
public sealed class UpdateVM : DetailRow
{
    public override Details Details => new(Name, Skipped ? "You chose to skip updates for this app." : "A newer version is out.",
        new("You have", From), new("New version", To + (Size is { Length: > 0 } size ? ", " + size : "")), new("Where it comes from", "Downloaded from its maker through Windows' own package manager."), DetailPart.Technical("Package name", new[] { Update.Id }));

    public UpdateVM(AppUpdate u, bool skipped)
    {
        Update = u; Skipped = skipped;
        var known = AppCatalog.All.FirstOrDefault(a => a.Winget.Equals(u.Id, StringComparison.OrdinalIgnoreCase));
        Art = new TileArt(known?.Id ?? u.Id, u.Name);
    }
    public AppUpdate Update { get; }
    public TileArt Art { get; }
    public string Name => Update.Name;
    public bool Skipped { get; }
    public string Versions => $"{Update.Installed.TrimStart('<', '>', ' ')} to {Update.Available}";
    string _phase = "";
    bool _busy;
    public string Phase { get => _phase; set { if (Set(ref _phase, value)) Raise(nameof(Line)); } }
    UpdateAbout? _about;
    /// <summary>Arrives a moment after the row itself.</summary>
    public UpdateAbout? About { get => _about; set { if (Set(ref _about, value)) { Raise(nameof(Line)); Raise(nameof(More)); Raise(nameof(HasNews)); Raise(nameof(Details)); } } }
    public string Size => AppUpdates.SizeText(_about?.Bytes ?? 0) is { Length: > 0 } s ? s + " download" : "";
    public bool HasNews => _about?.Notes != null;
    public string From => Update.Installed.TrimStart('<', '>', ' ');
    public string To => Update.Available;
    /// <summary>What is happening with it, or how big the download is.</summary>
    public string Line => _phase.Length > 0 ? _phase : Skipped ? "Not offered until you show it again" : Size.Length > 0 ? Size : "A newer version is out";
    bool _showInfo;
    /// <summary>Its maker's notes and the way to skip it are open under it.</summary>
    public bool ShowInfo { get => _showInfo; set => Set(ref _showInfo, value); }
    public string More => "Comes from its maker, through Windows' own package manager." + (_about is { Notes: null } ? " There are no notes about this version." : "");
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) Raise(nameof(Ready)); } }
    public bool Ready => !_busy;
    public bool CanUpdate => !Skipped;
    /// <summary>The only app with an update: there is no "Update all", so its own button is the filled one.</summary>
    public bool Only { get; init; }
    public bool OneOfMany => CanUpdate && !Only;
}

/// <summary>The "Updates" section of the Install apps page: newer versions of what is on this PC, with a way to skip an app.</summary>
public partial class AppsPage
{
    const string UpdatesKey = "Updates";
    List<AppUpdate>? _updates;      // null = not looked yet
    readonly Dictionary<string, string> _why = new(StringComparer.OrdinalIgnoreCase);   // what went wrong last time, by app
    bool _checkingUpdates, _updatesFailed;
    DateTime _updatesAt = DateTime.MinValue;

    readonly Dictionary<string, UpdateAbout> _abouts = new(StringComparer.OrdinalIgnoreCase);   // by app and version, so each is asked once
    static string AboutKey(AppUpdate u) => u.Id + " " + u.Available;
    bool _askingAbout;

    /// <summary>Fills in sizes and notes, one app after another, while the list is open and nothing is being installed.</summary>
    async Task FillAboutAsync()
    {
        if (_askingAbout || MainWindow.CheckMode) return;
        _askingAbout = true;
        try
        {
            while (!_working && IsVisible && _new.Open && _updates?.FirstOrDefault(u => !_abouts.ContainsKey(AboutKey(u))) is { } next)
            {
                var about = await AppUpdates.AboutAsync(next);
                _abouts[AboutKey(next)] = about;
                foreach (var row in _updateRows.OfType<UpdateVM>().Where(v => AboutKey(v.Update) == AboutKey(next))) row.About = about;
            }
        }
        catch (Exception ex) { Log.Error("About the updates: " + ex.Message); }
        finally { _askingAbout = false; }
    }

    void OnWhatsNew(object sender, RoutedEventArgs e)
    {
        if (MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not UpdateVM { About.Notes: { } page }) return;
        TrapShack.Core.Drivers.AppFinder.OpenUrl(page);
    }

    string? _exampleSkip;   // for the pictures: nothing of theirs is saved
    bool IsSkipped(AppUpdate u) => u.Id == _exampleSkip || _host?.Cfg.SkippedUpdates.ContainsKey(u.Id) == true;
    int OpenUpdates => _updates?.Count(u => !IsSkipped(u)) ?? -1;

    /// <summary>Opens the page on its newer versions.</summary>
    public void ShowUpdates()
    {
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        Deck.GoTo(UpdatesKey);
    }

    /// <summary>Asks winget for newer versions. Looks again after half an hour, or when asked to.</summary>
    public async Task CheckUpdatesAsync(bool force = false)
    {
        if (MainWindow.CheckMode) { ExampleUpdates(); return; }
        if (_checkingUpdates || _working || _host == null) return;
        if (!force && _updates != null && DateTime.Now - _updatesAt < TimeSpan.FromMinutes(30)) return;
        _checkingUpdates = true;
        Rebuild();
        try
        {
            var found = await Task.Run(() => AppUpdates.ListAsync());
            _updatesFailed = found == null;
            if (found != null) { _updates = found; _updatesAt = DateTime.Now; }
        }
        catch (Exception ex) { Log.Error("Update check: " + ex.Message); _updatesFailed = true; }
        finally { _checkingUpdates = false; }
        Rebuild();
        _ = FillAboutAsync();
    }

    List<object> _updateRows = new();
    string _updateRowsOf = "";

    /// <summary>The apps with a newer version, then the ones you skipped. The same rows as long as nothing about them changed.</summary>
    List<object> UpdateRows()
    {
        var all = _updates ?? new();
        var key = string.Join("|", all.Select(u => $"{AboutKey(u)} {IsSkipped(u)} {_why.GetValueOrDefault(u.Id)}")) + $"|{_updates == null} {_checkingUpdates} {_updatesFailed} {WingetService.Available}";
        if (key == _updateRowsOf) return _updateRows;
        _updateRowsOf = key;
        // the same rows stay open, unless the button under one just moved it
        var open = _updateRows.OfType<UpdateVM>().Where(v => v.ShowInfo).Select(v => (v.Update.Id, v.Skipped)).ToHashSet();
        UpdateVM Row(AppUpdate u, bool skipped) => new(u, skipped) { ShowInfo = open.Contains((u.Id, skipped)), Only = !skipped && OpenUpdates == 1, Phase = skipped ? "" : _why.GetValueOrDefault(u.Id, ""), About = _abouts.GetValueOrDefault(AboutKey(u)) };
        var rows = all.Where(u => !IsSkipped(u)).Select(u => Row(u, false)).ToList<object>();
        if (rows.Count == 0) rows.Add(
            !WingetService.Available ? new RowNote("\uE774", "Updates can't be checked", "Windows' package manager (winget) isn't available on this PC.")
            : _updatesFailed ? new RowNote("\uE774", "Couldn't check for updates", "See if you're online, then check again.")
            : _updates == null ? new RowNote("update", "Looking for newer versions", "This takes a few seconds.")
            : new RowNote("tick", "Everything is up to date", "Every app winget knows has its newest version."));
        var skipped = all.Where(IsSkipped).Select(u => Row(u, true)).ToList();
        if (skipped.Count > 0) { rows.Add(new RowHead("Skipped", skipped.Count.ToString())); rows.AddRange(skipped); }
        return _updateRows = rows;
    }

    async void OnUpdateAll(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy || _checkingUpdates || MainWindow.CheckMode) return;
        var todo = (_updates ?? new()).Where(u => !IsSkipped(u)).ToList();
        if (todo.Count == 0) { await CheckUpdatesAsync(true); return; }
        // a setup may close the app it updates, and you may want one left alone this time
        if (todo.Count > 1)
        {
            var ask = UpdatePicks.Window(UpdateRows().OfType<UpdateVM>().Where(v => !v.Skipped).ToList(), v => _why.GetValueOrDefault(v.Update.Id, ""));
            if (!Dialogs.Choose(_host.Win, ask)) return;
            todo = ask.Chosen<AppUpdate>();
        }
        await UpdateAppsAsync(todo);
    }

    async void OnUpdateOne(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy || _checkingUpdates || MainWindow.CheckMode) return;
        if (((FrameworkElement)sender).DataContext is UpdateVM vm) await UpdateAppsAsync(new() { vm.Update });
    }

    /// <summary>The same update from the app's own row in its category.</summary>
    async void OnUpdateCard(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy || _checkingUpdates || MainWindow.CheckMode) return;
        if (((FrameworkElement)sender).DataContext is not AppCardVM { Update: { } update } card) return;
        card.Busy = true;
        try { await UpdateAppsAsync(new() { update }); }
        finally { card.Busy = false; }
    }

    void OnSkipUpdate(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not UpdateVM vm) return;
        if (!_host.Cfg.SkippedUpdates.Remove(vm.Update.Id)) _host.Cfg.SkippedUpdates[vm.Update.Id] = vm.Name;
        _host.Cfg.Save();
        Rebuild();
    }

    async Task UpdateAppsAsync(List<AppUpdate> todo)
    {
        _working = true; _host!.Busy = true;
        var rows = _updateRows.OfType<UpdateVM>().ToDictionary(v => v.Update.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows.Values) r.Busy = true;
        UpdateStats();
        var dock = _host.Dock;
        dock.Begin(todo.Count == 1 ? $"Updating {todo[0].Name}" : $"Updating {todo.Count} apps", todo.Select(u => (u.Name, $"{u.Installed} to {u.Available}")).ToList(), true);
        using var cts = new CancellationTokenSource();
        var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        watch.Tick += (_, _) => { if (dock.CancelRequested) cts.Cancel(); };
        watch.Start();

        var done = new List<AppUpdate>();
        var problems = new List<string>();
        var waiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // updated, but only after a restart
        var stopped = false;
        List<AppUpdate>? left = null;
        try
        {
            for (var i = 0; i < todo.Count; i++)
            {
                if (cts.IsCancellationRequested) { stopped = true; break; }
                var u = todo[i];
                dock.StartStep(i, u.Name);
                var row = rows.GetValueOrDefault(u.Id);
                if (row != null) row.Phase = "Starting…";
                var res = await AppUpdates.UpdateAsync(u, new Progress<DlProgress>(p => { var line = StepLine(dock, p); if (row is { Busy: true }) row.Phase = line; }), cts.Token);
                dock.EndStep(i);
                if (res.Stopped) { stopped = true; if (row != null) row.Phase = ""; break; }
                if (res.Ok) { done.Add(u); if (res.Restart) waiting.Add(u.Id); _why.Remove(u.Id); }
                else { _why[u.Id] = res.Message; problems.Add($"{u.Name}: {res.Message}"); }
                if (row != null) row.Phase = res.Message;
            }
            // asked again afterwards: "done" only counts when the old version is really gone
            if (done.Count > 0) left = await Task.Run(() => AppUpdates.ListAsync());
        }
        catch (Exception ex) { Log.Error("Update run failed: " + ex); problems.Add(ex.Message); }
        finally { watch.Stop(); _working = false; _host.Busy = false; foreach (var r in rows.Values) r.Busy = false; }

        if (left != null)
        {
            foreach (var u in AppUpdates.NotReplaced(done, left, waiting))
            {
                done.Remove(u);
                _why[u.Id] = "Its setup finished, but the old version is still there. Restart the app or the PC, or skip it.";
                problems.Add($"{u.Name}: still shows its old version");
            }
            _updates = left; _updatesAt = DateTime.Now;
        }
        else _updates = _updates?.Where(u => !done.Contains(u)).ToList();
        if (done.Count > 0) Journal.Add(Journal.Change, done.Count == 1 ? $"{done[0].Name} updated" : $"TrapShack updated {done.Count} apps",
            string.Join(", ", done.Take(6).Select(u => done.Count == 1 ? $"{u.Installed} to {u.Available}" : u.Name)) + (done.Count > 6 ? $" and {done.Count - 6} more" : ""));

        var note = $"{done.Count} updated" + (problems.Count > 0 ? $", {problems.Count} couldn't be updated" : "") + (stopped ? ", the rest were stopped" : "") + "." +
                   (problems.Count > 0 ? "\n" + string.Join("\n", problems.Take(3)) + (problems.Count > 3 ? $"\n…and {problems.Count - 3} more, shown in the list." : "") : "");
        dock.Finish(stopped ? "Stopped" : problems.Count > 0 ? (done.Count > 0 ? $"{done.Count} of {todo.Count} apps updated" : todo.Count == 1 ? "Couldn't update " + todo[0].Name : "None of the apps could be updated") : "Done", note, done.Count, problems.Count, problems.Count == 0 && !stopped);
        _updateRowsOf = "";   // their lines say how it went
        Rebuild();
        if (waiting.Count > 0) _host.SuggestRestart(NeedRestart(todo.Where(u => waiting.Contains(u.Id)).Select(u => u.Name).ToList()));
    }

    static string NeedRestart(List<string> names) => Words.Names(names) + (names.Count == 1 ? " needs" : " need") + " a restart to finish.";

    /// <summary>Shows a step's progress in the window and gives the short line for its row.</summary>
    static string StepLine(ProgressDock dock, DlProgress p)
    {
        switch (p.Phase)
        {
            case "Downloading":
                var pct = (int)Math.Round(p.Fraction * 100);
                dock.SetStepProgress(p.Fraction * 0.8, p.Total > 0 ? $"{WingetService.FormatPair(p.Done, p.Total)}, {pct}%" : $"{pct}%");
                return $"Downloading  {pct}%";
            case "Verified": dock.SetStepProgress(0.85, "Checking the download"); return "Checking the download";
            case "Installing": dock.SetStepProgress(0.92, "Installing…"); return "Installing…";
            default: dock.SetStepProgress(0.03, p.Phase); return p.Phase;
        }
    }

    /// <summary>Made-up updates for the pictures.</summary>
    void ExampleUpdates()
    {
        _updates = new()
        {
            new("7zip.7zip", "7-Zip", "26.01", "26.06", "winget"), new("Discord.Discord", "Discord", "1.0.9201", "1.0.9214", "winget"),
            new("Git.Git", "Git", "2.56.0.2", "2.56.1.2", "winget"), new("Valve.Steam", "Steam", "2.10.91", "2.11.4", "winget"), new("VideoLAN.VLC", "VLC media player", "3.0.21", "3.0.23", "winget"),
        };
        _why["Git.Git"] = AppUpdates.Why(unchecked((int)0x8A150101));
        _exampleSkip = "VideoLAN.VLC";
        foreach (var (u, size, page) in _updates.Zip(new long[] { 1_620_000, 118_000_000, 68_000_000, 0, 44_000_000 }, new[] { "x", null, "x", null, "x" })) _abouts[AboutKey(u)] = new(page, size);
        Rebuild();
        if (_updateRows.OfType<UpdateVM>().FirstOrDefault() is { } first) first.ShowInfo = true;
    }
}
