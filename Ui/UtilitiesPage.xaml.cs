using System.Text;
using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One utility as shown on the page.</summary>
public sealed partial class UtilVM : DetailRow
{
    /// <summary>What kind of job it is, so nobody mistakes a check for a repair.</summary>
    string Kind => Tool.Desc.Contains("hanges nothing") || Tool.Read ? "A check. It only looks and changes nothing." : OpensWindow ? "A shortcut. It opens Windows' own window."
        : Tool.Section == "DNS" ? Tool.Id == "dns-speed" ? "A check. It only measures and changes nothing." : "Changes a setting. Pick another one here to change it again." : "A repair. It changes something on this PC.";
    public override Details Details => new(Title, Words.Line(_said ?? Tool.Desc),
        new("What kind of tool", Kind),
        new("Restart", Tool.Restart ? "Restart the PC afterwards to finish." : ""),
        new("Before it starts", Tool.Confirm is { } ask ? ask : ""),
        new("Last time", LastText));

    public UtilVM(UtilTool t) { Tool = t; }
    public UtilTool Tool { get; }
    public string Title => Tool.Title;
    public string Desc => Words.Line(_said ?? About);
    /// <summary>What it does, without the closing words its label on the right already says.</summary>
    string About => System.Text.RegularExpressions.Regex.Replace(Tool.Desc, @"( About)? \d+ to \d+ minutes\.$| Changes nothing\.$| and changes nothing(?=\.$)", "");
    public string Glyph => Tool.Glyph;
    /// <summary>The one thing to know before running it: how long it takes, that it changes nothing, or that a restart follows.</summary>
    public string Fact => System.Text.RegularExpressions.Regex.Match(Tool.Desc, @"(\d+ to \d+) minutes") is { Success: true } m ? m.Groups[1].Value + " min"
                        : Tool.Desc.Contains("hanges nothing") ? "Changes nothing" : Tool.Restart ? "Restart after" : "";
    public string FactGlyph => Fact.EndsWith("min") ? "\uE81C" : Fact == "Restart after" ? "again" : "tick";
    public string FactKind => Fact == "Changes nothing" ? "good" : "info";
    public string MarkWord => !HasFact ? "" : Fact.EndsWith("min") ? "Takes " + Fact[..^3] + "minutes" : Fact == "Restart after" ? "Needs a restart" : Fact;
    public string FactSays => Fact.EndsWith("min") ? "You can keep using the PC while it runs, but leave TrapShack open." : Fact == "Restart after" ? "Restart your PC when it is done." : "It only looks. Nothing on this PC is changed.";
    public bool HasFact => Fact != "" && !Tested;
    public bool OpensWindow => Tool.Steps.Length == 0 && !Tool.Builtin;
    /// <summary>One of several to choose from, rather than a job to run.</summary>
    bool Picks => Tool.Section == "DNS" && Tool.Id != "dns-speed";
    public string ButtonText => OpensWindow ? "Open" : !Tested ? Picks ? "Use" : "Run" : InUse ? "In use" : "Use this one";

    ToolRun? _last;
    /// <summary>When it last ran and how it went; null when it never did.</summary>
    public ToolRun? Last { get => _last; set { _last = value; Raise(nameof(LastText)); Raise(nameof(HasLast)); Raise(nameof(Details)); } }
    public string LastText => _last == null ? "" : $"{_last.How}, {Words.Day(_last.At)}";
    public bool HasLast => _last != null && !Tested;

    bool _running, _blocked;
    public bool IsRunning { get => _running; set { if (Set(ref _running, value)) Raise(nameof(CanRun)); } }
    /// <summary>True while another utility is running (only one runs at a time).</summary>
    public bool Blocked { get => _blocked; set { if (Set(ref _blocked, value)) Raise(nameof(CanRun)); } }
    public bool CanRun => OpensWindow || !_blocked && !(Tested && (InUse || NoUse));
}

/// <summary>A Windows tool shortcut, as a row.</summary>
public sealed class WinToolVM : DetailRow
{
    public override Details Details => new(Name, Sub, new("What kind of tool", "A shortcut to a tool Windows comes with. Opening it changes nothing."), DetailPart.Technical("What it opens", new[] { (Tool.Target + " " + Tool.Args).Trim() }));
    public WinToolVM(WinTool t) { Tool = t; }
    public WinTool Tool { get; }
    public string Name => Tool.Name;
    public string Glyph => Tool.Glyph;
    public string Target => Tool.Target;
    public string Sub => Words.Line(Tool.Target.StartsWith("ms-settings:") || Tool.Target.EndsWith(":") ? "Opens in Settings" : "Opens " + Tool.Target);
}

/// <summary>The Utilities page: Windows repair and maintenance tools, run one at a time in their own window (see UtilitiesPage.Run.cs).</summary>
public partial class UtilitiesPage : UserControl, ISectionPage
{
    IPageHost? _host;
    readonly List<UtilVM> _all = new();

