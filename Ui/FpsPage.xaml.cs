using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One line of the FPS check.</summary>
public sealed class FpsRowVM : FindingRow
{
    public required string Title { get; init; }
    public required string Glyph { get; init; }
    public string Reading { get; init; } = "";
    public Found? Found { get; init; }
    public bool Hidden { get; init; }
    public string Button => Found?.Do?.Label ?? "";
    /// <summary>Repairs it here (red, as on PC Health), or only leads to the place for it.</summary>
    public bool HasFix => HasButton && Button == "Fix";
    public bool HasStep => HasButton && Button != "Fix";
    public string? ButtonTip => Found?.Do?.Kind == FixKind.Games ? "Sets them to High performance, after a registry backup" : null;
    protected override bool HasMore => HasSecond;
    bool HasButton => Found?.Do != null && !Hidden;
    public string Second => Found is not { Level: FoundLevel.Note } ? "" : Hidden ? "Show again" : "Hide";
    public string SecondTip => Hidden ? "Counts this again" : "For something you chose on purpose. PC Health and the Dashboard leave it out too";
    public bool HasSecond => Second.Length > 0;
}

/// <summary>
/// The FPS check: six places where a PC often runs slower than it could. It uses the same checks as PC Health, but shows
/// all of them with what was measured, also the ones that are fine. It only reads, except for the button that sets games to the stronger graphics card.
/// </summary>
public partial class FpsPage : UserControl
{
    IPageHost? _host;
    List<FullSpeed.Check>? _checks;
    DateTime _at;
    bool _checking;

    /// <summary>The number to fix may have changed: the tab and the Dashboard follow.</summary>
    public event Action? Counted;

    public FpsPage() => InitializeComponent();

    public void Init(IPageHost host)
    {
        _host = host;
        Show();
        // back from Windows' own settings: look again, also when another page is open and the Dashboard still names something
        host.Win.Activated += (_, _) => { if (IsVisible || host.Cfg.FpsCount > 0) _ = LoadAsync(); };
    }

    /// <summary>What is held back and not hidden; null while nothing was checked. -1: nothing here could be judged.</summary>
    public static int Count(List<FullSpeed.Check> checks, ICollection<string> hidden)
    {
        if (checks.All(c => c.Result == null || c.Result.Any(f => f.Level == FoundLevel.Unknown))) return -1;
        return checks.SelectMany(c => c.Result ?? new()).Count(f => f.Level == FoundLevel.Note && !hidden.Contains(f.Key));
    }

    public Task LoadAsync(bool now = false) => _checking ? _running : _running = CheckAsync(now);

    Task _running = Task.CompletedTask;

    async Task CheckAsync(bool now)
    {
        if (_host == null) return;
        if (MainWindow.CheckMode) { ShowExample(); return; }
        if (!now && _checks != null && DateTime.Now - _at < TimeSpan.FromSeconds(20)) return;
        _checking = true; CheckBtn.IsEnabled = false;
        if (_checks == null) Show();   // otherwise the rows stay as they are: one of their buttons may be held down right now
        try { _checks = await Task.Run(FullSpeed.Checks); _at = DateTime.Now; }
        catch (Exception ex) { Log.Error("FPS check: " + ex); }
        finally { _checking = false; CheckBtn.IsEnabled = true; }
        Remember();
        Show();
    }

    void Remember()
    {
        if (_host == null || _checks == null) return;
        _host.Cfg.FpsCount = Count(_checks, _host.Cfg.HealthIgnored);
        _host.Cfg.FpsNames = _checks.Where(c => Count(new() { c }, _host.Cfg.HealthIgnored) > 0).Select(c => c.Name).ToList();
        _host.Cfg.FpsAt = _at;
        _host.Cfg.Save();
        Counted?.Invoke();
    }

    async void OnCheck(object sender, RoutedEventArgs e) => await LoadAsync(true);

