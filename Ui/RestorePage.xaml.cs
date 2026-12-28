using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

public sealed class RestoreVM : Notify
{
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
    public string Sub => string.IsNullOrEmpty(When) ? Kind : $"{Kind}, {When}";
    public bool ByTrapShack => Description.Contains("TrapShack", StringComparison.OrdinalIgnoreCase);
    bool _busy;
    public bool NotBusy { get => !_busy; set { _busy = !value; Raise(); } }
}

/// <summary>One saved registry backup.</summary>
public sealed class RegBackupVM : Notify
{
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
        Raise(nameof(Items));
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

/// <summary>The Restore points page: see, create and delete System Restore points.</summary>
public partial class RestorePage : UserControl
{
    IPageHost? _host;
    bool _working;

    public RestorePage() { InitializeComponent(); }

    // ------------------------------------------------------------------ what to show (the list on the left)
    static readonly (string Key, string Glyph)[] Views = { ("All restore points", "\uE81C"), ("Made by TrapShack", "\uE945"), ("Made by Windows", "\uE770"), (Registry, "\uE8B7") };
    const string Registry = "Registry backups";
    List<RegBackupVM> _backups = new();
    string _view = "All restore points";
    List<RestoreVM> _points = new();
    bool _on, _building;
    readonly List<RailVM> _rail = new();

    static bool In(string view, RestoreVM p) => view switch
    {
        "Made by TrapShack" => p.ByTrapShack,
        "Made by Windows" => !p.ByTrapShack,
        _ => true,
    };

    void Show()
    {
        _rail.Clear();
        foreach (var v in Views)
        {
            var count = v.Key == Registry ? _backups.Count : _points.Count(p => In(v.Key, p));
            if (count == 0 && v.Key != Views[0].Key && v.Key != _view) continue;   // a button that leads nowhere isn't offered
            _rail.Add(new RailVM { Key = v.Key, Title = v.Key, Glyph = v.Glyph, Count = count.ToString(), Selected = v.Key == _view });
        }
        _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;
        RailRow.Visibility = _rail.Count > 1 ? Visibility.Visible : Visibility.Collapsed;   // one button alone is nothing to choose from
        Loading.Visibility = Visibility.Collapsed;
        Foot.Text = _view == Registry
            ? "TrapShack keeps the last 20 of each kind. Putting one back only changes the values it holds, and how they are now is saved first."
            : "Windows keeps restore points in a share of your drive and removes the oldest when it fills up. Deleting one can't be undone.";
        OtherWays.Visibility = _view == Registry ? Visibility.Collapsed : Visibility.Visible;
        ShowCard();
        if (_view == Registry) { Points.ItemsSource = _backups; Empty.Visibility = _backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed; Empty.Text = "None yet. TrapShack saves one by itself before it applies a group of settings."; Empty.Action = ""; return; }
        var shown = _points.Where(p => In(_view, p)).ToList();
        Points.ItemsSource = shown;
        Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = !_on ? "System Restore is off, so Windows keeps no restore points. Turn it on to make one."
                   : _points.Count == 0 ? "No restore points yet. Create one before making big changes."
                   : "None of that kind.";
        Empty.Action = !_on ? "Turn on System Restore" : _points.Count == 0 ? "Create restore point" : "";
    }

    string? _say, _sayMore;   // what is happening now, or why it failed, instead of the usual lines
    void Say(string? title, string? more = null) { (_say, _sayMore) = (title, more); ShowCard(); }

