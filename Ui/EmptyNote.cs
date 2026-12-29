using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>What a list shows when there is nothing in it, or when it could not be read: an icon, one plain line and, where there is something to do, a button. It is a panel like any other.</summary>
public sealed class EmptyNote : Border
{
    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(nameof(Action), typeof(string), typeof(EmptyNote),
        new PropertyMetadata("", (d, e) => ((EmptyNote)d).ShowAction()));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(EmptyNote),
        new PropertyMetadata("", (d, e) => ((EmptyNote)d)._text.Text = (string)e.NewValue));
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(EmptyNote),
        new PropertyMetadata("", (d, e) => ((EmptyNote)d)._glyph.Glyph = (string)e.NewValue));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }

    /// <summary>The words on its button; without any there is none.</summary>
    public string Action { get => (string)GetValue(ActionProperty); set => SetValue(ActionProperty, value); }
    public event RoutedEventHandler? Acted;

    void ShowAction()
    {
        _act.Content = Action;
        _act.Visibility = Action.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    readonly Button _act = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
    readonly TextBlock _text = new() { FontSize = 16, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 620, Margin = new Thickness(0, 13, 0, 0) };
    readonly SectionIcon _glyph = new() { Width = 24.5, Height = 24.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public EmptyNote()
    {
        SetResourceReference(StyleProperty, "SectionPanel");
        Padding = new Thickness(24, 30, 24, 32);

        var pill = new Border
        {
            Width = 45, Height = 45, CornerRadius = new CornerRadius(11.3),
            HorizontalAlignment = HorizontalAlignment.Center, Child = _glyph,
        };
        pill.SetResourceReference(BackgroundProperty, "RowTileBrush");
        _glyph.SetResourceReference(SectionIcon.ForegroundProperty, "RowIconBrush");
        _text.SetResourceReference(TextBlock.ForegroundProperty, "SoftTextBrush");
        _act.SetResourceReference(StyleProperty, "RowButton");
        _act.Click += (s, e) => Acted?.Invoke(s, e);
        Child = new StackPanel { Children = { pill, _text, _act } };
        Loaded += (_, _) => { if (Pane.GetJoined(this)) CornerRadius = new CornerRadius(0, 0, 13.2, 13.2); };   // under a strip that is its heading
    }
}

/// <summary>
/// A fixed time axis leaves the unsampled part of the minute blank.
/// Draw the original samples as a single path with a marker for the latest reading.
/// </summary>
public sealed class HistoryGraph : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(PointCollection), typeof(HistoryGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(HistoryGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Each point from 0 to 1 across and down; 0,0 is the top left.</summary>
    public PointCollection? Points { get => (PointCollection?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    /// <summary>A dot on the latest reading.</summary>
    public bool Marker { get; set; } = true;

    protected override void OnRender(DrawingContext dc)
    {
        if (Points is not { Count: > 0 } points || ActualWidth < 1 || ActualHeight < 6) return;
        if (Stroke == null) return;
        const double inset = 3;
        double w = Math.Max(0, ActualWidth - 2 * inset), h = ActualHeight - 2 * inset;
        Point Sample(Point p) => new(inset + p.X * w, inset + p.Y * h);

        var line = new StreamGeometry();
        using (var path = line.Open())
        {
            path.BeginFigure(Sample(points[0]), false, false);
            for (int i = 1; i < points.Count; i++)
                path.LineTo(Sample(points[i]), true, true);
        }
        line.Freeze();
        dc.DrawGeometry(null, new Pen(Stroke, 2) { LineJoin = PenLineJoin.Round }, line);
        if (Marker) dc.DrawEllipse(Stroke, null, Sample(points[^1]), inset, inset);
    }
}
