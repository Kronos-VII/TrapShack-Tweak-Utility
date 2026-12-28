using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One cleaning rule on the page.</summary>
public sealed class CleanRuleVM : Notify
{
    public CleanRuleVM(CleanRule rule) { Rule = rule; _checked = !rule.StartsUnticked; }
    public CleanRule Rule { get; }
    public string Name => Rule.Name;
    public Action? Changed;
    /// <summary>What it cleans, at a glance: a log, the web, the graphics card's cache, or plain files.</summary>
    public string Glyph => Rule.ShaderCache ? "\uE7FC" : Has("log", "report", "dump", "history") ? "\uE81C" : Has("internet", "browser", "cookie", "web") ? "\uE774"
                         : Has("temp", "trash", "recycle") ? "\uE74D" : Rule.Registry.Count > 0 && Rule.Targets.Count == 0 ? "\uE945" : "\uE8B7";
    bool Has(params string[] words) => words.Any(w => Name.Contains(w, StringComparison.OrdinalIgnoreCase));
    double _share;
    /// <summary>What it found next to the most in this list, 0 to 1.</summary>
    public double Share { get => _share; set => Set(ref _share, value); }

    bool _checked = true, _busy, _edit = true;
    public bool Checked { get => _checked; set { if (Set(ref _checked, value)) { Raise(nameof(Sub)); Changed?.Invoke(); } } }
    public bool IsBusy { get => _busy; set { if (Set(ref _busy, value)) { Raise(nameof(SizeText)); Raise(nameof(Sub)); } } }
    public bool CanEdit { get => _edit; set => Set(ref _edit, value); }

    CleanScan? _scan;
    public CleanScan? Scan
    {
        get => _scan;
        set { _scan = value; if (value != null) _last = -1; _left = 0; Raise(nameof(SizeText)); Raise(nameof(HasFound)); Raise(nameof(Sub)); }
    }
    long _last = -1;
    /// <summary>What this rule found the last time the app ran, shown until this run's scan gets to it. -1 = nothing to show.</summary>
    public long Last { get => _last; set { _last = value; RaiseSize(); } }
    int _left;
    /// <summary>Things the last clean couldn't delete because a program was using them.</summary>
    public int Left { get => _left; set { _left = value; Raise(nameof(SizeText)); Raise(nameof(Sub)); } }
    public long Bytes => _scan?.Bytes ?? Math.Max(0, _last);
    public bool HasFound => _scan is { Count: > 0 };
    public bool Scanned => _scan != null;
    public string SizeText => _scan == null && _last > 0 ? CleanScan.Format(_last) : _busy ? "…" : _scan == null ? "" : _left > 0 ? "In use" : _scan.Count == 0 ? "Clean" : _scan.Bytes > 0 ? CleanScan.Format(_scan.Bytes) : Words.Count(_scan.Count, "item");

    /// <summary>The line under the name: what the scan found.</summary>
    public string Sub => Words.Line(Found);
    string Found
    {
        get
        {
            if (_busy) return "Checking…";
            // shader caches and event logs say why they start unticked
            var note = _checked || !Rule.StartsUnticked ? null
                     : Rule.ShaderCache ? "Not ticked by default: games rebuild it and may stutter for a while"
                     : "Not ticked by default: these logs show why a PC crashed";
            if (_scan == null) return note ?? "Not scanned yet";
            if (note != null && _scan.Count > 0)
                return (_scan.Files.Count == 1 ? "1 file" : $"{_scan.Files.Count:N0} files") + (Rule.ShaderCache ? ". Not ticked by default: games rebuild it" : ". Not ticked by default: they explain crashes");
            if (_left > 0) return (_left == 1 ? "1 item is" : $"{_left:N0} items are") + " in use and couldn't be deleted";
            if (_scan.Count == 0) return "Nothing to clean";
            var parts = new List<string>();
            if (_scan.Files.Count > 0) parts.Add(_scan.Files.Count == 1 ? "1 file" : $"{_scan.Files.Count:N0} files");
            if (_scan.Registry.Count > 0) parts.Add(_scan.Registry.Count == 1 ? "1 registry item" : $"{_scan.Registry.Count:N0} registry items");
            return string.Join(", ", parts) + (CleanNotes.For(Rule.Name) is { } what ? ". " + what : "");   // what it is, where the name doesn't say
        }
    }
    public void RaiseSize() { Raise(nameof(SizeText)); Raise(nameof(Sub)); }
}

