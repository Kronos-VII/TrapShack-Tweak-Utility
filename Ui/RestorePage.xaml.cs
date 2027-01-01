using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

public sealed class RestoreVM : DetailRow, IFindable
{
    public override Details Details => new(Description, Sub,
        new("Going back to it", "Windows restarts and puts its own files, drivers, programs and settings back as they were then. It can take a while."),
        new("Your files", "Documents, pictures and saves are left alone. Programs installed since then are removed."),
        new("Made by", ByTrapShack ? "TrapShack, before a change" : Kind));

    string IFindable.Words => $"{Description} {Sub}";
    public string Glyph => ByTrapShack ? "\uE81C" : Description.Contains("driver", StringComparison.OrdinalIgnoreCase) || Kind.Contains("driver", StringComparison.OrdinalIgnoreCase) ? "chip"
        : Description.Contains("update", StringComparison.OrdinalIgnoreCase) ? "update" : "\uE81C";
    public RestoreVM(RestorePointInfo p) { P = p; }
    public RestorePointInfo P { get; }
    public string Description => string.IsNullOrWhiteSpace(P.Description) ? "Restore point" : P.Description;
    public string Kind => P.Kind;
    public string When => P.Created == DateTime.MinValue ? "" : Words.Moment(P.Created.ToLocalTime());
    public string Ago
    {
        get
        {
            if (P.Created == DateTime.MinValue) return "";
            var d = DateTime.Now - P.Created.ToLocalTime();
            return d.TotalMinutes < 60 ? $"{Math.Max(1, (int)d.TotalMinutes)} min ago"
                 : d.TotalHours < 24 ? $"{(int)d.TotalHours} h ago"
                 : $"{(int)d.TotalDays} day{((int)d.TotalDays == 1 ? "" : "s")} ago";
        }
    }
    public string Sub => string.IsNullOrEmpty(When) ? Kind : $"{When}, {char.ToLowerInvariant(Kind[0]) + Kind[1..]}";
    public bool ByTrapShack => Description.Contains("TrapShack", StringComparison.OrdinalIgnoreCase);
    bool _busy;
    public bool NotBusy { get => !_busy; set { _busy = !value; Raise(); } }
}

/// <summary>One saved registry backup.</summary>
public sealed class RegBackupVM : DetailRow, IFindable
{
    public override Details Details => new(Title, Sub,
        new("Putting it back", Values > 0 ? "Only the values it holds change. How they are now is saved first, so this can be undone too." : "This file can't be read, so it can't be put back."),
        new("What is in it", Items == null ? "Open it to see every setting it holds and which would change." : About));

    string IFindable.Words => $"{Title} {Sub}";
    public RegBackupVM(RegBackupFile f, int values) { File = f; Values = values; }
    public RegBackupFile File { get; }
    public int Values { get; }
    public string Title => RegBackup.Title(File.Name);
    public string When => Words.Moment(File.Made);
    public string Sub => Values > 0 ? $"{When}, {Words.Count(Values, "registry value")}" : When + ", can't be read";
    public bool CanRestore => Values > 0;

    bool _open;
    public bool Open { get => _open; set => Set(ref _open, value); }
    string _about = "Reading the backup…";
    /// <summary>What putting it back would do, in one line.</summary>
    public string About { get => _about; private set => Set(ref _about, value); }
    const int Most = 200;
    /// <summary>What is in it; null until it is opened for the first time.</summary>
    public List<BackupItemVM>? Items { get; private set; }
    public void Fill(List<BackupItem>? found)
    {
        if (found == null) { About = "This file couldn't be read."; return; }
        var changed = found.Count(f => f.Changes);
        // the switches it moves, so "Turn off tips" with "Turns off" beside it can't be read the wrong way round
        int off = found.Count(f => f.Changes && f.Turn == BackupItem.Off), on = found.Count(f => f.Changes && f.Turn == BackupItem.On);
        var turns = off + on == 0 ? "" : off > 0 && on > 0 ? $" It switches {Words.Count(off, "setting")} off and {on} on in TrapShack." : $" It switches {Words.Count(off + on, "setting")} {(off > 0 ? "off" : "on")} in TrapShack.";
        About = (changed == 0 ? "Everything in it is as it is now, so putting it back changes nothing." : changed == found.Count ? "Putting it back changes all of these." : $"Putting it back changes {changed} of these {found.Count}. The rest already match.")
              + turns + (found.Count > Most ? $" The first {Most} are shown." : "");
        Items = found.OrderByDescending(f => f.Changes).Take(Most).Select(f => new BackupItemVM(f)).ToList();
        Raise(nameof(Items)); Raise(nameof(Details));
    }
}

