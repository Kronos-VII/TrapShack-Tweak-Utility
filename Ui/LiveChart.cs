using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>How a line looks. Each part of the PC keeps its own look, whatever else is on the graph.</summary>
public enum LineInk { Accent, Strong, StrongDashed, Quiet }

/// <summary>One reading: when it was taken (seconds on <see cref="LiveChart.Clock"/>) and what it said.</summary>
public readonly record struct LivePoint(double At, double Value);

/// <summary>One line on the live graph.</summary>
public sealed record LiveLine(string Name, LineInk Ink, IReadOnlyList<LivePoint> Points);

/// <summary>
/// The last minute (or ten, or the last hour) as smooth lines that glide to the left without a step. The lines are drawn once per reading and then
/// only moved by the graphics card, so the motion costs next to nothing. The right edge runs two seconds behind, which is
/// what lets a line curve into its next reading instead of jumping to it. Hold the mouse over it to read any moment.
/// </summary>
public sealed class LiveChart : FrameworkElement
{
    /// <summary>Seconds across the graph, behind the clock, and drawn ahead of the right edge.</summary>
    const double Lag = 2.2, Runway = 5;
    double Span = 60;
    /// <summary>Readings further apart than this are not joined: nothing was measured in between.</summary>
    double Gap => Span <= 60 ? 15 : 45;
    const double LeftRoom = 52, RightRoom = 12, TopRoom = 12, BottomRoom = 30;

    static readonly Stopwatch Watch = Stopwatch.StartNew();
    /// <summary>Seconds since the app started.</summary>
    public static double Clock => Watch.Elapsed.TotalSeconds;

    static DependencyProperty Ink(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(LiveChart),
        new PropertyMetadata(Brushes.Transparent, (d, _) => ((LiveChart)d).Redraw()));
    static readonly DependencyProperty AccentInk = Ink("AccentInk"), StrongInk = Ink("StrongInk"), QuietInk = Ink("QuietInk"),
        RuleInk = Ink("RuleInk"), LabelInk = Ink("LabelInk"), SurfaceInk = Ink("SurfaceInk"), BoxInk = Ink("BoxInk"), BoxEdgeInk = Ink("BoxEdgeInk");
    Brush Get(DependencyProperty p) => (Brush)GetValue(p);

    // the grid at the back, the lines behind a fixed window, the points at their ends, and what the mouse reads on top
    readonly DrawingVisual _back = new(), _lines = new(), _hover = new();
    readonly ContainerVisual _window = new(), _dots = new();
    readonly VisualCollection _parts;
    readonly TranslateTransform _glide = new();

    IReadOnlyList<LiveLine> _data = Array.Empty<LiveLine>();
    string _unit = "°";
    bool _percent, _live = true, _hooked;
    double _low = 20, _high = 80, _lowTo = 20, _highTo = 80;
    Point? _mouse;

    public LiveChart()
    {
        _parts = new VisualCollection(this) { _back, _window, _dots, _hover };
        _window.Children.Add(_lines);
        _lines.Transform = _glide;
        SetResourceReference(AccentInk, "AccentBrush"); SetResourceReference(StrongInk, "TextBrush"); SetResourceReference(QuietInk, "FaintBrush");
        SetResourceReference(RuleInk, "Ink_1CFFFFFF"); SetResourceReference(LabelInk, "MutedBrush"); SetResourceReference(SurfaceInk, "InsetFillBrush");
        SetResourceReference(BoxInk, "PopupFillBrush"); SetResourceReference(BoxEdgeInk, "PopupEdgeBrush");
        SizeChanged += (_, _) => Redraw();
        IsVisibleChanged += (_, _) => Redraw();
        MouseMove += (_, e) => { _mouse = e.GetPosition(this); Hook(); };
        MouseLeave += (_, _) => { _mouse = null; DrawHover(); };
    }

    protected override int VisualChildrenCount => _parts.Count;
    protected override Visual GetVisualChild(int index) => _parts[index];