/// <summary>One program or area (Windows, Google Chrome ...) and its rules. Shown in the list on the left.</summary>
public sealed class CleanCategoryVM : Notify
{
    public string Name { get; init; } = "";
    public string Title => Name == "Developer Tools" ? "Developer tools" : Name;   // like every other name in the app
    public string Glyph { get; init; } = "";
    public int Order { get; init; }
    public List<CleanRuleVM> Rules { get; init; } = new();

    bool _sel;
    public bool Selected { get => _sel; set => Set(ref _sel, value); }

    public long Bytes => Rules.Where(r => r.Checked).Sum(r => r.Bytes);
    public bool Scanned => Rules.All(r => r.Scanned);
    public bool HasFound => Rules.Any(r => r.HasFound || r.Left > 0);
    public int Ticked => Rules.Count(r => r.Checked);

    /// <summary>The figure on the right of the list entry: the size found, or how many rules before a scan.</summary>
    public string CountText => Figure ?? (!Scanned ? Bytes > 0 ? CleanScan.Format(Bytes) : $"{Rules.Count}" : Rules.All(r => !r.HasFound) && Rules.Any(r => r.Left > 0) ? "In use" : HasFound ? (Bytes > 0 ? CleanScan.Format(Bytes) : Words.Count(Rules.Where(r => r.Checked).Sum(r => r.Scan?.Count ?? 0), "item")) : "Clean");
    /// <summary>Set for the chip that isn't a program: what it shows instead of a size.</summary>
    public string? Figure { get; init; }
    /// <summary>Everything ticked across the page, for this entry's share of it.</summary>
    public Func<long>? AllBytes { get; set; }
    /// <summary>This entry's share of the space to clean, for the ring around its icon (-1: nothing found).</summary>
    public double Share { get { var all = AllBytes?.Invoke() ?? 0; return all > 0 && Bytes > 0 ? Math.Max(0.04, (double)Bytes / all) : -1; } }
    public void Refresh() { Raise(nameof(CountText)); Raise(nameof(Share)); }
}

/// <summary>What each rule found last time (sizes only), so the page opens with figures while it checks again.</summary>
static class CleanMemory
{
    static string FilePath => System.IO.Path.Combine(Log.Dir, "cleaner-last.json");

    public static Dictionary<string, long>? Load()
    {
        try { return System.IO.File.Exists(FilePath) ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, long>>(SafeFile.Read(FilePath)) : null; }
        catch (Exception ex) { Log.Error("Last cleaner figures: " + ex.Message); return null; }
    }

    public static void Save(Dictionary<string, long> found)
    {
        try { SafeFile.Write(FilePath, System.Text.Json.JsonSerializer.Serialize(found)); }
        catch (Exception ex) { Log.Error("Last cleaner figures: " + ex.Message); }
    }
}

/// <summary>
/// The PC Cleaner page: finds which programs are on this PC, ticks every safe rule for them, scans (read only),
/// then deletes what the scan found when the user presses Clean. Programs on the left, biggest first; the chosen
/// program's rules on the right.
/// </summary>
public partial class CleanerPage : UserControl
{
    IPageHost? _host;
    List<CleanCategoryVM> _all = new();
    bool _loaded, _working, _scanned, _showEmptyGroups, _showCleanRules;
    Task? _loadTask;
    string? _sel;
    CancellationTokenSource? _cts;

    public CleanerPage() { InitializeComponent(); }

