using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>
/// Home's centre stage: the logo in the middle, the four live chips around it, thin lines from each chip to the logo and
/// the PC's name underneath. Everything is placed from the size it is given, so it fits a small window, a maximised one
/// and every scaling without anything being cut off.
/// </summary>
public sealed class HomeStage : Panel
{
    /// <summary>What a child is: cpu, gpu (left), ram, disk (right), logo, mirror (its reflection) or title.</summary>
    public static readonly DependencyProperty SlotProperty =
        DependencyProperty.RegisterAttached("Slot", typeof(string), typeof(HomeStage), new PropertyMetadata(""));
    public static string GetSlot(DependencyObject o) => (string)o.GetValue(SlotProperty);
    public static void SetSlot(DependencyObject o, string value) => o.SetValue(SlotProperty, value);

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(HomeStage),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(HomeStage),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    /// <summary>The colour of the connecting lines.</summary>
    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    const double Smallest = 110;
    const double Full = 452;   // the height the design was drawn at
    Rect _logo;
    readonly List<(Point A, Point B, Point C)> _lines = new();

    public HomeStage()
    {
        SetResourceReference(AccentProperty, "AccentColor");
        SetResourceReference(InkProperty, "Ink_33FFFFFF");
    }

    UIElement? Child(string slot) => InternalChildren.Cast<UIElement>().FirstOrDefault(c => GetSlot(c) == slot && c.Visibility != Visibility.Collapsed);

    /// <summary>The name and specs stay between the chips, which can reach down beside them in a low window.</summary>
    static double TitleRoom(double w) => Math.Max(120, w - 2 * ChipWidth(w) - 20);

    static double ChipWidth(double w) => w < 1000 ? 214 : w < 1500 ? 234 : 264;

    protected override Size MeasureOverride(Size size)
    {
        var w = double.IsInfinity(size.Width) ? 1368 : size.Width;
        var chip = ChipWidth(w);
        double left = 0, right = 0, title = 0;
        foreach (UIElement c in InternalChildren)
        {
            var slot = GetSlot(c);
            if (slot is "cpu" or "gpu" or "ram" or "disk")
            {
                c.Measure(new Size(chip, double.PositiveInfinity));
                var h = c.Visibility == Visibility.Collapsed ? 0 : c.DesiredSize.Height;
                if (slot is "cpu" or "gpu") left += h; else right += h;
            }
            else if (slot == "title") { c.Measure(new Size(TitleRoom(w), double.PositiveInfinity)); title = c.DesiredSize.Height; }
        }
        var needed = Math.Max(Math.Max(left, right) + 12, title + 170);
        // measured at the smallest size it can get: the picture stretches to the place it is given below
        foreach (UIElement c in InternalChildren) if (GetSlot(c) is "logo" or "mirror") c.Measure(new Size(Smallest, Smallest));
        return new Size(w, needed);
    }

    static double LogoSize(Size s, double title)
    {
        var tall = s.Height - title - 62 * Math.Min(1, s.Height / Full);
        var wide = s.Width - 2 * ChipWidth(s.Width) - 150;
        return Math.Round(Math.Clamp(Math.Min(tall, wide), Smallest, 660));
    }

