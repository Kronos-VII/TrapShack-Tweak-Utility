using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Lists the Windows apps found on this PC, with a clear label on each, and removes the ones the user picks.</summary>
public partial class DebloatAppsPage : UserControl
{
    IPageHost? _host;
    readonly List<WinAppVM> _all = new();
    bool _working, _loaded, _building;
    DateTime _lastScan = DateTime.MinValue;

    public DebloatAppsPage() => InitializeComponent();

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
    public void Find(string name) => Search.Text = name;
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

    void OnChanged(WinAppVM vm) { if (!_building) UpdateStats(); }

    List<object> _rows = new();   // what is on show, headings included

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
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
        foreach (var a in _all) if (WinAppCatalog.IsSafePick(a.Def) && a.CanSelect) a.Selected = true;
        _building = false; UpdateStats();
    }

    void OnClear(object sender, RoutedEventArgs e)
    {
        if (_working) return;
        _building = true;
        foreach (var a in _all) a.Selected = false;
        _building = false; UpdateStats();
    }

    // ------------------------------------------------------------------ kinds of apps (the list on the left)
    static readonly (string Key, string Glyph, string Desc)[] Kinds =
    {
        ("All apps", "\uE71D", "Every removable app found on this PC"),
        ("Gaming & Xbox", "\uE7FC", "Xbox, Game Bar and games. Removing some of these stops Game Pass or game capture"),
        ("Windows & Microsoft apps", "\uE770", "Apps that came with Windows. Most can be reinstalled from the Microsoft Store"),
        ("Third-party apps", "\uE719", "Games and apps installed by Microsoft or your PC maker as promotions"),
        ("PC maker apps", "\uE7F8", "Your PC maker's tools. They can handle drivers, fans or battery: read each one first"),
        ("AI & Copilot", "\uE99A", "Copilot and Windows AI pieces. Some can't be reinstalled once removed"),
        ("Required by Windows", "\uE72E", "Windows and other apps need these, so they are locked"),
        (Gone, "\uE81C", "Apps taken off this PC. The Microsoft Store opens on the app's page, and you press Install there"),
    };

    static string KindOf(WinAppDef d) =>
        d.Tier == RemoveTier.Protected ? "Required by Windows" :
        d.Group == "AI" || d.Name.Contains("Copilot", StringComparison.OrdinalIgnoreCase) ? "AI & Copilot" :
        d.Group == "Games" || d.Appx.Contains("Xbox", StringComparison.OrdinalIgnoreCase) || d.Appx.Contains("GamingApp", StringComparison.OrdinalIgnoreCase) ? "Gaming & Xbox" :
        d.Group == "Third-party apps" ? "Third-party apps" :
        d.Group == "PC maker apps" ? "PC maker apps" : "Windows & Microsoft apps";

    const string Gone = "Removed";
    string _kind = "All apps";
    readonly List<RailVM> _rail = new();

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r) return;
        if (r.Key == _kind && Search.Text.Length == 0) return;
        _kind = r.Key;
        if (Search.Text.Length > 0) { Search.Text = ""; return; }
        Refresh();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    /// <summary>How many removable Windows apps are still installed, for the page's tab.</summary>
    public event Action<int>? Counted;

    int _shown;
    const string SafeGroup = "Safe to remove", LookGroup = "Look before you remove", CoreGroup = "Everyday apps most people keep", LockedGroup = "Required by Windows";

    static string GroupOf(WinAppDef d) => d.Tier == RemoveTier.Protected ? LockedGroup : d.Tier == RemoveTier.Core ? CoreGroup : WinAppCatalog.IsSafePick(d) ? SafeGroup : LookGroup;

    /// <summary>The apps under a heading for how safe removing them is. A label that only repeats its heading goes; the ones that say something of their own stay.</summary>
    internal static List<object> InGroups(List<WinAppVM> apps, bool group)
    {
        var groups = new[] { SafeGroup, LookGroup, CoreGroup, LockedGroup }.Select(g => (Name: g, Apps: apps.Where(a => GroupOf(a.Def) == g).ToList())).Where(g => g.Apps.Count > 0).ToList();
        if (groups.Count < 2) group = false;
        foreach (var a in apps) a.Grouped = group && GroupOf(a.Def) is CoreGroup or LockedGroup;
        return group ? groups.SelectMany(g => g.Apps.Prepend<object>(new RowHead(g.Name, g.Apps.Count.ToString()))).ToList() : apps.ToList<object>();
    }

    void Refresh()
    {
        var q = Search.Text.Trim();
        var live = _all.Where(a => !a.Removed).ToList();
        if (_loaded) Counted?.Invoke(live.Count);
        // the list on the left: only the kinds this PC has, each with how many were found
        var kinds = Kinds.Where(k => k.Key == "All apps" || k.Key == Gone && (_gone.Count > 0 || _kind == Gone) || live.Any(a => KindOf(a.Def) == k.Key)).ToList();
        if (kinds.All(k => k.Key != _kind)) _kind = "All apps";
        _rail.Clear();
        foreach (var k in kinds)
            _rail.Add(new RailVM { Key = k.Key, Title = k.Key, Glyph = k.Glyph, Count = (k.Key == "All apps" ? live.Count : k.Key == Gone ? _gone.Count : live.Count(a => KindOf(a.Def) == k.Key)).ToString(),
                                   Selected = q.Length == 0 && k.Key == _kind });
        _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;

        var removed = q.Length == 0 && _kind == Gone;
        FoundPart.Visibility = removed ? Visibility.Collapsed : Visibility.Visible;
        var tiles = removed ? _gone.OrderByDescending(a => a.CanGetBack).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList() : live.Where(a => a.Matches(q) && (q.Length > 0 || _kind == "All apps" || KindOf(a.Def) == _kind))
            .OrderBy(a => a.Def.Tier == RemoveTier.Protected ? 1 : 0).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var rows = InGroups(tiles, q.Length == 0 && !removed);
        if (!_rows.SequenceEqual(rows)) { _rows = rows; Pane.Show(Tiles, ListPart, PanelGroup.Of(rows)); }   // the same apps keep their rows
        _shown = tiles.Count;
        var kind = Kinds.First(k => k.Key == _kind);
        PaneGlyph.Glyph = q.Length > 0 ? "\uE721" : kind.Glyph;
        PaneTitle.Text = q.Length > 0 ? $"Results for \u201c{q}\u201d" : kind.Key;
        PaneDesc.Text = Words.Line(q.Length > 0 ? $"{tiles.Count} app{(tiles.Count == 1 ? "" : "s")} found" : kind.Desc);
        if (_loaded) Chapter.Total(ChapterBig, tiles.Count, "app", "apps"); else Chapter.Hide(ChapterBig);
        Empty.Visibility = tiles.Count == 0 && _loaded ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = q.Length > 0 ? "Nothing matches that." : removed ? "No app on this list was removed from this PC." : "None of the apps on this list are installed on this PC. Nothing to remove.";
        Empty.Action = q.Length > 0 ? "Clear search" : "";
        UpdateStats();
    }

    List<WinAppVM> Picked => _all.Where(a => a.Selected && !a.Removed).ToList();

    void UpdateStats()
    {
        var live = _all.Where(a => !a.Removed).ToList();
        StatFound.Text = _loaded ? Words.Count(live.Count, "app") : "Checking…";
        // the count at the end of the card already says it while every app is on show
        StatFound.Visibility = FoundLabel.Visibility = _loaded && _shown == live.Count ? Visibility.Collapsed : Visibility.Visible;
        var p = Picked;
        PickBar.Visibility = p.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PickText.Text = $"{p.Count} app{(p.Count == 1 ? "" : "s")} ticked";
        var perm = p.Count(a => a.Def.Tier == RemoveTier.Perm);
        var warn = p.Count(a => a.HasWarning && a.Def.Tier != RemoveTier.Perm);
        PickSub.Text = perm > 0 || warn > 0
            ? string.Join(", ", new[]
              {
                  perm > 0 ? $"{perm} can't be reinstalled" : null,
                  warn > 0 ? $"{warn} will change how Windows works" : null,
              }.Where(x => x != null)) + ". You'll see exactly what before anything is removed."
            : string.Join(", ", p.Take(5).Select(a => a.Name)) + (p.Count > 5 ? $" and {p.Count - 5} more" : "");
        RemoveBtn.Content = $"Remove {p.Count}";
        RemoveBtn.IsEnabled = !_working && p.Count > 0;
    }

    /// <summary>Opens the list of removed apps.</summary>
    public void ShowRemoved()
    {
        _kind = Gone;
        if (Search.Text.Length > 0) Search.Text = ""; else Refresh();
    }

    /// <summary>The first list again, for the pictures.</summary>
    internal void ShowAll() { _kind = "All apps"; Refresh(); }

    /// <summary>Every app that can go, ticked: the longest the line beside the button gets.</summary>
    internal void ShowTickedExample()
    {
        ShowAll();
        foreach (var a in _all.Where(a => !a.Locked && !a.Removed)) a.Selected = true;
    }

    /// <summary>Made-up removed apps for the pictures of this page.</summary>
    internal void ShowRemovedExample()
    {
        _gone = WinAppCatalog.All.Where(d => d.Name is "Calculator" or "Clipchamp" or "MSN Weather" or "Paint" or "Sticky Notes" or "Solitaire Collection" or "Maps" or "LinkedIn").Select(d => new WinAppVM(d) { Removed = true }).ToList();
        _ = LoadLogosAsync(_gone);
        _kind = Gone; Search.Text = "";
        Refresh();
    }

    async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy) return;
        var queue = Picked;
        if (queue.Count == 0) return;

        // spell out every consequence before anything is removed
        var perm = queue.Where(a => a.Def.Tier == RemoveTier.Perm).ToList();
        var warned = queue.Where(a => a.HasWarning && a.Def.Tier != RemoveTier.Perm).ToList();
        var core = queue.Where(a => a.Def.Tier == RemoveTier.Core && !a.HasWarning).Select(a => a.Name).ToList();
        var risky = perm.Count > 0 || warned.Count > 0 || core.Count > 0;
        var msg = $"{queue.Count} app{(queue.Count == 1 ? "" : "s")} will be removed from this PC.";
        if (perm.Count > 0)
            msg += "\n\nThese can't be brought back. The Microsoft Store no longer offers them:\n•  " +
                   string.Join("\n•  ", perm.Select(a => a.Name + (WinAppCatalog.LossOf(a.Def) is { } loss ? ": " + loss : "")));
        if (warned.Count > 0)
            msg += "\n\nWhat will stop working:\n" + string.Join("\n", warned.Select(a => $"•  {a.Name}: {a.Warning}"));
        if (core.Count > 0)
            msg += "\n\nEveryday Windows apps. You can get these back from the Microsoft Store:\n•  " + string.Join("\n•  ", core);
        msg += risky ? "\n\nA restore point doesn't bring removed apps back. Only continue if you're sure."
                     : "\n\nYou can get them back here later, under Removed.";
        if (!Dialogs.Confirm(_host.Win, risky ? "Check before removing" : "Remove these apps?", msg, risky ? "Remove anyway" : "Remove", "Cancel")) return;

        _working = true; _host.Busy = true;
        foreach (var a in queue) { a.Busy = true; }
        UpdateStats();

        var dock = _host.Dock;
        dock.Begin(queue.Count == 1 ? $"Removing {queue[0].Name}" : $"Removing {queue.Count} apps",
            queue.Select(a => (a.Name, a.Def.Appx.Split('|')[0])).ToList(), true);

        int ok = 0, bad = 0, left = 0;
        string? why = null;
        var kept = new List<string>();
        try
        {
            for (var i = 0; i < queue.Count; i++)
            {
                var a = queue[i];
                if (dock.CancelRequested) { a.Busy = false; left++; continue; }   // still ticked
                dock.StartStep(i, a.Name);
                var removed = await Task.Run(() =>
                {
                    try
                    {
                        new AppxAction(a.Def.Appx.Split('|')).Apply();
                        return !Caches.AppxMatchesAny(a.Def.Appx.Split('|'));
                    }
                    catch (Exception ex) { Log.Error("Removing " + a.Name + " failed: " + ex.Message); why ??= a.Name + ": " + ex.Message; return false; }
                });
                a.Busy = false;
                if (removed) { ok++; a.Removed = true; dock.EndStep(i); }
                else { bad++; kept.Add(a.Name); dock.EndStep(i); }
            }
        }
        finally { foreach (var a in queue) a.Busy = false; _working = false; _host.Busy = false; }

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