    public void Init(IPageHost host) => _host = host;
    public void FocusSearch() => Search.Focus();

    // ------------------------------------------------------------------------------------------ loading
    /// <summary>Finds the programs on this PC and their safe rules. Runs once; later calls wait for the same work.</summary>
    public Task LoadAsync() => _loadTask ??= LoadCoreAsync();

    async Task LoadCoreAsync()
    {
        Loading.Visibility = Visibility.Visible;
        try
        {
            var cats = await Task.Run(() =>
            {
                var rules = CleanRules.Bundled();
                var det = new CleanPresence();
                var found = new System.Collections.Concurrent.ConcurrentBag<CleanRule>();
                Parallel.ForEach(rules, r => { if (det.IsHere(r)) found.Add(r); });
                return found
                    .GroupBy(r => CleanRules.HeadingOf(r))
                    .OrderBy(g => g.Key.Order).ThenBy(g => g.Key.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(g => (g.Key.Name, g.Key.Order, Rules: g.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList()))
                    .ToList();
            });
            _all = cats.Select(c => new CleanCategoryVM
            {
                Name = c.Name, Order = c.Order, Glyph = GlyphFor(c.Name),
                Rules = c.Rules.Select(r => new CleanRuleVM(r)).ToList(),
            }).ToList();
            foreach (var cat in _all) cat.AllBytes = () => _all.Sum(c => c.Bytes);
            foreach (var cat in _all)
                foreach (var r in cat.Rules)
                {
                    r.Changed = () => { foreach (var c in _all) c.Refresh(); UpdateHeader(); UpdatePaneHeader(); };
                }
            var last = TrapShack.MainWindow.CheckMode ? null : await Task.Run(CleanMemory.Load);
            if (last != null)
                foreach (var r in _all.SelectMany(c => c.Rules)) if (last.TryGetValue(r.Rule.Name, out var bytes)) r.Last = bytes;
            _loaded = true;
        }
        catch (Exception ex) { Log.Error("Cleaner rules failed to load: " + ex.Message); StateLine.Text = "The cleaning rules could not be read: " + ex.Message; }
        finally { Loading.Visibility = Visibility.Collapsed; }
        Rebuild();
        UpdateHeader();
    }

    static string GlyphFor(string category) => category switch
    {
        "Windows" => "",
        "Microsoft Store" => "",
        "Multimedia" or "Spotify" or "iTunes" => "",
        "Utilities" => "",
        "Applications" or "Other applications" => "",
        "Thunderbird" => "",
        "WhatsApp" or "Discord" or "Communication" => "",
        "Games" => "",
        _ => "",   // browsers and the internet group
    };

    // ------------------------------------------------------------------------------------------ the two columns
    void Rebuild()
    {
        var q = Search.Text.Trim();
        // before a scan: the natural order; after: biggest first, programs with nothing to clean tucked away
        var ordered = _scanned
            ? _all.OrderByDescending(c => c.HasFound).ThenByDescending(c => c.Bytes).ThenBy(c => c.Order).ToList()
            : _all.OrderByDescending(c => c.Bytes).ThenBy(c => c.Order).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var main = _scanned ? ordered.Where(c => c.HasFound).ToList() : ordered;
        var empty = _scanned ? ordered.Where(c => !c.HasFound).ToList() : new List<CleanCategoryVM>();
        if (_scanned && main.Count == 0) { main = ordered; empty = new(); }   // a clean PC still lists its programs

        if (_sel == null || _all.All(c => c.Name != _sel)) _sel = main.FirstOrDefault()?.Name;
        if (_sel != null && empty.Any(c => c.Name == _sel)) _showEmptyGroups = true;
        foreach (var c in _all) c.Selected = !_onDrive && q.Length == 0 && c.Name == _sel;
        _driveChip.Selected = _onDrive;

        RailList.ItemsSource = main.Prepend(_driveChip).ToList();
        EmptyList.ItemsSource = empty;
        EmptyList.Visibility = _showEmptyGroups && empty.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyToggle.Visibility = empty.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyToggle.Content = (_showEmptyGroups ? "Hide " : "Show ") + $"{empty.Count} with nothing to clean";

        List<CleanRuleVM> rules;
        if (q.Length > 0)
        {
            rules = _all.SelectMany(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ? c.Rules
                                         : c.Rules.Where(r => r.Name.Contains(q, StringComparison.OrdinalIgnoreCase))).Distinct().ToList();
        }
        else
        {
            var cat = _all.FirstOrDefault(c => c.Name == _sel);
            rules = cat?.Rules ?? new List<CleanRuleVM>();
        }
        var hidden = 0;
        if (_scanned && !_showCleanRules && q.Length == 0)
        {
            var visible = rules.Where(r => r.HasFound || r.Left > 0 || !r.Scanned || r.IsBusy).ToList();
            hidden = rules.Count - visible.Count;
            if (visible.Count > 0) rules = visible; else hidden = 0;   // a group with nothing found still shows its rules
        }
        if (_scanned) rules = rules.OrderByDescending(r => r.Bytes).ThenByDescending(r => r.Scan?.Count ?? 0).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var most = rules.Count > 0 ? rules.Max(r => r.Bytes) : 0;
        foreach (var r in rules) r.Share = most > 0 && r.Bytes > 0 ? Math.Max(0.02, (double)r.Bytes / most) : 0;
        Rules.ItemsSource = rules;
        CleanRulesToggle.Visibility = _scanned && q.Length == 0 && (hidden > 0 || _showCleanRules) ? Visibility.Visible : Visibility.Collapsed;
        CleanRulesToggle.Content = _showCleanRules ? "Hide clean rules" : $"Show {hidden} clean rule{(hidden == 1 ? "" : "s")}";
        PaneEmpty.Visibility = rules.Count == 0 && _loaded ? Visibility.Visible : Visibility.Collapsed;
        PaneEmpty.Action = q.Length > 0 ? "Clear search" : ""; PaneEmpty.Text = q.Length > 0 ? "Nothing matches that." : "Nothing here.";
        UpdatePaneHeader();
    }

    void UpdatePaneHeader()
    {
        var q = Search.Text.Trim();
        if (q.Length > 0)
        {
            PaneTitle.Text = $"Results for “{q}”";
            PaneSub.Text = "Across every program and area";
            PaneGlyph.Glyph = "\uE721";
            TickAll.Visibility = Visibility.Collapsed;
            Chapter.Hide(ChapterBig);
            return;
        }
        var cat = _all.FirstOrDefault(c => c.Name == _sel);
        PaneGlyph.Glyph = cat?.Glyph ?? "\uE74D";
        TickAll.Visibility = cat != null ? Visibility.Visible : Visibility.Collapsed;
        if (cat == null) { PaneTitle.Text = _loaded ? "Nothing found" : ""; PaneSub.Text = ""; Chapter.Hide(ChapterBig); return; }
        Chapter.Count(ChapterBig, cat.Ticked, cat.Rules.Count, "ticked");
        PaneTitle.Text = cat.Name;
        PaneSub.Text = !cat.Scanned ? "Scan to see what can be cleaned" : cat.Bytes > 0 ? $"{CleanScan.Format(cat.Bytes)} to clean" : "Nothing to clean";
        TickAll.IsChecked = cat.Rules.All(r => r.Checked);
        TickAll.IsEnabled = !_working;
    }

    void OnRailPick(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not CleanCategoryVM c) return;
        if (c == _driveChip) { if (!_onDrive) { ShowDrive(); Fx.Appear(DriveScroll); } return; }
        if (c.Name == _sel && Search.Text.Length == 0 && !_onDrive) return;
        if (_onDrive) PickDrive(false);
        _sel = c.Name;
        if (Search.Text.Length > 0) Search.Text = "";   // re-runs Rebuild
        else Rebuild();
        PaneScroll.ScrollToTop();
        Fx.Appear(PaneScroll);
    }

