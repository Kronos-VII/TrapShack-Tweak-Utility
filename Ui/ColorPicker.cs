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
/// One bar of the colour picker: a row of slanted pieces, cut like the letters of the logo, each in the colour you would
/// get there. Click, drag, or use the arrow keys.
/// </summary>
public sealed class ColorBar : FrameworkElement
{
    const double Pitch = 15, Space = 3, Lean = 0.31;   // the logo's letters lean 31 to the side for every 100 down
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

    static Geometry Slanted(double x, double top, double width, double height)
    {
        var lean = height * Lean;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x + lean, top), true, true);
            c.PolyLineTo(new[] { new Point(x + lean + width, top), new Point(x + width, top + height), new Point(x, top + height) }, true, true);
        }
        g.Freeze();
        return g;
    }

    const double TrackHeight = 24, HandleWidth = 14;
    double Room => Math.Max(1, ActualWidth - TrackHeight * Lean - HandleWidth);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));   // the gaps answer the mouse too
        var count = Math.Max(8, (int)((w - TrackHeight * Lean + Space) / Pitch));
        var piece = (w - TrackHeight * Lean + Space) / count;
        var top = (h - TrackHeight) / 2;
        for (var i = 0; i < count; i++)
        {
            var fill = new SolidColorBrush(At((double)i / (count - 1)));
            fill.Freeze();
            dc.DrawGeometry(fill, null, Slanted(i * piece, top, piece - Space, TrackHeight));
        }

        // the handle: a taller piece in the colour that is set now, with a dark gap and a light edge, so it stands out on any colour
        const double tall = 34;
        var x = Value * Room + TrackHeight * Lean / 2 - tall * Lean / 2;
        var shape = Slanted(x, (h - tall) / 2, HandleWidth, tall);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xD0, 0, 0, 0)), 7) { LineJoin = PenLineJoin.Round }, shape);
        dc.DrawGeometry(new SolidColorBrush(Part == ColorPart.Hue ? At(Value) : State.Color), new Pen(Brushes.White, 2.5) { LineJoin = PenLineJoin.Round }, shape);
    }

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

    void Pick(MouseEventArgs e) => Value = (e.GetPosition(this).X - (TrackHeight * Lean + HandleWidth) / 2) / Room;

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
