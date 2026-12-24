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
    public string Desc => _said ?? Tool.Desc;
    public string Glyph => Tool.Glyph;
    public bool OpensWindow => Tool.Steps.Length == 0 && !Tool.Builtin;
    public string ButtonText => OpensWindow ? "Open" : !Tested ? "Run" : InUse ? "In use" : "Use this one";
    public string ButtonGlyph => Tested && InUse ? "\uE73E" : OpensWindow ? "" : "";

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
    public string Sub => Tool.Target.StartsWith("ms-settings:") || Tool.Target.EndsWith(":") ? "Opens in Settings" : "Opens " + Tool.Target;
}

public sealed class UtilSectionVM
{
    public string Name { get; init; } = "";
    public string Glyph { get; init; } = "";
    public string Blurb { get; init; } = "";
    public List<UtilVM> Tools { get; init; } = new();
}

/// <summary>The Utilities page: Windows repair and maintenance tools, run one at a time in the built-in terminal.</summary>
public partial class UtilitiesPage : UserControl
{
    IPageHost? _host;
    readonly List<UtilVM> _all = new();
    CancellationTokenSource? _cts;
    bool _running;

    public UtilitiesPage()
    {
        InitializeComponent();
    }

    // the pop-up terminal, made the first time a tool runs
    TerminalWindow? _win;
    TerminalView Term => _win!.Term;

    void ShowTerminal(string title)
    {
        if (_win == null)
        {
            _win = new TerminalWindow { Owner = _host!.Win };
            _win.Term.StopRequested += () => _cts?.Cancel();
            _win.Closed += (_, _) => _win = null;
        }
        _win.Term.Clear();
        _win.Term.Title = title;
        if (!_win.IsVisible) _win.Show();
        _win.Activate();
    }

    public void Init(IPageHost host, bool isLaptop)
    {
        _host = host;
        var sections = new List<UtilSectionVM>();
        foreach (var (name, glyph, blurb) in UtilityCatalog.Sections)
        {
            var tools = UtilityCatalog.Tools.Where(t => t.Section == name && (!t.LaptopOnly || isLaptop)).Select(t => new UtilVM(t)).ToList();
            _all.AddRange(tools);
            if (tools.Count > 0) sections.Add(new UtilSectionVM { Name = name, Glyph = glyph, Blurb = blurb, Tools = tools });
        }
        _sections = sections;
        _winTools = UtilityCatalog.WindowsTools.Select(t => new WinToolVM(t)).ToList();
        _key = sections.FirstOrDefault()?.Name ?? WinToolsKey;
        Rebuild();
    }

