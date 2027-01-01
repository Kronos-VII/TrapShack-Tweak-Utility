using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Lists the Windows apps found on this PC, with a clear label on each, and removes the ones the user picks.</summary>
public partial class DebloatAppsPage : UserControl, ISectionPage
{
    IPageHost? _host;
    readonly List<WinAppVM> _all = new();
    bool _working, _loaded, _building;
    DateTime _lastScan = DateTime.MinValue;

    public DebloatAppsPage()
    {
        InitializeComponent();
        foreach (var (name, glyph, about, _) in Groups) _sections.Add(new(name, new(), glyph, about));
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
    }

    public SectionDeck Deck { get; }

    public void Init(IPageHost host)
    {
        _host = host;
        // back from the Store: the app you just got moves out of the removed ones
        host.Win.Activated += (_, _) => { if (_fromStore && IsVisible) _ = LoadAsync(force: true); };
        ThemeMode.Changed += () => { foreach (var a in _all.Concat(_gone)) a.Recolour(); };
    }

    bool _fromStore;
    List<WinAppVM> _gone = new();

    static List<WinAppVM> ReadGone() => RemovedApps.List().Select(d => new WinAppVM(d) { Removed = true }).ToList();

    void OnGetBack(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not WinAppVM a || _host == null || _working) return;
        if (RemovedApps.OpenStore(a.Def) is { } problem) { Dialogs.Info(_host.Win, "Couldn't open the Store", problem); return; }
        _fromStore = true;
        _host.AppComesBack(a.Def.Appx.Split('|'));
    }

    /// <summary>Counts for the Home page and the menu.</summary>
    public int Found => _all.Count(a => !a.Removed);

    public void FocusSearch() => Search.Focus();

    /// <summary>Opens an app's section with its row in view and lit for a moment.</summary>
    public void PointAt(string name)
    {
        if (Search.Text.Length > 0) Search.Text = "";
        if (_all.FirstOrDefault(a => !a.Removed && a.Name == name) is { } app) SectionDeck.Mark(Deck.GoTo(SectionOf(app.Def), app));
    }

    /// <summary>The Windows apps found on this PC that can be removed.</summary>
    public IEnumerable<WinAppDef> Installed => _all.Where(a => !a.Removed && a.Def.Tier != RemoveTier.Protected).Select(a => a.Def).ToList();

    public async Task LoadAsync(bool force = false)
    {
        if (_host == null || _working) return;
        if (!force && _loaded && (DateTime.Now - _lastScan).TotalSeconds < 60) { Refresh(); return; }
        if (!_loaded) Loading.Visibility = Visibility.Visible;
        try
        {
            if (_loaded) await Task.Run(Caches.RefreshAppx);   // the startup scan already covers the first visit
            var found = await Task.Run(() => WinAppCatalog.All.Where(d => Caches.AppxMatchesAny(d.Appx.Split('|'))).ToList());
            var gone = await Task.Run(ReadGone);
            if (!gone.Select(a => a.Def.Id).SequenceEqual(_gone.Select(a => a.Def.Id))) { _gone = gone; _ = LoadLogosAsync(_gone); }
            // an app that was already listed keeps its row, with its logo and its tick
            var before = _all.Where(a => !a.Removed).ToDictionary(a => a.Def.Id);
            _all.Clear();
            _all.AddRange(found.Select(d => before.GetValueOrDefault(d.Id) ?? new WinAppVM(d) { Changed = OnChanged }));
            _loaded = true; _lastScan = DateTime.Now;
        }
        catch (Exception ex) { Log.Error("Windows app scan failed: " + ex.Message); }
        Loading.Visibility = Visibility.Collapsed;
        Refresh();
        _ = LoadLogosAsync(_all.Where(a => a.Photo == null).ToList());
    }

    /// <summary>Reads each app's own icon from its package folder, in the background, and swaps it into the tile.</summary>
    static async Task LoadLogosAsync(List<WinAppVM> apps)
    {
        foreach (var a in apps)
        {
            // a logo shipped with TrapShack (Assets/AppLogos/<app id>.png) wins: used where the package's own icon is missing or wrong
            var own = new TileArt(a.Def.Id, a.Name);
            if (own.Photo != null) { a.Art = own; continue; }
            // an app that is also on the Apps page uses the same brand logo there (Spotify, Teams, WhatsApp ...)
            var twin = AppCatalog.All.FirstOrDefault(d => SameApp(d.Name, a.Name));
            if (twin != null)
            {
                var art = new TileArt(twin.Id, twin.Name);
                if (art.Photo != null || art.HasIcon) { a.Art = art; continue; }
            }
            var img = await Task.Run<System.Windows.Media.ImageSource?>(() =>
            {
                try
                {
                    var file = AppxLogo.Find(Caches.AppxHome(a.Def.Appx.Split('|')));
                    if (file == null) return null;
                    using var fs = System.IO.File.OpenRead(file);   // read the bytes directly: works for files inside WindowsApps too
                    var bi = new System.Windows.Media.Imaging.BitmapImage();
                    bi.BeginInit();
                    bi.StreamSource = fs;
                    bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bi.EndInit();
                    bi.Freeze();
                    return (System.Windows.Media.ImageSource)bi;
                }
                catch { return null; }
            });
            if (img != null) a.Photo = img;
        }
    }

    static bool SameApp(string catalogName, string winName)
    {
        static string N(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var c = N(catalogName); var w = N(winName);
        return c.Length > 3 && (c == w || w.StartsWith(c) || c.StartsWith(w) && w.Length > 5);
    }

    void OnChanged(WinAppVM vm) { if (_building) return; _left = new(); UpdateStats(); }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
        PageList.ScrollToTop();
    }

    void OnRowClick(object sender, MouseButtonEventArgs e)
    {
        if (_working) return;
        if (((FrameworkElement)sender).DataContext is WinAppVM vm && vm.CanSelect) vm.Selected = !vm.Selected;
    }

    void OnPickSafe(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _building = true;
        var came = WinAppCatalog.CameWithWindows();
        var (go, yours) = SafePicks(_all, came);
        foreach (var a in go) a.Selected = true;
        _building = false;
        _left = yours.Where(a => !a.Selected).Select(a => a.Name).ToList();
        UpdateStats();
    }

    /// <summary>Apps "Tick the safe ones" left alone, for the line above the list. Empty again at the next tick.</summary>
    List<string> _left = new();

    /// <summary>What "Tick the safe ones" ticks, and what it leaves alone because you may have installed it yourself.</summary>
    internal static (List<WinAppVM> Go, List<WinAppVM> Yours) SafePicks(IEnumerable<WinAppVM> all, IReadOnlyCollection<string> cameWithWindows)
    {
        var safe = all.Where(a => WinAppCatalog.IsSafePick(a.Def) && a.CanSelect).ToLookup(a => WinAppCatalog.MayBeYours(a.Def, cameWithWindows));
        return (safe[false].ToList(), safe[true].ToList());
    }

    void OnClear(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _building = true;
        foreach (var a in _all) a.Selected = false;
        _left = new();
        _building = false; UpdateStats();
    }

    // ------------------------------------------------------------------ the sections
    const string Gone = "Removed", Other = "Microsoft apps";
    /// <summary>In the order of the page. The ones that are not on every PC are only named when there is something in them.</summary>
    static readonly (string Name, string Glyph, string About, bool Always)[] Groups =
    {
        ("Windows", "start", "Apps that come with Windows itself", true),
        ("Games", "\uE7FC", "Solitaire and the Xbox apps", true),
        ("Communication", "\uE8BD", "Teams, Mail and Family Safety", true),
        ("Media", "play", "Music, films and recording", true),
        ("Office", "\uE8FD", "Outlook, OneNote and the Microsoft 365 start page", true),
        ("AI", "\uE99A", "Copilot parts and Office's AI helpers", true),
        (Other, "box", "Older apps some PCs still come with", true),
        ("Third-party apps", "\uE719", "Games and apps added as promotions", false),
        ("PC maker apps", "\uE7F8", "Tools of your PC's maker. Read each one first", false),
        (Gone, "\uE81C", "Apps you removed. Get one back any time", false),
    };
    readonly List<SectionVM> _sections = new();
    /// <summary>The groups with nothing in them, together in one section at the bottom, a row for each.</summary>
    readonly SectionVM _nothing = new("Nothing to remove", new(), "tick") { Figure = "None installed", Quiet = true };
    readonly Dictionary<string, RowNote> _empty = Groups.Where(g => g.Always).ToDictionary(g => g.Name, g => new RowNote(g.Glyph, g.Name, g.About));

    /// <summary>The section an app is in: every app is in exactly one.</summary>
    internal static string SectionOf(WinAppDef d) => d.Group != Gone && Groups.Any(g => g.Name == d.Group) ? d.Group : Other;

    /// <summary>What anyone can remove first, then what needs a look, then what most people keep, and the locked ones last.</summary>
    static int Order(WinAppDef d) => d.Tier == RemoveTier.Protected ? 3 : d.Tier == RemoveTier.Core ? 2 : WinAppCatalog.IsSafePick(d) ? 0 : 1;

    /// <summary>How many removable Windows apps are still installed, for the page's tab.</summary>
    public event Action<int>? Counted;

    void Refresh()
    {
        var q = Search.Text.Trim();
        var live = _all.Where(a => !a.Removed).ToList();
        if (_loaded) Counted?.Invoke(live.Count);
        var none = new List<object>();
        foreach (var s in _sections)
        {
            var gone = s.Title == Gone;
            var apps = gone ? _gone.OrderByDescending(a => a.CanGetBack).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList()
                : live.Where(a => SectionOf(a.Def) == s.Title).OrderBy(a => Order(a.Def)).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
            s.Figure = gone ? $"{apps.Count} removed" : $"{apps.Count} installed";
            if (apps.Count == 0 && _empty.TryGetValue(s.Title, out var note)) none.Add(note);
            var rows = apps.Where(a => a.Matches(q) || s.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList<object>();
            if (!gone) rows = WithHeads(rows);
            if (!rows.SequenceEqual(s.Items)) s.Items = rows;   // the same apps keep their rows
        }
        var shown = _sections.Where(s => s.Items.Count > 0).ToList();
        // a search finds an empty group by its name too, and says there is nothing in it
        if (q.Length > 0 && !_nothing.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
            none.RemoveAll(n => q.Length < 3 || !((RowNote)n).Title.Contains(q, StringComparison.OrdinalIgnoreCase));
        if (_loaded && none.Count > 0)
        {
            if (!none.SequenceEqual(_nothing.Items)) (_nothing.Items, _nothing.About) = (none, Words.Names(none.Cast<RowNote>().Select(n => n.Title), 7));
            shown.Add(_nothing);
        }
        if (Rows.ItemsSource is not List<SectionVM> now || !now.SequenceEqual(shown)) Rows.ItemsSource = shown;
        Empty.Visibility = shown.Count == 0 && _loaded ? Visibility.Visible : Visibility.Collapsed;
        Deck.Use("", shown, q.Length > 0);
        UpdateStats();
    }

    /// <summary>A small heading over the apps most people keep, and one over the locked ones, in place of the same words on every row.</summary>
    internal static List<object> WithHeads(List<object> apps)
    {
        var rows = new List<object>();
        foreach (var g in apps.Cast<WinAppVM>().GroupBy(a => a.Def.Tier is RemoveTier.Core or RemoveTier.Protected ? a.Def.Tier : RemoveTier.Ok))
        {
            if (g.Key != RemoveTier.Ok) rows.Add(new RowHead(g.Key == RemoveTier.Core ? "Best kept" : "Required", g.Count().ToString()));
            rows.AddRange(g);
        }
        return rows;
    }

    List<WinAppVM> Picked => _all.Where(a => a.Selected && !a.Removed).ToList();

    void UpdateStats()
    {
        var p = Picked;
        var perm = p.Count(a => a.Def.Tier == RemoveTier.Perm);
        var warn = p.Count(a => a.HasWarning && a.Def.Tier != RemoveTier.Perm);
        ClearBtn.Visibility = p.Count > 0 && !_working ? Visibility.Visible : Visibility.Collapsed;
        BarLine.Text = _left.Count > 0 ? $"Left alone, because you may have installed {(_left.Count == 1 ? "it" : "them")} yourself: {Words.Names(_left, 4)}."
            : p.Count == 0 ? "Most of them can be put back from Removed."
            : perm > 0 || warn > 0
            ? string.Join(", ", new[]
              {
                  perm > 0 ? $"{perm} can't be reinstalled" : null,
                  warn > 0 ? $"{warn} will change how Windows works" : null,
              }.Where(x => x != null)) + ". You'll see exactly what before anything is removed."
            : "Ticked: " + Words.Names(p.Select(a => a.Name), 6) + ".";
        Chosen.Figure = p.Count.ToString();
        Chosen.Mark = p.Count == 0 ? "" : perm + warn > 0 ? "warn" : "tick";
        Chosen.Says = p.Count == 0 ? "Tick the apps you don't use. Nothing is removed until you press Remove."
            : perm > 0 ? $"{perm} can't be reinstalled from the Store" : warn > 0 ? $"{warn} will change how Windows works" : "All of them can be reinstalled";
        SafeBtn.IsEnabled = _loaded && !_working;
        RemoveBtn.Content = p.Count > 0 ? $"Remove {Words.Count(p.Count, "app")}" : "Remove apps";
        RemoveBtn.IsEnabled = !_working && p.Count > 0;
        RemoveBtn.ToolTip = p.Count == 0 ? "Tick the apps you want to remove first" : null;
    }

    /// <summary>Opens the section of removed apps; the first one when nothing was removed.</summary>
    public void ShowRemoved()
    {
        if (Search.Text.Length > 0) Search.Text = ""; else Refresh();
        Deck.GoTo(Gone);
    }

    /// <summary>Every app that can go, ticked: the longest the line beside the button gets.</summary>
    internal void ShowTickedExample()
    {
        Deck.GoTo("Windows");
        foreach (var a in _all.Where(a => !a.Locked && !a.Removed)) a.Selected = true;
    }

    /// <summary>"Tick the safe ones" on a PC with two apps of your own, for the pictures.</summary>
    internal void ShowSafeExample()
    {
        Deck.GoTo("Windows");
        _building = true;
        foreach (var a in SafePicks(_all, Array.Empty<string>()).Go) a.Selected = true;
        _building = false;
        _left = new() { "PC Manager", "Spotify" };
        UpdateStats();
    }

    /// <summary>Made-up removed apps for the pictures of this page.</summary>
    internal void ShowRemovedExample()
    {
        _gone = WinAppCatalog.All.Where(d => d.Name is "Calculator" or "Clipchamp" or "MSN Weather" or "Paint" or "Sticky Notes" or "Solitaire Collection" or "Maps" or "LinkedIn").Select(d => new WinAppVM(d) { Removed = true }).ToList();
        _ = LoadLogosAsync(_gone);
        ShowRemoved();
    }

    /// <summary>The question for a single app: what it is, what goes with it, and whether it can come back.</summary>
    internal static (string Title, string Message) OneApp(WinAppVM a)
    {
        var loss = WinAppCatalog.LossOf(a.Def);
        var back = a.Def.Tier == RemoveTier.Perm ? "It can't be brought back: the Microsoft Store no longer offers it, and a restore point doesn't bring it back either."
            : a.HasWarning || a.Def.Tier == RemoveTier.Core ? "You can get it back from the Microsoft Store. A restore point doesn't bring it back."
            : "You can get it back here later, under Removed.";
        return ($"Remove {a.Name}?", string.Join("\n\n", new[] { a.Desc, loss ?? "", back }.Where(s => s.Length > 0)));
    }

    async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy) return;
        var queue = Picked;
        if (queue.Count == 0 || AskRemove(queue) is not { } chosen) return;
        _building = true;
        foreach (var a in queue.Except(chosen)) a.Selected = false;
        _building = false;
        await RemoveAsync(chosen);
    }

    /// <summary>Asks before these apps go, and gives back the ones that may. Null: none of them.</summary>
    internal List<WinAppVM>? AskRemove(List<WinAppVM> queue)
    {
        if (_host == null) return null;
        // spell out every consequence before anything is removed; several are listed, and any of them can still be left out
        if (queue.Count == 1)
        {
            if (!Dialogs.Confirm(_host.Win, OneApp(queue[0]).Title, OneApp(queue[0]).Message, "Remove", "Cancel")) return null;
            return queue;
        }
        var ask = AppPicks.Window(queue);
        return Dialogs.Choose(_host.Win, ask) && ask.Chosen<WinAppVM>() is { Count: > 0 } chosen ? chosen : null;
    }

    /// <summary>The apps anyone can remove without missing something, and that the Store can put back.</summary>
    internal List<WinAppVM> SafeToRemove => _all.Where(IsSafe).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();

    internal static bool IsSafe(WinAppVM a) => !a.Removed && !a.Locked && !a.HasWarning && a.Def.Tier == RemoveTier.Ok && WinAppCatalog.IsSafePick(a.Def);

    /// <summary>Removes these apps one after another, with the progress at the bottom of the window. Whoever calls it has asked first.</summary>
    internal async Task RemoveAsync(List<WinAppVM> queue)
    {
        if (_host == null || _working || _host.Busy || queue.Count == 0) return;
        _working = true; _host.Busy = true;
        foreach (var a in queue) { a.Busy = true; }
        UpdateStats();

        var dock = _host.Dock;
        dock.Begin(queue.Count == 1 ? $"Removing {queue[0].Name}" : $"Removing {queue.Count} apps",
            queue.Select(a => (a.Name, a.Def.Appx.Split('|')[0])).ToList(), true);

        int ok = 0, bad = 0, left = 0;
        string? why = null;
        var kept = new List<string>();
        AppxRemover? remover = null;
        try
        {
            if (queue.Count > 1) remover = await Task.Run(() => AppxRemover.Start());
            for (var i = 0; i < queue.Count; i++)
            {
                var a = queue[i];
                if (dock.CancelRequested) { a.Busy = false; left++; continue; }   // still ticked
                dock.StartStep(i, a.Name);
                var removed = await Task.Run(() =>
                {
                    try
                    {
                        new AppxAction(a.Def.Appx.Split('|')).Apply(remover);
                        return !Caches.AppxMatchesAny(a.Def.Appx.Split('|'));
                    }
                    catch (Exception ex) { Log.Error("Removing " + a.Name + " failed: " + ex.Message); why ??= a.Name + ": " + ex.Message; return false; }
                });
                a.Busy = false;
                if (removed) { ok++; a.Removed = true; dock.EndStep(i); }
                else { bad++; kept.Add(a.Name); dock.EndStep(i); }
            }
        }
        finally
        {
            if (remover != null) _ = Task.Run(remover.Dispose);
            foreach (var a in queue) a.Busy = false; _working = false; _host.Busy = false;
        }

        var off = queue.Where(a => a.Removed).Select(a => a.Name).ToList();
        if (off.Count > 0) Journal.Add(Journal.Change, off.Count == 1 ? off[0] + " removed" : $"{off.Count} Windows apps removed", off.Count == 1 ? null : string.Join(", ", off));
        var note = (queue.Count == 1 && ok == 1 ? $"{off[0]} is removed." : $"{ok} of {Words.Count(queue.Count, "app")} removed.") + (bad > 0 ? $" Still installed: {Words.Names(kept, 5)}. {why ?? "Windows still lists " + (bad == 1 ? "it." : "them.")}" : "") +
                   (left > 0 ? $" {left} not started, and still ticked." : "");
        if (ok > 0) { _gone = await Task.Run(ReadGone); _ = LoadLogosAsync(_gone); }
        dock.Finish(left > 0 ? "Stopped" : bad == 0 ? "Removed" : ok > 0 ? $"{ok} of {queue.Count} apps removed" : queue.Count == 1 ? "Couldn't remove " + queue[0].Name : "None of the apps could be removed", note, ok, bad, bad == 0 && left == 0);
        Refresh();
        if (ok > 0) _host.SuggestRestart("Restart to finish removing " + Words.Names(off) + ".");
    }

}