/// <summary>One line of an opened registry backup.</summary>
public sealed class BackupItemVM
{
    readonly BackupItem _i;
    public BackupItemVM(BackupItem i) => _i = i;
    public string Title => _i.Title;
    public string State => _i.Changes ? _i.Turn : "Same as now";
    public bool Changes => _i.Changes;
    public string Tip => string.Join("\n", _i.Places.Take(12)) + (_i.Places.Count > 12 ? $"\n…and {_i.Places.Count - 12} more" : "");
}

/// <summary>Settings switched on together not long ago, which can still go back.</summary>
public sealed class LastChangeVM : DetailRow, IFindable
{
    public LastChangeVM(DateTime at, string title, int all, List<(string Id, string Title)> left)
    {
        // one setting goes by its own name: "Turned on: Turn off Widgets" says it twice
        (Title, Left) = (all == 1 ? left[0].Title : title, left);
        var day = Words.Day(at);
        Sub = (all == 1 ? "Turned on " + day : char.ToUpper(day[0]) + day[1..]) + (left.Count < all ? $", {left.Count} of {all} can still go back" : "");
    }
    public string Title { get; }
    public string Sub { get; }
    public List<(string Id, string Title)> Left { get; }
    public string Button => Left.Count == 1 ? "Undo" : $"Undo {Left.Count}";
    string IFindable.Words => $"{Title} {Sub} {string.Join(" ", Left.Select(l => l.Title))}";
    public override Details Details => new(Title, Sub,
        new("Going back to it", "Only these settings go back to how they were. You see the list first and can keep any of them."),
        new("Settings", "", false, Left.Select(l => l.Title).ToList()));

    /// <summary>The newest changes with something left to undo. A setting switched on twice belongs to the last time only.</summary>
    internal static List<LastChangeVM> From(IEnumerable<Journal.Entry> entries, Func<string, string?> undoable, int most = 3)
    {
        var (list, seen) = (new List<LastChangeVM>(), new HashSet<string>());
        foreach (var e in entries.Where(e => e.Ids is { Count: > 0 }).OrderByDescending(e => e.At))
        {
            var ids = e.Ids!.Distinct().ToList();
            var left = ids.Where(seen.Add).Select(id => (Id: id, Title: undoable(id))).Where(x => x.Title != null).Select(x => (x.Id, x.Title!)).ToList();
            if (left.Count > 0) list.Add(new(e.At, e.Title, ids.Count, left));
            if (list.Count == most) break;
        }
        return list;
    }
}

/// <summary>The Restore points page: see, create and delete System Restore points.</summary>
public partial class RestorePage : UserControl, ISectionPage
{
    IPageHost? _host;
    bool _working;

    public SectionDeck Deck { get; }

    public RestorePage()
    {
        InitializeComponent();
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
        foreach (var s in All) s.Has = false;
        SecBroke.Figure = "Last 30 days";
        Deck.Keep(Search, SearchHint, NoneFound, All);
    }

    Section[] All => new[] { SecLast, SecPoints, SecBackups, SecUndo, SecBroke };
    public void FocusSearch() => Search.Focus();

    List<RegBackupVM> _backups = new();
    List<RestoreVM> _points = new();
    bool _on;
    string _kind = "";   // "t": made by TrapShack, "w": made by Windows and other programs

