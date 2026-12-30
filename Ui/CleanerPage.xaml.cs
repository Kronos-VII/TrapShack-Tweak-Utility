using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One cleaning rule on the page.</summary>
public sealed class CleanRuleVM : DetailRow
{
    /// <summary>What the panel at the right says about it.</summary>
    public override Details Details => new(Name, CleanNotes.For(Rule.Name) is { } what ? char.ToUpper(what[0]) + what[1..].TrimEnd('.') + "." : "",
        new("Found", _scan == null ? "Not scanned yet" : _scan.Count == 0 ? "Nothing to clean" : string.Join(", ", new[] { _scan.Files.Count > 0 ? Words.Count(_scan.Files.Count, "file") : "", _scan.Registry.Count > 0 ? Words.Count(_scan.Registry.Count, "registry item") : "", _scan.Bytes > 0 ? CleanScan.Format(_scan.Bytes) : "" }.Where(s => s.Length > 0))),
        new("In use", _left > 0 ? "A program has some of it open. Close the program and scan again to clean the rest." : ""),
        new("Good to know", Rule.ShaderCache ? "Games build this again after it is cleaned, and may stutter for a while." : Rule.StartsUnticked ? "These logs show why a PC crashed, so they are only cleaned when you tick them." : LeftOut && !_checked ? "You left this out last time, so it isn't ticked." : "", Rule.StartsUnticked),
        new("Will it be cleaned?", _checked ? "Yes, it is ticked." : "No, it isn't ticked."));

    public CleanRuleVM(CleanRule rule) { Rule = rule; _checked = !rule.StartsUnticked; Name = Short(rule.Name, CleanRules.HeadingOf(rule).Name); }
    public CleanRule Rule { get; }
    /// <summary>Its name on the page. The section already says which program it belongs to, so that isn't said again on every row.</summary>
    public string Name { get; }
    /// <summary>With the program, for the search box, a screen reader and the line above the list.</summary>
    public string FullName => Rule.Name;

    static readonly HashSet<string> Plain = new(StringComparer.OrdinalIgnoreCase)
    {
        "apps", "backups", "browsing", "burning", "cache", "caches", "connections", "data", "detection", "devices", "extensions", "favicons", "files", "handlers", "history", "insights",
        "libraries", "logs", "permissions", "preferences", "queue", "restore", "saved", "screen", "shader", "statistics", "tabs", "threat", "web",
    };

    /// <summary>"Windows Temporary Files" under Windows is "Temporary files". Names of their own, such as Recycle Bin, keep their capitals.</summary>
    internal static string Short(string name, string section)
    {
        var from = new[] { section, "Mozilla " + section }.FirstOrDefault(s => name.StartsWith(s + " ", StringComparison.OrdinalIgnoreCase));
        if (from == null && section != "Windows") return name;
        var rest = from == null ? name : name[(from.Length + 1)..].TrimStart('-', ' ');
        if (rest.Length == 0 || !char.IsLetter(rest[0])) return name;
        var words = rest.Split(' ');
        // DRM, PDF and DirectX are written like that anywhere
        bool AsIs(string w) => w == "&" || w.Skip(1).Any(char.IsUpper);
        return words.Skip(1).All(w => AsIs(w) || Plain.Contains(w)) ? string.Join(" ", words.Select((w, n) => n == 0 || AsIs(w) ? w : w.ToLowerInvariant())) : rest;
    }
    public Action? Changed;
    /// <summary>What it cleans, at a glance: a log, the web, the graphics card's cache, or plain files.</summary>
    public string Glyph => Rule.ShaderCache ? "\uE7FC" : Has("log", "report", "dump", "history") ? "\uE81C" : Has("internet", "browser", "cookie", "web") ? "\uE774"
                         : Has("temp", "trash", "recycle") ? "\uE74D" : Rule.Registry.Count > 0 && Rule.Targets.Count == 0 ? "\uE945" : "\uE8B7";
    bool Has(params string[] words) => words.Any(w => FullName.Contains(w, StringComparison.OrdinalIgnoreCase));

    bool _checked = true, _busy, _edit = true;
    public bool Checked { get => _checked; set { if (Set(ref _checked, value)) { Raise(nameof(Sub)); Changed?.Invoke(); } } }
    public bool IsBusy { get => _busy; set { if (Set(ref _busy, value)) { Raise(nameof(SizeText)); Raise(nameof(Sub)); } } }
    public bool CanEdit { get => _edit; set => Set(ref _edit, value); }

