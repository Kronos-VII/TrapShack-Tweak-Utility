using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// How much of a list is switched on, drawn as a row of slanted segments cut at the same angle as the T.T.U logo.
/// One segment per setting (a long list is shared out over at most <see cref="MaxSegments"/>); lit ones take the accent.
/// It watches its settings, so it follows every switch the moment it changes.
/// </summary>
public sealed class SlantMeter : FrameworkElement
{
    const double Slope = 0.42;      // the logo's cut
    const int MaxSegments = 24;

    public static readonly DependencyProperty ItemsProperty =
        DependencyProperty.Register(nameof(Items), typeof(IEnumerable), typeof(SlantMeter), new PropertyMetadata(null, (d, e) => ((SlantMeter)d).Watch()));
    public IEnumerable? Items { get => (IEnumerable?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(SlantMeter), new FrameworkPropertyMetadata(Brushes.Red, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public static readonly DependencyProperty RestProperty =
        DependencyProperty.Register(nameof(Rest), typeof(Brush), typeof(SlantMeter), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Rest { get => (Brush)GetValue(RestProperty); set => SetValue(RestProperty, value); }

    public static readonly DependencyProperty OnCountProperty =
        DependencyProperty.Register(nameof(OnCount), typeof(int), typeof(SlantMeter), new PropertyMetadata(0));
    /// <summary>How many of its settings are on (for a count shown beside it).</summary>
    public int OnCount { get => (int)GetValue(OnCountProperty); private set => SetValue(OnCountProperty, value); }

    public static readonly DependencyProperty TotalProperty =
        DependencyProperty.Register(nameof(Total), typeof(int), typeof(SlantMeter), new PropertyMetadata(0));
    /// <summary>How many settings it counts.</summary>
    public int Total { get => (int)GetValue(TotalProperty); private set => SetValue(TotalProperty, value); }

    readonly List<TweakVM> _watched = new();

    public SlantMeter()
    {
        SetResourceReference(FillProperty, "AccentBrush");
        SetResourceReference(RestProperty, "Ink_1CFFFFFF");
        SnapsToDevicePixels = true;
        Loaded += (_, _) => Watch();
        Unloaded += (_, _) => Unwatch();
    }

    /// <summary>The switches it counts: the same ones the "N of M on" counts use.</summary>
    static bool Counts(TweakVM v) => !v.T.OneShot && v.T.ChoiceGroup == null;

    void Watch()
    {
        Unwatch();
        if (Items != null)
            foreach (var o in Items)
                if (o is TweakVM v && Counts(v)) { _watched.Add(v); v.PropertyChanged += OnItemChanged; }
        ToolTip = _watched.Count == 0 ? null : $"{_watched.Count(v => v.IsOn)} of {_watched.Count} on";
        Total = _watched.Count;
        OnCount = _watched.Count(v => v.IsOn);
        InvalidateVisual();
    }

    void Unwatch()
    {
        foreach (var v in _watched) v.PropertyChanged -= OnItemChanged;
        _watched.Clear();
    }

    void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or "" or nameof(TweakVM.IsOn))
        {
            ToolTip = $"{_watched.Count(v => v.IsOn)} of {_watched.Count} on";
            OnCount = _watched.Count(v => v.IsOn);
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        int n = _watched.Count;
        if (n == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        int on = _watched.Count(v => v.IsOn);
        int segs = Math.Min(n, MaxSegments);
        int lit = n <= MaxSegments ? on : (int)Math.Round((double)on / n * segs);
        if (on > 0 && lit == 0) lit = 1;            // something on always shows
        if (on < n && lit == segs) lit = segs - 1;  // and something off never looks complete

        double h = ActualHeight, dx = h * Slope * 2.2, gap = Math.Max(2, h * 0.45);
        double w = (ActualWidth - dx - gap * (segs - 1)) / segs;
        if (w < 1) return;
        for (int i = 0; i < segs; i++)
        {
            double x = i * (w + gap);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, h), true, true);
                c.LineTo(new Point(x + w, h), false, false);
                c.LineTo(new Point(x + w + dx, 0), false, false);
                c.LineTo(new Point(x + dx, 0), false, false);
            }
            g.Freeze();
            dc.DrawGeometry(i < lit ? Fill : Rest, null, g);
        }
    }
}
