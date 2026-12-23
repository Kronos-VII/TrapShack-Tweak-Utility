using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One line of the FPS check.</summary>
public sealed class FpsRowVM
{
    public required string Title { get; init; }
    public required string Sub { get; init; }
    public required string Glyph { get; init; }
    public string Reading { get; init; } = "";
    public Found? Found { get; init; }
    public bool Hidden { get; init; }
    public string Button => Found?.Do?.Label ?? "";
    /// <summary>Repairs it here (red, as on PC Health), or only leads to the place for it.</summary>
    public bool HasFix => HasButton && Button == "Fix";
    public bool HasStep => HasButton && Button != "Fix";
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
        // back from Windows' own settings: look again
        host.Win.Activated += (_, _) => { if (IsVisible) _ = LoadAsync(); };
    }

    /// <summary>What is held back and not hidden; null while nothing was checked. -1: nothing here could be judged.</summary>
    public static int Count(List<FullSpeed.Check> checks, ICollection<string> hidden)
    {
        if (checks.All(c => c.Result == null || c.Result.Any(f => f.Level == FoundLevel.Unknown))) return -1;
        return checks.SelectMany(c => c.Result ?? new()).Count(f => f.Level == FoundLevel.Note && !hidden.Contains(f.Key));
    }

    public async Task LoadAsync(bool now = false)
    {
        if (_host == null || _checking) return;
        if (MainWindow.CheckMode) { ShowExample(); return; }
        if (!now && _checks != null && DateTime.Now - _at < TimeSpan.FromSeconds(20)) return;
        _checking = true; CheckBtn.IsEnabled = false;
        Show();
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
        _host.Cfg.FpsAt = _at;
        _host.Cfg.Save();
        Counted?.Invoke();
    }

    async void OnCheck(object sender, RoutedEventArgs e) => await LoadAsync(true);

    async void OnFix(object sender, RoutedEventArgs e)
    {
        if (_host == null || _host.Busy || _checking || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not FpsRowVM { Found.Do: { } fix }) return;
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

    void OnHide(object sender, RoutedEventArgs e)
    {
        if (_host == null || _checking || MainWindow.CheckMode || ((FrameworkElement)sender).DataContext is not FpsRowVM { Found: { } f } row) return;
        if (row.Hidden) _host.Cfg.HealthIgnored.RemoveAll(k => k == f.Key); else _host.Cfg.HealthIgnored.Add(f.Key);
        Remember();
        Show();
    }

    static string GlyphOf(string key) => key switch { "rebar" => "chip", "channels" => "ram", "memory" => "\uE945", "screens" => "monitor", "games" => "\uE7FC", _ => "gpu" };

    void Show()
    {
        Loading.Visibility = _checking && _checks == null ? Visibility.Visible : Visibility.Collapsed;
        if (_checks == null)
        {
            PaneTitle.Text = _checking ? "Checking this PC" : "Not checked yet";
            PaneDesc.Text = "Takes a few seconds and changes nothing";
            Pill.Visibility = Visibility.Collapsed; Mark.Level = -1; Rows.ItemsSource = null;
            return;
        }
        var hidden = _host!.Cfg.HealthIgnored;
        var rows = new List<FpsRowVM>();
        foreach (var c in _checks)
        {
            if (c.Result == null) rows.Add(new() { Title = c.Name, Sub = c.Why, Glyph = GlyphOf(c.Key), Reading = c.Reading.Length > 0 ? c.Reading : "Can't tell" });
            else if (c.Result.Count == 0) rows.Add(new() { Title = c.Name, Sub = c.Good, Glyph = "tick", Reading = c.Reading });
            else foreach (var f in c.Result)
                rows.Add(new()
                {
                    Title = f.Title, Glyph = f.Level == FoundLevel.Note && !hidden.Contains(f.Key) ? "warn" : GlyphOf(c.Key), Found = f, Hidden = hidden.Contains(f.Key),
                    Reading = c.Result.Count == 1 ? c.Reading : "", Sub = string.Join(" ", new[] { f.Detail, f.Fix }.Where(x => !string.IsNullOrEmpty(x))),
                });
        }
        // what needs doing first, then the rest in its own order
        Rows.ItemsSource = rows.OrderBy(r => r.Glyph == "warn" ? 0 : 1).ToList();
        var n = Count(_checks, hidden);
        var judged = _checks.Count(c => c.Result is { } r && r.All(f => f.Level != FoundLevel.Unknown));
        var fine = _checks.Count(c => c.Result is { } r && r.All(f => f.Level != FoundLevel.Unknown && hidden.Contains(f.Key)));
        Mark.Level = judged == 0 ? -1 : (double)fine / judged;
        PaneTitle.Text = n < 0 ? "Nothing to check here" : n == 0 ? "Nothing is holding your games back" : n == 1 ? "One thing can hold your games back" : $"{Words.Number(n)} things can hold your games back";
        PaneDesc.Text = $"{fine} of {judged} checks are fine" + (judged < _checks.Count ? $", {_checks.Count - judged} can't be judged on this PC" : "");
        Pill.Visibility = n < 0 ? Visibility.Collapsed : Visibility.Visible;
        Pill.Tag = n == 0 ? "tick" : "list";
        PillText.Text = n == 0 ? "All good" : $"{n} to fix";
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
    }
}