    public UtilitiesPage()
    {
        InitializeComponent();
        Deck = new(PageList, OpenAllBtn); Work.Follow(Deck);
    }

    public SectionDeck Deck { get; }

    public void Init(IPageHost host, bool isLaptop)
    {
        _host = host;
        _trouble = null;
        _sections.Add(new(TroubleKey, new(), "help", "Pick what is wrong and see which of your settings can cause it") { Figure = Words.Count(Troubles.All.Length, "topic") });
        _sections.Add(new(HuntKey, new(), "\uE721", "Switches your settings off and on until only the one behind it is left"));
        foreach (var (name, glyph, blurb) in UtilityCatalog.Sections)
        {
            var tools = UtilityCatalog.Tools.Where(t => t.Section == name && (!t.LaptopOnly || isLaptop)).Select(t => new UtilVM(t) { Last = MainWindow.CheckMode ? ExampleRun(t.Id) : host.Cfg.ToolRuns.GetValueOrDefault(t.Id) }).ToList();
            if (tools.Count == 0) continue;
            _all.AddRange(tools);
            _sections.Add(new(name, new(), glyph, blurb) { Figure = FigureOf(name, tools.Count) });
        }
        _winTools = UtilityCatalog.WindowsTools.Select(t => new WinToolVM(t)).ToList();
        _sections.Add(new(WinToolsKey, new(), "\uE7F4", "The tools Windows comes with, in one place") { Figure = Words.Count(_winTools.Count, "tool") });
        Rebuild();
    }

    static string FigureOf(string section, int tools) => section == "DNS" ? Words.Count(tools, "choice") : Words.Count(tools, "tool");

    static ToolRun? ExampleRun(string id) => id switch
    {
        "diagnose-pc" => new(DateTime.Today.AddHours(9.5), "No problems"), "repair-system" => new(DateTime.Today.AddDays(-3).AddHours(19), "Worked"),
        "wu-reset" => new(DateTime.Today.AddDays(-12).AddHours(14), "Needs attention"), _ => null,
    };

    // ------------------------------------------------------------------ the sections
    const string WinToolsKey = "Windows tools";
    readonly List<SectionVM> _sections = new();
    List<WinToolVM> _winTools = new();
    SectionVM? SectionOf(string name) => _sections.FirstOrDefault(s => s.Title == name);

    /// <summary>The rows of a section, or the ones of it a search is about.</summary>
    List<object> RowsOf(SectionVM s, string q)
    {
        bool Hit(string text) => text.Contains(q, StringComparison.OrdinalIgnoreCase);
        if (q.Length == 0 || Hit(s.Title)) return s.Title == TroubleKey ? TroubleRows() : s.Title == HuntKey ? HuntRows() : s.Title == WinToolsKey ? _winTools.ToList<object>() : _all.Where(t => t.Tool.Section == s.Title).ToList<object>();
        return s.Title == TroubleKey ? Troubles.All.Where(t => Matches(t, q)).Select(Row).ToList<object>()
             : s.Title == HuntKey ? new()
             : s.Title == WinToolsKey ? _winTools.Where(t => Hit(t.Name)).ToList<object>()
             : _all.Where(t => t.Tool.Section == s.Title && (Hit(t.Title) || Hit(t.Desc))).ToList<object>();
    }

    void Rebuild()
    {
        HuntHeader();
        var q = Search.Text.Trim();
        foreach (var s in _sections) if (RowsOf(s, q) is var rows && !rows.SequenceEqual(s.Items)) s.Items = rows;
        var shown = _sections.Where(s => s.Items.Count > 0).ToList();
        if (Rows.ItemsSource is not List<SectionVM> now || !now.SequenceEqual(shown)) Rows.ItemsSource = shown;
        NoMatch.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Deck.Use("", shown, q.Length > 0);
    }

    /// <summary>While a tool runs its section stays open, and its header says how far it is. Below 0: it has finished.</summary>
    void ShowRunning(UtilVM vm, double done)
    {
        if (SectionOf(vm.Tool.Section) is not { } s) return;
        if (done >= 0 && !s.Pinned) { s.Pinned = true; if (!s.Open) Deck.GoTo(s.Title); }
        if (done < 0) s.Pinned = false;
        (s.Level, s.Hot) = (done, done >= 0);
        s.Figure = done >= 0 ? "Running" : FigureOf(s.Title, _all.Count(t => t.Tool.Section == s.Title));
    }

    void OnEmptyAct(object sender, RoutedEventArgs e) => Search.Text = "";

    void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Rebuild();
        PageList.ScrollToTop();
    }

    public void FocusSearch() => Search.Focus();

    /// <summary>Opens the tool's list with its row in view and lit for a moment. It isn't run.</summary>
    public void PointAt(string id)
    {
        if (_all.FirstOrDefault(v => v.Tool.Id == id) is not { } vm) return;
        if (Search.Text.Length > 0) Search.Text = "";
        SectionDeck.Mark(Deck.GoTo(vm.Tool.Section, vm));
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
