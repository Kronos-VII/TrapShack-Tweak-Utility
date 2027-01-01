using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Wait: not started. Now: running. Good: worked. Note: worth knowing. Bad: something still needs doing. Skip: there was no need for it.</summary>
public enum RunState { Wait, Now, Good, Note, Bad, Skip }

/// <summary>One step in the run window, or one thing a check found.</summary>
public sealed class RunRow : Notify
{
    RunState _state;
    string _said = "", _right = "", _label = "";
    public string Label { get => _label; set => Set(ref _label, value); }
    public RunState State { get => _state; set { if (Set(ref _state, value)) Raise(nameof(Glyph)); } }
    /// <summary>What it is doing or what came of it, in plain words.</summary>
    public string Said { get => _said; set => Set(ref _said, value); }
    /// <summary>The figure on the right: a percentage while Windows gives one, otherwise the time.</summary>
    public string Right { get => _right; set => Set(ref _right, value); }
    public string Glyph => State switch { RunState.Good => "\uE73E", RunState.Bad => "\uE7BA", RunState.Note => "\uE946", RunState.Skip => "\uE738", _ => "\uE712" };
    /// <summary>The button that puts it right, when there is one.</summary>
    public string ActText { get; init; } = "";
    public Action? Act { get; init; }
    public bool HasAct => Act != null;
}

/// <summary>
/// The window a repair tool runs in: every step with what came of it, the progress Windows reports, and at the end what to do next.
/// It closes by itself when everything worked. With a problem, or something to read, it waits for you. It can't be closed while
/// something runs (use Stop). What the Windows tools print is one click away.
/// </summary>
public partial class RunWindow : Window
{
    /// <summary>How long it stays up after everything worked.</summary>
    internal const int StaysFor = 8;

    readonly ObservableCollection<RunRow> _rows = new();
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly System.Diagnostics.Stopwatch _step = new();
    RunRow? _now;
    Action? _next;
    double _percent = -1;
    bool _measured, _dragged;
    DateTime _closesAt = DateTime.MaxValue;
    string _sub = "";

    public event Action? StopRequested;
    public bool Running { get; private set; }
    public IReadOnlyList<RunRow> Steps => _rows;

    public RunWindow()
    {
        InitializeComponent();
        Rows.ItemsSource = _rows;
        _tick.Tick += (_, _) => Tick();
        SizeChanged += (_, _) => Center();
        IsVisibleChanged += (_, _) => { if (!IsVisible) _tick.Stop(); };
    }

    // ------------------------------------------------------------------ while it runs

    /// <param name="measured">Every step reports a percentage of its own, so the whole can show one too.</param>
    public void Start(string title, string sub, IEnumerable<string> steps, bool measured = false)
    {
        Running = true;
        _measured = measured;
        _dragged = false;
        _now = null; _next = null; _percent = -1; _closesAt = DateTime.MaxValue; _sub = sub;
        TitleText.Text = title;
        Mark.State = WorkState.Busy;
        _rows.Clear();
        foreach (var s in steps) _rows.Add(new RunRow { Label = s });
        Term.Clear();
        Details(false);
        Meter.SetResourceReference(LiveMark.FillProperty, "AccentBrush");
        BigText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        StopBtn.Visibility = Visibility.Visible; StopBtn.IsEnabled = true; StopBtn.Content = "Stop";
        KeepBtn.Visibility = CloseBtn.Visibility = NextBtn.Visibility = CopyBtn.Visibility = Visibility.Collapsed;
        ClosingText.Text = "";
        Scroller.ScrollToTop();
        Progress();
        _tick.Start();
    }

    /// <summary>Hides the Stop button: from here on stopping halfway would leave something half done.</summary>
    public void CannotStop() => StopBtn.Visibility = Visibility.Collapsed;

    public void Add(RunRow row) => _rows.Add(row);

    public void Now(int i, string? doing = null)
    {
        _now = _rows[i];
        _now.State = RunState.Now;
        _now.Said = doing ?? "";
        _now.Right = "";
        _percent = -1;
        _step.Restart();
        Progress();
        var row = _now;
        Dispatcher.BeginInvoke(() => (Rows.ItemContainerGenerator.ContainerFromItem(row) as FrameworkElement)?.BringIntoView(), DispatcherPriority.Loaded);
    }

