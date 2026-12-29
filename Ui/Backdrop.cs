using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// What lies behind the pages: on the Dashboard two stepped lines with a glow under them, one from each side, that end on the
/// row of hardware boxes; on every other page two slanted lights at the top right. Drawn in the accent, never in the way of the mouse.
/// </summary>
public sealed class Backdrop : FrameworkElement
{
    public static readonly DependencyProperty HomeProperty = DependencyProperty.Register(nameof(Home), typeof(bool), typeof(Backdrop),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(Backdrop),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>How far the Dashboard is scrolled down.</summary>
    public static readonly DependencyProperty ShiftProperty = DependencyProperty.Register(nameof(Shift), typeof(double), typeof(Backdrop),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>How strong it is: the light theme needs far less.</summary>
    public static readonly DependencyProperty StrengthProperty = DependencyProperty.Register(nameof(Strength), typeof(double), typeof(Backdrop),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool Home { get => (bool)GetValue(HomeProperty); set => SetValue(HomeProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public double Shift { get => (double)GetValue(ShiftProperty); set => SetValue(ShiftProperty, value); }
    public double Strength { get => (double)GetValue(StrengthProperty); set => SetValue(StrengthProperty, value); }

    /// <summary>The room a page's buttons need at the right: the bands end to the left of them.</summary>
    public static readonly DependencyProperty BesideProperty = DependencyProperty.Register(nameof(Beside), typeof(double), typeof(Backdrop),
        new FrameworkPropertyMetadata(630.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>How much larger the page over it is drawn, so the lights keep clear of its buttons.</summary>
    public double PageZoom { get => _pageZoom; set { if (_pageZoom == value) return; _pageZoom = value; InvalidateVisual(); } }
    double _pageZoom = 1;
    /// <summary>Where the words beside the page's icon end. The lights are left out when one would touch them.</summary>
    public double WordsEnd { get => _wordsEnd; set { if (Math.Abs(_wordsEnd - value) < 0.5) return; _wordsEnd = value; InvalidateVisual(); } }
    double _wordsEnd;
    public double Beside { get => (double)GetValue(BesideProperty); set => SetValue(BesideProperty, value); }

    /// <summary>The bands beside a page's name. A small window has no room for them.</summary>
    public static readonly DependencyProperty BandsProperty = DependencyProperty.Register(nameof(Bands), typeof(bool), typeof(Backdrop),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool Bands { get => (bool)GetValue(BandsProperty); set => SetValue(BandsProperty, value); }

    public Backdrop()
    {
        IsHitTestVisible = false;
        SetResourceReference(AccentProperty, "AccentColor");
        SetResourceReference(StrengthProperty, "BackdropStrength");
    }

    static Geometry Shape(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }
    static readonly Geometry Step = Shape("M0,81 H30 Q39,81 45,87 L114,156 Q121,163 131,163 H296 Q305,163 311,169 L374,232");
    static readonly Geometry Under = Shape("M0,81 H30 Q39,81 45,87 L114,156 Q121,163 131,163 H296 Q305,163 311,169 L374,232 H0 Z");
    static readonly Geometry Between = Shape("M296,163 Q305,163 311,169 L374,232 H472 L380,140 H240 V163 Z");
    static readonly Geometry Second = Shape("M380,140 L472,232");

    Color A(double a) => Color.FromArgb((byte)Math.Round(Math.Clamp(a * Strength, 0, 1) * 255), Accent.R, Accent.G, Accent.B);

    static LinearGradientBrush Along(Point from, Point to, params (Color, double)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = from, EndPoint = to, MappingMode = BrushMappingMode.Absolute };
        foreach (var (c, at) in stops) b.GradientStops.Add(new GradientStop(c, at));
        b.Freeze();
        return b;
    }

    static RadialGradientBrush Glow(Point at, double rx, double ry, params (Color, double)[] stops)
    {
        var b = new RadialGradientBrush { Center = at, GradientOrigin = at, RadiusX = rx, RadiusY = ry, MappingMode = BrushMappingMode.Absolute };
        foreach (var (c, o) in stops) b.GradientStops.Add(new GradientStop(c, o));
        b.Freeze();
        return b;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        if (w <= 0) return;
        dc.PushTransform(new TranslateTransform(0, -76 - Shift));   // the drawing is measured from the top of the window; the top bar is 76 high
        if (Home)
        {
            Side(dc);
            dc.PushTransform(new MatrixTransform(-1, 0, 0, 1, w, 0));
            Side(dc);
            dc.Pop();
        }
        else if (Bands) Slashes(dc, w);
        dc.Pop();
    }

    void Side(DrawingContext dc)
    {
        // the panel under the line is a touch lighter than the page, and warm where the line glows
        var lift = (byte)(6 * Strength);
        dc.DrawGeometry(Along(new Point(0, 81), new Point(0, 232), (Color.FromArgb(lift, 255, 255, 255), 0), (Color.FromArgb((byte)(lift / 2), 255, 255, 255), 1)), null, Under);
        dc.PushClip(Under);
        dc.DrawRectangle(Glow(new Point(285, 160), 175, 74, (A(0.22), 0), (A(0.09), 0.5), (A(0), 1)), null, new Rect(100, 140, 300, 92));
        dc.Pop();
        dc.DrawGeometry(Glow(new Point(390, 215), 150, 90, (A(0.085), 0), (A(0.045), 0.55), (A(0), 1)), null, Between);
        dc.DrawGeometry(null, new Pen(Along(new Point(380, 140), new Point(472, 232), (A(0.02), 0), (A(0.09), 0.6), (A(0.03), 1)), 1), Second);
        var line = Along(new Point(0, 0), new Point(374, 0), (Color.FromArgb((byte)(26 * Strength), 160, 160, 160), 0), (A(0.10), 0.13), (A(0.42), 0.30), (A(0.75), 0.52), (A(1), 0.72), (A(0.7), 0.86), (A(0.42), 1));
        dc.DrawGeometry(null, new Pen(Along(new Point(0, 0), new Point(374, 0), (A(0), 0.4), (A(0.16), 0.75), (A(0.10), 1)), 5), Step);
        dc.DrawGeometry(null, new Pen(line, 1.6), Step);
        // the bright spot on the flat stretch
        dc.DrawRectangle(Along(new Point(225, 0), new Point(300, 0), (Color.FromArgb(0, 255, 190, 190), 0), (Color.FromArgb((byte)(150 * Strength), 255, 190, 190), 0.6), (Color.FromArgb(0, 255, 190, 190), 1)), null, new Rect(225, 162.4, 75, 1.2));
    }

    /// <summary>Two slanted bands to the left of a page's buttons, each fading in from its left; the first one is fainter.</summary>
    void Slashes(DrawingContext dc, double w)
    {
        const double top = 85, height = 77, width = 82.8, lean = 58.3;
        void Band(double right, double strength)
        {
            var r = w - right;
            var shape = new StreamGeometry();
            using (var g = shape.Open())
            {
                g.BeginFigure(new Point(r - width, top), true, true);
                g.PolyLineTo(new[] { new Point(r, top), new Point(r - lean, top + height), new Point(r - lean - width, top + height) }, false, false);
            }
            shape.Freeze();
            dc.DrawGeometry(Along(new Point(r - width - lean, 0), new Point(r, 0), (A(0), 0), (A(0.55 * strength), 1)), null, shape);
        }
        if (w - Beside * _pageZoom - 169 - lean - width < _wordsEnd + 16) return;   // both or neither: one alone looks like a mistake
        Band(Beside * _pageZoom + 169, 0.55);
        Band(Beside * _pageZoom, 1);
    }
}