    /// <summary>You left this one out of your last clean. It starts unticked until you tick it again, so nothing asks you to clean it.</summary>
    public bool LeftOut { get; set; }

    CleanScan? _scan;
    public CleanScan? Scan
    {
        get => _scan;
        set { _scan = value; if (value != null) _last = -1; _left = 0; Raise(nameof(SizeText)); Raise(nameof(HasFound)); Raise(nameof(Sub)); Raise(nameof(Details)); }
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
            if (LeftOut && !_checked && _scan is { Count: > 0 })
                return (_scan.Files.Count > 0 ? Words.Count(_scan.Files.Count, "file") : Words.Count(_scan.Registry.Count, "registry item")) + ". Not ticked: you left it last time";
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
    public void RaiseSize() { Raise(nameof(SizeText)); Raise(nameof(Sub)); Raise(nameof(Details)); }
}

/// <summary>One program or area (Windows, Google Chrome ...) and its rules: a section of the page.</summary>
public sealed class CleanCategoryVM : SectionVM
{
    public CleanCategoryVM(string name, int order, List<CleanRuleVM> rules, bool found = false)
        : base(name == "Developer Tools" ? "Developer tools" : name, new(), Kind(name).Glyph, Kind(name).About)
    {
        (Name, Order, Rules, Key) = (name, order, rules, name);
        _rows = rules.Cast<object>().ToList();
        if (!found) Extra = new CleanTools(this);
        Refresh();
    }

    public string Name { get; }
    public int Order { get; }
    public List<CleanRuleVM> Rules { get; }

    static (string Glyph, string About) Kind(string name) => name switch
    {
        "Windows" => ("start", "Temporary files, logs and update leftovers"),
        "Microsoft Store" => ("\uE719", "What the Store keeps from past downloads"),
        "Games" => ("\uE7FC", "Launcher caches, never your saves"),
        "Internet" => ("down", "Chat and download programs"),
        "Communication" or "WhatsApp" or "Discord" => ("\uE8BD", "Caches and logs, never your messages"),
        "Thunderbird" => ("\uE715", "Caches and logs, never your mail"),
        "Utilities" => ("gpu", "Graphics, tuning and other tools"),
        "Developer Tools" => ("\uE943", "Caches and logs from coding tools"),
        "Spotify" => ("play", "Caches and logs, never your downloaded songs"),
        "Multimedia" or "iTunes" => ("play", "Caches and logs from music, video and picture programs"),
        "Applications" or "Other applications" => ("apps", "Caches and logs from your other programs"),
        "Google Chrome" or "Microsoft Edge" or "Brave" or "Firefox" or "Mozilla Firefox" or "Opera" or "Vivaldi" => ("\uE774", "Caches and stored site data"),
        "Safari" or "Opera GX" => ("\uE774", "Caches and stored site data"),
        _ when name.EndsWith("Browser") => ("\uE774", "Caches and stored site data"),
        _ => ("apps", "Temporary files, caches and logs"),
    };

    List<object> _rows;
    public override List<object> Items => _rows ?? new();
    /// <summary>Which of its rules show, and how many are left out because nothing was found for them.</summary>
    public void Show(List<CleanRuleVM> rules, int hidden, bool all)
    {
        if (!_rows.SequenceEqual(rules)) { _rows = rules.Cast<object>().ToList(); Raise(nameof(Items)); }
        HiddenText = (all ? "Hide " : "Show ") + $"{hidden} with nothing to clean";
        HasHidden = hidden > 0;
        Raise(nameof(HiddenText)); Raise(nameof(HasHidden));
    }
    public string HiddenText { get; private set; } = "";
    public bool HasHidden { get; private set; }

    public long Bytes => Rules.Where(r => r.Checked).Sum(r => r.Bytes);
    public bool Scanned => Rules.All(r => r.Scanned);
    public bool HasFound => Rules.Any(r => r.HasFound || r.Left > 0);
    public bool AllTicked => Rules.All(r => r.Checked);
    public bool CanEdit => Rules.All(r => r.CanEdit);

