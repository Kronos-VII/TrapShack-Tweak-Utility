using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The live part of the startup screen: one slim loading bar under the logo, as wide as its letters and cut at their slant,
/// with a soft light gliding along the part that is filled. The bar is real: it stands for how far getting ready has come.
/// </summary>
public sealed class StartScene : FrameworkElement
{
    static DependencyProperty Number(string name, double start) => DependencyProperty.Register(name, typeof(double), typeof(StartScene),
        new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How far getting ready has come, 0 to 1.</summary>
    public static readonly DependencyProperty ProgressProperty = Number(nameof(Progress), 0);
    /// <summary>Where the gliding light is; goes round from 0 to 1.</summary>
    public static readonly DependencyProperty TurnProperty = Number(nameof(Turn), 0);
    public static readonly DependencyProperty ZoomProperty = Number(nameof(Zoom), 1);
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(StartScene),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty RestProperty = DependencyProperty.Register(nameof(Rest), typeof(Brush), typeof(StartScene),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    public double Turn { get => (double)GetValue(TurnProperty); set => SetValue(TurnProperty, value); }
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    /// <summary>The bar where it isn't filled yet.</summary>
    public Brush? Rest { get => (Brush?)GetValue(RestProperty); set => SetValue(RestProperty, value); }

    /// <summary>The bar, measured from the middle of the window: its height there, half its length, and how thick and slanted it is.</summary>
    const double BarY = 62, Half = 193, Thick = 8, Lean = 1.1;

    public StartScene()
    {
        IsHitTestVisible = false;
        SetResourceReference(AccentProperty, "AccentColor");
        SetResourceReference(RestProperty, "Ink_22FFFFFF");
    }

    Color A(double a) => Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), Accent.R, Accent.G, Accent.B);
    /// <summary>The accent on its way to white (above 0) or black (below 0).</summary>
    Color Shade(double by)
    {
        byte Part(byte c) => (byte)(by >= 0 ? c + (255 - c) * by : c * (1 + by));
        return Color.FromRgb(Part(Accent.R), Part(Accent.G), Part(Accent.B));
    }
    static T Still<T>(T f) where T : Freezable { f.Freeze(); return f; }

    /// <summary>A piece of the bar, cut at the letters' slant at both ends.</summary>
    static Geometry Cut(double from, double to)
    {
        const double top = BarY - Thick / 2, bottom = BarY + Thick / 2;
        var shape = new StreamGeometry();
        using (var g = shape.Open())
        {
            g.BeginFigure(new Point(from + Lean, top), true, true);
            g.PolyLineTo(new[] { new Point(to + Lean, top), new Point(to - Lean, bottom), new Point(from - Lean, bottom) }, false, false);
        }
        return Still(shape);
    }

    static LinearGradientBrush Across(double from, double to, params (Color, double)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(from, 0), EndPoint = new Point(to, 0), MappingMode = BrushMappingMode.Absolute };
        foreach (var (c, at) in stops) b.GradientStops.Add(new GradientStop(c, at));
        return Still(b);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 10 || ActualHeight < 10) return;
        dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
        dc.PushTransform(new ScaleTransform(Zoom, Zoom));

        dc.DrawGeometry(Rest, null, Cut(-Half, Half));
        var full = Math.Clamp(Progress, 0, 1);
        var head = -Half + Half * 2 * full;
        if (full > 0.004)
        {
            // a soft glow where the bar is filling, gone once it is full
            var warm = 0.42 * Math.Min(1, (1 - full) * 8) * Math.Min(1, full * 12);
            dc.DrawEllipse(Still(new RadialGradientBrush(A(warm), A(0))), null, new Point(head - 6, BarY), 46, 20);

            var filled = Cut(-Half, head);
            dc.DrawGeometry(Across(-Half, Math.Max(head, -Half + 1), (Shade(-0.38), 0), (Accent, 0.62), (Shade(0.16), 1)), null, filled);

            // the light starts before the bar and leaves past its filled end, so it never pops up or vanishes
            const double wide = 130;
            var at = -Half - wide + (Half * 2 + wide * 2) * Turn;
            var shine = Shade(0.7);
            Color Light(double a) => Color.FromArgb((byte)(a * 255), shine.R, shine.G, shine.B);
            dc.DrawGeometry(Across(at - wide / 2, at + wide / 2, (Light(0), 0), (Light(0.55), 0.5), (Light(0), 1)), null, filled);
        }
        dc.Pop();
        dc.Pop();
    }
}
