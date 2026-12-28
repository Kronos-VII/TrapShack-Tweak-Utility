using System.Windows;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One app with a newer version, as a row.</summary>
public sealed class UpdateVM : Notify
{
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
    public string Phase { get => _phase; set { if (Set(ref _phase, value)) { Raise(nameof(Line)); Raise(nameof(Quiet)); } } }
    /// <summary>Nothing is happening with it, so its two versions show.</summary>
    public bool Quiet => _phase.Length == 0;
    UpdateAbout? _about;
    /// <summary>Arrives a moment after the row itself.</summary>
    public UpdateAbout? About { get => _about; set { if (Set(ref _about, value)) { Raise(nameof(Size)); Raise(nameof(HasNews)); } } }
    public string Size => AppUpdates.SizeText(_about?.Bytes ?? 0) is { Length: > 0 } s ? "  " + s + " download" : "";
    public bool HasNews => _about?.Notes != null;
    public string From => Update.Installed.TrimStart('<', '>', ' ');
    public string To => Update.Available;
    public string Line => _phase.Length > 0 ? _phase : Versions;
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) Raise(nameof(Ready)); } }
    public bool Ready => !_busy;
    public string SkipText => Skipped ? "Show again" : "Skip";
    public string SkipTip => Skipped ? "Offer updates for this app again" : "Don't offer updates for this app";
    public bool CanUpdate => !Skipped;
}

/// <summary>The "Updates" list on the Install apps page: newer versions of what is on this PC, with a way to skip an app.</summary>
public partial class AppsPage
{
    const string UpdatesKey = "updates";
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
            while (!_working && IsVisible && _group == UpdatesKey && _updates?.FirstOrDefault(u => !_abouts.ContainsKey(AboutKey(u))) is { } next)
            {
                var about = await AppUpdates.AboutAsync(next);
                _abouts[AboutKey(next)] = about;
                foreach (var row in (Sections.ItemsSource as List<AppSectionVM>)?.SelectMany(s => s.Items).OfType<UpdateVM>().Where(v => AboutKey(v.Update) == AboutKey(next)) ?? Array.Empty<UpdateVM>()) row.About = about;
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

    /// <summary>Opens the page on its list of updates.</summary>
    public void ShowUpdates()
    {
        _group = UpdatesKey;
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        Scroller.ScrollToTop();
        _ = CheckUpdatesAsync();
    }

    /// <summary>Asks winget for newer versions. Looks again after half an hour, or when asked to.</summary>
    public async Task CheckUpdatesAsync(bool force = false)
    {
        if (MainWindow.CheckMode) { ExampleUpdates(); return; }
        if (_checkingUpdates || _working || _host == null) return;
        if (!force && _updates != null && DateTime.Now - _updatesAt < TimeSpan.FromMinutes(30)) return;
        _checkingUpdates = true;
        if (_group == UpdatesKey) Rebuild();
        try
        {
            var found = await Task.Run(() => AppUpdates.ListAsync());
            _updatesFailed = found == null;
            if (found != null) { _updates = found; _updatesAt = DateTime.Now; }
        }
        catch (Exception ex) { Log.Error("Update check: " + ex.Message); _updatesFailed = true; }
        finally { _checkingUpdates = false; }
        if (_group == UpdatesKey) Rebuild(); else UpdateRailCounts();
    }

    /// <summary>The rows, in place of a category's apps.</summary>
    void ShowUpdateRows()
    {
        var sections = new List<AppSectionVM>();
        var all = _updates ?? new();
        var open = all.Where(u => !IsSkipped(u)).Select(u => new UpdateVM(u, false) { Phase = _why.GetValueOrDefault(u.Id, ""), About = _abouts.GetValueOrDefault(AboutKey(u)) }).ToList();
        var skipped = all.Where(IsSkipped).Select(u => new UpdateVM(u, true) { About = _abouts.GetValueOrDefault(AboutKey(u)) }).ToList();
        if (open.Count > 0) sections.Add(new() { Title = "Ready to update", Items = open.Cast<object>().ToList(), Total = open.Count, ShowTitle = skipped.Count > 0 });
        if (skipped.Count > 0) sections.Add(new() { Title = "Skipped", Items = skipped.Cast<object>().ToList(), Total = skipped.Count, ShowTitle = true });
        Pane.SetJoined(ListPart, sections.All(s => !s.ShowTitle));   // one list alone is a single panel with its strip
        Sections.ItemsSource = sections;
        var waiting = _checkingUpdates && all.Count == 0;
        UpdatesLoading.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        NoMatch.Visibility = sections.Count == 0 && !waiting ? Visibility.Visible : Visibility.Collapsed;
        NoMatch.Glyph = _updatesFailed || !WingetService.Available ? "\uE774" : "tick";
        NoMatch.Text = !WingetService.Available ? "Windows' package manager (winget) isn't available on this PC."
            : _updatesFailed ? "Couldn't check for updates. See if you're online, then check again." : "Every app winget knows is up to date.";
        NoMatch.Action = "";
        PaneGlyph.Glyph = "\uE895";
        PaneTitle.Text = "App updates";
        PaneDesc.Text = Words.Line(_checkingUpdates ? "Looking for newer versions" : "Newer versions of the apps on this PC. Skip any you'd rather leave alone");
        UpdateAllBtn.Content = open.Count == 0 ? "Check again" : open.Count == 1 ? "Update 1 app" : $"Update all {open.Count}";
        UpdateAllBtn.IsEnabled = !_working && !_checkingUpdates && WingetService.Available;
        if (_updates == null) Chapter.Hide(ChapterBig); else Chapter.Total(ChapterBig, open.Count, "update", "updates");
        UpdateRailCounts();
        UpdateStats();
        _ = FillAboutAsync();
    }

    async void OnUpdateAll(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy || _checkingUpdates || MainWindow.CheckMode) return;
        var todo = (_updates ?? new()).Where(u => !IsSkipped(u)).ToList();
        if (todo.Count == 0) { await CheckUpdatesAsync(true); return; }
        // the one thing worth asking: a setup may close the app it updates
        if (todo.Count > 1 && !Dialogs.Confirm(_host.Win, $"Update {todo.Count} apps?",
                "An app that is open may be closed while it updates, so save your work first.\n\n" +
                string.Join("\n", todo.Take(12).Select(u => "•  " + u.Name)) + (todo.Count > 12 ? $"\n…and {todo.Count - 12} more" : ""), "Update", "Cancel")) return;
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
        Rebuild(false);
    }

    async Task UpdateAppsAsync(List<AppUpdate> todo)
    {
        _working = true; _host!.Busy = true;
        var rows = (Sections.ItemsSource as List<AppSectionVM>)?.SelectMany(s => s.Items).OfType<UpdateVM>().ToDictionary(v => v.Update.Id, StringComparer.OrdinalIgnoreCase) ?? new();
        foreach (var r in rows.Values) r.Busy = true;
        UpdateAllBtn.IsEnabled = false;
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
        if (_group == UpdatesKey) Rebuild(); else UpdateRailCounts();
    }
}