    /// <summary>Shows these lines. Percentages keep the whole 0 to 100; temperatures get a scale that fits them.</summary>
    /// <param name="live">False while the app is behind another window: the graph then stands still between readings.</param>
    public void Show(IReadOnlyList<LiveLine> lines, bool percent, bool live, double span = 60)
    {
        var switched = percent != _percent || span != Span;
        Span = span;
        _data = lines; _percent = percent; _unit = percent ? " %" : "°"; _live = live;
        FitScale(switched);
        if (switched || !IsVisible) (_low, _high) = (_lowTo, _highTo);
        else if (_low != _lowTo || _high != _highTo) Hook();
        Redraw();
    }

    // ------------------------------------------------------------------------------------------ scale
    double Newest => _data.SelectMany(l => l.Points).Select(p => p.At).DefaultIfEmpty(Clock).Max();
    /// <summary>The moment at the right edge.</summary>
    double Edge => _live ? Clock - Lag : Math.Min(Clock, Newest);
    Rect Plot => new(LeftRoom, TopRoom, Math.Max(1, ActualWidth - LeftRoom - RightRoom), Math.Max(1, ActualHeight - TopRoom - BottomRoom));
    double Y(double value) => Plot.Bottom - (value - _low) / (_high - _low) * Plot.Height;

    void FitScale(bool afresh)
    {
        if (_percent) { (_lowTo, _highTo) = (0, 100); return; }
        var from = Clock - Span - Lag;
        var seen = _data.SelectMany(l => l.Points).Where(p => p.At >= from).Select(p => p.Value).ToList();
        if (seen.Count == 0) return;
        double min = seen.Min(), max = seen.Max();
        var low = Math.Max(0, Math.Floor((min - 5) / 10) * 10);
        var high = Math.Max(low + 40, Math.Ceiling((max + 5) / 10) * 10);
        // the scale only moves when the lines need it to, not with every little change
        var fits = min >= _lowTo + 2 && max <= _highTo - 2 && _highTo - _lowTo <= high - low + 10;
        if (afresh || !fits) (_lowTo, _highTo) = (low, high);
    }

    // ------------------------------------------------------------------------------------------ the curve
    /// <summary>The slope at a reading, chosen so the curve never swings past the readings themselves.</summary>
    double Slope(IReadOnlyList<LivePoint> p, int i)
    {
        if (i == 0 || i == p.Count - 1) return 0;
        double before = p[i].At - p[i - 1].At, after = p[i + 1].At - p[i].At;
        if (before <= 0 || after <= 0 || before > Gap || after > Gap) return 0;
        double a = (p[i].Value - p[i - 1].Value) / before, b = (p[i + 1].Value - p[i].Value) / after;
        return a * b <= 0 ? 0 : 2 * a * b / (a + b);
    }

    /// <summary>What the line says at a moment, or null where nothing was measured.</summary>
    double? At(IReadOnlyList<LivePoint> p, double t)
    {
        for (var i = p.Count - 1; i > 0; i--)
        {
            if (p[i - 1].At > t) continue;
            var d = p[i].At - p[i - 1].At;
            if (t > p[i].At || d <= 0 || d > Gap) return null;
            double u = (t - p[i - 1].At) / d, u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * p[i - 1].Value + (u3 - 2 * u2 + u) * d * Slope(p, i - 1)
                 + (-2 * u3 + 3 * u2) * p[i].Value + (u3 - u2) * d * Slope(p, i);
        }
        return null;
    }

    // ------------------------------------------------------------------------------------------ drawing
    Brush BrushFor(LineInk ink) => Get(ink switch { LineInk.Accent => AccentInk, LineInk.Quiet => QuietInk, _ => StrongInk });