    /// <summary>The card on top: whether Windows makes restore points, or how many registry backups there are.</summary>
    void ShowCard()
    {
        var registry = _view == Registry && _say == null;
        StatusGlyph.Glyph = registry ? "\uE8B7" : "\uEA18";
        StatusTitle.Text = _say ?? (registry ? Registry : _on ? "System Restore is on" : "System Restore is off");
        StatusLine.Text = Words.Line(_say != null ? _sayMore ?? "" : registry ? "Every registry value that was about to change, saved before each round"
            : !_on ? "Without it, Windows can't roll back a bad update, driver or change"
            : (_points.Count > 0 && _points[0].When.Length > 0 ? $"Newest: {_points[0].When}. " : "") + "Windows also makes them before updates and driver installs");
        RegFolderBtn.Visibility = registry ? Visibility.Visible : Visibility.Collapsed;
        var n = registry ? _backups.Count : _points.Count;
        Chapter.Total(CountText, n, registry ? "saved" : "restore point", registry ? "saved" : "restore points");
        CountHolder.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnGoHome(object sender, RoutedEventArgs e) => _host?.GoTo("home");
    void OnGoHistory(object sender, RoutedEventArgs e) => _host?.GoTo("health:history");

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r || r.Key == _view) return;
        _view = r.Key;
        Show();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }
    public void Init(IPageHost host) => _host = host;

    /// <summary>When the newest restore point was made, for the status line.</summary>
    public DateTime? Newest { get; private set; }
    public event Action? ListRead;

    public async Task LoadAsync()
    {
        await ReadBackupsAsync();
        var (on, points) = await Task.Run(() => (RestorePoints.IsEnabled(), RestorePoints.List()));
        _points = points.Select(p => new RestoreVM(p)).ToList();
        _on = on; _say = null;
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
        var all = _backups.Select(b => b.File).ToList();
        RegRestoreBtn.IsEnabled = RegFolderBtn.IsEnabled = all.Count > 0;
        RegLine.Text = all.Count == 0
            ? "None yet. TrapShack saves one by itself before it applies a group of settings."
            : $"Newest: {Words.Moment(all[0].Made)}. {all.Count} saved. Holds every registry value that was about to change.";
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
                "To undo everything TrapShack changed, use Restore on the Dashboard instead.", "Restore", "Cancel"))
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
        Say("Creating a restore point…", "This usually takes under a minute");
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
        Say("Turning on System Restore…");
        var (ok, msg) = await Task.Run(() => RestorePoints.Enable());
        _working = false; TurnOnBtn.IsEnabled = true;
        await LoadAsync();
        if (!ok) Say("Windows didn't turn it on", msg);
    }

    /// <summary>Opens the list of registry backups.</summary>
    public async void ShowBackups()
    {
        await ReadBackupsAsync();
        _view = Registry;
        Show();
    }

    bool _example;   // the pictures keep their made-up backups

    /// <summary>Made-up backups for the pictures of this page.</summary>
    internal void ShowBackupsExample()
    {
        var d = DateTime.Today;
        _backups = new[] { (d.AddHours(10.4), "before applying", 214), (d.AddDays(-3).AddHours(19.2), "PC Cleaner", 38), (d.AddDays(-9).AddHours(20.7), "before turning back on", 6), (d.AddDays(-24).AddHours(15), "before applying", 187) }
            .Select(b => new RegBackupVM(new("", b.Item1, b.Item2), b.Item3)).ToList();
        _view = Registry; _example = true;
        _backups[2].Fill(new() { new("Taskbar search", true, new[] { "Example" }, "Back to Search box"), new("Fewer visual effects", true, new[] { "Example" }, BackupItem.Off), new("Don't track opened files", false, new[] { "Example" }),
                                 new("Dark mode for apps", true, new[] { "Example" }, BackupItem.Off), new("Sharper text", true, new[] { "Example" }, BackupItem.On), new("Mouse acceleration off", false, new[] { "Example" }) });
        _backups[2].Open = true;
        RegRestoreBtn.IsEnabled = RegFolderBtn.IsEnabled = true;
        RegLine.Text = $"{_backups.Count} saved, the newest on {_backups[0].When}.";
        Show();
    }

    /// <summary>The first list again, for the pictures.</summary>
    internal void ShowAllPoints() { _view = Views[0].Key; Show(); }

    void OnOpenRestore(object sender, RoutedEventArgs e) => CommandRunner.Open("rstrui.exe");
}
