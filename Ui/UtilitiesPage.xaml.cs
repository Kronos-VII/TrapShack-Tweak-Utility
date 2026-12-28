using System.Text;
using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One utility as shown on the page.</summary>
public sealed partial class UtilVM : Notify
{
    public UtilVM(UtilTool t) { Tool = t; }
    public UtilTool Tool { get; }
    public string Title => Tool.Title;
    public string Desc => Words.Line(_said ?? About);
    /// <summary>What it does, without the closing words its label on the right already says.</summary>
    string About => System.Text.RegularExpressions.Regex.Replace(Tool.Desc, @"( About)? \d+ to \d+ minutes\.$| Changes nothing\.$", "");
    public string Glyph => Tool.Glyph;
    /// <summary>The one thing to know before running it: how long it takes, that it changes nothing, or that a restart follows.</summary>
    public string Fact => System.Text.RegularExpressions.Regex.Match(Tool.Desc, @"(\d+ to \d+) minutes") is { Success: true } m ? m.Groups[1].Value + " min"
                        : Tool.Desc.Contains("hanges nothing") ? "Changes nothing" : Tool.Restart ? "Restart after" : "";
    public string FactGlyph => Fact.EndsWith("min") ? "\uE81C" : Fact == "Restart after" ? "again" : "tick";
    public bool HasFact => Fact != "" && !Tested;
    public bool OpensWindow => Tool.Steps.Length == 0 && !Tool.Builtin;
    public string ButtonText => OpensWindow ? "Open" : !Tested ? "Run" : InUse ? "In use" : "Use this one";
    public string ButtonGlyph => Tested && InUse ? "\uE73E" : OpensWindow ? "" : "";

    ToolRun? _last;
    /// <summary>When it last ran and how it went; null when it never did.</summary>
    public ToolRun? Last { get => _last; set { _last = value; Raise(nameof(LastText)); Raise(nameof(HasLast)); } }
    public string LastText => _last == null ? "" : $"{_last.How}, {Words.Day(_last.At)}";
    public bool HasLast => _last != null && !Tested;

    bool _running, _blocked;
    bool _pointed;
    /// <summary>The search brought you to this row.</summary>
    public bool PointedAt { get => _pointed; set => Set(ref _pointed, value); }
    public bool IsRunning { get => _running; set { if (Set(ref _running, value)) Raise(nameof(CanRun)); } }
    /// <summary>True while another utility is running (only one runs at a time).</summary>
    public bool Blocked { get => _blocked; set { if (Set(ref _blocked, value)) Raise(nameof(CanRun)); } }
    public bool CanRun => OpensWindow || !_blocked && !(Tested && (InUse || NoUse));
}

/// <summary>A Windows tool shortcut, as a row.</summary>
public sealed class WinToolVM
{
    public WinToolVM(WinTool t) { Tool = t; }
    public WinTool Tool { get; }
    public string Name => Tool.Name;
    public string Glyph => Tool.Glyph;
    public string Target => Tool.Target;
    public string Sub => Words.Line(Tool.Target.StartsWith("ms-settings:") || Tool.Target.EndsWith(":") ? "Opens in Settings" : "Opens " + Tool.Target);
}

public sealed class UtilSectionVM
{
    public string Name { get; init; } = "";
    public string Glyph { get; init; } = "";
    public string Blurb { get; init; } = "";
    public List<UtilVM> Tools { get; init; } = new();
}

/// <summary>The Utilities page: Windows repair and maintenance tools, run one at a time in their own window (see UtilitiesPage.Run.cs).</summary>
public partial class UtilitiesPage : UserControl
{
    IPageHost? _host;
    readonly List<UtilVM> _all = new();

    public UtilitiesPage()
    {
        InitializeComponent();
    }

    public void Init(IPageHost host, bool isLaptop)
    {
        _host = host;
        var sections = new List<UtilSectionVM>();
        foreach (var (name, glyph, blurb) in UtilityCatalog.Sections)
        {
            var tools = UtilityCatalog.Tools.Where(t => t.Section == name && (!t.LaptopOnly || isLaptop)).Select(t => new UtilVM(t) { Last = MainWindow.CheckMode ? ExampleRun(t.Id) : host.Cfg.ToolRuns.GetValueOrDefault(t.Id) }).ToList();
            _all.AddRange(tools);
            if (tools.Count > 0) sections.Add(new UtilSectionVM { Name = name, Glyph = glyph, Blurb = blurb, Tools = tools });
        }
        _sections = sections;
        _winTools = UtilityCatalog.WindowsTools.Select(t => new WinToolVM(t)).ToList();
        _key = sections.FirstOrDefault()?.Name ?? WinToolsKey;
        Rebuild();
    }

    static ToolRun? ExampleRun(string id) => id switch
    {
        "diagnose-pc" => new(DateTime.Today.AddHours(9.5), "No problems"), "repair-system" => new(DateTime.Today.AddDays(-3).AddHours(19), "Worked"),
        "wu-reset" => new(DateTime.Today.AddDays(-12).AddHours(14), "Needs attention"), _ => null,
    };

    // ------------------------------------------------------------------ categories on the left, tools on the right
    const string WinToolsKey = "Windows tools";
    List<UtilSectionVM> _sections = new();
    List<WinToolVM> _winTools = new();
    readonly List<RailVM> _rail = new();
    string _key = "";
    bool _building;

