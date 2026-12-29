using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>The colour being picked, shared by the three bars.</summary>
public sealed class HsvState
{
    public double H { get; set; }
    public double S { get; set; } = 1;
    public double V { get; set; } = 1;
    public Color Color => AccentTheme.FromHsv(H, S, V);
    public void Set(Color c) { var (h, s, v) = AccentTheme.ToHsv(c); if (s > 0.001 || v < 0.001) H = h; S = s; V = v; }
}

/// <summary>What a bar changes.</summary>
public enum ColorPart { Hue, Richness, Brightness }

/// <summary>
/// One slider of the colour picker: a thin line in the colours you would get along it, with a round knob on the one that is set.
/// Click, drag, or use the arrow keys.
/// </summary>
public sealed class ColorBar : FrameworkElement
{
    const double Darkest = 0.05;                       // never fully black: the app would vanish

    public ColorPart Part { get; set; }
    public HsvState State { get; set; } = new();
    /// <summary>While the colour is changing, and once when it has been chosen.</summary>
    public event Action? Picking, Picked;
    bool _drag, _keyed;

    public ColorBar()
    {
        Cursor = Cursors.Hand; Height = 38; Focusable = true;
        SetResourceReference(FocusVisualStyleProperty, "FocusRing");
    }

    public void Redraw() => InvalidateVisual();

    /// <summary>Where the bar stands, 0 to 1.</summary>
    internal double Value
    {
        get => Part switch { ColorPart.Hue => State.H / 360, ColorPart.Richness => State.S, _ => State.V };
        set
        {
            value = Math.Clamp(value, 0, 1);
            if (Part == ColorPart.Hue) State.H = Math.Min(359.5, value * 360);
            else if (Part == ColorPart.Richness) State.S = value;
            else State.V = Math.Max(Darkest, value);
            InvalidateVisual();
            Picking?.Invoke();
        }
    }

    internal void Choose() => Picked?.Invoke();

    /// <summary>The colour at a point of the bar, with the other two parts left as they are.</summary>
    Color At(double v) => Part switch
    {
        ColorPart.Hue => AccentTheme.FromHsv(v * 359.5, 0.86, 0.94),
        ColorPart.Richness => AccentTheme.FromHsv(State.H, v, Math.Max(0.45, State.V)),
        _ => AccentTheme.FromHsv(State.H, State.S, Math.Max(Darkest, v)),
    };

    const double TrackHeight = 5.6, Knob = 18.8;
    double Room => Math.Max(1, ActualWidth - Knob);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 40) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // all of it answers the mouse, not only the thin line
        var colours = new GradientStopCollection();
        for (var i = 0; i <= 12; i++) colours.Add(new GradientStop(At(i / 12.0), i / 12.0));
        var fill = new LinearGradientBrush(colours, 0);
        fill.Freeze();
        dc.DrawRoundedRectangle(fill, null, new Rect(0, (h - TrackHeight) / 2, w, TrackHeight), TrackHeight / 2, TrackHeight / 2);

        // the knob: white, with a fine dark edge so it stands out on the light theme and on pale colours
        var at = new Point(Knob / 2 + Value * Room, h / 2);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x50, 0, 0, 0)), null, new Point(at.X, at.Y + 0.8), Knob / 2 + 0.9, Knob / 2 + 0.9);
        dc.DrawEllipse(Brushes.White, null, at, Knob / 2, Knob / 2);
        if (_drag || IsMouseOver) dc.DrawEllipse(new SolidColorBrush(Part == ColorPart.Hue ? At(Value) : State.Color), null, at, 4.7, 4.7);
    }

    protected override void OnMouseEnter(MouseEventArgs e) => InvalidateVisual();
    protected override void OnMouseLeave(MouseEventArgs e) => InvalidateVisual();

    // ---------------------------------------------------------------------------------- mouse and keyboard
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus(); _drag = true; CaptureMouse(); Pick(e); e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e) { if (_drag) Pick(e); }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if (!_drag) return;
        _drag = false;
        Choose();
    }

    void Pick(MouseEventArgs e) => Value = (e.GetPosition(this).X - Knob / 2) / Room;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double? to = e.Key switch
        {
            Key.Left or Key.Down => Value - 0.01,
            Key.Right or Key.Up => Value + 0.01,
            Key.PageDown => Value - 0.1,
            Key.PageUp => Value + 0.1,
            Key.Home => 0,
            Key.End => 1,
            _ => null,
        };
        if (to is not { } v) return;
        Value = v; _keyed = true; e.Handled = true;
    }

    protected override void OnKeyUp(KeyEventArgs e) => Finish();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => Finish();
    void Finish() { if (_keyed) { _keyed = false; Choose(); } }

    // ---------------------------------------------------------------------------------- screen readers
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    sealed class Peer(ColorBar bar) : FrameworkElementAutomationPeer(bar), IRangeValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => nameof(ColorBar);
        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.RangeValue ? this : base.GetPattern(pattern);
        public double Value => Math.Round(bar.Value * 100);
        public bool IsReadOnly => false;
        public double Minimum => 0;
        public double Maximum => 100;
        public double SmallChange => 1;
        public double LargeChange => 10;
        public void SetValue(double value) { if (!bar.IsEnabled) throw new ElementNotEnabledException(); bar.Value = value / 100; bar.Choose(); }
    }
}