    Pen PenFor(LineInk ink)
    {
        var pen = new Pen(BrushFor(ink), ink == LineInk.Accent ? 2.6 : 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (ink == LineInk.StrongDashed) { pen.DashStyle = new DashStyle(new double[] { 3, 3 }, 0); pen.DashCap = PenLineCap.Round; }
        if (pen.CanFreeze) pen.Freeze();
        return pen;
    }

    FormattedText Words(string text, double size, DependencyProperty ink, bool bold = false) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)FindResource("AppFont"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
        size, Get(ink), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    void Redraw()
    {
        _glide.BeginAnimation(TranslateTransform.XProperty, null);
        _dots.Children.Clear();   // and with them their motion
        if (!IsVisible || ActualWidth < 120 || ActualHeight < 80) return;
        var edge = Edge;
        DrawBack();
        DrawLines(edge);
        DrawDots(edge);
        DrawHover();
    }

    void DrawBack()
    {
        var plot = Plot;
        _window.Clip = new RectangleGeometry(new Rect(plot.Left, 0, plot.Width, ActualHeight));
        using var dc = _back.RenderOpen();
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // so the whole graph answers the mouse
        var rule = new Pen(Get(RuleInk), 1);
        var span = _highTo - _lowTo;
        var step = _percent ? 25 : span <= 60 ? 10 : 20;
        for (var v = _lowTo; v <= _highTo + 0.1; v += step)
        {
            var y = Math.Round(Y(v)) + 0.5;
            if (y < plot.Top - 1 || y > plot.Bottom + 1) continue;
            dc.DrawLine(rule, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Words($"{v:0}{_unit}", 13.5, LabelInk);
            dc.DrawText(label, new Point(plot.Left - 12 - label.Width, y - label.Height / 2));
        }
        foreach (var (ago, text) in Marks())
        {
            var label = Words(text, 13.5, LabelInk);
            var x = plot.Right - ago / Span * plot.Width;
            if (ago != 0 && ago != Span) dc.DrawLine(rule, new Point(Math.Round(x) + 0.5, plot.Top), new Point(Math.Round(x) + 0.5, plot.Bottom));   // a fine line over each time
            dc.DrawText(label, new Point(ago == Span ? x : ago == 0 ? x - label.Width : x - label.Width / 2, plot.Bottom + 9));
        }
    }

    /// <summary>What is written under the graph: how long ago, and the words for it.</summary>
    (int Ago, string Text)[] Marks() => Span switch
    {
        <= 60 => new[] { (60, "1 minute ago"), (45, "45 s"), (30, "30 s"), (15, "15 s"), (0, "Now") },
        <= 600 => new[] { (600, "10 minutes ago"), (480, "8 min"), (360, "6 min"), (240, "4 min"), (120, "2 min"), (0, "Now") },
        _ => new[] { (3600, "1 hour ago"), (2700, "45 min"), (1800, "30 min"), (900, "15 min"), (0, "Now") },
    };

    /// <summary>"12 minutes ago, 8:42 PM": on a longer stretch the time of day says more than the seconds.</summary>
    string When(double ago) => Span <= 60
        ? ago < 1 ? "Now" : ago < 1.5 ? "1 second ago" : $"{ago:0} seconds ago"
        : (ago < 30 ? "Now" : ago < 90 ? "1 minute ago" : $"{ago / 60:0} minutes ago") + ", " + DateTime.Now.AddSeconds(-ago).ToShortTimeString();

    void DrawLines(double edge)
    {
        var plot = Plot;
        double X(double t) => plot.Right - (edge - t) / Span * plot.Width;
        using (var dc = _lines.RenderOpen())
            foreach (var line in _data.Reverse())   // the first one lies on top
            {
                var p = line.Points;
                var start = 0;
                while (start < p.Count - 2 && p[start + 1].At < edge - Span) start++;
                if (p.Count - start < 2) continue;
                var curve = new StreamGeometry();
                var under = line.Ink == LineInk.Accent ? new StreamGeometry() : null;
                using (var c = curve.Open())
                using (var u = under?.Open())
                {
                    var open = false;
                    for (var i = start + 1; i < p.Count; i++)
                    {
                        var d = p[i].At - p[i - 1].At;
                        var from = new Point(X(p[i - 1].At), Y(p[i - 1].Value));
                        if (d <= 0 || d > Gap)
                        {
                            if (open) u?.LineTo(new Point(from.X, plot.Bottom), false, false);
                            open = false;
                            continue;
                        }
                        if (!open)
                        {
                            c.BeginFigure(from, false, false);
                            u?.BeginFigure(new Point(from.X, plot.Bottom), true, true);
                            u?.LineTo(from, false, false);
                            open = true;
                        }
                        var to = new Point(X(p[i].At), Y(p[i].Value));
                        var one = new Point(X(p[i - 1].At + d / 3), Y(p[i - 1].Value + Slope(p, i - 1) * d / 3));
                        var two = new Point(X(p[i].At - d / 3), Y(p[i].Value - Slope(p, i) * d / 3));
                        c.BezierTo(one, two, to, true, true);
                        u?.BezierTo(one, two, to, false, false);
                    }
                    if (open) u?.LineTo(new Point(X(p[^1].At), plot.Bottom), false, false);
                }
                curve.Freeze();
                if (under != null && Get(AccentInk) is SolidColorBrush { Color: var a })
                {
                    under.Freeze();
                    var wash = new LinearGradientBrush(Color.FromArgb(0x4A, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B), 90)
                    { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, plot.Top), EndPoint = new Point(0, plot.Bottom) };
                    wash.Freeze();
                    dc.DrawGeometry(wash, null, under);
                }
                dc.DrawGeometry(null, PenFor(line.Ink), curve);
            }
        if (_live) _glide.BeginAnimation(TranslateTransform.XProperty, Calm(new DoubleAnimation(0, -Runway / Span * plot.Width, TimeSpan.FromSeconds(Runway))));
    }

    /// <summary>The lines move a few pixels a second: sixty steps are smooth, and a fast screen would only cost more.</summary>
    static T Calm<T>(T motion) where T : Timeline { Timeline.SetDesiredFrameRate(motion, 60); return motion; }

    /// <summary>The bright point at the end of each line; it rides along the curve as the line glides past.</summary>
    void DrawDots(double edge)
    {
        foreach (var line in _data.Reverse())
        {
            if (At(line.Points, edge) is not { } value) continue;
            var move = new TranslateTransform(Plot.Right, Y(value));
            var dot = new DrawingVisual { Transform = move };
            using (var dc = dot.RenderOpen())
            {
                var ink = BrushFor(line.Ink);
                if (ink is SolidColorBrush { Color: var c }) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x38, c.R, c.G, c.B)), null, default, 10, 10);
                dc.DrawEllipse(Get(SurfaceInk), null, default, 6.5, 6.5);
                dc.DrawEllipse(ink, null, default, 4.5, 4.5);
            }
            _dots.Children.Add(dot);
            if (!_live) continue;
            var path = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(Runway) };
            for (var s = 0.0; s <= Runway; s += 0.1)
                if (At(line.Points, edge + s) is { } v) path.KeyFrames.Add(new LinearDoubleKeyFrame(Y(v), TimeSpan.FromSeconds(s)));
            if (path.KeyFrames.Count > 1) move.BeginAnimation(TranslateTransform.YProperty, Calm(path));
        }
    }

    void DrawHover()
    {
        using var dc = _hover.RenderOpen();
        var plot = Plot;
        if (_mouse is not { } m || m.X < plot.Left || m.X > plot.Right || m.Y > plot.Bottom + 8) return;
        var ago = (plot.Right - m.X) / plot.Width * Span;
        var t = Edge - ago;
        var said = _data.Select(l => (Line: l, Value: At(l.Points, t) ?? double.NaN)).Where(x => !double.IsNaN(x.Value)).ToList();
        if (said.Count == 0) return;

        dc.DrawLine(new Pen(Get(LabelInk), 1) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) }, new Point(m.X, plot.Top), new Point(m.X, plot.Bottom));
        foreach (var (line, value) in said)
        {
            dc.DrawEllipse(Get(SurfaceInk), null, new Point(m.X, Y(value)), 6, 6);
            dc.DrawEllipse(BrushFor(line.Ink), null, new Point(m.X, Y(value)), 4, 4);
        }

        const double pad = 14, rowHeight = 23;
        var head = Words(When(ago), 13.5, LabelInk);
        var rows = said.Select(x => (x.Line.Ink, Name: Words(x.Line.Name, 14.5, StrongInk), Value: Words($"{x.Value:0}{_unit}", 14.5, StrongInk, true))).ToList();
        var width = Math.Max(head.Width, rows.Max(r => 26 + r.Name.Width + 24 + r.Value.Width)) + 2 * pad;
        var height = 34 + rows.Count * rowHeight + 8;
        var left = m.X + 18 + width > plot.Right ? m.X - 18 - width : m.X + 18;
        var top = Math.Clamp(m.Y - height / 2, plot.Top, Math.Max(plot.Top, plot.Bottom - height));
        dc.DrawRoundedRectangle(Get(BoxInk), new Pen(Get(BoxEdgeInk), 1), new Rect(left, top, width, height), 8, 8);
        dc.DrawText(head, new Point(left + pad, top + 9));
        for (var i = 0; i < rows.Count; i++)
        {
            var y = top + 33 + i * rowHeight;
            dc.DrawLine(PenFor(rows[i].Ink), new Point(left + pad + 1, y + 10), new Point(left + pad + 16, y + 10));
            dc.DrawText(rows[i].Name, new Point(left + pad + 26, y));
            dc.DrawText(rows[i].Value, new Point(left + width - pad - rows[i].Value.Width, y));
        }
    }

    // ------------------------------------------------------------------------------------------ frame by frame, only while needed
    void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        _drawn = Clock - 1 / 60.0;
        CompositionTarget.Rendering += OnFrame;
    }

    double _drawn;

    void OnFrame(object? sender, EventArgs e)
    {
        var passed = Clock - _drawn;
        if (passed < 0.008) return;   // a fast screen asks far more often than anyone can see
        _drawn += passed;
        var easing = _low != _lowTo || _high != _highTo;
        if (easing)
        {
            var part = 1 - Math.Exp(-Math.Min(passed, 0.03) / 0.09);
            double Nearer(double at, double to) => Math.Abs(to - at) < 0.05 ? to : at + (to - at) * part;
            (_low, _high) = (Nearer(_low, _lowTo), Nearer(_high, _highTo));
            Redraw();
        }
        else if (_mouse != null) DrawHover();
        if (IsVisible && (easing || _mouse != null)) return;
        CompositionTarget.Rendering -= OnFrame;
        _hooked = false;
    }
}

/// <summary>The short piece of line beside a name in the graph's legend, drawn the way that line is.</summary>
public sealed class LineSample : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(LineInk), typeof(LineSample),
        new FrameworkPropertyMetadata(LineInk.Accent, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((LineSample)d).Follow()));
    static readonly DependencyProperty BrushProperty = DependencyProperty.Register("Brush", typeof(Brush), typeof(LineSample),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public LineInk Ink { get => (LineInk)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    public LineSample() { Width = 22; Height = 12; Follow(); }
    void Follow() => SetResourceReference(BrushProperty, Ink switch { LineInk.Accent => "AccentBrush", LineInk.Quiet => "FaintBrush", _ => "TextBrush" });

    protected override void OnRender(DrawingContext dc)
    {
        var pen = new Pen((Brush)GetValue(BrushProperty), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (Ink == LineInk.StrongDashed) { pen.DashStyle = new DashStyle(new double[] { 1.5, 2 }, 0); pen.DashCap = PenLineCap.Round; }
        dc.DrawLine(pen, new Point(2, ActualHeight / 2), new Point(ActualWidth - 2, ActualHeight / 2));
    }
}
