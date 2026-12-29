using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The soft end of a page's list: a card that runs out of the page melts into the background instead of being cut off flat.
/// It goes away as the list reaches its end. The top has none: that is where an open section's header is held. It is one thin strip in the page's own colour, not a mask, so scrolling stays as light as it was.
/// </summary>
public sealed class ScrollFade : FrameworkElement
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(ScrollFade),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The page's background.</summary>
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    ScrollViewer? _list;

    public ScrollFade()
    {
        IsHitTestVisible = false; Opacity = 0;
        Loaded += (_, _) =>
        {
            if (_list != null || TemplatedParent is not ScrollViewer list) return;
            _list = list; list.ScrollChanged += OnScroll; Follow();
        };
        Unloaded += (_, _) => { if (_list != null) _list.ScrollChanged -= OnScroll; _list = null; };
    }

    void OnScroll(object sender, ScrollChangedEventArgs e) { if (ReferenceEquals(e.OriginalSource, sender)) Follow(); }

    void Follow()
    {
        if (_list == null) return;
        var left = _list.ScrollableHeight - _list.VerticalOffset;
        var to = Math.Round(Math.Clamp(left / Math.Max(1, Height), 0, 1), 2);
        if (to != Opacity) Opacity = to;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Fill is not SolidColorBrush { Color: var c }) return;
        Color A(double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);
        // eased, so there is no line where it begins
        var stops = new GradientStopCollection { new(A(0), 0), new(A(0.26), 0.35), new(A(0.7), 0.7), new(A(1), 1) };
        var brush = new LinearGradientBrush(stops, new Point(0, 0), new Point(0, 1));
        brush.Freeze();
        dc.DrawRectangle(brush, null, new Rect(RenderSize));
    }
}