    protected override Size ArrangeOverride(Size s)
    {
        _lines.Clear();
        var title = Child("title");
        var th = title?.DesiredSize.Height ?? 0;
        var l = LogoSize(s, th);
        var cx = Math.Round(s.Width / 2);
        var top = Math.Round(22 * Math.Min(1, s.Height / Full));
        _logo = new Rect(Math.Round(cx - l / 2), top, l, l);
        foreach (UIElement c in InternalChildren)
        {
            var slot = GetSlot(c);
            if (slot == "logo") c.Arrange(_logo);
            else if (slot == "mirror") c.Arrange(new Rect(_logo.X, Math.Round(_logo.Bottom - l * 0.04), l, l));
        }
        title?.Arrange(new Rect(Math.Round((s.Width - TitleRoom(s.Width)) / 2), Math.Round(Math.Min(s.Height - th, _logo.Bottom + 40 * Math.Min(1, s.Height / Full))), TitleRoom(s.Width), th));

        var chip = ChipWidth(s.Width);
        // close to the logo as in the design; further out when the window is low and the chips stand beside the name
        var away = Math.Min(s.Height < Full * 0.85 ? s.Width : 390.0 / 330 * l, s.Width / 2 - chip - (s.Width > 1100 ? 36 : 0));   // chip's inner edge to the middle
        Side("cpu", "gpu", true); Side("ram", "disk", false);
        InvalidateVisual();
        return s;

        void Side(string a, string b, bool left)
        {
            UIElement? first = Child(a), second = Child(b);
            double h1 = first?.DesiredSize.Height ?? 0, h2 = second?.DesiredSize.Height ?? 0;
            double y1, y2;
            if (first == null || second == null) { y1 = (s.Height - th - h1) / 2; y2 = (s.Height - th - h2) / 2; }
            else
            {
                y1 = Math.Max(0, s.Height * 0.31 - h1 / 2);
                y2 = Math.Max(y1 + h1 + 12, s.Height * 0.708 - h2 / 2);
                if (y2 + h2 > s.Height) y2 = s.Height - h2;
                y1 = Math.Max(0, Math.Min(y1, y2 - h1 - 12));
            }
            var x = Math.Round(left ? cx - away - chip : cx + away);
            if (first != null) Put(first, y1, h1, left ? 0.167 : 0.864, left ? 0.57 : 0.54);
            if (second != null) Put(second, y2, h2, left ? 0.136 : 0.894, left ? 0.75 : 0.78);

            void Put(UIElement c, double y, double h, double lx, double ly)
            {
                y = Math.Round(y);
                c.Arrange(new Rect(x, y, chip, h));
                var start = new Point(left ? x + chip : x, y + Math.Round(h * 0.34));
                var end = new Point(_logo.X + _logo.Width * lx, _logo.Y + _logo.Height * ly);
                _lines.Add((start, new Point((start.X + end.X) / 2, start.Y), end));
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var pen = new Pen(Ink, 1) { LineJoin = PenLineJoin.Round }; pen.Freeze();
        var a = Accent;
        var dot = new SolidColorBrush(a); dot.Freeze();
        var halo = new RadialGradientBrush(Color.FromArgb(0x8C, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B)); halo.Freeze();
        foreach (var (p, q, r) in _lines)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(p, false, false); c.LineTo(q, true, true); c.LineTo(r, true, true); }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
            dc.DrawEllipse(halo, null, r, 11, 11);
            dc.DrawEllipse(dot, null, r, 3.5, 3.5);
        }
    }
}

