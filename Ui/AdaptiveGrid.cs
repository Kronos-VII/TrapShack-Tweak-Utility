using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>The part of a list's width a row takes.</summary>
public enum RowHalf { Whole, Left, Right }

/// <summary>
/// A tidy grid for cards: the same number of equal columns on every row, whatever the window size. It uses
/// <see cref="Columns"/> columns (3 by default) and only drops to fewer when a column would be narrower than
/// <see cref="MinItemWidth"/>. Every card in a row is as tall as the tallest one in that row.
/// </summary>
public sealed class AdaptiveGrid : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(230.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty RowHeightProperty = DependencyProperty.Register(
        nameof(RowHeight), typeof(double), typeof(AdaptiveGrid),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    /// <summary>Set on everything in the bottom row, so a row can leave out the line under it.</summary>
    public static readonly DependencyProperty LastRowProperty = DependencyProperty.RegisterAttached(
        "LastRow", typeof(bool), typeof(AdaptiveGrid), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetLastRow(DependencyObject o) => (bool)o.GetValue(LastRowProperty);
    public static void SetLastRow(DependencyObject o, bool value) => o.SetValue(LastRowProperty, value);

    /// <summary>Which half of the list a row takes when two stand beside each other.</summary>
    public static readonly DependencyProperty HalfProperty = DependencyProperty.RegisterAttached(
        "Half", typeof(RowHalf), typeof(AdaptiveGrid), new FrameworkPropertyMetadata(RowHalf.Whole, FrameworkPropertyMetadataOptions.Inherits));
    public static RowHalf GetHalf(DependencyObject o) => (RowHalf)o.GetValue(HalfProperty);
    public static void SetHalf(DependencyObject o, RowHalf value) => o.SetValue(HalfProperty, value);

    /// <summary>How many columns to aim for.</summary>
    public int Columns { get => (int)GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    /// <summary>A column is never narrower than this; the grid uses fewer columns instead.</summary>
    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }

    /// <summary>Space between cards, horizontally and vertically.</summary>
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    /// <summary>If above zero, every row is exactly this tall (cards then line up perfectly across sections).</summary>
    public double RowHeight { get => (double)GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }

    /// <summary>Uses one column less when the last row would hold a single card: four cards become two and two, not three and one.</summary>
    public bool NoneAlone { get; set; }

    /// <summary>The panel round it ends where this list does. False when more rows follow, so its last one gets no round corners.</summary>
    public bool Ends { get; set; } = true;

    int ColumnsFor(double width, int total)
    {
        var cols = ColumnsFor(width);
        return NoneAlone && cols > 2 && total > cols && total % cols == 1 ? cols - 1 : cols;
    }

    int ColumnsFor(double width)
    {
        var want = Math.Max(1, Columns);
        if (double.IsInfinity(width) || double.IsNaN(width)) return want;
        var fit = (int)Math.Floor((width + Gap) / (MinItemWidth + Gap));
        return Math.Max(1, Math.Min(want, fit));
    }

    /// <summary>
    /// The cards of one row and how wide each is. In a list of rows (<see cref="RowHeight"/> set) every card is one
    /// column wide, so an odd last one isn't stretched; elsewhere a last row that isn't full spreads across the width.
    /// </summary>
    IEnumerable<(int Start, int Count, double Cell)> Rows(int total, int cols, double width)
    {
        for (var i = 0; i < total; i += cols)
        {
            var n = Math.Min(cols, total - i);
            var across = RowHeight > 0 ? cols : n;
            yield return (i, n, Math.Max(0, (width - Gap * (across - 1)) / across));
        }
    }

    protected override Size MeasureOverride(Size available)
    {
        var visible = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        if (visible.Count == 0) return new Size(0, 0);

        var cols = ColumnsFor(available.Width, visible.Count);
        var width = double.IsInfinity(available.Width) ? cols * MinItemWidth + (cols - 1) * Gap : available.Width;

        double total = 0;
        var first = true;
        foreach (var (start, n, cell) in Rows(visible.Count, cols, width))
        {
            double rowH = 0;
            for (var j = start; j < start + n; j++)
            {
                visible[j].Measure(new Size(cell, RowHeight > 0 ? RowHeight : double.PositiveInfinity));
                rowH = Math.Max(rowH, visible[j].DesiredSize.Height);
            }
            if (RowHeight > 0) rowH = RowHeight;
            total += rowH + (first ? 0 : Gap);
            first = false;
        }
        return new Size(width, total);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var visible = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        if (visible.Count == 0) return finalSize;

        var cols = ColumnsFor(finalSize.Width, visible.Count);
        var rows = Rows(visible.Count, cols, finalSize.Width).ToList();
        var heights = rows.Select(r =>
        {
            double h = 0;
            for (var j = r.Start; j < r.Start + r.Count; j++) h = Math.Max(h, visible[j].DesiredSize.Height);
            return RowHeight > 0 ? RowHeight : h;
        }).ToList();

        // when the parent gives more height than needed (cards sitting next to a taller group), the rows grow to fill it
        var used = heights.Sum() + Gap * (rows.Count - 1);
        if (RowHeight <= 0 && finalSize.Height > used + 0.5 && !double.IsInfinity(finalSize.Height))
        {
            var extra = (finalSize.Height - used) / rows.Count;
            for (var k = 0; k < heights.Count; k++) heights[k] += extra;
        }

        double y = 0;
        for (var k = 0; k < rows.Count; k++)
        {
            var (start, n, cell) = rows[k];
            for (var j = 0; j < n; j++)
            {
                if (RowHeight > 0 || Gap == 0) SetLastRow(visible[start + j], Ends && k == rows.Count - 1);
                if (Gap == 0) SetHalf(visible[start + j], n != 2 ? RowHalf.Whole : j == 0 ? RowHalf.Left : RowHalf.Right);
                visible[start + j].Arrange(new Rect(j * (cell + Gap), y, cell, heights[k]));
            }
            y += heights[k] + Gap;
        }
        return finalSize;
    }
}
