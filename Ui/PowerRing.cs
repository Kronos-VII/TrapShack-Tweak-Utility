using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The ring around the logo while the app starts. It fills with the accent as the checks get done, and the marks around it
/// light up with it, like a gauge; a faint inner ring turns slowly so it never looks stuck. Plain lines, no live blur.
/// </summary>
public sealed class PowerRing : FrameworkElement
{
    static DependencyProperty Drawn<T>(string name, T start) => DependencyProperty.Register(name, typeof(T), typeof(PowerRing),
        new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ProgressProperty = Drawn(nameof(Progress), 0.0);
    public static readonly DependencyProperty TurnProperty = Drawn(nameof(Turn), 0.0);
    public static readonly DependencyProperty AccentProperty = Drawn(nameof(Accent), Colors.Red);
    /// <summary>How full the ring is, 0 to 1.</summary>
    public double Progress { get => (double)GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    /// <summary>How far the inner ring has turned, in degrees.</summary>
    public double Turn { get => (double)GetValue(TurnProperty); set => SetValue(TurnProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    const int Marks = 90;

    public PowerRing()
    {
        IsHitTestVisible = false;
        SetResourceReference(AccentProperty, "AccentHotColor");
    }

    protected override void OnRender(DrawingContext dc)
    {
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        var r = Math.Min(c.X, c.Y) - 30;
        if (r < 10) return;
        var a = Accent;
        var p = Math.Clamp(Progress, 0, 1);
        var light = ThemeMode.IsLight;
        Pen Line(Color col, double width, double opacity)
        {
            var b = new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), col.R, col.G, col.B)); b.Freeze();
            var pen = new Pen(b, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; pen.Freeze();
            return pen;
        }
        var ink = light ? Colors.Black : Colors.White;
        Point At(double degrees, double radius)
        {
            var t = (degrees - 90) * Math.PI / 180;
            return new Point(c.X + radius * Math.Cos(t), c.Y + radius * Math.Sin(t));
        }
        void Arc(Pen pen, double from, double sweep, double radius)
        {
            if (sweep < 0.2) return;
            if (sweep >= 359.9) { dc.DrawEllipse(null, pen, c, radius, radius); return; }
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(At(from, radius), false, false);
                s.ArcTo(At(from + sweep, radius), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        // the marks: lit up to where the ring has got
        Pen off = Line(ink, 1.5, 0.11), on = Line(a, 1.5, 0.95);
        for (var i = 0; i < Marks; i++)
        {
            var at = 360.0 * i / Marks;
            dc.DrawLine(p > 0 && at <= p * 360 ? on : off, At(at, r + 12), At(at, r + (i % 15 == 0 ? 22 : 17)));
        }

        // the inner ring: two thin arcs that turn the other way
        var faint = Line(ink, 1, 0.16);
        Arc(faint, -Turn, 70, r - 13);
        Arc(faint, -Turn + 180, 70, r - 13);

        // the ring itself, with a soft glow made of wider, fainter lines
        dc.DrawEllipse(null, Line(ink, 2, 0.08), c, r, r);
        Arc(Line(a, 16, light ? 0.06 : 0.07), 0, p * 360, r);
        Arc(Line(a, 8, light ? 0.10 : 0.16), 0, p * 360, r);
        Arc(Line(a, 3, 1), 0, p * 360, r);
        if (p is <= 0.005 or >= 0.999) return;
        var head = At(p * 360, r);
        var halo = new RadialGradientBrush(Color.FromArgb(0x99, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B)); halo.Freeze();
        dc.DrawEllipse(halo, null, head, 18, 18);
        dc.DrawEllipse(light ? new SolidColorBrush(a) : Brushes.White, null, head, 3.5, 3.5);
    }
}