/// <summary>
/// The light behind Home: a soft beam from the top, a glow around the logo and a faint grid floor running away under it.
/// Drawn once as vectors (no live blur), and only again when the size or the accent changes.
/// </summary>
public sealed class HomeBackdrop : FrameworkElement
{
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(HomeBackdrop),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StageTopProperty = DependencyProperty.Register(nameof(StageTop), typeof(double), typeof(HomeBackdrop),
        new FrameworkPropertyMetadata(80.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StageHeightProperty = DependencyProperty.Register(nameof(StageHeight), typeof(double), typeof(HomeBackdrop),
        new FrameworkPropertyMetadata(452.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    /// <summary>Where the stage starts, down from the top of the window, and how tall it is.</summary>
    public double StageTop { get => (double)GetValue(StageTopProperty); set => SetValue(StageTopProperty, value); }
    public double StageHeight { get => (double)GetValue(StageHeightProperty); set => SetValue(StageHeightProperty, value); }

    public HomeBackdrop()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        SetResourceReference(AccentProperty, "AccentColor");
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, cx = w / 2;
        if (w < 1 || h < 1) return;
        var a = Accent;
        var light = ThemeMode.IsLight;
        Color At(double o) => Color.FromArgb((byte)Math.Round(Math.Clamp(o * (light ? 0.5 : 1), 0, 1) * 255), a.R, a.G, a.B);
        var k = StageHeight / 452;

        // the beam: thin slices from a point above the window, each a little brighter towards the middle
        var apex = new Point(cx, -160 * k);
        var reach = StageTop + StageHeight * 0.95 - apex.Y;
        const int Slices = 36;
        const double Spread = 0.46;   // how far it opens to each side
        for (var i = 0; i < Slices; i++)
        {
            double f0 = -1 + 2.0 * i / Slices, f1 = -1 + 2.0 * (i + 1) / Slices, m = (f0 + f1) / 2;
            var strength = 0.085 * Math.Pow(Math.Cos(m * Math.PI / 2), 2);
            var brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, Center = apex, GradientOrigin = apex, RadiusX = reach, RadiusY = reach,
                GradientStops = { new GradientStop(At(strength), 0), new GradientStop(At(strength), 0.35), new GradientStop(At(0), 1) },
            };
            brush.Freeze();
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(apex, true, true);
                c.LineTo(new Point(cx + f0 * Spread * reach, apex.Y + reach), false, false);
                c.LineTo(new Point(cx + f1 * Spread * reach, apex.Y + reach), false, false);
            }
            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }

        // the glow around the logo
        var middle = new Point(cx, StageTop + StageHeight * 0.53);
        var glow = new RadialGradientBrush
        {
            GradientStops = { new(At(0.33), 0), new(At(0.245), 0.22), new(At(0.14), 0.45), new(At(0.055), 0.7), new(At(0.015), 0.88), new(At(0), 1) },
        };
        glow.Freeze();
        dc.DrawEllipse(glow, null, middle, 395 * k, 262 * k);

        // the floor: a grid running away to a horizon behind the logo, fading out from the middle
        double horizon = StageTop + StageHeight * 0.60, depth = 230 * k;
        var fade = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute, Center = new Point(cx, horizon + depth * 0.42), GradientOrigin = new Point(cx, horizon + depth * 0.42),
            RadiusX = 430 * k, RadiusY = depth * 0.62,
            GradientStops = { new(At(0.21), 0), new(At(0.14), 0.4), new(At(0), 1) },
        };
        fade.Freeze();
        var pen = new Pen(fade, 1); pen.Freeze();
        var floor = new StreamGeometry();
        using (var c = floor.Open())
        {
            for (var i = -14; i <= 14; i++)
            {
                c.BeginFigure(new Point(cx + i * 22 * k, horizon), false, false);
                c.LineTo(new Point(cx + i * 78 * k, horizon + depth), true, false);
            }
            for (var i = 1; i <= 9; i++)
            {
                var y = horizon + depth * Math.Pow(i / 9.0, 1.9);
                c.BeginFigure(new Point(cx - 500 * k, y), false, false);
                c.LineTo(new Point(cx + 500 * k, y), true, false);
            }
        }
        floor.Freeze();
        dc.DrawGeometry(null, pen, floor);
    }
}

