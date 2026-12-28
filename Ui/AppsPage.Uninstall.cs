using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One installed program, as a row.</summary>
public sealed class ProgramVM : Notify
{
    public ProgramVM(Core.Program p)
    {
        Program = p; _bytes = p.Bytes;
        var plain = Leftovers.PlainName(p.Name);
        var known = AppCatalog.All.FirstOrDefault(a => a.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase) || a.Name.Equals(plain, StringComparison.OrdinalIgnoreCase));
        Art = new TileArt(known?.Id ?? "", p.Name);
    }
    public Core.Program Program { get; }
    public TileArt Art { get; }
    public string Name => Program.Name;
    long _bytes;
    public long Bytes { get => _bytes; set { if (Set(ref _bytes, value)) { Raise(nameof(SizeText)); Raise(nameof(HasSize)); } } }
    public bool HasSize => _bytes > 0;
    double _share;
    /// <summary>Its size next to the biggest program in the list, 0 to 1.</summary>
    public double Share { get => _share; set => Set(ref _share, value); }
    public string SizeText => _bytes > 0 ? CleanScan.Format(_bytes) : "";
    public string Line => string.Join(", ", new[] { Program.Publisher, Program.Installed is { } d ? (Program.Publisher.Length > 0 ? "installed " : "Installed ") + d.ToString("d MMM yyyy") : "" }.Where(x => x.Length > 0));
    public string Tip => Name + (Program.Version.Length > 0 ? "\nVersion " + Program.Version : "") + (Program.Folder != null ? "\n" + Program.Folder : "");
    public Action? Changed;
    bool _selected;
    /// <summary>Ticked, to be removed together with others.</summary>
    public bool Selected { get => _selected; set { if (Set(ref _selected, value)) Changed?.Invoke(); } }
    bool _busy;
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) Raise(nameof(Ready)); } }
    public bool Ready => !_busy;
    public bool Matches(string q) => q.Length == 0 || Name.Contains(q, StringComparison.OrdinalIgnoreCase) || Program.Publisher.Contains(q, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One folder a program left behind, with a tick.</summary>
public sealed class LeftoverVM : Notify
{
    public LeftoverVM(Leftover l, string of = "") { Item = l; Of = of; _picked = l.OwnFolder; }
    /// <summary>The program that left it.</summary>
    public string Of { get; }
    public Leftover Item { get; }
    public string Path => Item.Path;
    public string Sub => (Item.Files == 0 ? "Empty" : $"{CleanScan.Format(Item.Bytes)} in {Words.Count(Item.Files, "file")}") + (Item.OwnFolder ? ". The folder it was installed in" : ". May hold your settings or saves");
    bool _picked;
    public Action? Changed;
    public bool Picked { get => _picked; set { if (Set(ref _picked, value)) Changed?.Invoke(); } }
}

/// <summary>The "Uninstall" list on the Install apps page: every program on this PC, removed by its own uninstaller, and what it leaves behind.</summary>
public partial class AppsPage
{
    const string UninstallKey = "uninstall";
    List<ProgramVM>? _programs;
    List<LeftoverVM> _left = new();
    /// <summary>Uninstalled, but only finished after a restart: their folders are left alone until then.</summary>
    readonly List<Core.Program> _unfinished = new();
    int _sort;   // 0 biggest, 1 newest, 2 A to Z
    bool _reading, _filling, _removing;
    string? _uninstallNews;

    public void ShowUninstall()
    {
        _group = UninstallKey;
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        Scroller.ScrollToTop();
        _ = LoadProgramsAsync();
    }

    void OnBackInFront(object? sender, EventArgs e) { if (IsVisible && _group == UninstallKey && !_working) _ = LoadProgramsAsync(); }

    /// <summary>Reads Windows' list again; quick, so it is always up to date.</summary>
    async Task LoadProgramsAsync()
    {
        if (MainWindow.CheckMode) { ExamplePrograms(); return; }
        if (_reading) return;
        _reading = true;
        try
        {
            var list = await Task.Run(Programs.List);
            var had = (_programs ?? new()).GroupBy(v => v.Program).ToDictionary(g => g.Key, g => g.First());
            var same = _programs != null && list.Count == _programs.Count && list.All(had.ContainsKey);
            if (!same)
            {
                _programs = list.Select(p => had.GetValueOrDefault(p) ?? new ProgramVM(p) { Changed = UpdateStats }).ToList();
                if (_group == UninstallKey) Rebuild(); else UpdateRailCounts();
            }
        }
        catch (Exception ex) { Log.Error("Programs: " + ex); _programs ??= new(); if (_group == UninstallKey) Rebuild(); }
        finally { _reading = false; }
        if (_filling) return;
        _filling = true;
        try { await FillInAsync(_programs!.ToList()); } finally { _filling = false; }
    }

    /// <summary>Icons first, then the size of the programs that don't say how big they are.</summary>
    async Task FillInAsync(List<ProgramVM> rows)
    {
        foreach (var v in rows.Where(v => v.Art.NeedsRealIcon && v.Art.RealIcon == null && v.Program.Icon != null))
            if (await Task.Run(() => ShellIcon.For(v.Program.Icon)) is { } img) v.Art.UseRealIcon(img);
        var changed = false;
        foreach (var v in rows.Where(v => v.Bytes == 0 && v.Program.Folder != null))
        {
            if (_working || !IsVisible) return;   // not while something is being removed, and not for nobody
            var bytes = await Task.Run(() => Leftovers.Measure(v.Program.Folder!, CancellationToken.None).Bytes);
            if (bytes > 0) { v.Bytes = bytes; changed = true; }
        }
        if (changed && _group == UninstallKey && !_working && _sort == 0) ShowProgramRows();
    }

    void ShowProgramRows()
    {
        var q = Search.Text.Trim();
        var all = _programs ?? new();
        var rows = all.Where(v => v.Matches(q));
        rows = _sort switch { 0 => rows.OrderByDescending(v => v.Bytes).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase), 1 => rows.OrderByDescending(v => v.Program.Installed ?? DateTime.MinValue).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase), _ => rows.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase) };
        var list = rows.ToList();
        var most = list.Count > 0 ? list.Max(v => v.Bytes) : 0;
        foreach (var v in list) v.Share = most > 0 && v.Bytes > 0 ? Math.Max(0.02, (double)v.Bytes / most) : 0;
        var sections = new List<AppSectionVM>();
        foreach (var g in _left.GroupBy(l => l.Of)) sections.Add(new() { Title = "Left behind by " + g.Key, Items = g.Cast<object>().ToList(), Total = g.Count(), ShowTitle = true });
        if (list.Count > 0) sections.Add(new() { Title = "Programs", Items = list.Cast<object>().ToList(), Total = list.Count, ShowTitle = _left.Count > 0 });
        Pane.SetJoined(ListPart, sections.All(s => !s.ShowTitle));   // one list alone is a single panel with its strip
        Sections.ItemsSource = sections;
        UpdatesLoading.Visibility = _programs == null ? Visibility.Visible : Visibility.Collapsed;
        NoMatch.Visibility = sections.Count == 0 && _programs != null ? Visibility.Visible : Visibility.Collapsed;
        NoMatch.Glyph = "\uE721"; NoMatch.Text = q.Length > 0 ? "Nothing matches that." : "No programs were found."; NoMatch.Action = q.Length > 0 ? "Clear search" : "";
        PaneGlyph.Glyph = "\uE74D";
        PaneTitle.Text = q.Length > 0 ? $"Results for \u201c{q}\u201d" : "Uninstall programs";
        PaneDesc.Text = Words.Line(_programs == null ? "Reading Windows' list" : _uninstallNews ?? "Runs each program's own uninstaller. Tick several to remove them in one go. Windows' own apps are in Debloat apps");
        SortBtn.Content = _sort switch { 0 => "Biggest first", 1 => "Newest first", _ => "A to Z" };
        SortBtn.Visibility = _left.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowLeftoverButtons();
        if (_programs == null) Chapter.Hide(ChapterBig); else Chapter.Total(ChapterBig, list.Count, "program", "programs");
        UpdateRailCounts();
        UpdateStats();
    }

    void ShowLeftoverButtons()
    {
        var on = _group == UninstallKey && _left.Count > 0;
        KeepBtn.Visibility = RecycleBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        var n = _left.Count(l => l.Picked);
        RecycleBtn.Content = n == 0 ? "Move to Recycle Bin" : $"Move {Words.Count(n, "folder")} to Recycle Bin";
        RecycleBtn.IsEnabled = n > 0 && !_working;
        KeepBtn.IsEnabled = !_working;
    }

    void OnSort(object sender, RoutedEventArgs e) { _sort = (_sort + 1) % 3; ShowProgramRows(); Scroller.ScrollToTop(); }

    void OnLeftoverClick(object sender, MouseButtonEventArgs e) { if (!_working && ((FrameworkElement)sender).DataContext is LeftoverVM l) { l.Picked = !l.Picked; e.Handled = true; } }

    void OnKeepLeftovers(object sender, RoutedEventArgs e)
    {
        if (_working || MainWindow.CheckMode) return;
        _uninstallNews = "The folders stay where they are.";
        _left = new();
        ShowProgramRows();
    }

    List<ProgramVM> Ticked => (_programs ?? new()).Where(v => v.Selected).ToList();

    /// <summary>Everything whose folders must stay: what is installed, and what a restart still has to finish.</summary>
    List<Core.Program> StillUsed() => Programs.List().Concat(_unfinished).ToList();

    void OnProgramClick(object sender, MouseButtonEventArgs e) { if (!_working && ((FrameworkElement)sender).DataContext is ProgramVM { Ready: true } v) { v.Selected = !v.Selected; e.Handled = true; } }

    async void OnUninstallProgram(object sender, RoutedEventArgs e) { if (((FrameworkElement)sender).DataContext is ProgramVM vm) await UninstallAsync(new() { vm }); }

    /// <summary>Asks once, runs the uninstallers one after another, then looks for what they left behind.</summary>
    async Task UninstallAsync(List<ProgramVM> chosen)
    {
        if (_host == null || _working || _host.Busy || MainWindow.CheckMode || chosen.Count == 0) return;
        _working = _removing = true;   // nothing else starts while the question is open
        UpdateStats();
        var queue = new List<ProgramVM>();
        try
        {
            var able = await Task.Run(() => chosen.Where(v => Programs.Split(v.Program.Command) != null).Select(v => v.Program).ToList());
            var lost = chosen.Where(v => !able.Contains(v.Program)).ToList();
            if (able.Count == 0)
            {
                Dialogs.Info(_host.Win, chosen.Count == 1 ? "It can't remove itself" : "They can't remove themselves", string.Join("\n\n", lost.Take(4).Select(v => ProgramRemoval.Say(ProgramRemoval.End.NoUninstaller, v.Name))));
                return;
            }
            if (_host.Busy || !Dialogs.Confirm(_host.Win, able.Count == 1 ? $"Uninstall {able[0].Name}?" : $"Uninstall {able.Count} programs?", Question(able, lost.Select(v => v.Name).ToList()), able.Count == 1 ? "Uninstall" : $"Uninstall {able.Count}", "Cancel")) return;
            queue = ProgramRemoval.InOrder(able).Select(p => chosen.First(v => v.Program == p)).ToList();
        }
        catch (Exception ex) { Log.Error("Uninstall: " + ex); return; }
        finally { if (queue.Count == 0) { _working = _removing = false; UpdateStats(); } }

        _host.Busy = true;
        foreach (var v in queue) v.Busy = true;
        _left = new(); _uninstallNews = null;
        ShowProgramRows();
        var many = queue.Count > 1;
        var dock = _host.Dock;
        dock.Begin(many ? $"Uninstalling {queue.Count} programs" : $"Uninstalling {queue[0].Name}",
            queue.Select(v => (many ? v.Name : "Its own uninstaller", "")).Append(("Look for what " + (many ? "they" : "it") + " left behind", "")).ToList(), true);
        using var cts = new CancellationTokenSource();
        var watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        watch.Tick += (_, _) => { if (dock.CancelRequested) cts.Cancel(); };
        watch.Start();
        var results = new List<ProgramRemoval.Result>();
        var broke = "";
        var found = new List<(Core.Program Of, Leftover Left)>();
        try
        {
            results = await ProgramRemoval.RunAllAsync(queue.Select(v => v.Program).ToList(), cts.Token,
                i => { dock.StartStep(i, queue[i].Name); dock.SetStepProgress(0.4, "Follow the steps in its own window. " + (many ? "Stop starts no more of them" : "Stop only ends the waiting here")); },
                (i, _) => { dock.EndStep(i); queue[i].Busy = false; });
            _unfinished.AddRange(results.Where(r => r.End == ProgramRemoval.End.Restart).Select(r => r.Program));
            // waiting for a restart, its files may still be needed to finish: only what is really gone is looked at
            var gone = results.Where(r => r.End == ProgramRemoval.End.Gone).Select(r => r.Program).ToList();
            if (gone.Count > 0)
            {
                dock.StartStep(queue.Count, "Looking for folders");
                // also after Stop: what is already gone may have left something
                found = await Task.Run(() => Leftovers.FindAll(gone, StillUsed()));
            }
            dock.EndStep(queue.Count);
        }
        catch (Exception ex) { Log.Error("Uninstall: " + ex); broke = ex.Message; }
        finally { watch.Stop(); _working = _removing = false; _host.Busy = false; foreach (var v in queue) v.Busy = false; }

        // what was tried isn't ticked any more; what never started still is
        foreach (var r in results.Where(r => r.End != null)) queue.First(v => v.Program == r.Program).Selected = false;
        var off = results.Where(r => r.Gone).Select(r => r.Program).ToList();
        if (off.Count > 0) Journal.Add(Journal.Change, off.Count == 1 ? off[0].Name + " uninstalled" : $"{off.Count} programs uninstalled", off.Count == 1 ? null : string.Join(", ", off.Select(p => p.Name)));
        var bad = results.Count(r => r.End is ProgramRemoval.End.Failed or ProgramRemoval.End.NotAllowed or ProgramRemoval.End.NoUninstaller or ProgramRemoval.End.StillThere);
        _uninstallNews = (results.Count > 0 ? ProgramRemoval.Sum(results) : "TrapShack ran into an error, so nothing more was started: " + broke)
            + (found.Count > 0 ? $" {Words.Count(found.Count, "folder")} left behind." : results.Any(r => r.End == ProgramRemoval.End.Gone) ? " Nothing was left behind." : "");
        dock.Finish(off.Count == queue.Count ? "Uninstalled" : off.Count > 0 ? $"{off.Count} of {queue.Count} programs uninstalled" : bad > 0 ? (many ? "None of the programs could be uninstalled" : "Couldn't uninstall " + queue[0].Name) : "Not uninstalled", _uninstallNews, off.Count, bad, off.Count == queue.Count);
        if (found.Count > 0)
        {
            _left = found.Select(f => new LeftoverVM(f.Left, f.Of.Name) { Changed = ShowLeftoverButtons }).ToList();
            Scroller.ScrollToTop();
        }
        _programs = _programs?.Where(v => !off.Contains(v.Program)).ToList();
        if (_group == UninstallKey) ShowProgramRows(); else UpdateStats();
        await LoadProgramsAsync();
        if (off.Count > 0) _ = ScanAsync(true);
        var restart = results.Where(r => r.End == ProgramRemoval.End.Restart).Select(r => r.Program.Name).ToList();
        if (restart.Count > 0) _host.SuggestRestart(restart.Count == 1 ? $"{restart[0]} needs a restart to finish." : Words.Names(restart) + " need a restart to finish.");
    }

    /// <summary>The one question before it starts: which ones, what to be careful with, and what will happen.</summary>
    internal static string Question(IReadOnlyList<Core.Program> able, IReadOnlyList<string> lost)
    {
        static string Names(IEnumerable<string> all, int most) { var l = all.ToList(); return string.Join(", ", l.Take(most)) + (l.Count > most ? $" and {l.Count - most} more" : ""); }
        var parts = new List<string>();
        var many = able.Count > 1;
        if (many) parts.Add(Names(able.Select(p => p.Name), 12) + ".");
        foreach (var g in able.Where(p => Programs.Caution(p.Kind).Length > 0).GroupBy(p => p.Kind)) parts.Add((many ? Names(g.Select(p => p.Name), 5) + ": " : "") + Programs.Caution(g.Key));
        if (lost.Count > 0) parts.Add($"Skipped, because {(lost.Count == 1 ? "its own uninstaller is" : "their own uninstallers are")} missing: {Names(lost, 5)}.");
        parts.Add((many ? "They go one after another. Follow the steps in each one's own window, and if one offers to restart the PC, choose later."
            : able[0].Msi ? "Windows removes it, and may ask you to confirm." : "Its own uninstaller opens. Follow its steps.")
            + $" After that, TrapShack looks for folders {(many ? "they" : "it")} left behind and lets you choose what happens to them.");
        return string.Join("\n\n", parts);
    }

    async void OnRecycleLeftovers(object sender, RoutedEventArgs e)
    {
        if (_host == null || _working || _host.Busy || MainWindow.CheckMode) return;
        var todo = _left.Where(l => l.Picked).ToList();
        if (todo.Count == 0) return;
        _working = true; _host.Busy = true;
        RecycleBtn.IsEnabled = KeepBtn.IsEnabled = false;
        PaneDesc.Text = Words.Line("Moving to the Recycle Bin");
        var window = new WindowInteropHelper(_host.Win).Handle;
        var moved = new List<LeftoverVM>();
        try
        {
            var others = await Task.Run(StillUsed);
            foreach (var l in todo) if (await OnOwnThread(() => Leftovers.Recycle(l.Path, others, window))) moved.Add(l);
        }
        catch (Exception ex) { Log.Error("Leftovers: " + ex); }
        finally { _working = false; _host.Busy = false; }
        if (moved.Count > 0) Journal.Add(Journal.Change, $"{Words.Count(moved.Count, "folder")} left by {string.Join(", ", moved.Select(l => l.Of).Distinct())} moved to the Recycle Bin", string.Join(", ", moved.Select(l => l.Path)));
        _uninstallNews = moved.Count == todo.Count ? $"{Words.Count(moved.Count, "folder")} moved to the Recycle Bin. Restore {(moved.Count == 1 ? "it" : "them")} from there if you miss something."
            : $"{moved.Count} of {Words.Count(todo.Count, "folder")} moved. The rest is in use, or you chose to keep it.";
        _left = _left.Except(moved).ToList();
        if (_left.Count == 0 || moved.Count == todo.Count) _left = new();
        if (_group == UninstallKey) ShowProgramRows();
    }

    /// <summary>Windows' file functions want a thread of their own kind, and may show a question while they work.</summary>
    static Task<bool> OnOwnThread(Func<bool> work)
    {
        var done = new TaskCompletionSource<bool>();
        var t = new Thread(() => { try { done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    /// <summary>Made-up programs for the pictures.</summary>
    internal void ExamplePrograms(bool leftovers = false, bool picked = false)
    {
        Core.Program P(string name, string maker, double gb, int days) => new(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64, name, name, maker, "1.0", (long)(gb * (1L << 30)), new DateTime(2026, 6, 1).AddDays(-days), null, null, "x", false);
        _programs = new[]
        {
            P("Example Racing Game", "Example Studios", 94.2, 40), P("Steam", "Valve Corporation", 1.4, 300), P("Discord", "Discord Inc.", 0.62, 210), P("OBS Studio", "OBS Project", 0.48, 95),
            P("Photo Editor 2024", "Example Software", 3.1, 510), P("VLC media player", "VideoLAN", 0.19, 400), P("7-Zip", "Igor Pavlov", 0.006, 620), P("Old Toolbar", "Unknown Maker", 0.03, 900), P("Notepad++", "Notepad++ Team", 0.02, 130),
        }.Select(p => new ProgramVM(p)).ToList();
        foreach (var v in _programs) { v.Changed = UpdateStats; v.Selected = picked && v.Name is ("Discord" or "Old Toolbar" or "Photo Editor 2024"); }
        _left = leftovers ? new() { new(new(@"C:\Program Files\Old Video Tool", true, 214L << 20, 1204), "Old Video Tool") { Changed = ShowLeftoverButtons }, new(new(@"C:\Users\You\AppData\Roaming\Old Video Tool", false, 3L << 20, 48), "Old Video Tool") { Changed = ShowLeftoverButtons } } : new();
        _uninstallNews = leftovers ? "Old Video Tool is uninstalled. It left 2 folders behind." : null;
        if (_group == UninstallKey) Rebuild(); else UpdateRailCounts();
    }
}
