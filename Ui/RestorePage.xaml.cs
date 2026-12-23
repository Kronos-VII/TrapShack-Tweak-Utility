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
        foreach (var v in Views.Where(v => v.Key != Registry || _backups.Count > 0 || _view == Registry))
            _rail.Add(new RailVM { Key = v.Key, Title = v.Key, Glyph = v.Glyph, Count = (v.Key == Registry ? _backups.Count : _points.Count(p => In(v.Key, p))).ToString(), Selected = v.Key == _view });
        _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;
        Loading.Visibility = Visibility.Collapsed;
        Foot.Text = _view == Registry
            ? "TrapShack keeps the last 20 of each kind. Putting one back only changes the values it holds, and how they are now is saved first."
            : "Windows keeps restore points in a share of your drive and removes the oldest when it fills up. Deleting one can't be undone.";
        if (_view == Registry) { Points.ItemsSource = _backups; Empty.Visibility = _backups.Count == 0 ? Visibility.Visible : Visibility.Collapsed; Empty.Text = "None yet. TrapShack saves one by itself before it applies a group of settings."; return; }
        var shown = _points.Where(p => In(_view, p)).ToList();
        Points.ItemsSource = shown;
        Empty.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = !_on ? "System Restore is off, so Windows keeps no restore points. Turn it on to make one."
                   : _points.Count == 0 ? "No restore points yet. Create one before making big changes."
                   : "None of that kind.";
    }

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
        _on = on;
        Newest = points.Count > 0 && points[0].Created != DateTime.MinValue ? points[0].Created.ToLocalTime() : null;
        ListRead?.Invoke();
        Show();
        StatusTitle.Text = on ? "System Restore is on" : "System Restore is off";
        StatusLine.Text = on
            ? (points.Count > 0 ? $"Newest: {new RestoreVM(points[0]).When}. Windows also makes them before updates and driver installs." : "Windows also makes them before updates and driver installs.")
            : "Without it, Windows can't roll back a bad update, driver or change.";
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

    void OnRegFolder(object sender, RoutedEventArgs e) => CommandRunner.Open(RegBackup.Folder);

    async void OnCreate(object sender, RoutedEventArgs e)
    {
        if (_working || _host == null || _host.Busy) return;
        _working = true; _host.Busy = true; CreateBtn.IsEnabled = false;
        StatusTitle.Text = "Creating a restore point…";
        StatusLine.Text = "This usually takes under a minute.";
        var (ok, msg) = await Task.Run(() => RestorePoint.Create("TrapShack - made by hand " + DateTime.Now.ToString("d MMM HH:mm")));
        _working = false; _host.Busy = false;
        await LoadAsync();
        if (!ok) { StatusTitle.Text = "Windows didn't create it"; StatusLine.Text = msg; }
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
        StatusTitle.Text = "Turning on System Restore…";
        var (ok, msg) = await Task.Run(() => RestorePoints.Enable());
        _working = false; TurnOnBtn.IsEnabled = true;
        await LoadAsync();
        if (!ok) { StatusTitle.Text = "Windows didn't turn it on"; StatusLine.Text = msg; }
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
        RegRestoreBtn.IsEnabled = RegFolderBtn.IsEnabled = true;
        RegLine.Text = $"{_backups.Count} saved, the newest on {_backups[0].When}.";
        Show();
    }

    /// <summary>The first list again, for the pictures.</summary>
    internal void ShowAllPoints() { _view = Views[0].Key; Show(); }

    void OnOpenRestore(object sender, RoutedEventArgs e) => CommandRunner.Open("rstrui.exe");
}
