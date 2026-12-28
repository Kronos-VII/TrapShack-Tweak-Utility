using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Controls;

namespace TrapShack.Ui;


/// <summary>
/// The panel that slides up at the bottom of the window while changes are applied or undone: a live percentage and bar,
/// the step in progress, then a short result. It never blocks the page behind it. Every method must be called on the UI thread.
/// </summary>
public partial class ProgressDock : UserControl
{
    const string Ok = "AccentBrush", Warn = "AmberBrush";   // by name, so they follow the colours when those change

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    readonly List<string> _names = new();
    TaskCompletionSource? _closed;
    double _shown, _target;
    int _count, _doneCount, _running = -1, _version;
    double _stepFrac;
    string _stepName = "";
    bool _finished, _autoClose;
    DateTime _finishedAt;

    public bool CancelRequested { get; private set; }

    // ---------------------------------------------------------------- console
    bool _consoleOn;

    void Append(string line)
    {
        var kind = line.StartsWith("PS>") || line.StartsWith("> ") ? TrapShack.Core.TermKind.Command
                 : line.StartsWith("! ") ? TrapShack.Core.TermKind.Error : TrapShack.Core.TermKind.Output;
        if (kind == TrapShack.Core.TermKind.Command) ConsoleTerm.Command(line.StartsWith("PS>") ? line[3..].Trim() : line[2..]);
        else ConsoleTerm.Line(kind == TrapShack.Core.TermKind.Error ? line[2..] : line, false, kind);
    }

    void ShowConsole(bool on)
    {
        _consoleOn = on;
        ConsoleTerm.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ConsoleBtn.Content = on ? "Hide details" : "Show details";
    }

    /// <summary>Raised when the user shows or hides the console, so the main window can remember it.</summary>
    public event Action<bool>? ConsoleToggled;

    /// <summary>Sets the console's starting state from the saved settings.</summary>
    public void SetConsole(bool on) => ShowConsole(on);

    void OnToggleConsole(object sender, RoutedEventArgs e)
    {
        ShowConsole(!_consoleOn);
        Keep();   // somebody who opens the details wants to read them
        ConsoleToggled?.Invoke(_consoleOn);
    }

    public ProgressDock()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        TrapShack.Core.Log.Console += line => Dispatcher.BeginInvoke(new Action(() => Append(line)));