    public void Refresh()
    {
        // the size of what is ticked in it; before a scan there is nothing to say yet
        Figure = Bytes > 0 ? CleanScan.Format(Bytes) : !Rules.Any(r => r.Scanned) ? ""
               : Rules.Where(r => r.Checked).Any(r => r.Left > 0) ? "In use"
               : Rules.All(r => !r.HasFound) || Rules.Any(r => r.Checked && r.Scanned) && Rules.All(r => !r.Checked || !r.HasFound) ? "Clean"   // what you left unticked doesn't count
               : Rules.Where(r => r.Checked).Sum(r => r.Scan?.Count ?? 0) is > 0 and var items ? Words.Count(items, "item") : "Nothing ticked";
        Raise(nameof(AllTicked)); Raise(nameof(CanEdit));
    }
}

/// <summary>
/// What you left out of your last clean on purpose, by name. Only ever unticks: the shader caches and event logs start
/// unticked anyway, and nothing you ticked once is ticked for you the next time.
/// </summary>
static class CleanChoices
{
    public static void Recall(IEnumerable<CleanRuleVM> rules, ICollection<string> left)
    {
        foreach (var r in rules.Where(r => !r.Rule.StartsUnticked && left.Contains(r.Rule.Name))) { r.Checked = false; r.LeftOut = true; }
    }

    /// <summary>After a clean: what was left unticked. A program that isn't on this PC right now keeps its earlier answer.</summary>
    public static List<string> After(IReadOnlyCollection<CleanRuleVM> rules, IEnumerable<string> before)
    {
        foreach (var r in rules) r.LeftOut = !r.Checked && !r.Rule.StartsUnticked;
        var here = rules.Select(r => r.Rule.Name).ToHashSet();
        return before.Where(n => !here.Contains(n)).Concat(rules.Where(r => r.LeftOut).Select(r => r.Rule.Name)).Distinct().ToList();
    }
}

/// <summary>The line on top of a program's rules.</summary>
public sealed record CleanTools(CleanCategoryVM Of);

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
/// then deletes what the scan found when the user presses Clean. Every program is a section, biggest first.
/// </summary>
public partial class CleanerPage : UserControl, ISectionPage
{
    IPageHost? _host;
    List<CleanCategoryVM> _all = new();
    bool _loaded, _working, _scanned, _showEmptyGroups;
    Task? _loadTask;
    DateTime _scanAt;
    readonly HashSet<string> _showAllRules = new();
    CancellationTokenSource? _cts;

    public SectionDeck Deck { get; }