    /// <summary>The tools of a section, under a heading for each kind where the section has kinds.</summary>
    internal static List<object> InParts(List<UtilVM> tools)
    {
        if (tools.Any(t => UtilityCatalog.PartOf(t.Tool.Id) == "")) return tools.ToList<object>();
        var rows = new List<object>();
        foreach (var part in UtilityCatalog.Parts)
        {
            var some = tools.Where(t => UtilityCatalog.PartOf(t.Tool.Id) == part).ToList();
            if (some.Count == 0) continue;
            rows.Add(new RowHead(part, some.Count.ToString()));
            rows.AddRange(some);
        }
        return rows;
    }

    void Rebuild()
    {
        var q = Search.Text.Trim();
        _rail.Clear();
        foreach (var sct in _sections)
            _rail.Add(new RailVM { Key = sct.Name, Title = sct.Name, Glyph = sct.Glyph, Count = sct.Tools.Count.ToString(), Selected = q.Length == 0 && sct.Name == _key });
        _rail.Add(new RailVM { Key = WinToolsKey, Title = WinToolsKey, Glyph = "\uE71D", Count = _winTools.Count.ToString(), Selected = q.Length == 0 && _key == WinToolsKey });
        _rail.Add(new RailVM { Key = TroubleKey, Title = TroubleKey, Glyph = "\uE897", Selected = q.Length == 0 && _key == TroubleKey });
        _building = true; Rail.ItemsSource = null; Rail.ItemsSource = _rail; _building = false;

        var rows = new List<object>();
        BackBtn.Visibility = q.Length == 0 && _key == TroubleKey && _trouble != null ? Visibility.Visible : Visibility.Collapsed;
        if (q.Length > 0)
        {
            rows.AddRange(_all.Where(t => t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || t.Desc.Contains(q, StringComparison.OrdinalIgnoreCase)));
            rows.AddRange(_winTools.Where(t => t.Name.Contains(q, StringComparison.OrdinalIgnoreCase)));
            rows.AddRange(Troubles.All.Where(t => Matches(t, q)).Select(Row));
            PaneGlyph.Glyph = "\uE721";
            PaneTitle.Text = $"Results for \u201c{q}\u201d";
            PaneDesc.Text = Words.Line(rows.Count == 0 ? "Nothing matches." : $"{rows.Count} found");
        }
        else if (_key == TroubleKey) FillTroubles(rows);
        else if (_key == WinToolsKey)
        {
            rows.AddRange(_winTools);
            PaneGlyph.Glyph = "\uE71D";
            PaneTitle.Text = WinToolsKey;
            PaneDesc.Text = Words.Line("Jump straight to the Windows tool you need");
        }
        else
        {
            var sct = _sections.FirstOrDefault(x => x.Name == _key);
            if (sct != null) { rows.AddRange(InParts(sct.Tools)); PaneGlyph.Glyph = sct.Glyph; PaneTitle.Text = sct.Name; PaneDesc.Text = Words.Line(sct.Blurb); }
        }
        Pane.Show(Rows, ListPart, PanelGroup.Of(rows));
        if (q.Length > 0 || _key != TroubleKey) Chapter.Total(ChapterBig, rows.Count(r => r is not RowHead), q.Length > 0 ? "result" : "tool", q.Length > 0 ? "results" : "tools");
        NoMatch.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnRailChecked(object sender, RoutedEventArgs e)
    {
        if (_building || ((FrameworkElement)sender).DataContext is not RailVM r) return;
        if (r.Key == _key && Search.Text.Length == 0) return;
        _key = r.Key;
        _trouble = null;
        if (Search.Text.Length > 0) { Search.Text = ""; return; }
        Rebuild();
        Scroller.ScrollToTop();
        Fx.Appear(Scroller);
    }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Rebuild();
    }

    public void FocusSearch() => Search.Focus();

    /// <summary>Opens the tool's list with its row in view and lit for a moment. It isn't run.</summary>
    public async void PointAt(string id)
    {
        if (_all.FirstOrDefault(v => v.Tool.Id == id) is not { } vm) return;
        _trouble = null;
        _key = vm.Tool.Section;
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        foreach (var other in _all) other.PointedAt = false;
        vm.PointedAt = true;
        _ = Dispatcher.BeginInvoke(() => Pane.RowOf(Rows, vm)?.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
        await Task.Delay(2500);
        vm.PointedAt = false;
    }

    public void OpenWinTool(string name)
    {
        if (_winTools.FirstOrDefault(t => t.Name == name) is { } vm) Open(vm.Tool);
    }


    void OnOpenWinTool(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is WinToolVM vm) Open(vm.Tool);
    }

    void Open(WinTool t)
    {
        if (!CommandRunner.Open(t.Target, t.Args) && _host != null)
            Dialogs.Info(_host.Win, t.Name, "Windows couldn't open " + t.Name + " on this PC.");
    }

    async void OnRunTool(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not UtilVM vm) return;
        _checkAgain = null;
        await RunAsync(vm);
    }

    /// <summary>Runs a tool by its id, the same way its button does.</summary>
    public async Task<bool?> RunAsync(string id)
    {
        _checkAgain = null;
        return _all.FirstOrDefault(v => v.Tool.Id == id) is { } vm ? await RunAsync(vm) : null;
    }
}