    void OnToggleEmptyGroups(object sender, RoutedEventArgs e) { _showEmptyGroups = !_showEmptyGroups; Rebuild(); }
    void OnToggleCleanRules(object sender, RoutedEventArgs e) { _showCleanRules = !_showCleanRules; Rebuild(); }

    void OnTickAll(object sender, RoutedEventArgs e)
    {
        var cat = _all.FirstOrDefault(c => c.Name == _sel);
        if (cat == null || _working) return;
        var v = TickAll.IsChecked == true;
        foreach (var r in cat.Rules) r.Checked = v;
    }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_onDrive && Search.Text.Length > 0) { PickDrive(false); return; }   // it searches the cleaning rules
        Rebuild();
    }

    void OnRuleRowClick(object sender, MouseButtonEventArgs e)
    {
        if (_working || e.OriginalSource is DependencyObject d && FindParent<CheckBox>(d) != null) return;
        if (((FrameworkElement)sender).DataContext is CleanRuleVM r && r.CanEdit) r.Checked = !r.Checked;
    }

    static T? FindParent<T>(DependencyObject d) where T : DependencyObject
    {
        while (d != null)
        {
            if (d is T t) return t;
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        }
        return null;
    }

    void OnResetTicks(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        // every safe rule except the GPU shader caches and the event logs, which stay your choice
        foreach (var r in _all.SelectMany(c => c.Rules)) r.Checked = !r.Rule.StartsUnticked;
        UpdatePaneHeader();
    }

    IEnumerable<CleanRuleVM> Ticked => _all.SelectMany(c => c.Rules).Where(r => r.Checked);

    /// <summary>The result bar: the figure, the line under it and the Clean button.</summary>
    void UpdateHeader()
    {
        if (_working) return;
        var total = Ticked.Sum(r => r.Bytes);
        var found = Ticked.Where(r => r.HasFound).ToList();
        if (!_scanned)
        {
            var before = Ticked.Sum(r => r.Bytes);
            ShowSize(before > 0 ? CleanScan.Format(before) : "");
            StateRest.Text = _loaded ? "Ready to scan" : "Getting ready…";
            StateLine.Text = _loaded ? $"{_all.Count} programs and areas found on this PC. Press Scan to see how much space can be freed." + LastCleaned : "Finding the programs on this PC…";
            CleanText.Text = "Clean";
            CleanBtn.IsEnabled = false;
            return;
        }
        var programs = _all.Count(c => c.Rules.Any(r => r.Checked && r.HasFound));
        if (found.Count == 0)
        {
            ShowSize("");
            StateRest.Text = Ticked.Any(r => r.Left > 0) ? "Cleaned, except what's in use" : "This PC is already clean";
            StateLine.Text = "Nothing to clean right now. Scan again any time." + LastCleaned;
        }
        else
        {
            ShowSize(total > 0 ? CleanScan.Format(total) : Words.Count(found.Sum(r => r.Scan!.Count), "item"));
            StateRest.Text = "Ready to clean";
            StateLine.Text = $"{Words.Count(found.Sum(r => r.Scan!.Count), "item")} across {programs} program{(programs == 1 ? "" : "s")}. Close open programs first for a full clean";
        }
        CleanText.Text = total > 0 ? $"Clean {CleanScan.Format(total)}" : "Clean";
        CleanBtn.IsEnabled = found.Count > 0;
    }

    // ------------------------------------------------------------------------------------------ scan
    /// <summary>Raised after a scan or clean finishes, with the size that can still be freed.</summary>
    public event Action<long>? Measured;
    void Remember()
    {
        if (TrapShack.MainWindow.CheckMode) return;
        var found = _all.SelectMany(c => c.Rules).Where(r => r.Scanned && r.Bytes > 0).GroupBy(r => r.Rule.Name).ToDictionary(g => g.Key, g => g.First().Bytes);
        _ = Task.Run(() => CleanMemory.Save(found));
    }
    public bool Busy => _working;
    public bool Scanned => _scanned;

    async void OnScanClick(object sender, RoutedEventArgs e)
    {
        if (_working) { _cts?.Cancel(); return; }
        await ScanAsync();
    }

    /// <summary>
    /// Scans every ticked rule (reads only). Several rules are checked at the same time, so a full scan takes a few
    /// seconds. Also used quietly at startup for the Home page's figure.
    /// </summary>
    public async Task ScanAsync()
    {
        if (_working) return;
        await LoadAsync();
        if (!_loaded) return;
        // shader caches and event logs are measured even when unticked, so you can see how big they are before deciding
        var queue = _all.SelectMany(c => c.Rules).Where(r => r.Checked || r.Rule.StartsUnticked).ToList();
        if (!Ticked.Any()) { ShowSize(""); StateRest.Text = "Nothing is ticked"; StateLine.Text = "Tick at least one rule, or press “Tick the safe ones”."; return; }

        Begin("Scanning");
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        foreach (var r in _all.SelectMany(c => c.Rules)) { var was = r.Bytes; r.Scan = null; r.Last = was > 0 ? was : -1; }
        foreach (var r in queue) r.IsBusy = true;
        var done = 0;
        long total = 0;
        var shown = Ticked.Sum(r => r.Bytes);   // the last figures stay up while they are checked again
        if (shown > 0) { ShowSize(CleanScan.Format(shown)); StateRest.Text = "Checking again"; }
        try
        {
            var results = new System.Collections.Concurrent.ConcurrentDictionary<CleanRuleVM, CleanScan>();
            var progress = new Progress<(CleanRuleVM Rule, CleanScan Res)>(p =>
            {
                p.Rule.IsBusy = false; p.Rule.Scan = p.Res;
                done++; if (p.Rule.Checked) total += p.Res.Bytes;
                if (shown <= 0) { ShowSize(CleanScan.Format(total)); StateRest.Text = "Found so far"; }
                StateLine.Text = $"Checked {done} of {queue.Count}: {p.Rule.Name}";
                WorkBar.Value = (double)done / queue.Count;
                foreach (var c in _all) c.Refresh();
            });
            IProgress<(CleanRuleVM, CleanScan)> report = progress;
            await Task.Run(() => Parallel.ForEach(BiggestFirst(queue, r => Math.Max(r.Last, r.Rule.Name == "Windows Recycle Bin" ? long.MaxValue : 0)),
                new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 6) },
                r => report.Report((r, CleanerEngine.Scan(r.Rule, token)))), token);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);   // let the last reports land
            _scanned = true;
            Measured?.Invoke(Ticked.Sum(r => r.Bytes));
            Remember();
        }
        catch (OperationCanceledException)
        {
            _scanned = done > 0;
            StateLine.Text = $"Stopped after {done} of {queue.Count} rules. What was found so far can still be cleaned.";
        }
        catch (Exception ex)
        {
            Log.Error("Cleaner scan failed: " + ex);
            StateLine.Text = "The scan stopped because of an error. Nothing was deleted: " + ex.Message;
        }
        finally
        {
            foreach (var r in queue) if (r.IsBusy) { r.IsBusy = false; r.RaiseSize(); }
            if (_scanned) foreach (var r in _all.SelectMany(c => c.Rules)) if (!r.Scanned) r.Last = -1;   // only this run's figures count now
            End();
        }
    }

    /// <summary>
    /// Hands the work out one at a time, biggest first, so a long job runs beside the small ones instead of keeping
    /// some of them waiting behind it.
    /// </summary>
    static System.Collections.Concurrent.OrderablePartitioner<T> BiggestFirst<T>(IEnumerable<T> work, Func<T, long> size) =>
        System.Collections.Concurrent.Partitioner.Create(work.OrderByDescending(size).ToList(), System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering);

    // ------------------------------------------------------------------------------------------ clean
    async void OnCleanClick(object sender, RoutedEventArgs e)
    {
        if (_working || _host == null || _host.Busy) return;
        var queue = Ticked.Where(r => r.HasFound).ToList();
        if (queue.Count == 0) return;
        var files = queue.Sum(r => r.Scan!.Files.Count);
        var reg = queue.Sum(r => r.Scan!.Registry.Count);
        var bytes = queue.Sum(r => r.Bytes);
        if (!Dialogs.Confirm(_host.Win, "Clean this PC?",
                $"{Words.Count(files, "file")} ({CleanScan.Format(bytes)})" + (reg > 0 ? $" and {Words.Count(reg, "registry item")}" : "") +
                $" from {Words.Count(queue.Count, "rule")} will be deleted. Deleted files can't be brought back.\n\n" +
                (Running(queue) is { Length: > 0 } open ? $"Open right now: {open}. Close {(open.Contains(" and ") ? "them" : "it")} first for a full clean. Files in use are skipped."
                    : "Files that a running program is using are skipped."), "Clean", "Cancel"))
            return;

        Begin("Cleaning");
        TaskbarProgress.Show("clean", -1);
        var well = false;
        _host.Busy = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        int count = 0, left = 0; long freed = 0; var done = 0; var note = "";
        try
        {
            // several rules at once; a file two rules both found is deleted (and counted) once
            var claimed = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in queue) r.IsBusy = true;
            StateLine.Text = $"Cleaning {Words.Count(queue.Count, "rule")}…";
            var progress = new Progress<(CleanRuleVM R, CleanResult Res)>(p =>
            {
                count += p.Res.Count; freed += p.Res.Bytes; left += p.Res.Left; done++;
                p.R.IsBusy = false; p.R.Scan = new CleanScan { Rule = p.R.Rule }; p.R.Left = p.Res.Left;
                ShowSize(CleanScan.Format(freed));
                StateRest.Text = "Freed so far";
                StateLine.Text = $"Cleaned {done} of {queue.Count}: {p.R.Name}";
                WorkBar.Value = (double)done / queue.Count;
                if (_working) TaskbarProgress.Show("clean", WorkBar.Value);
                foreach (var cat in _all) cat.Refresh();
            });
            IProgress<(CleanRuleVM, CleanResult)> report = progress;
            var jobs = queue.Select(r => (Vm: r, Scan: r.Scan!)).ToList();
            // registry items are saved first; if that fails they stay, and only the files are cleaned
            if (reg > 0)
            {
                try { await Task.Run(() => RegBackup.CreateForCleaner(jobs.SelectMany(j => j.Scan.Registry).ToList()), token); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Error("Cleaner registry backup failed: " + ex.Message);
                    foreach (var j in jobs) j.Scan.Registry.Clear();
                    note = " Registry items were left alone because they couldn't be backed up.";
                }
            }
            await Task.Run(() => Parallel.ForEach(BiggestFirst(jobs, j => j.Scan.Files.Count), new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 3 }, j =>
            {
                report.Report((j.Vm, CleanerEngine.Clean(j.Scan, token, claimed)));
            }), token);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);   // let the last reports land
            StateLineAfter = $"Cleaned {CleanScan.Format(freed)}: {Words.Count(count, "item")} removed." + (left > 0 ? $" {left:N0} in use {(left == 1 ? "was" : "were")} skipped." : "") + note + " Scan again any time.";
            well = true;
        }
        catch (OperationCanceledException) { StateLineAfter = $"Stopped. {CleanScan.Format(freed)} freed, {Words.Count(count, "item")} removed before stopping."; }
        catch (Exception ex)
        {
            Log.Error("Cleaner clean failed: " + ex);
            StateLineAfter = "Cleaning stopped because of an error: " + ex.Message;
        }
        finally
        {
            foreach (var r in queue) if (r.IsBusy) { r.IsBusy = false; r.RaiseSize(); }
            _host.Busy = false;
            TaskbarProgress.End("clean", well);
            if (freed > 100L << 20) Journal.Add(Journal.Change, "PC Cleaner freed " + CleanScan.Format(freed));
            if (count > 0) { _host.Cfg.CleanedAt = DateTime.Now; _host.Cfg.CleanedBytes = freed; _host.Cfg.Save(); }
            End();
            StateLine.Text = StateLineAfter;
            Remember();
            Measured?.Invoke(Ticked.Sum(r => r.Bytes));
        }
    }

    string StateLineAfter = "";

    /// <summary>When the cleaner last ran and what it freed, or nothing before the first time.</summary>
    string LastCleaned => _host?.Cfg.CleanedAt is DateTime at ? $" Last cleaned {Words.Day(at)}: {CleanScan.Format(_host.Cfg.CleanedBytes)} freed." : "";

    /// <summary>The big figure with its unit beside it: "4.1 GB". An empty text hides it.</summary>
    void ShowSize(string size)
    {
        var cut = size.LastIndexOf(' ');
        StateSize.Text = cut < 0 ? size : size[..cut];
        var bytes = Ticked.Sum(r => r.Bytes);   // the meter beside it: full at 8 GB or more
        StateMeter.Level = bytes <= 0 ? 0 : Math.Clamp(bytes / (8.0 * (1L << 30)), 0.08, 1);
        StateUnit.Text = cut < 0 ? "" : size[(cut + 1)..];
    }

    static readonly (string Process, string Name, string Area)[] Known =
    {
        ("chrome", "Chrome", "Google Chrome"), ("msedge", "Edge", "Microsoft Edge"), ("brave", "Brave", "Brave"), ("firefox", "Firefox", "Firefox"),
        ("opera", "Opera", "Opera"), ("vivaldi", "Vivaldi", "Vivaldi"), ("discord", "Discord", "Discord"), ("steam", "Steam", "Steam"), ("spotify", "Spotify", "Spotify"),
    };

    /// <summary>The open programs these rules would clean, e.g. "Brave and Steam".</summary>
    static string Running(List<CleanRuleVM> queue)
    {
        var names = new List<string>();
        foreach (var (process, name, area) in Known)
        {
            if (!queue.Any(r => r.Rule.Name.StartsWith(area, StringComparison.OrdinalIgnoreCase))) continue;
            var found = System.Diagnostics.Process.GetProcessesByName(process);
            if (found.Length > 0) names.Add(name);
            foreach (var p in found) p.Dispose();
        }
        return names.Count < 2 ? string.Concat(names) : string.Join(", ", names.SkipLast(1)) + " and " + names[^1];
    }

    // ------------------------------------------------------------------------------------------ look
    void Begin(string what)
    {
        _working = true;
        foreach (var c in _all) foreach (var r in c.Rules) r.CanEdit = false;
        ScanText.Text = "Stop"; ScanIcon.Glyph = "";
        CleanBtn.IsEnabled = false; ResetBtn.IsEnabled = false; TickAll.IsEnabled = false;
        ShowSize("0 B"); StateRest.Text = what == "Scanning" ? "Found so far" : "Freed so far";
        StateLine.Text = what + "…";
        WorkBar.Value = 0; WorkBar.Visibility = Visibility.Visible;
    }

    void End()
    {
        _working = false;
        foreach (var c in _all) { foreach (var r in c.Rules) r.CanEdit = true; c.Refresh(); }
        ScanText.Text = _scanned ? "Scan again" : "Scan"; ScanIcon.Glyph = "";
        ResetBtn.IsEnabled = true;
        WorkBar.Visibility = Visibility.Collapsed;
        var line = StateLine.Text;
        UpdateHeader();
        if (line.StartsWith("Stopped") || line.StartsWith("The scan")) StateLine.Text = line;
        Rebuild();
    }
}