        _timer.Tick += (_, _) => Tick();
    }

    // ---------------------------------------------------------------- lifecycle

    public void Begin(string title, IReadOnlyList<(string Name, string Detail)> steps, bool canCancel)
    {
        _version++;
        _closed = new TaskCompletionSource();
        _finished = false; _autoClose = false; CancelRequested = false;
        _count = steps.Count; _doneCount = 0; _running = -1; _shown = 0; _target = 0;
        _names.Clear();
        foreach (var s in steps) _names.Add(s.Name);

        TitleText.Text = title;
        SubText.Text = _count > 0 ? "Getting ready…" : "";
        SubText.TextWrapping = TextWrapping.NoWrap;
        SubText.ToolTip = null;
        PercentText.Text = "0%";
        Bar.Level = 0;
        Spin.Visibility = Visibility.Visible;
        Glyph.Visibility = Visibility.Collapsed;
        CloseBtn.Visibility = KeepBtn.Visibility = Visibility.Collapsed;
        ClosingText.Text = "";
        CancelBtn.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
        CancelBtn.IsEnabled = true;

        Visibility = Visibility.Visible;
        if (_consoleOn) ShowConsole(true);
        SetBarColor(Ok);
        PercentText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        Card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
        Slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        SpinRot.BeginAnimation(RotateTransform.AngleProperty,
            new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever });
        _timer.Start();
        TaskbarProgress.Show("apply", 0);
    }

    public void StartStep(int i, string? what = null)
    {
        _running = i; _stepFrac = 0;
        var name = what ?? (i >= 0 && i < _names.Count ? _names[i] : "");
        _stepName = _count > 1 ? $"{Math.Min(i + 1, _count)} of {_count}: {name}" : name;
        SubText.Text = _stepName;
        Retarget();
    }

    public void EndStep(int i)
    {
        _doneCount = Math.Max(_doneCount, i + 1);
        if (_running == i) { _running = -1; _stepFrac = 0; }
        Retarget();
    }

    void Retarget() =>
        _target = _count == 0 ? 0 : Math.Min(99.0, (_doneCount + (_running >= 0 ? (_stepFrac > 0 ? _stepFrac : 0.05) : 0)) / _count * 100.0);

    /// <summary>Progress inside the step that is running (a download, say): fraction 0-1 and a short line such as "48 of 120 MB, 40%".</summary>
    public void SetStepProgress(double fraction, string? detail)
    {
        if (_running < 0 || _finished || CancelRequested) return;   // after Stop the line keeps saying that it is stopping
        _stepFrac = Math.Clamp(fraction, 0, 1);
        SubText.Text = string.IsNullOrEmpty(detail) ? _stepName : _stepName + ", " + detail;
        Retarget();
    }

    public void Finish(string heading, string note, int verified, int failed, bool autoClose)
    {
        _finished = true;
        _running = -1;
        var bad = failed > 0;
        _target = bad && verified == 0 ? Math.Max(_target, 1) : 100;
        TitleText.Text = heading;
        SubText.Text = note;
        SubText.TextWrapping = TextWrapping.Wrap;   // the result may need a few lines: what changed, what didn't and why
        SubText.ToolTip = note;
        SpinRot.BeginAnimation(RotateTransform.AngleProperty, null);
        Spin.Visibility = Visibility.Collapsed;
        Glyph.Glyph = bad ? "\uE7BA" : "\uE73E";
        Glyph.SetResourceReference(SectionIcon.ForegroundProperty, bad ? Warn : Ok);
        Glyph.Visibility = Visibility.Visible;
        CancelBtn.Visibility = Visibility.Collapsed;
        CloseBtn.Visibility = Visibility.Visible;
        _autoClose = autoClose && !bad;
        KeepBtn.Visibility = _autoClose ? Visibility.Visible : Visibility.Collapsed;
        _finishedAt = DateTime.Now;
        SetBarColor(bad ? Warn : Ok);
        TaskbarProgress.End("apply", !bad);
        _closed?.TrySetResult();   // the page is free again straight away; the panel just stays up for a moment
    }

    void SetBarColor(string brush)
    {
        Bar.SetResourceReference(LiveMark.FillProperty, brush);
        PercentText.SetResourceReference(TextBlock.ForegroundProperty, brush == Ok ? "TextBrush" : brush);
    }

    void Tick()
    {
        _shown += (_target - _shown) * 0.18;
        if (Math.Abs(_target - _shown) < 0.2) _shown = _target;
        Bar.SetNow(_shown / 100.0);
        PercentText.Text = $"{(int)Math.Round(_shown)}%";
        if (!_finished) { TaskbarProgress.Show("apply", _shown / 100); return; }
        if (!_autoClose) { if (_shown == _target) _timer.Stop(); }   // it waits for its Close button: nothing moves any more
        else
        {
            var left = StaysFor - (DateTime.Now - _finishedAt).TotalSeconds;
            if (left <= 0) Hide();
            else ClosingText.Text = $"Closes by itself in {(int)Math.Ceiling(left)} s";
        }
    }

    /// <summary>How long the result stays up when everything worked.</summary>
    const double StaysFor = 8;

    void Keep()
    {
        if (!_autoClose) return;
        _autoClose = false;
        KeepBtn.Visibility = Visibility.Collapsed;
        ClosingText.Text = "";
    }

    void OnKeep(object sender, RoutedEventArgs e) => Keep();

    public void Dismiss() => Hide();

    public Task WaitClosedAsync() => _closed?.Task ?? Task.CompletedTask;

    void Hide()
    {
        _timer.Stop();
        TaskbarProgress.End("apply");
        SpinRot.BeginAnimation(RotateTransform.AngleProperty, null);
        _closed?.TrySetResult();
        var v = ++_version;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => { if (v == _version) Visibility = Visibility.Collapsed; };
        Card.BeginAnimation(OpacityProperty, fade);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(20, TimeSpan.FromMilliseconds(180)));
    }

    void OnClose(object sender, RoutedEventArgs e) => Hide();

    void OnCancel(object sender, RoutedEventArgs e)
    {
        CancelRequested = true;
        CancelBtn.IsEnabled = false;
        SubText.Text = "Stopping after the current step…";
    }
}