    async void OnFix(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not FpsRowVM { Found.Do: { } fix }) return;
        await _running;   // clicking into the window also looks again; the click still counts
        if (_host.Busy) return;
        _at = default;   // it is checked again when you come back
        if (fix.Kind == FixKind.Page) _host.GoTo(fix.Target);
        else if (fix.Kind == FixKind.Games) { await FixGamesAsync(_host); await LoadAsync(true); }
    }

    /// <summary>Sets the games on the weaker graphics chip to the stronger one. PC Health uses it too.</summary>
    internal static async Task FixGamesAsync(IPageHost host)
    {
        try { await Task.Run(GameGpu.Fix); }
        catch (Exception ex)
        {
            Log.Error("Graphics card per game: " + ex);
            Dialogs.Info(host.Win, "Nothing was changed", "The games' graphics card couldn't be set. " + ex.Message);
        }
    }

    void OnRowClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FindingRow { CanOpen: true } row) row.Open = !row.Open;
    }

    async void OnHide(object sender, RoutedEventArgs e)
    {
        if (_host == null || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not FpsRowVM { Found: { } f } row) return;
        await _running;
        if (row.Hidden) _host.Cfg.HealthIgnored.RemoveAll(k => k == f.Key); else _host.Cfg.HealthIgnored.Add(f.Key);
        Remember();
        Show();
    }

    static string GlyphOf(string key) => key switch { "rebar" => "chip", "channels" => "ram", "memory" => "\uE945", "screens" => "monitor", "games" => "\uE7FC", _ => "gpu" };

    string _looks = "";
    List<FpsRowVM> _rows = new();

    /// <summary>What can be fixed in a panel of its own, then everything that needs nothing.</summary>
    static List<PanelGroup> Panels(List<FpsRowVM> rows)
    {
        List<object> todo = rows.Where(r => r.Glyph == "warn").Cast<object>().ToList(), rest = rows.Where(r => r.Glyph != "warn").Cast<object>().ToList();
        var panels = new List<PanelGroup>();
        if (todo.Count > 0) panels.Add(new("Holding your games back", todo.Count.ToString(), "", todo));
        if (rest.Count > 0) panels.Add(new(rows.All(r => r.Glyph is "warn" or "tick") ? "In good shape" : "Everything else", rest.Count.ToString(), "", rest));
        return panels;
    }

    void Show()
    {
        Loading.Visibility = _checking && _checks == null ? Visibility.Visible : Visibility.Collapsed;
        if (_checks == null)
        {
            PaneTitle.Text = _checking ? "Checking this PC" : "Not checked yet";
            PaneDesc.Text = Words.Line("Takes a few seconds and changes nothing");
            Pill.Visibility = Visibility.Collapsed; Mark.Level = -1; Rows.ItemsSource = null;
            return;
        }
        var hidden = _host!.Cfg.HealthIgnored;
        var rows = new List<FpsRowVM>();
        foreach (var c in _checks)
        {
            if (c.Result == null) rows.Add(new() { Title = c.Name, Line = c.Why, Glyph = GlyphOf(c.Key), Reading = c.Reading.Length > 0 ? c.Reading : "Can't tell" });
            else if (c.Result.Count == 0) rows.Add(new() { Title = c.Name, Line = c.Good, Glyph = "tick", Reading = c.Reading });
            else foreach (var f in c.Result)
                rows.Add(new()
                {
                    Title = f.Title, Glyph = f.Level == FoundLevel.Note && !hidden.Contains(f.Key) ? "warn" : GlyphOf(c.Key), Found = f, Hidden = hidden.Contains(f.Key),
                    Reading = c.Result.Count == 1 ? c.Reading : "", Line = f.Line, Means = f.Rest, Steps = f.Steps,
                });
        }
        // what needs doing first, then the rest in its own order
        rows = rows.OrderBy(r => r.Glyph == "warn" ? 0 : 1).ToList();
        var looks = string.Join("\n", rows.Select(r => $"{r.Title}|{r.Line}|{r.Means}|{r.Steps}|{r.Glyph}|{r.Reading}|{r.Hidden}|{r.Button}"));
        if (looks != _looks || Rows.ItemsSource == null) { _rows = rows; Rows.ItemsSource = Panels(rows); }   // nothing new: the rows aren't made again
        _looks = looks;
        var n = Count(_checks, hidden);
        var judged = _checks.Count(c => c.Result is { } r && r.All(f => f.Level != FoundLevel.Unknown));
        var fine = _checks.Count(c => c.Result is { } r && r.All(f => f.Level != FoundLevel.Unknown && hidden.Contains(f.Key)));
        Mark.Level = judged == 0 ? -1 : (double)fine / judged;
        PaneTitle.Text = n < 0 ? "Nothing to check here" : n == 0 ? "Nothing is holding your games back" : n == 1 ? "One thing can hold your games back" : $"{Words.Number(n)} things can hold your games back";
        PaneDesc.Text = Words.Line((n > 0 ? "Open a line to see what it costs you and how to fix it" : "Screens, memory, graphics card and Windows' settings for games")
                      + (judged < _checks.Count ? $". {_checks.Count - judged} can't be judged on this PC" : ""));
        if (n < 0) Chapter.Hide(PillText); else Chapter.Score(PillText, fine, judged, "checks fine");
    }

    /// <summary>For the pictures: made-up hardware.</summary>
    internal void ShowExample()
    {
        _checks = new()
        {
            new("rebar", "Resizable BAR", "Off", FullSpeed.Resizable(new() { new("NVIDIA GeForce RTX 5070 Ti", 256UL << 20) }, "AMD Ryzen 7 7700X", false, false)),
            new("channels", "Memory sticks", "2 sticks", new(), "", "The memory is spread over more than one stick, so games get its full bandwidth."),
            new("memory", "Memory speed", "6000 MT/s", new(), "", "It runs as fast as it was sold, or as fast as this processor likes best."),
            new("screens", "Screen refresh rate", "60 Hz", FullSpeed.Screens(new() { new("x", 2560, 1440, 60, 165) }, false)),
            new("card", "Graphics card slot", "16 of 16 lanes", new(), "", "The card gets all the data it can use."),
            new("games", "Graphics card per game", "", GameGpu.Judge(new(1, "NVIDIA GeForce RTX 5070 Ti", true), new(2, "AMD Radeon Graphics", false), new() { new("a", "Example Game", "GpuPreference=1;"), new("b", "Another Game", "GpuPreference=1;") }, false)),
        };
        Show();
        if (_rows.Count > 0) _rows[0].Open = true;   // one open, so the picture shows both
    }
}
