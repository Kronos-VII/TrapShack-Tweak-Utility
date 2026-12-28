using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>
/// A small live graphic that stands in for an icon and shows a real figure at a glance:
/// "ring" (a share, with the icon in the middle), "bars" (how much there is, in four steps), "slants" (a share, in slanted pieces),
/// "chip" (the processor, its core filling with the live load) and "temps" (two thermometer bars, processor and graphics).
/// Changes glide to the new value. Every colour comes from the theme, so it follows the accent and the light theme.
/// </summary>
public sealed class LiveMark : FrameworkElement
{
    static FrameworkPropertyMetadata Draw(object v) => new(v, FrameworkPropertyMetadataOptions.AffectsRender);

    static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(LiveMark), Draw(-1.0));
    static readonly DependencyProperty Shown2Property = DependencyProperty.Register("Shown2", typeof(double), typeof(LiveMark), Draw(-1.0));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(LiveMark), Draw("ring"));
    /// <summary>0 to 1; below 0 means there is no figure, so only the icon (or an empty meter) shows.</summary>
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(double), typeof(LiveMark),
        new FrameworkPropertyMetadata(-1.0, (d, e) => ((LiveMark)d).Glide(ShownProperty, (double)e.NewValue)));
    /// <summary>The second figure: the graphics card's temperature on "temps".</summary>
    public static readonly DependencyProperty Level2Property = DependencyProperty.Register(nameof(Level2), typeof(double), typeof(LiveMark),
        new FrameworkPropertyMetadata(-1.0, (d, e) => ((LiveMark)d).Glide(Shown2Property, (double)e.NewValue)));
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(LiveMark), Draw(""));
    public static readonly DependencyProperty GlyphSizeProperty = DependencyProperty.Register(nameof(GlyphSize), typeof(double), typeof(LiveMark), Draw(14.0));
    /// <summary>A ring with no figure still draws its faint track, so the icon sits in a circle like the others.</summary>
    public static readonly DependencyProperty OutlineProperty = DependencyProperty.Register(nameof(Outline), typeof(bool), typeof(LiveMark), Draw(false));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(LiveMark), Draw(3.0));
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(LiveMark), Draw(Brushes.Red));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(LiveMark), Draw(Brushes.DimGray));
    /// <summary>The icon's colour: the surrounding text colour, so a tile's or button's state colours it.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(LiveMark),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public double Level2 { get => (double)GetValue(Level2Property); set => SetValue(Level2Property, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public double GlyphSize { get => (double)GetValue(GlyphSizeProperty); set => SetValue(GlyphSizeProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public bool Outline { get => (bool)GetValue(OutlineProperty); set => SetValue(OutlineProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public LiveMark()
    {
        SetResourceReference(FillProperty, "AccentBrush");
        SetResourceReference(TrackProperty, "TrackBrush");
        IsHitTestVisible = false;
    }

    /// <summary>Shows a figure at once, for something that already moves smoothly by itself.</summary>
    public void SetNow(double level) { BeginAnimation(ShownProperty, null); SetValue(ShownProperty, level); }

    /// <summary>A new figure glides in; the first one, or "no figure", is shown at once.</summary>
    void Glide(DependencyProperty shown, double to)
    {
        var from = (double)GetValue(shown);
        if (from < 0 || to < 0 || !IsLoaded || Math.Abs(from - to) < 0.002) { BeginAnimation(shown, null); SetValue(shown, to); return; }
        BeginAnimation(shown, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(520)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>
    /// Every live graphic under <paramref name="root"/> fills up from empty to its figure: the moment a page opens.
    /// Skipped when Windows' animations are turned off.
    /// </summary>
    public static void Replay(DependencyObject root)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        Walk(root);
        static void Walk(DependencyObject at)
        {
            if (at is LiveMark m && m.IsVisible) m.Rise();
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Walk(VisualTreeHelper.GetChild(at, i));
        }
    }

    void Rise()
    {
        void One(DependencyProperty shown, double to)
        {
            if (to < 0) return;
            BeginAnimation(shown, new DoubleAnimation(0, Math.Min(to, 1), TimeSpan.FromMilliseconds(700)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        One(ShownProperty, Level);
        if (Kind == "temps") One(Shown2Property, Level2);
    }

    double V(DependencyProperty p) { var v = (double)GetValue(p); return double.IsNaN(v) ? -1 : Math.Min(v, 1); }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        switch (Kind)
        {
            case "bars": Bars(dc, w, h); break;
            case "slants": Slants(dc, w, h); break;
            case "chip": Chip(dc, w, h); break;
            case "temps": Temps(dc, w, h); break;
            default: Ring(dc, w, h); break;
        }
    }

    void Ring(DrawingContext dc, double w, double h)
    {
        var level = V(ShownProperty);
        var size = Math.Min(w, h);
        var c = new Point(w / 2, h / 2);
        if (level < 0 && Outline && size > Thickness * 2)
        {
            var r0 = (size - Thickness) / 2;
            dc.DrawEllipse(null, new Pen(Track, Thickness), c, r0, r0);
        }
        if (level >= 0 && size > Thickness * 2)
        {
            var r = (size - Thickness) / 2;
            dc.DrawEllipse(null, new Pen(Track, Thickness), c, r, r);
            var pen = new Pen(Fill, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (level >= 0.9995) dc.DrawEllipse(null, pen, c, r, r);
            else if (level > 0.001)
            {
                var angle = level * 360.0;
                Point At(double deg) { var rad = (deg - 90) * Math.PI / 180; return new Point(c.X + r * Math.Cos(rad), c.Y + r * Math.Sin(rad)); }
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(At(0), false, false);
                    ctx.ArcTo(At(angle), new Size(r, r), 0, angle > 180, SweepDirection.Clockwise, true, false);
                }
                g.Freeze();
                dc.DrawGeometry(null, pen, g);
            }
        }
        if (!string.IsNullOrEmpty(Glyph)) SectionIcon.Draw(dc, Glyph, Foreground, c, Level < 0 && !Outline ? GlyphSize * 1.5 : GlyphSize);   // with no ring round it the icon can be larger
    }

    /// <summary>A row of slanted pieces, cut like the letters of the logo; as many light up as the figure reaches.</summary>
    void Slants(DrawingContext dc, double w, double h)
    {
        var level = V(ShownProperty);
        const double gap = 3, piece = 6;
        var lean = h * 0.45;
        var n = Math.Max(1, (int)((w - lean + gap) / (piece + gap)));
        var lit = level <= 0 ? 0 : Math.Max(1, level >= 0.9995 ? n : (int)Math.Min(n - 1, Math.Round(level * n)));   // full only when everything is
        for (var i = 0; i < n; i++)
        {
            var x = i * (piece + gap);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(x + lean, 0), true, true);
                ctx.PolyLineTo(new[] { new Point(x + lean + piece, 0), new Point(x + piece, h), new Point(x, h) }, false, false);
            }
            g.Freeze();
            if (i < lit) dc.PushOpacity(0.5 + 0.5 * (i + 1) / lit);
            dc.DrawGeometry(i < lit ? Fill : Track, null, g);
            if (i < lit) dc.Pop();
        }
    }

    /// <summary>Four rising bars; as many light up as the figure reaches.</summary>
    void Bars(DrawingContext dc, double w, double h)
    {
        var level = V(ShownProperty);
        const int n = 4;
        var bw = Math.Round(w * 0.13); var gap = Math.Round(w * 0.07);
        var total = n * bw + (n - 1) * gap;
        var x0 = (w - total) / 2; var bottom = h * 0.82; var tall = h * 0.64;
        for (var i = 0; i < n; i++)
        {
            var bh = tall * (0.36 + 0.64 * i / (n - 1));
            var rect = new Rect(x0 + i * (bw + gap), bottom - bh, bw, bh);
            var lit = level > 0 && level * n > i;
            var part = lit ? Math.Clamp(level * n - i, 0, 1) : 0;
            dc.DrawRoundedRectangle(Track, null, rect, bw / 2.5, bw / 2.5);
            if (part > 0)
            {
                dc.PushOpacity(0.55 + 0.45 * i / (n - 1));
                var fh = Math.Max(bw, bh * part);
                dc.DrawRoundedRectangle(Fill, null, new Rect(rect.X, rect.Bottom - fh, bw, fh), bw / 2.5, bw / 2.5);
                dc.Pop();
            }
        }
    }

    /// <summary>A processor chip; its core fills from the bottom with the live load.</summary>
    void Chip(DrawingContext dc, double w, double h)
    {
        var s = Math.Min(w, h);
        var c = new Point(w / 2, h / 2);
        var body = s * 0.56; var stroke = Math.Max(1.5, s * 0.05);
        var outer = new Rect(c.X - body / 2, c.Y - body / 2, body, body);
        var pen = new Pen(Fill, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawRoundedRectangle(null, pen, outer, s * 0.1, s * 0.1);
        for (var i = -1; i <= 1; i++)
        {
            var x = c.X + i * body * 0.3; var y = c.Y + i * body * 0.3;
            dc.DrawLine(pen, new Point(x, outer.Top - s * 0.12), new Point(x, outer.Top - stroke));
            dc.DrawLine(pen, new Point(x, outer.Bottom + stroke), new Point(x, outer.Bottom + s * 0.12));
            dc.DrawLine(pen, new Point(outer.Left - s * 0.12, y), new Point(outer.Left - stroke, y));
            dc.DrawLine(pen, new Point(outer.Right + stroke, y), new Point(outer.Right + s * 0.12, y));
        }
        var core = body * 0.46;
        var inner = new Rect(c.X - core / 2, c.Y - core / 2, core, core);
        var load = V(ShownProperty);
        if (load < 0) { dc.DrawRoundedRectangle(Fill, null, inner, s * 0.05, s * 0.05); return; }
        dc.DrawRoundedRectangle(Track, null, inner, s * 0.05, s * 0.05);
        var fh = core * Math.Clamp(0.12 + 0.88 * load, 0, 1);
        dc.PushClip(new RectangleGeometry(inner, s * 0.05, s * 0.05));
        dc.DrawRectangle(Fill, null, new Rect(inner.X, inner.Bottom - fh, core, fh));
        dc.Pop();
    }

    /// <summary>Two thermometer bars: processor and graphics, each green, amber or red by how warm it is.</summary>
    void Temps(DrawingContext dc, double w, double h)
    {
        var bw = Math.Round(w * 0.16); var gap = Math.Round(w * 0.18);
        var top = h * 0.16; var bottom = h * 0.84; var tall = bottom - top;
        var x0 = (w - (2 * bw + gap)) / 2;
        Bar(x0, V(ShownProperty), (double)GetValue(LevelProperty), 0.85);
        Bar(x0 + bw + gap, V(Shown2Property), (double)GetValue(Level2Property), 0.83);

        void Bar(double x, double shown, double now, double hot)
        {
            var rect = new Rect(x, top, bw, tall);
            dc.DrawRoundedRectangle(Track, null, rect, bw / 2, bw / 2);
            if (shown < 0) return;
            var brush = (Brush)(TryFindResource(now >= hot ? "HotBrush" : now >= hot - 0.15 ? "AmberBrush" : "GreenBrush") ?? Fill);
            var fh = Math.Max(bw, tall * Math.Clamp(shown, 0, 1));
            dc.DrawRoundedRectangle(brush, null, new Rect(x, bottom - fh, bw, fh), bw / 2, bw / 2);
        }
    }
}
