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
    public string When => P.Created == DateTime.MinValue ? "" : P.Created.ToLocalTime().ToString("d MMM yyyy, HH:mm");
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
    public string Sub => string.IsNullOrEmpty(When) ? Kind : $"{Kind}  ·  {When}";
    public bool ByTrapShack => Description.Contains("TrapShack", StringComparison.OrdinalIgnoreCase);
    bool _busy;
    public bool NotBusy { get => !_busy; set { _busy = !value; Raise(); } }
}

/// <summary>The Restore points page: see, create and delete System Restore points.</summary>
public partial class RestorePage : UserControl
{
    IPageHost? _host;
    bool _working;

    public RestorePage() { InitializeComponent(); }

    // ------------------------------------------------------------------ what to show (the list on the left)
    static readonly (string Key, string Glyph)[] Views = { ("All restore points", "\uE81C"), ("Made by TrapShack", "\uE945"), ("Made by Windows", "\uE770") };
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
            _rail.Add(new RailVM { Key = v.Key, Title = v.Key, Glyph = v.Glyph, Count = _points.Count(p => In(v.Key, p)).ToString(), Selected = v.Key == _view });
        _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;
        var shown = _points.Where(p => In(_view, p)).ToList();
        Points.ItemsSource = shown;
        Loading.Visibility = Visibility.Collapsed;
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
        ShowRegBackups();
        var (on, points) = await Task.Run(() => (RestorePoints.IsEnabled(), RestorePoints.List()));
        _points = points.Select(p => new RestoreVM(p)).ToList();
        _on = on;
        Newest = points.Count > 0 && points[0].Created != DateTime.MinValue ? points[0].Created.ToLocalTime() : null;
        ListRead?.Invoke();
        Show();
        StatOn.Text = on ? "On" : "Off";
        StatOn.Foreground = (System.Windows.Media.Brush)FindResource(on ? "TextBrush" : "AmberBrush");
        StatusTitle.Text = on ? "System Restore is on" : "System Restore is off";
        StatusLine.Text = on
            ? (points.Count > 0 ? $"Newest: {new RestoreVM(points[0]).When}. Windows also makes them before updates and driver installs." : "Windows also makes them before updates and driver installs.")
            : "Without it, Windows can't roll back a bad update, driver or change.";
        TurnOnBtn.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        CreateBtn.IsEnabled = on && !_working;
    }

    // ------------------------------------------------------------------ the .reg backups made before every batch
    void ShowRegBackups()
    {
        var all = RegBackup.List();
        RegRestoreBtn.IsEnabled = RegFolderBtn.IsEnabled = all.Count > 0;
        RegLine.Text = all.Count == 0
            ? "None yet. TrapShack saves one by itself before it applies a group of settings."
            : $"Newest: {all[0].Made:d MMM yyyy, HH:mm}. {all.Count} saved. Holds every registry value that was about to change.";
    }

    async void OnRegRestore(object sender, RoutedEventArgs e)
    {
        if (_working || _host == null || _host.Busy || RegBackup.List().FirstOrDefault() is not { } newest) return;
        if (!Dialogs.Confirm(_host.Win, "Restore the newest registry backup?",
                $"The registry values saved on {newest.Made:d MMM yyyy, HH:mm} go back as they were. To undo everything TrapShack changed, use Restore on the Home page instead.", "Restore", "Cancel"))
            return;
        _working = true; _host.Busy = true; RegRestoreBtn.IsEnabled = false;
        var (ok, msg) = await Task.Run(() => RegBackup.Restore(newest.Path));
        _working = false; _host.Busy = false;
        ShowRegBackups();
        _host.RecheckNow();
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

    void OnOpenRestore(object sender, RoutedEventArgs e) => CommandRunner.Open("rstrui.exe");
}
