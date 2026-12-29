using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// How the pages fit the window. The app shrinks with a small window; the pages don't, so their words stay easy to read:
/// they sit closer together instead. Every page style in Theme.xaml follows <see cref="SmallProperty"/>.
/// </summary>
public static class PageFit
{
    /// <summary>Below this many units across, the pages sit closer together.</summary>
    public const double SmallBelow = 1440;
    /// <summary>The pages are never drawn smaller than this: the size they have in a maximised window on a 1920 x 1080 screen.</summary>
    public const double Least = 1.063;

    public static readonly DependencyProperty SmallProperty =
        DependencyProperty.RegisterAttached("Small", typeof(bool), typeof(PageFit), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure, (d, _) => Place(d)));
    public static bool GetSmall(DependencyObject o) => (bool)o.GetValue(SmallProperty);
    public static void SetSmall(DependencyObject o, bool value) => o.SetValue(SmallProperty, value);

    /// <summary>Set by the window when it is so narrow that a page's search box has to be a magnifier until it is used.</summary>
    public static readonly DependencyProperty NarrowProperty =
        DependencyProperty.RegisterAttached("Narrow", typeof(bool), typeof(PageFit), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetNarrow(DependencyObject o) => (bool)o.GetValue(NarrowProperty);
    public static void SetNarrow(DependencyObject o, bool value) => o.SetValue(NarrowProperty, value);

    /// <summary>How close together the row of tabs sits, 0 (roomy) to 3, so it stays on one line. The row sets it on itself.</summary>
    public static readonly DependencyProperty TightProperty =
        DependencyProperty.RegisterAttached("Tight", typeof(int), typeof(PageFit), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.Inherits));
    public static int GetTight(DependencyObject o) => (int)o.GetValue(TightProperty);
    public static void SetTight(DependencyObject o, int value) => o.SetValue(TightProperty, value);

    /// <summary>What has no icon of its own starts where the words of the rows around it do.</summary>
    public static readonly DependencyProperty InsetProperty = DependencyProperty.RegisterAttached("Inset", typeof(bool), typeof(PageFit), new PropertyMetadata(false, (d, _) => Place(d)));
    public static bool GetInset(DependencyObject o) => (bool)o.GetValue(InsetProperty);
    public static void SetInset(DependencyObject o, bool value) => o.SetValue(InsetProperty, value);
    static void Place(DependencyObject d)
    {
        if (d is not FrameworkElement e || !GetInset(e)) return;
        var left = GetSmall(e) ? 58.4 : 62.1;
        if (e.Margin.Left != left) e.Margin = new Thickness(left, e.Margin.Top, e.Margin.Right, e.Margin.Bottom);
    }

    /// <summary>How much larger a page is drawn than the rest of the window.</summary>
    public static double Extra(double shellZoom) => Math.Max(1, Least / shellZoom);
}

/// <summary>A page's own search box, with its magnifier and its hint. In a narrow window only the magnifier shows until it is used.</summary>
public sealed class SearchSpot : Grid
{
    TextBox? _box;
    UIElement? _hint;

    public SearchSpot() { VerticalAlignment = VerticalAlignment.Center; Loaded += (_, _) => Find(); }

    void Find()
    {
        if (_box != null || Children.OfType<TextBox>().FirstOrDefault() is not { } box) { Fit(); return; }
        (_box, _hint) = (box, Children.OfType<TextBlock>().FirstOrDefault());
        box.TextChanged += (_, _) => Fit();
        box.IsKeyboardFocusWithinChanged += (_, _) => Fit();
        Fit();
    }

    internal void Fit()
    {
        var folded = PageFit.GetNarrow(this) && _box is { IsKeyboardFocusWithin: false, Text.Length: 0 };
        Width = folded ? 41.4 : PageFit.GetSmall(this) ? 169 : 207;
        if (_hint != null) _hint.Opacity = folded ? 0 : 1;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == PageFit.SmallProperty || e.Property == PageFit.NarrowProperty) Fit();
    }
}

/// <summary>
/// One row of a section, on every page: icon, words, status, details, and what you press at the end. The last three are as wide
/// on every row, so they line up from row to row and from page to page. Each column starts with the space before it.
/// </summary>
public class RowGrid : Grid
{
    /// <summary>The space between two columns, and the widths of the columns themselves.</summary>
    public const double Gap = 16.9, Icon = 45.2, Status = 178.7, Info = 99.7, End = 79;
    const double SmallGap = 13.2, SmallStatus = 156;

    public RowGrid()
    {
        foreach (var _ in Enumerable.Range(0, 5)) ColumnDefinitions.Add(new());
        ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
        Fit();
    }

    void Fit()
    {
        var small = PageFit.GetSmall(this);
        var gap = small ? SmallGap : Gap;
        void Wide(int i, double w) => ColumnDefinitions[i].Width = new GridLength(w);
        Wide(0, Icon + gap); Wide(2, gap + (small ? SmallStatus : Status)); Wide(3, gap + Info); Wide(4, gap + End);
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == PageFit.SmallProperty && ColumnDefinitions.Count == 5) Fit();
    }
}