    /// <summary>What the running step is doing at this moment.</summary>
    public void Say(string text)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Say(text)); return; }
        if (_now != null) _now.Said = text;
    }

    /// <summary>How far the running step is, 0 to 100, as Windows reports it. It never runs backwards.</summary>
    public void Percent(double p)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => Percent(p)); return; }
        if (_now == null || p <= _percent) return;
        _percent = Math.Min(p, 100);
        _now.Right = $"{(int)_percent}%";
        Progress();
    }

    static readonly Regex Share = new(@"(\d{1,3})(?:[.,]\d+)?\s?%", RegexOptions.Compiled);

    /// <summary>The percentage at the end of a line a Windows tool printed ("[====  62.3%  ]", "Stage: 44%; Total: 22%"), or null.</summary>
    public static double? ReadPercent(string line)
    {
        var all = Share.Matches(line);
        return all.Count > 0 && double.TryParse(all[^1].Groups[1].Value, out var p) && p <= 100 ? p : null;
    }

    public void End(int i, RunState state, string? said = null)
    {
        var row = _rows[i];
        row.State = state;
        if (said != null) row.Said = said;
        row.Right = state == RunState.Skip || !ReferenceEquals(row, _now) ? "" : Time(_step.Elapsed);
        if (ReferenceEquals(row, _now)) _now = null;
        _percent = -1;
        Progress();
    }

    /// <summary>"0:42" while it runs, "2 min 10 s" once it is known; nothing for under a second.</summary>
    static string Time(TimeSpan t) => t.TotalSeconds < 1 ? "" : t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min {t.Seconds} s" : $"{t.Seconds} s";

    void Progress()
    {
        var done = _rows.Count(r => r.State is not (RunState.Wait or RunState.Now));
        var share = _rows.Count == 0 ? 0 : (done + Math.Max(0, _percent) / 100) / _rows.Count;
        Meter.Level = Running ? Math.Min(share, 0.99) : 1;
        if (!Running) return;
        TaskbarProgress.Show("repair", share);
        BigText.Text = _measured ? $"{(int)(Math.Min(share, 0.99) * 100)}%" : _rows.Count > 1 ? $"{Math.Min(done + 1, _rows.Count)} of {_rows.Count}" : "";
        SubText.Text = (_measured && _rows.Count > 1 ? $"Step {Math.Min(done + 1, _rows.Count)} of {_rows.Count}. " : "") + _sub;
    }

    void Tick()
    {
        if (Running)
        {
            // no percentage from Windows: the time shows that it is still busy
            if (_now != null && _percent < 0 && _step.Elapsed.TotalSeconds >= 2) _now.Right = $"{(int)_step.Elapsed.TotalMinutes}:{_step.Elapsed.Seconds:00}";
            return;
        }
        if (_closesAt == DateTime.MaxValue) { _tick.Stop(); return; }
        var left = (_closesAt - DateTime.Now).TotalSeconds;
        if (left <= 0) { Hide(); return; }
        ClosingText.Text = $"Closes by itself in {(int)Math.Ceiling(left)} s";
    }

    // ------------------------------------------------------------------ the end

    /// <param name="stay">There is something to read or to do, so it doesn't close by itself.</param>
    /// <param name="next">The one button that takes you further: try again, or the tool that helps.</param>
    public void Finish(string title, string sub, bool good, bool stay, string? nextText = null, Action? next = null, string big = "Done")
    {
        Running = false;
        TaskbarProgress.End("repair", good);
        if (_now != null) { _now.State = RunState.Skip; _now.Right = ""; _now = null; }
        foreach (var r in _rows.Where(r => r.State == RunState.Wait)) { r.State = RunState.Skip; if (r.Said.Length == 0) r.Said = "Not reached"; }
        TitleText.Text = title;
        SubText.Text = sub;
        BigText.Text = big;
        Mark.State = good ? WorkState.Good : WorkState.Warn;
        BigText.SetResourceReference(TextBlock.ForegroundProperty, good ? "AccentBrush" : "AmberBrush");
        Meter.SetResourceReference(LiveMark.FillProperty, good ? "AccentBrush" : "AmberBrush");
        Progress();
        _next = next;
        StopBtn.Visibility = Visibility.Collapsed;
        CloseBtn.Visibility = Visibility.Visible;
        CopyBtn.Visibility = stay ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Visibility = next != null ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = nextText;
        // somebody reading the details keeps them
        stay |= Term.Visibility == Visibility.Visible;
        KeepBtn.Visibility = stay ? Visibility.Collapsed : Visibility.Visible;
        _closesAt = stay ? DateTime.MaxValue : DateTime.Now.AddSeconds(StaysFor);
        if (stay) CopyBtn.Visibility = Visibility.Visible;
        ClosingText.Text = "";
        Tick();
        if (IsActive) (next != null ? NextBtn : CloseBtn).Focus();
    }

    /// <summary>Shows these rows instead of the steps: what a check found.</summary>
    public void Show(IEnumerable<RunRow> rows)
    {
        _now = null;
        _rows.Clear();
        foreach (var r in rows) _rows.Add(r);
        Scroller.ScrollToTop();
    }

    /// <summary>Opens or closes what the Windows tools printed.</summary>
    public void Details(bool open)
    {
        Term.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open) Term.ToEnd();
        DetailsBtn.Content = open ? "Hide details" : "Show details";
    }

    void Keep()
    {
        _closesAt = DateTime.MaxValue;
        ClosingText.Text = "";
        KeepBtn.Visibility = Visibility.Collapsed;
        if (!Running) CopyBtn.Visibility = Visibility.Visible;
    }

    void OnDetails(object sender, RoutedEventArgs e) { Details(Term.Visibility != Visibility.Visible); Keep(); }
    void OnKeep(object sender, RoutedEventArgs e) { Keep(); CloseBtn.Focus(); }
    void OnClose(object sender, RoutedEventArgs e) { if (!Running) Hide(); }
    void OnNext(object sender, RoutedEventArgs e) { if (!Running) _next?.Invoke(); }
    void OnAct(object sender, RoutedEventArgs e) { if (!Running && ((FrameworkElement)sender).DataContext is RunRow { Act: { } act }) act(); }

    void OnStop(object sender, RoutedEventArgs e)
    {
        StopBtn.IsEnabled = false; StopBtn.Content = "Stopping…";
        StopRequested?.Invoke();
    }

    async void OnCopy(object sender, RoutedEventArgs e)
    {
        Keep();
        var text = TitleText.Text + Environment.NewLine + SubText.Text + Environment.NewLine + Environment.NewLine +
                   string.Join(Environment.NewLine, _rows.Select(r => r.Label + (r.Said.Length > 0 ? ": " + r.Said : ""))) + Environment.NewLine + Environment.NewLine + Term.All;
        try { Clipboard.SetText(text); CopyBtn.Content = "Copied"; }
        catch (System.Runtime.InteropServices.ExternalException) { CopyBtn.Content = "Couldn't copy"; }   // another program holds the clipboard
        await Task.Delay(1500);
        CopyBtn.Content = "Copy details";
    }

    // ------------------------------------------------------------------ the window itself

    void OnDrag(object sender, MouseButtonEventArgs e)
    {
        _dragged = true;
        try { DragMove(); } catch (InvalidOperationException) { }   // the button was let go already
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !Running) { e.Handled = true; Hide(); return; }
        base.OnPreviewKeyDown(e);
    }

    /// <summary>It grows and shrinks with its steps, so it is put in the middle of the app again, unless you moved it.</summary>
    void Center()
    {
        if (_dragged || Owner is not { IsLoaded: true } o || PresentationSource.FromVisual(o)?.CompositionTarget is not { } t) return;
        var at = t.TransformFromDevice.Transform(o.PointToScreen(new Point(0, 0)));
        Left = at.X + (o.ActualWidth - ActualWidth) / 2;
        Top = at.Y + Math.Max(8, (o.ActualHeight - ActualHeight) / 2);
    }

    /// <summary>Opens it over the app, never taller or wider than it.</summary>
    public void Open()
    {
        if (Owner is { ActualHeight: > 0 } o)
        {
            MaxHeight = Math.Clamp(o.ActualHeight - 30, 420, 860);
            Width = Math.Clamp(o.ActualWidth - 60, 620, 840);
        }
        if (!IsVisible) Show();
        Center();
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // never lose a running repair by closing its window (use Stop first)
        if (Running) e.Cancel = true;
        base.OnClosing(e);
    }
}