    // ------------------------------------------------------------------ categories on the left, tools on the right
    const string WinToolsKey = "Windows tools";
    List<UtilSectionVM> _sections = new();
    List<WinToolVM> _winTools = new();
    readonly List<RailVM> _rail = new();
    string _key = "";
    bool _building;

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
            PaneDesc.Text = rows.Count == 0 ? "Nothing matches." : $"{rows.Count} found";
        }
        else if (_key == TroubleKey) FillTroubles(rows);
        else if (_key == WinToolsKey)
        {
            rows.AddRange(_winTools);
            PaneGlyph.Glyph = "\uE71D";
            PaneTitle.Text = WinToolsKey;
            PaneDesc.Text = "Jump straight to the Windows tool you need";
        }
        else
        {
            var sct = _sections.FirstOrDefault(x => x.Name == _key);
            if (sct != null) { rows.AddRange(sct.Tools); PaneGlyph.Glyph = sct.Glyph; PaneTitle.Text = sct.Name; PaneDesc.Text = sct.Blurb; }
        }
        Rows.ItemsSource = rows;
        if (q.Length > 0 || _key != TroubleKey) Chapter.Total(ChapterBig, rows.Count, q.Length > 0 ? "result" : "tool", q.Length > 0 ? "results" : "tools");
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
        _ = Dispatcher.BeginInvoke(() => (Rows.ItemContainerGenerator.ContainerFromItem(vm) as FrameworkElement)?.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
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
        if (((FrameworkElement)sender).DataContext is UtilVM vm) await RunAsync(vm);
    }

    /// <summary>Runs a tool by its id, the same way its button does.</summary>
    public async Task<bool?> RunAsync(string id) => _all.FirstOrDefault(v => v.Tool.Id == id) is { } vm ? await RunAsync(vm) : null;

    /// <summary>True: it worked. False: something still needs doing. Null: it didn't run to the end, or only opened a window.</summary>
    async Task<bool?> RunAsync(UtilVM vm)
    {
        if (_host == null) return null;
        var tool = vm.Tool;

        if (vm.OpensWindow)
        {
            if (!CommandRunner.Open(tool.Open!, tool.OpenArgs))
                Dialogs.Info(_host.Win, tool.Title, "Windows couldn't open " + tool.Title + " on this PC.");
            return null;
        }

        if (_running || _host.Busy) return null;
        if (tool.Builtin)
        {
            await (tool.Id switch { "diagnose-pc" => DiagnosePcAsync(vm), "diagnose-network" => DiagnoseNetworkAsync(vm), "wifi-check" => CheckWifiAsync(vm), "dns-speed" => TestDnsAsync(vm), _ => RepairTweaksAsync(vm) });
            return tool.Id == "repair-tweaks" && !_declined ? true : null;   // whoever asked looks for itself what is left
        }
        if (tool.Confirm != null && !Dialogs.Confirm(_host.Win, tool.Title, tool.Confirm, "Run", "Cancel")) return null;

        _running = true; _host.Busy = true;
        vm.IsRunning = true;
        foreach (var other in _all) other.Blocked = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        ShowTerminal(tool.Title);
        _win!.Running = true;
        Term.SetState(TermState.Running, tool.Title);
        var problems = 0;
        var stopped = false;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            for (var i = 0; i < tool.Steps.Length; i++)
            {
                var step = tool.Steps[i];
                var args = UtilityCatalog.Expand(step.Args);
                Term.Note($"Step {i + 1} of {tool.Steps.Length}: {step.Label}", TermKind.Info);
                Term.Command(step.File.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase)
                    ? "powershell  (" + step.Label + ")"
                    : System.IO.Path.GetFileNameWithoutExtension(step.File) + (args.Length > 0 ? " " + args : ""));
                var (code, output, started) = await RunStepAsync(step.File, args, step.Unicode ? Encoding.Unicode : null, token);
                if (code == -2) { stopped = true; break; }
                var verdict = step.Judge == null || code == -1 ? null : await Task.Run(() => step.Judge(new(code, output, started)));
                if (verdict != null)
                {
                    Term.Note(verdict.Text, verdict.Kind);
                    if (verdict.Problem) problems++;
                    if (verdict.SkipNext && i + 1 < tool.Steps.Length) { i++; Term.Note($"Step {i + 1} of {tool.Steps.Length}: {tool.Steps[i].Label} isn't needed.", TermKind.Info); }
                }
                else if (code == 0 || step.AnyExitIsFine) Term.Note(code == 0 ? "Done" : $"Finished (code {code})", TermKind.Success);
                else { problems++; Term.Note($"Finished with code {code}. Windows reported a problem with this step (details above).", TermKind.Warning); }
            }
        }
        catch (Exception ex)
        {
            problems++;
            Log.Error($"Utility {tool.Id} failed: {ex}");
            Term.Note("Something went wrong: " + ex.Message, TermKind.Error);
        }

        var took = clock.Elapsed.TotalMinutes >= 1 ? $"{(int)clock.Elapsed.TotalMinutes} min {clock.Elapsed.Seconds} s" : $"{clock.Elapsed.Seconds} s";
        if (stopped) { Term.Note("Stopped.", TermKind.Warning); Term.SetState(TermState.Stopped, tool.Title + " was stopped"); }
        else if (problems == 0) { Term.Note($"{tool.Title} finished in {took}.", TermKind.Success); Term.SetState(TermState.Done, tool.Title + " finished"); }
        else { Term.Note($"{tool.Title} finished in {took}, with {problems} step{(problems == 1 ? "" : "s")} reporting a problem.", TermKind.Warning); Term.SetState(TermState.Failed, tool.Title + " needs a look"); }

        if (!stopped && tool.OpenAfter != null && problems > 0 == tool.OpenOnlyIfNeeded) CommandRunner.Open(UtilityCatalog.Expand(tool.OpenAfter));
        if (_win != null) _win.Running = false;
        vm.IsRunning = false;
        foreach (var other in _all) other.Blocked = false;
        _running = false; _host.Busy = false;
        if (tool.Section == "DNS") await ShowDnsInUseAsync();
        if (!stopped) Journal.Add(Journal.Change, $"{tool.Title} ran", problems == 0 ? null : "It reported a problem.");
        if (!stopped && tool.Restart) _host.SuggestRestart(tool.Title + " is finished. Restart to complete it.");
        return stopped ? null : problems == 0;
    }

    /// <summary>Runs one program in the terminal and keeps what it printed, so its result can be read afterwards.</summary>
    async Task<(int Code, string Output, DateTime Started)> RunStepAsync(string file, string args, Encoding? encoding, CancellationToken token)
    {
        var output = new StringBuilder();
        var started = DateTime.Now;
        var code = await CommandRunner.RunAsync(file, args, encoding, (text, live, kind) =>
        {
            if (!live) lock (output) output.AppendLine(text);
            Term.Line(text, live, kind);
        }, token);
        lock (output) return (code, output.ToString(), started);
    }

    // ------------------------------------------------------------------ Diagnose

    /// <summary>Runs a diagnosis in the terminal: it only reads, can be stopped at any time, and ends with what to do.</summary>
    async Task DiagnoseAsync(UtilVM vm, Func<List<Found>, CancellationToken, Task> look)
    {
        _running = true; _host!.Busy = true;
        vm.IsRunning = true;
        foreach (var other in _all) other.Blocked = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        ShowTerminal(vm.Tool.Title);
        _win!.Running = true;
        Term.SetState(TermState.Running, vm.Tool.Title);
        var found = new List<Found>();
        var stopped = false;
        try
        {
            Say("This only reads. Nothing on your PC is changed.");
            await look(found, token);
        }
        catch (OperationCanceledException) { stopped = true; }
        catch (Exception ex)
        {
            Log.Error($"{vm.Tool.Id} failed: {ex}");
            found.Add(new(FoundLevel.Unknown, "The diagnosis stopped early", ex.Message));
            Say("Something went wrong: " + ex.Message, TermKind.Error);
        }

        if (stopped) Say("Stopped. What was found so far still counts.", TermKind.Warning);
        var problems = found.Count(f => f.Level == FoundLevel.Problem);
        var unknown = found.Count(f => f.Level == FoundLevel.Unknown);
        var steps = found.Where(f => f.Level is FoundLevel.Problem && f.Fix != null).Concat(found.Where(f => f.Level is FoundLevel.Note && f.Fix != null)).Select(f => f.Fix!).Distinct().ToList();
        if (steps.Count > 0)
        {
            Say("What to do, most important first:");
            foreach (var s in steps) Say("•  " + s, TermKind.Output);
        }
        if (problems > 0) Say($"Found {Words.Count(problems, "problem")}.", TermKind.Warning);
        else if (!stopped) Say(unknown > 0 ? $"No problems found, but {Words.Count(unknown, "check")} couldn't be done (see above)." : "No problems found.", unknown > 0 ? TermKind.Warning : TermKind.Success);
        _win?.Term.SetState(stopped ? TermState.Stopped : problems > 0 || unknown > 0 ? TermState.Failed : TermState.Done,
            problems > 0 ? $"Found {Words.Count(problems, "problem")}" : stopped ? vm.Tool.Title + " was stopped" : unknown > 0 ? $"{Words.Count(unknown, "check")} couldn't be done" : "No problems found");
        Log.Info($"{vm.Tool.Title}: {problems} problems, {found.Count(f => f.Level == FoundLevel.Note)} notes, {unknown} not checked{(stopped ? ", stopped early" : "")}");
        if (_win != null) _win.Running = false;
        vm.IsRunning = false;
        foreach (var other in _all) other.Blocked = false;
        _running = false; _host.Busy = false;
    }

    void Show(IEnumerable<Found> found)
    {
        foreach (var f in found)
        {
            Say(f.Title, f.Level switch { FoundLevel.Good => TermKind.Success, FoundLevel.Problem => TermKind.Error, FoundLevel.Unknown => TermKind.Warning, _ => TermKind.Info });
            if (f.Detail != null) Say("     " + f.Detail, TermKind.Output);
        }
    }

    Task DiagnosePcAsync(UtilVM vm) => DiagnoseAsync(vm, async (found, token) =>
    {
        foreach (var part in PcDiagnosis.Parts)
        {
            token.ThrowIfCancellationRequested();
            _win?.Term.SetState(TermState.Running, "Checking: " + part.Name.ToLowerInvariant());
            var r = await Task.Run(() => part.Run(token), token).WaitAsync(token);
            found.AddRange(r);
            Show(r);
        }
        // Windows' own quick mark can be out of date, so its files are gone through as well
        if (found.Any(f => f.Level == FoundLevel.Problem && f.Title.StartsWith("Windows' own files"))) return;
        Say("Now going through every Windows component. This takes a few minutes. You can press Stop: everything above still counts.");
        _win?.Term.SetState(TermState.Running, "Checking every Windows component");
        var (code, output, _) = await RunStepAsync("DISM.exe", "/Online /English /Cleanup-Image /ScanHealth", null, token);
        token.ThrowIfCancellationRequested();
        var full = new DiagnosisPart("Every Windows component", _ => PcDiagnosis.Image(code, output)).Run(token);
        found.AddRange(full);
        Show(full);
    });

    Task DiagnoseNetworkAsync(UtilVM vm) => DiagnoseAsync(vm, async (found, token) =>
    {
        var facts = await Task.Run(() => NetDiagnosis.MeasureAsync(t => Say(t), token), token);
        found.AddRange(NetDiagnosis.Decide(facts));
        Show(found);
    });

    // ------------------------------------------------------------------ Check my Wi-Fi

    Task CheckWifiAsync(UtilVM vm) => DiagnoseAsync(vm, async (found, token) =>
    {
        var facts = await Task.Run(() => WifiCheck.MeasureAsync(t => Say(t), token), token);
        found.AddRange(WifiCheck.Decide(facts));
        Show(found);
    });

    // ------------------------------------------------------------------ Repair harmful tweaks

    void Say(string text, TermKind kind = TermKind.Info) => _win?.Term.Note(text, kind);

    bool _declined;   // you said no to the repair

    async Task RepairTweaksAsync(UtilVM vm)
    {
        var tool = vm.Tool;
        _declined = false;
        _running = true; _host!.Busy = true;
        vm.IsRunning = true;
        foreach (var other in _all) other.Blocked = true;
        ShowTerminal(tool.Title);
        _win!.Running = true;
        _win.Term.SetState(TermState.Running, tool.Title);
        var restart = false;
        try
        {
            Say("Scanning (this only reads; nothing is changed yet)…");
            Say("Looks at: " + TweakDoctor.Covers, TermKind.Output);
            Say("Settings TrapShack itself manages are skipped: they're verified and have their own switch and Undo.", TermKind.Output);
            var found = await Task.Run(TweakDoctor.Scan);

            if (found.Count == 0)
            {
                Say("Nothing harmful found. Everything checked is at Windows' default or a verified setting.", TermKind.Success);
                _win?.Term.SetState(TermState.Done, "Nothing to repair");
                return;
            }

            Say($"Found {found.Count} problem{(found.Count == 1 ? "" : "s")}:", TermKind.Warning);
            foreach (var f in found)
            {
                Say($"•  {f.Title}  [{f.Area}]", TermKind.Warning);
                Say($"     Why it matters: {f.Problem}", TermKind.Output);
                Say($"     Fix: {f.Fix}", TermKind.Output);
            }

            var list = string.Join("\n", found.Take(12).Select(f => "•  " + f.Title));
            if (found.Count > 12) list += $"\n…and {found.Count - 12} more (all listed in the window behind)";
            if (!Dialogs.Confirm(_host.Win, "Repair harmful tweaks",
                    $"TrapShack found {(found.Count == 1 ? "this" : $"these {found.Count}")} and will put {(found.Count == 1 ? "it" : "each one")} back to Windows' default:\n\n{list}\n\n" +
                    "A restore point is made first. Nothing else is changed.", "Repair", "Cancel"))
            {
                _declined = true;
                Say("Cancelled. Nothing was changed.", TermKind.Warning);
                _win?.Term.SetState(TermState.Stopped, "Nothing was changed");
                return;
            }

            Say("Making a restore point first…");
            var rp = await Task.Run(() => RestorePoint.Create("TrapShack - before repairing tweaks"));
            if (rp.Ok) Say("Restore point made.", TermKind.Success);
            else
            {
                Say("Windows didn't make a restore point: " + rp.Message, TermKind.Warning);
                if (!Dialogs.Confirm(_host.Win, "No restore point",
                        "Windows couldn't make a restore point (System Restore may be off). Repair anyway? Each fix only puts back Windows' own default.",
                        "Repair anyway", "Cancel"))
                {
                    _declined = true;
                    Say("Cancelled. Nothing was changed.", TermKind.Warning);
                    _win?.Term.SetState(TermState.Stopped, "Nothing was changed");
                    return;
                }
            }

            int fixedCount = 0, failed = 0;
            foreach (var f in found)
            {
                Say("Repairing: " + f.Title);
                var (ok, error) = await Task.Run(() =>
                {
                    try { f.Repair(); return (!f.StillBad(), (string?)null); }
                    catch (Exception ex) { return (false, (string?)ex.Message); }
                });
                if (ok)
                {
                    fixedCount++;
                    restart |= f.Restart;
                    Log.Info("Repair tool fixed: " + f.Id);
                    Say("   Fixed" + (f.Restart ? " (takes effect after a restart)" : ""), TermKind.Success);
                }
                else
                {
                    failed++;
                    Log.Error($"Repair tool couldn't fix {f.Id}: {error ?? "still set afterwards"}");
                    Say("   Couldn't fix this one: " + (error ?? "Windows kept the old setting (a policy or security software may be holding it)."), TermKind.Error);
                }
            }

            if (failed == 0)
            {
                Say($"All {fixedCount} repaired.", TermKind.Success);
                _win?.Term.SetState(TermState.Done, $"{fixedCount} repaired");
            }
            else
            {
                Say($"{fixedCount} repaired, {failed} couldn't be fixed (see above).", TermKind.Warning);
                _win?.Term.SetState(TermState.Failed, $"{failed} couldn't be fixed");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Repair tool failed: " + ex);
            Say("Something went wrong: " + ex.Message, TermKind.Error);
            _win?.Term.SetState(TermState.Failed, tool.Title + " needs a look");
        }
        finally
        {
            if (_win != null) _win.Running = false;
            vm.IsRunning = false;
            foreach (var other in _all) other.Blocked = false;
            _running = false; _host.Busy = false;
        }
        if (restart) _host.SuggestRestart("Harmful tweaks were repaired. Restart to finish.");
    }
}
