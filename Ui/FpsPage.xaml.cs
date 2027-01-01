using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

public enum FpsPlace { Fix, Good, Games, Other }

/// <summary>One line of the FPS check.</summary>
public sealed class FpsRowVM : FindingRow, IFindable
{
    string IFindable.Words => $"{Title} {Line} {Means} {Steps} {Reading}";
    public override Details Details => About(Title, Reading, ButtonTip is { } tip && HasButton ? tip + "." : "");
    /// <summary>Which check it came from, and the section it belongs in.</summary>
    public string Key { get; init; } = "";
    public FpsPlace Place { get; init; }
    public required string Title { get; init; }
    public required string Glyph { get; init; }
    public string Reading { get; init; } = "";
    public Found? Found { get; init; }
    public bool Hidden { get; init; }
    /// <summary>A setting of this app it is about, for one that is a choice and no fault.</summary>
    public string Leads { get; init; } = "";
    public string Button => Found?.Do?.Label ?? (Leads.Length > 0 ? "See the setting" : "");
    /// <summary>Repairs it here (red, as on PC Health), or only leads to the place for it.</summary>
    public bool HasFix => HasButton && Button == "Fix";
    public bool HasStep => HasButton && Button != "Fix";
    public string? ButtonTip => Found?.Do?.Kind == FixKind.Games ? "Sets them to High performance, after a registry backup" : null;
    protected override bool HasMore => HasSecond;
    bool HasButton => (Found?.Do != null || Leads.Length > 0) && !Hidden;
    public string Second => Found is not { Level: FoundLevel.Note } ? "" : Hidden ? "Show again" : "Hide";
    public string SecondTip => Hidden ? "Counts this again" : "For something you chose on purpose. PC Health and the Dashboard leave it out too";
    public bool HasSecond => Second.Length > 0;
}

/// <summary>
/// The FPS check: seven places where a PC often runs slower than it could. It uses the same checks as PC Health, but shows
/// all of them with what was measured, also the ones that are fine. It only reads, except for the button that sets games to the stronger graphics card.
/// </summary>
public partial class FpsPage : UserControl, ISectionPage
{
    IPageHost? _host;
    List<FullSpeed.Check>? _checks;
    DateTime _at;
    bool _checking;

    /// <summary>The number to fix may have changed: the tab and the Dashboard follow.</summary>
    public event Action? Counted;

    public SectionDeck Deck { get; }

    public FpsPage()
    {
        InitializeComponent();
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
        foreach (var s in new[] { SecClear, SecFix, SecGood, SecGames, SecOther }) s.Has = false;
        Deck.Keep(Search, SearchHint, NoneFound, SecClear, SecFix, SecGood, SecGames, SecOther);
    }

    public void FocusSearch() => Search.Focus();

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
        if (_host == null || _host.Busy || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not FpsRowVM row) return;
        if (row.Leads.Length > 0) { _host.GoTo("find:" + row.Leads); return; }
        if (row.Found?.Do is not { } fix) return;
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
            Dialogs.Info(host.Win, "Nothing was changed", "The games' graphics card couldn't be set. " + PlainError.Say(ex));
        }
    }

    void OnRowClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is FindingRow { CanOpen: true } row && !Work.ShowsDetails)   // the panel beside the list says it already
            row.Open = !row.Open;
    }

    async void OnHide(object sender, RoutedEventArgs e)
    {
        if (_host == null || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not FpsRowVM { Found: { } f } row) return;
        await _running;
        if (row.Hidden) _host.Cfg.HealthIgnored.RemoveAll(k => k == f.Key); else _host.Cfg.HealthIgnored.Add(f.Key);
        Remember();
        Show();
    }

    static string GlyphOf(string key) => key switch { "rebar" => "chip", "channels" => "ram", "memory" => "\uE945", "screens" => "monitor", "games" => "\uE7FC", FullSpeed.IntegrityKey => "shield", _ => "gpu" };
    /// <summary>The title of its setting.</summary>
    internal const string MemoryIntegrity = "Turn off Memory Integrity (HVCI)";

    string _looks = "";

    void Show()
    {
        Loading.Visibility = _checking && _checks == null ? Visibility.Visible : Visibility.Collapsed;
        if (_checks == null)
        {
            StateLine.Text = _checking ? "Checking this PC. It takes a few seconds and changes nothing." : "Not checked yet";
            return;
        }
        var hidden = _host!.Cfg.HealthIgnored;
        var rows = new List<FpsRowVM>();
        foreach (var c in _checks)
        {
            var fine = c.Key == "games" ? FpsPlace.Games : FpsPlace.Good;
            if (c.Result == null) rows.Add(new() { Key = c.Key, Title = c.Name, Line = c.Why, Glyph = GlyphOf(c.Key), Place = FpsPlace.Other, Reading = c.Reading.Length > 0 ? c.Reading : "Can't tell", Leads = c.Key == FullSpeed.IntegrityKey && c.Reading.Length > 0 ? MemoryIntegrity : "" });
            else if (c.Result.Count == 0) rows.Add(new() { Key = c.Key, Title = c.Name, Line = c.Good, Glyph = GlyphOf(c.Key), Place = fine, Reading = c.Reading });
            else foreach (var f in c.Result)
                rows.Add(new()
                {
                    Key = c.Key, Title = f.Title, Glyph = GlyphOf(c.Key), Found = f, Hidden = hidden.Contains(f.Key),
                    Place = f.Level == FoundLevel.Note && !hidden.Contains(f.Key) ? FpsPlace.Fix : f.Level == FoundLevel.Good ? fine : FpsPlace.Other,
                    Reading = c.Result.Count == 1 ? c.Reading : "", Line = f.Line, Means = f.Rest, Steps = f.Steps,
                });
        }
        var looks = string.Join("\n", rows.Select(r => $"{r.Title}|{r.Line}|{r.Means}|{r.Steps}|{r.Place}|{r.Reading}|{r.Hidden}|{r.Button}"));
        foreach (var (section, list, place) in new[] { (SecFix, FixList, FpsPlace.Fix), (SecGood, GoodList, FpsPlace.Good), (SecGames, GamesList, FpsPlace.Games), (SecOther, OtherList, FpsPlace.Other) })
        {
            var mine = rows.Where(r => r.Place == place).ToList();
            if (looks != _looks || list.ItemsSource == null) list.ItemsSource = mine;   // nothing new: the rows aren't made again
            section.Has = mine.Count > 0;
            section.Figure = place switch { FpsPlace.Fix => $"{mine.Count} to fix", FpsPlace.Games => "All set", _ => Words.Count(mine.Count, "check") };
        }
        int Of(FpsPlace place) => rows.Count(r => r.Place == place);
        var good = Of(FpsPlace.Good) + Of(FpsPlace.Games);
        (GoodCard.Figure, GoodCard.Level) = ($"{good} / {rows.Count}", rows.Count > 0 ? (double)good / rows.Count : -1);
        GoodCard.Says = Of(FpsPlace.Fix) > 0 ? $"{Of(FpsPlace.Fix)} worth changing" : "Nothing to change";
        SecFix.Hot = true;
        _looks = looks;
        var n = Count(_checks, hidden);
        SecClear.Has = n == 0;
        StateLine.Text = (n < 0 ? "Nothing here can be judged on this PC. " : "") + "The check only reads. Nothing changes until you press a button.";
        Deck.Fit();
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
            FullSpeed.Integrity(true, new() { "Riot Vanguard" }),
        };
        Show();
    }
}