    void OnKind(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || (string)((FrameworkElement)sender).Tag == _kind) return;
        _kind = (string)((FrameworkElement)sender).Tag;
        Show();
        Fx.Appear(Points);
    }

    void Show()
    {
        Loading.Visibility = Visibility.Collapsed;
        foreach (var s in All) s.Has = true;

        // with both kinds there, either can be looked at alone
        var both = _points.Any(p => p.ByTrapShack) && _points.Any(p => !p.ByTrapShack);
        KindBar.Visibility = both ? Visibility.Visible : Visibility.Collapsed;
        if (!both && _kind != "") { _kind = ""; KindAll.IsChecked = true; }
        Points.ItemsSource = _points.Where(p => _kind == "" || p.ByTrapShack == (_kind == "t")).ToList();
        Points.Visibility = _points.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = _points.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = _on ? "No restore points yet. Create one before making big changes." : "System Restore is off, so Windows can't roll back a bad update, driver or change.";
        EmptyBtn.Content = _on ? "Create restore point" : "Turn on System Restore";
        SecPoints.Figure = _points.Count > 0 ? Words.Count(_points.Count, "point") : _on ? "None yet" : "Off";

        Backups.ItemsSource = _backups;
        Backups.Visibility = _backups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RegRestoreBtn.Visibility = RegFolderBtn.Visibility = _backups.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RegLine.Text = _backups.Count == 0 ? "None yet. TrapShack saves one by itself before it applies a group of settings."
            : "The last 20 of each kind are kept.";
        SecBackups.Figure = _backups.Count > 0 ? Words.Count(_backups.Count, "backup") : "None yet";

        SecPoints.About = "Take Windows back to an earlier day" + (_points.Count > 0 && _points.Max(p => p.P.Created) is var last && last > DateTime.MinValue ? ". Newest " + Words.Day(last.ToLocalTime()) : "");
        SecBackups.About = "Saved before bigger changes" + (_backups.Count > 0 ? ". Newest " + Words.Day(_backups.Max(b => b.File.Made)) : "");
        LastList.ItemsSource = _last;
        SecLast.Has = _last.Count > 0;
        ShowUndo();
        ShowState();
        Deck.Fit();
    }

    string? _say;   // what is happening now, or why it failed, instead of the usual line
    void Say(string? title, string? more = null) { _say = title == null ? null : title + (string.IsNullOrEmpty(more) ? "" : ". " + more); ShowState(); }

    /// <summary>The line above the list: whether Windows makes restore points.</summary>
    void ShowState()
    {
        var drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
        StateLine.Text = _say ?? (_on ? $"System Restore is on for the {drive} drive." : "System Restore is off.");
    }

    /// <summary>How much there is to put back. With nothing to undo, the button rests.</summary>
    void ShowUndo()
    {
        var n = _example ? 42 : _host?.UndoCount ?? 0;
        SecUndo.Figure = n > 0 ? Words.Count(n, "setting") : "Nothing to undo";
        UndoAllBtn.IsEnabled = n > 0;
    }

    async void OnUndoAll(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy) return;
        await _host.UndoEverythingAsync();
        await LoadAsync();
    }

    List<LastChangeVM> _last = new();

    void ReadLast(List<Journal.Entry> entries)
    {
        if (_host == null || _example) return;
        var on = _host.AllSettings.Where(_host.CanUndo).ToDictionary(v => v.T.Id, v => v.T.Title);
        _last = LastChangeVM.From(entries, on.GetValueOrDefault);
    }

    async void OnUndoLast(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy || _working || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not LastChangeVM row) return;
        await _host.UndoAsync(row.Left.Select(l => l.Id).ToList());
        await LoadAsync();
    }

    void OnGoHistory(object sender, RoutedEventArgs e) => _host?.GoTo("health:history");
    public void Init(IPageHost host) => _host = host;

    /// <summary>When the newest restore point was made, for the status line.</summary>
    public DateTime? Newest { get; private set; }
    public event Action? ListRead;

    public async Task LoadAsync()
    {
        var read = Task.Run(() => (RestorePoints.IsEnabled(), RestorePoints.List()));   // while the backups are read
        var journal = Task.Run(Journal.Read);
        await ReadBackupsAsync();
        var (on, points) = await read;
        ReadLast(await journal);
        if (!_example) { _points = points.Select(p => new RestoreVM(p)).ToList(); _on = on; }
        _say = null;
        Newest = points.Count > 0 && points[0].Created != DateTime.MinValue ? points[0].Created.ToLocalTime() : null;
        ListRead?.Invoke();
        Show();
        TurnOnBtn.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        CreateBtn.IsEnabled = on && !_working;
    }

    // ------------------------------------------------------------------ the .reg backups made before every batch
    async Task ReadBackupsAsync()
    {
        var read = await Task.Run(() => RegBackup.List().Select(f => new RegBackupVM(f, RegBackup.Count(f.Path))).ToList());
        if (_example) return;
        _backups = read;
        RegRestoreBtn.IsEnabled = RegFolderBtn.IsEnabled = _backups.Count > 0;
    }

    async void OnRegRestore(object sender, RoutedEventArgs e)
    {
        if (_backups.FirstOrDefault() is { } newest) await RestoreAsync(newest);
    }

    async void OnRegRestoreOne(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is RegBackupVM b) await RestoreAsync(b);
    }

    async Task RestoreAsync(RegBackupVM b)
    {
        if (_working || _host == null || _host.Busy) return;
        if (!Dialogs.Confirm(_host.Win, b == _backups[0] ? "Restore the newest registry backup?" : "Restore this registry backup?",
                $"{Words.Count(b.Values, "registry value")} saved on {b.When} {(b.Values == 1 ? "goes" : "go")} back as {(b.Values == 1 ? "it was" : "they were")} then. How they are now is saved first, so you can come back.\n\n" +
                "To undo everything TrapShack changed, use \u201cPut every setting back\u201d on this page instead.", "Restore", "Cancel"))
            return;
        _working = true; _host.Busy = true; RegRestoreBtn.IsEnabled = false;
        var (ok, msg) = await Task.Run(() =>
        {
            try { RegBackup.CreateBefore(b.File.Path); }
            catch (Exception ex) { Log.Error("Backup before going back: " + ex.Message); return (false, "How things are now couldn't be saved first, so nothing was changed.\n\n" + ex.Message); }
            return RegBackup.Restore(b.File.Path);
        });
        _working = false; _host.Busy = false;
        await ReadBackupsAsync();
        Show();
        if (ok) Journal.Add(Journal.Change, "Registry backup put back", $"The one saved on {b.When}");
        await _host.PutBackDoneAsync();
        if (ok) _host.SuggestRestart("Registry backup restored. Restart to finish.");
        else Dialogs.Info(_host.Win, "Couldn't restore it", msg);
    }

    async void OnBackupClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.Handled || ((FrameworkElement)sender).DataContext is not RegBackupVM { CanRestore: true } b) return;
        b.Open = !b.Open;
        await FillAsync(b);
    }

    async void OnBackupOpen(object sender, RoutedEventArgs e) { if (((FrameworkElement)sender).DataContext is RegBackupVM b) await FillAsync(b); }

    /// <summary>Reads what is in a backup, once, when it is opened. Nothing is changed by looking.</summary>
    async Task FillAsync(RegBackupVM b)
    {
        if (!b.Open || b.Items != null || _host == null || _example) return;
        var all = _host.AllSettings.Select(v => v.T).ToList();
        b.Fill(await Task.Run(() =>
        {
            try { return RegBackup.Contents(b.File.Path, all); }
            catch (Exception ex) { Log.Error("Reading a registry backup failed: " + ex.Message); return null; }
        }));
    }

    void OnRegFolder(object sender, RoutedEventArgs e) => CommandRunner.Open(RegBackup.Folder);

    void OnEmptyAct(object sender, RoutedEventArgs e) { if (_on) OnCreate(sender, e); else OnTurnOn(sender, e); }

    async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_working || _host == null || _host.Busy) return;
        _working = true; _host.Busy = true; CreateBtn.IsEnabled = false;
        Say("Creating a restore point", "This usually takes under a minute.");
        var (ok, msg) = await Task.Run(() => RestorePoint.Create("TrapShack - made by hand " + DateTime.Now.ToString("d MMM HH:mm")));
        _working = false; _host.Busy = false;
        await LoadAsync();
        if (!ok) Say("Windows didn't create it", msg);
    }

    async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not RestoreVM vm || _host == null || _working) return;
        if (!Dialogs.Confirm(_host.Win, "Delete this restore point?",
                $"“{vm.Description}” from {vm.When} will be deleted. You won't be able to go back to it.", "Delete", "Cancel"))
            return;
        vm.NotBusy = false;
        var (ok, msg) = await Task.Run(() => RestorePoints.Delete(vm.P.Sequence));
        if (!ok) Dialogs.Info(_host.Win, "Couldn't delete it", msg);
        await LoadAsync();
    }

    async void OnTurnOn(object sender, RoutedEventArgs e)
    {
        if (_working || _host == null) return;
        _working = true; TurnOnBtn.IsEnabled = false;
        Say("Turning on System Restore");
        var (ok, msg) = await Task.Run(() => RestorePoints.Enable());
        _working = false; TurnOnBtn.IsEnabled = true;
        await LoadAsync();
        if (!ok) Say("Windows didn't turn it on", msg);
    }

    /// <summary>Opens the list of registry backups.</summary>
    public async void ShowBackups()
    {
        await ReadBackupsAsync();
        Show();
        Deck.GoTo(nameof(SecBackups));
    }

    bool _example;   // the pictures keep their made-up backups

    /// <summary>Made-up backups for the pictures of this page.</summary>
    internal void ShowBackupsExample()
    {
        var d = DateTime.Today;
        _backups = new[] { (d.AddHours(10.4), "before applying", 214), (d.AddDays(-3).AddHours(19.2), "PC Cleaner", 38), (d.AddDays(-9).AddHours(20.7), "before turning back on", 6), (d.AddDays(-24).AddHours(15), "before applying", 187) }
            .Select(b => new RegBackupVM(new("", b.Item1, b.Item2), b.Item3)).ToList();
        _example = true;
        _backups[2].Fill(new() { new("Taskbar search", true, new[] { "Example" }, "Back to Search box"), new("Fewer visual effects", true, new[] { "Example" }, BackupItem.Off), new("Don't track opened files", false, new[] { "Example" }),
                                 new("Dark mode for apps", true, new[] { "Example" }, BackupItem.Off), new("Sharper text", true, new[] { "Example" }, BackupItem.On), new("Mouse acceleration off", false, new[] { "Example" }) });
        _backups[2].Open = true;
        RegRestoreBtn.IsEnabled = RegFolderBtn.IsEnabled = true;
        Show();
        Deck.GoTo(nameof(SecBackups));
    }

    /// <summary>Made-up restore points, for the pictures.</summary>
    internal void ShowExample()
    {
        var d = DateTime.Today;
        _on = true;
        _points = new() { new(new(3, "Before TrapShack settings", d.AddHours(0.2), "Settings changed")), new(new(2, "Before a driver update", d.AddDays(-7).AddHours(18), "Driver installed")), new(new(1, "Windows Update", d.AddDays(-10).AddHours(3.3), "System change")) };
        _last = new()
        {
            new(d.AddHours(10.4), "Turned on: Turn off Widgets", 1, new() { ("a", "Turn off Widgets") }),
            new(d.AddDays(-1).AddHours(20), "TrapShack turned on 38 settings", 38, Enumerable.Range(1, 38).Select(i => ("b" + i, "Example setting " + i)).ToList()),
            new(d.AddDays(-4).AddHours(17.5), "TrapShack turned on 6 settings", 6, new() { ("c", "Turn off tips"), ("d", "Dark mode for apps") }),
        };
        ShowBackupsExample();
        Deck.CloseAll();
    }

    void OnOpenRestore(object sender, RoutedEventArgs e) => CommandRunner.Open("rstrui.exe");
}