/// <summary>
/// A small live line with a soft fill under it. New readings slide in from the right; nothing moves between readings,
/// and nothing is drawn while it isn't on screen.
/// </summary>
public sealed class LiveGraph : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(LiveGraph),
        new FrameworkPropertyMetadata(Brushes.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(LiveGraph),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty ShiftProperty = DependencyProperty.Register("Shift", typeof(double), typeof(LiveGraph),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    const int Keep = 32;
    readonly List<double> _values = new();

    public LiveGraph()
    {
        ClipToBounds = true;
        SetResourceReference(StrokeProperty, "AccentHotBrush");
        SetResourceReference(AccentProperty, "AccentColor");
    }

    public void Add(double value)
    {
        if (_values.Count == 0) for (var i = 0; i < Keep; i++) _values.Add(value);   // a flat line to start with
        _values.Add(value);
        if (_values.Count > Keep) _values.RemoveAt(0);
        if (IsVisible && Fx.On)
            BeginAnimation(ShiftProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4) return;
        var a = Accent;
        if (_values.Count < 2)
        {
            var idle = new Pen(new SolidColorBrush(Color.FromArgb(0x40, a.R, a.G, a.B)), 1.7);
            dc.DrawLine(idle, new Point(0, h - 3), new Point(w, h - 3));
            return;
        }
        // at least 12 units from bottom to top, so a steady reading stays a calm line
        double min = _values.Min(), max = _values.Max(), room = Math.Max(12, max - min), mid = (min + max) / 2;
        double lo = mid - room / 2, step = w / (Keep - 1), shift = (double)GetValue(ShiftProperty) * step;
        Point P(int i) => new((i - (_values.Count - Keep)) * step + shift - (i == 0 ? step : 0), h - 3 - (_values[i] - lo) / room * (h - 6));

        var line = new StreamGeometry(); var fill = new StreamGeometry();
        using (var c = line.Open()) Trace(c, false);
        using (var c = fill.Open()) Trace(c, true);
        line.Freeze(); fill.Freeze();
        var under = new LinearGradientBrush(Color.FromArgb(0x60, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B), 90); under.Freeze();
        dc.DrawGeometry(under, null, fill);
        dc.DrawGeometry(null, new Pen(Stroke, 1.7) { LineJoin = PenLineJoin.Round }, line);

        // a smooth curve through every reading
        void Trace(StreamGeometryContext c, bool closed)
        {
            var n = _values.Count;
            if (closed) { c.BeginFigure(new Point(P(0).X, h), true, true); c.LineTo(P(0), false, false); }
            else c.BeginFigure(P(0), false, false);
            for (var i = 0; i < n - 1; i++)
            {
                Point p0 = P(Math.Max(0, i - 1)), p1 = P(i), p2 = P(i + 1), p3 = P(Math.Min(n - 1, i + 2));
                c.BezierTo(p1 + (p2 - p0) / 6, p2 - (p3 - p1) / 6, p2, !closed, true);
            }
            c.LineTo(new Point(w + step, P(n - 1).Y), !closed, true);
            if (closed) c.LineTo(new Point(w + step, h), false, false);
        }
    }
}

/// <summary>A hair-thin progress line that ends in a small glowing dot.</summary>
public sealed class GlowLine : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(GlowLine),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Color), typeof(GlowLine),
        new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(GlowLine),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>From 0 to 1.</summary>
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Color Accent { get => (Color)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public GlowLine()
    {
        Height = 24;
        SetResourceReference(AccentProperty, "AccentColor");
        SetResourceReference(TrackProperty, "TrackBrush");
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, y = Math.Round(ActualHeight / 2);
        if (w < 12) return;
        var a = Accent;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, y - 1, w, 2), 1, 1);
        var x = 4 + (w - 8) * Math.Clamp(Value, 0, 1);
        var fill = new LinearGradientBrush(Color.FromArgb(0x40, a.R, a.G, a.B), a, 0); fill.Freeze();
        dc.DrawRoundedRectangle(fill, null, new Rect(0, y - 1, x, 2), 1, 1);
        var halo = new RadialGradientBrush(Color.FromArgb(0xB0, a.R, a.G, a.B), Color.FromArgb(0, a.R, a.G, a.B)); halo.Freeze();
        dc.DrawEllipse(halo, null, new Point(x, y), 12, 12);
        // the dot is nearly white, with a breath of the accent
        byte Pale(byte v) => (byte)(255 - (255 - v) * 0.12);
        var dot = new SolidColorBrush(Color.FromRgb(Pale(a.R), Pale(a.G), Pale(a.B))); dot.Freeze();
        dc.DrawEllipse(dot, null, new Point(x, y), 4, 4);
    }
}