    public CleanerPage() { InitializeComponent(); Deck = new(PageList, OpenAllBtn) { StartsClosed = true }; Work.Follow(Deck); DriveSpace.Visibility = Visibility.Collapsed; }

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
            _all = cats.Select(c => new CleanCategoryVM(c.Name, c.Order, c.Rules.Select(r => new CleanRuleVM(r)).ToList())).ToList();
            foreach (var cat in _all)
                foreach (var r in cat.Rules)
                {
                    r.Changed = () => { if (_quiet) return; cat.Refresh(); UpdateHeader(); };
                }
            if (_host != null) CleanChoices.Recall(_all.SelectMany(c => c.Rules), _host.Cfg.CleanerLeftOut);
            var last = TrapShack.MainWindow.CheckMode ? null : await Task.Run(CleanMemory.Load);
            if (last != null)
                foreach (var r in _all.SelectMany(c => c.Rules)) if (last.TryGetValue(r.Rule.Name, out var bytes)) r.Last = bytes;
            foreach (var cat in _all) cat.Refresh();
            ListDrives();
            _loaded = true;
        }
        catch (Exception ex) { Log.Error("Cleaner rules failed to load: " + ex); StateLine.Text = "The list of what can be cleaned couldn't be read. " + PlainError.Say(ex) + " Close TrapShack and open it again."; }
        finally { Loading.Visibility = Visibility.Collapsed; }
        Rebuild();
        UpdateHeader();
    }

    // ------------------------------------------------------------------------------------------ the sections
    void Rebuild()
    {
        var q = Search.Text.Trim();
        // before a scan: the natural order; after: biggest first, programs with nothing to clean tucked away
        var ordered = _scanned
            ? _all.OrderByDescending(c => c.HasFound).ThenByDescending(c => c.Bytes).ThenBy(c => c.Order).ToList()
            : _all.OrderByDescending(c => c.Bytes).ThenBy(c => c.Order).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var empty = _scanned ? ordered.Where(c => !c.HasFound).ToList() : new List<CleanCategoryVM>();
        if (empty.Count == _all.Count) empty.Clear();   // a clean PC still lists its programs

        foreach (var c in _all)
        {
            List<CleanRuleVM> rules = c.Rules;
            var hidden = 0;
            if (q.Length > 0) { if (!c.Title.Contains(q, StringComparison.OrdinalIgnoreCase)) rules = rules.Where(r => r.FullName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList(); }
            else if (_scanned)
            {
                var visible = rules.Where(r => r.HasFound || r.Left > 0 || !r.Scanned || r.IsBusy).ToList();
                hidden = visible.Count > 0 ? rules.Count - visible.Count : 0;   // a program with nothing found still shows its rules
                if (hidden > 0 && !_showAllRules.Contains(c.Name)) rules = visible;
            }
            if (_scanned) rules = rules.OrderByDescending(r => r.Bytes).ThenByDescending(r => r.Scan?.Count ?? 0).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
            c.Show(rules, hidden, _showAllRules.Contains(c.Name));
            c.Refresh();
        }

        var shown = q.Length > 0 ? ordered.Where(c => c.Items.Count > 0).ToList() : _showEmptyGroups ? ordered : ordered.Except(empty).ToList();
        if (Programs.ItemsSource is not List<CleanCategoryVM> now || !now.SequenceEqual(shown)) Programs.ItemsSource = shown;
        DriveSpace.Visibility = _loaded && (DriveSpace.Title + "\n" + DriveSpace.About).Contains(q, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        EmptyToggle.Visibility = empty.Count > 0 && q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyToggle.Content = (_showEmptyGroups ? "Hide " : "Show ") + $"{empty.Count} with nothing to clean";
        PaneEmpty.Visibility = shown.Count == 0 && q.Length > 0 && DriveSpace.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        Deck.Use("", shown.Cast<ISection>().Append(DriveSpace), q.Length > 0);
        UpdateReset();
    }

    void OnToggleEmptyGroups(object sender, RoutedEventArgs e) { _showEmptyGroups = !_showEmptyGroups; Rebuild(); }

    void OnToggleCleanRules(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not CleanTools { Of: var c }) return;
        if (!_showAllRules.Remove(c.Name)) _showAllRules.Add(c.Name);
        Rebuild();
    }

    void OnTickAll(object sender, RoutedEventArgs e) => TickAll(((FrameworkElement)sender).DataContext as CleanTools);
    void OnTickAllText(object sender, MouseButtonEventArgs e) => TickAll(((FrameworkElement)sender).DataContext as CleanTools);

    void TickAll(CleanTools? tools)
    {
        if (tools is not { Of: var c }) return;
        if (!_working) Tick(c.Rules, _ => !c.AllTicked);
        c.Refresh();
    }

    bool _quiet;
    /// <summary>Many ticks at once, counted once.</summary>
    void Tick(IEnumerable<CleanRuleVM> rules, Func<CleanRuleVM, bool> to)
    {
        var want = rules.Select(r => (r, On: to(r))).ToList();
        _quiet = true;
        try { foreach (var (r, on) in want) r.Checked = on; }
        finally { _quiet = false; }
        foreach (var c in _all) c.Refresh();
        UpdateHeader();
    }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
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
        Tick(_all.SelectMany(c => c.Rules), r => !r.Rule.StartsUnticked);
    }

    IEnumerable<CleanRuleVM> Ticked => _all.SelectMany(c => c.Rules).Where(r => r.Checked);

    /// <summary>"Tick the safe ones" is only there when it would change something.</summary>
    void UpdateReset() => ResetBtn.Visibility = _all.SelectMany(c => c.Rules).Any(r => r.Checked == r.Rule.StartsUnticked) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The figures on top and the breakdown beside the list: what is ticked, by category, the biggest first.</summary>
    void ShowFigures()
    {
        var total = Ticked.Sum(r => r.Bytes);
        StatFound.Figure = total > 0 ? CleanScan.Format(total) : _scanned ? "Nothing" : "\u2013";
        StatFound.Says = _working ? "Working\u2026" : _scanned ? $"Last scan: {_scanAt:t}" : total > 0 ? "From last time. Checking again" : "Not scanned yet";
        StatLast.Figure = _host?.Cfg.CleanedAt is DateTime at ? CleanScan.Format(_host.Cfg.CleanedBytes) : "Not yet";
        StatLast.Says = _host?.Cfg.CleanedAt is DateTime day ? $"Freed {Words.Day(day)}" : "What a clean freed shows here";
        var kinds = _all.Where(c => !_scanned || c.HasFound).ToList();
        StatKinds.Figure = _loaded ? kinds.Count.ToString() : "\u2013";
        StatKinds.Says = _scanned ? "With something to clean" : "Programs on this PC";

        var by = _all.Select(c => (c.Title, c.Bytes)).Where(c => c.Bytes > 0).OrderByDescending(c => c.Bytes).ToList();
        var lines = by.Take(by.Count > 5 ? 4 : 5).ToList();
        if (by.Count > 5) lines.Add(("Other", by.Skip(4).Sum(c => c.Bytes)));
        Breakdown.Figure = total > 0 ? CleanScan.Format(total) : "";
        Breakdown.Says = total > 0 ? "" : _scanned ? "Nothing that is ticked takes up space right now." : "Scan to see what takes up space.";
        Breakdown.Mark = total > 0 || !_scanned ? "" : "tick";
        Breakdown.Lines = total > 0 ? lines.Select(c => new ShareLine(c.Title, CleanScan.Format(c.Bytes), (double)c.Bytes / total)).ToList() : null;
    }

    /// <summary>Opens every category, so all that is ticked can be read through before cleaning.</summary>
    void OnReview(object sender, RoutedEventArgs e)
    {
        if (Search.Text.Length > 0) Search.Text = "";
        Work.Drawer = false;
        Deck.OpenAll();
        PageList.ScrollToTop();
    }

    /// <summary>The line above the list and the Clean button. The button counts everything that is ticked, in closed sections too.</summary>
    void UpdateHeader()
    {
        UpdateReset();
        ShowFigures();
        if (_working) return;
        // ticked again: it counts from now on
        if (_all.SelectMany(c => c.Rules).Where(r => r.LeftOut && r.Checked).ToList() is { Count: > 0 } back)
        {
            foreach (var r in back) { r.LeftOut = false; _host?.Cfg.CleanerLeftOut.Remove(r.Rule.Name); }
            _host?.Cfg.Save();
        }
        var total = Ticked.Sum(r => r.Bytes);
        var found = Ticked.Any(r => r.HasFound);
        CleanBtn.IsEnabled = _scanned && found;
        if (!_scanned)
        {
            StateLine.Text = _loaded ? $"{Words.Count(_all.Count, "program")} found on this PC. Press Scan to see what can be cleaned." + LastCleaned : "Finding the programs on this PC…";
            CleanBtn.Content = "Clean";
            return;
        }
        var at = $"Scanned {Words.Day(_scanAt)}.";
        StateLine.Text = found ? at + LastCleaned
            : !Ticked.Any() ? at + " Nothing is ticked."
            : Ticked.Any(r => r.Left > 0) ? at + " Only what is in use is left." + LastCleaned
            : at + " There is nothing to clean right now." + LastCleaned;
        CleanBtn.Content = total > 0 ? $"Clean {CleanScan.Format(total)}" : found ? $"Clean {Words.Count(Ticked.Sum(r => r.Scan?.Count ?? 0), "item")}" : "Nothing to clean";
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
        // shader caches, event logs and what you left last time are measured even when unticked, so you can see how big they are before deciding
        var queue = _all.SelectMany(c => c.Rules).Where(r => r.Checked || r.Rule.StartsUnticked || r.LeftOut).ToList();
        if (!Ticked.Any()) { StateLine.Text = "Nothing is ticked. Tick something first, or press Tick the safe ones."; return; }

        Begin("Scanning");
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        foreach (var r in _all.SelectMany(c => c.Rules)) { var was = r.Bytes; r.Scan = null; r.Last = was > 0 ? was : -1; }
        foreach (var r in queue) r.IsBusy = true;
        var done = 0;
        long total = 0;
        try
        {
            var results = new System.Collections.Concurrent.ConcurrentDictionary<CleanRuleVM, CleanScan>();
            var progress = new Progress<(CleanRuleVM Rule, CleanScan Res)>(p =>
            {
                p.Rule.IsBusy = false; p.Rule.Scan = p.Res;
                done++; if (p.Rule.Checked) total += p.Res.Bytes;
                // near the end: what it is still busy with, usually one big folder
                var last = queue.Count - done is > 0 and <= 3 ? queue.First(r => r.IsBusy).Rule.Name : null;
                StateLine.Text = $"Checked {done} of {queue.Count}, {CleanScan.Format(total)} found so far. " + (last != null ? "Still looking through " + last : p.Rule.Name);
                WorkBar.Value = (double)done / queue.Count;
                foreach (var c in _all) c.Refresh();
            });
            IProgress<(CleanRuleVM, CleanScan)> report = progress;
            await Task.Run(() => Parallel.ForEach(BiggestFirst(queue, r => Math.Max(r.Last, r.Rule.Name == "Windows Recycle Bin" ? long.MaxValue : 0)),
                new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 6) },
                r => report.Report((r, CleanerEngine.Scan(r.Rule, token)))), token);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);   // let the last reports land
            (_scanned, _scanAt) = (true, DateTime.Now);
            Measured?.Invoke(Ticked.Sum(r => r.Bytes));
            Remember();
        }
        catch (OperationCanceledException)
        {
            (_scanned, _scanAt) = (done > 0, DateTime.Now);
            StateLine.Text = $"Stopped after {done} of {queue.Count} rules. What was found so far can still be cleaned.";
        }
        catch (Exception ex)
        {
            Log.Error("Cleaner scan failed: " + ex);
            StateLine.Text = "The scan stopped early. " + PlainError.Say(ex) + " Nothing was deleted. Try Scan again.";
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
        if (queue.Count == 1)
        {
            var (files, bytes) = (queue[0].Scan!.Files.Count, queue[0].Bytes);
            var items = queue[0].Scan!.Registry.Count;
            var what = string.Join(" and ", new[] { files > 0 ? $"{Words.Count(files, "file")} ({CleanScan.Format(bytes)})" : "", items > 0 ? Words.Count(items, "registry item") : "" }.Where(s => s.Length > 0));
            if (!Dialogs.Confirm(_host.Win, "Clean this PC?", $"{queue[0].FullName}: {what} will be deleted. That can't be brought back.\n\n{CleanPicks.Foot(Running(queue))}", "Clean", "Cancel")) return;
        }
        else
        {
            var ask = CleanPicks.Window(_all, Running(queue));
            if (!Dialogs.Choose(_host.Win, ask)) return;
            var chosen = ask.Chosen<CleanRuleVM>().ToHashSet();
            Tick(queue.Where(r => !chosen.Contains(r)), _ => false);   // the page shows it, and the next clean leaves it out too
            queue = queue.Where(chosen.Contains).ToList();
        }
        var reg = queue.Sum(r => r.Scan!.Registry.Count);

        Begin("Cleaning");
        TaskbarProgress.Show("clean", -1);
        var well = false;
        _host.Busy = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        // counted while files go, so a program with thousands of them moves too, and Stop knows what went before it
        var meter = new CleanMeter();
        var all = Math.Max(1, queue.Sum(r => r.Scan!.Files.Count));
        var done = 0; var note = ""; var began = System.Diagnostics.Stopwatch.StartNew();
        var beat = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        beat.Tick += (_, _) =>
        {
            if (meter.Done == 0) return;
            StateLine.Text = $"Cleaned {done} of {queue.Count}, {CleanScan.Format(meter.Bytes)} freed so far. {Words.Count(meter.Count, "item")} removed";
            WorkBar.Value = Math.Min(1, (double)meter.Done / all);
            TaskbarProgress.Show("clean", WorkBar.Value);
        };
        try
        {
            // several rules at once; a file two rules both found is deleted (and counted) once
            var claimed = new System.Collections.Concurrent.ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in queue) r.IsBusy = true;
            StateLine.Text = $"Cleaning {Words.Count(queue.Count, "rule")}…";
            var progress = new Progress<(CleanRuleVM R, CleanResult Res)>(p =>
            {
                done++;
                p.R.IsBusy = false; p.R.Scan = new CleanScan { Rule = p.R.Rule }; p.R.Left = p.Res.Left;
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
            beat.Start();
            await Task.Run(() => Parallel.ForEach(BiggestFirst(jobs, j => j.Scan.Files.Count), new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = 3 }, j =>
            {
                report.Report((j.Vm, CleanerEngine.Clean(j.Scan, token, claimed, meter)));
            }), token);
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);   // let the last reports land
            var left = meter.Left;
            StateLineAfter = $"Cleaned {CleanScan.Format(meter.Bytes)}: {Words.Count(meter.Count, "item")} removed." + (left > 0 ? $" {left:N0} in use {(left == 1 ? "was" : "were")} skipped." : "") + note + " Scan again any time.";
            well = true;
        }
        catch (OperationCanceledException) { StateLineAfter = $"Stopped. {CleanScan.Format(meter.Bytes)} freed, {Words.Count(meter.Count, "item")} removed before stopping."; }
        catch (Exception ex)
        {
            Log.Error("Cleaner clean failed: " + ex);
            StateLineAfter = $"Cleaning stopped early. {PlainError.Say(ex)} {CleanScan.Format(meter.Bytes)} was freed before that. Scan again to see what is left.";
        }
        finally
        {
            beat.Stop();
            var (count, freed) = (meter.Count, meter.Bytes);
            Log.Quiet($"Cleaner: {count} items, {CleanScan.Format(freed)}, {meter.Left} in use, in {began.ElapsedMilliseconds} ms");
            foreach (var r in queue) if (r.IsBusy) { r.IsBusy = false; r.RaiseSize(); }
            _host.Busy = false;
            TaskbarProgress.End("clean", well);
            if (freed > 100L << 20) Journal.Add(Journal.Change, "PC Cleaner freed " + CleanScan.Format(freed));
            if (count > 0)
            {
                _host.Cfg.CleanedAt = DateTime.Now; _host.Cfg.CleanedBytes = freed;
                _host.Cfg.CleanerLeftOut = CleanChoices.After(_all.SelectMany(c => c.Rules).ToList(), _host.Cfg.CleanerLeftOut);
                _host.Cfg.Save();
            }
            End();
            StateLine.Text = StateLineAfter;
            Remember();
            Measured?.Invoke(Ticked.Sum(r => r.Bytes));
        }
    }

    /// <summary>Made-up finds in a few programs, for the pictures and the tests.</summary>
    internal static List<CleanCategoryVM> CheckExample()
    {
        CleanCategoryVM Of(string name, params (string Rule, int Files, double Mb)[] rules) => new(name, 0, rules.Select(x =>
        {
            var rule = CleanRules.Bundled().First(r => r.Name == x.Rule);
            var scan = new CleanScan { Rule = rule };
            for (var i = 0; i < x.Files; i++) scan.Add("example", (long)(x.Mb * (1 << 20) / x.Files));
            return new CleanRuleVM(rule) { Checked = true, Scan = scan };
        }).ToList());
        var here = CleanRules.Bundled().GroupBy(r => CleanRules.HeadingOf(r).Name).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.ShaderCache).ToList());
        var n = 0;
        return new[] { "Windows", "Google Chrome", "Discord", "Games", "Utilities" }.Where(here.ContainsKey)
            .Select(k => Of(k, here[k].Take(4).Select(r => (r.Name, 40 + 7 * ++n, 2300.0 / (n * n))).ToArray())).ToList();
    }

    string StateLineAfter = "";

    /// <summary>When the cleaner last ran and what it freed, or nothing before the first time.</summary>
    string LastCleaned => _host?.Cfg.CleanedAt is DateTime at ? $" Last cleaned {Words.Day(at)}: {CleanScan.Format(_host.Cfg.CleanedBytes)} freed." : "";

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
        ScanBtn.Content = "Stop";
        CleanBtn.IsEnabled = false; ResetBtn.IsEnabled = false;
        foreach (var c in _all) c.Refresh();
        StateLine.Text = what + "…";
        WorkBar.Value = 0; WorkBar.Visibility = Visibility.Visible;
    }

    void End()
    {
        _working = false;
        foreach (var c in _all) { foreach (var r in c.Rules) r.CanEdit = true; c.Refresh(); }
        ScanBtn.Content = _scanned ? "Scan again" : "Scan";
        ResetBtn.IsEnabled = true;
        WorkBar.Visibility = Visibility.Collapsed;
        var line = StateLine.Text;
        UpdateHeader();
        if (line.StartsWith("Stopped") || line.StartsWith("The scan")) StateLine.Text = line;
        Rebuild();
    }
}
