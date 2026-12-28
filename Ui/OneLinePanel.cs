using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>Items side by side on one line, closer together when space is tight. Only when even that isn't enough does a second line start.</summary>
public sealed class OneLinePanel : Panel
{
    public double Gap { get; set; } = 26;
    public double LeastGap { get; set; } = 12;

    /// <summary>The space between items that gets them all on one line, or the least one when they won't fit.</summary>
    internal static double GapFor(IReadOnlyList<double> widths, double room, double most, double least) =>
        widths.Count < 2 || double.IsInfinity(room) ? most : Math.Clamp(Math.Floor((room - widths.Sum()) / (widths.Count - 1)), least, most);

    Size Place(double room, bool arrange)
    {
        var shown = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        var gap = GapFor(shown.Select(c => c.DesiredSize.Width).ToList(), room, Gap, LeastGap);
        double x = 0, y = 0, line = 0, widest = 0;
        foreach (var c in shown)
        {
            var s = c.DesiredSize;
            if (x > 0 && x + s.Width > room + 0.5) { x = 0; y += line; line = 0; }
            if (arrange) c.Arrange(new Rect(new Point(x, y), s));
            widest = Math.Max(widest, x + s.Width);
            x += s.Width + gap;
            line = Math.Max(line, s.Height);
        }
        return new(widest, y + line);
    }

    protected override Size MeasureOverride(Size room)
    {
        foreach (UIElement c in InternalChildren) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Place(room.Width, false);
    }

    protected override Size ArrangeOverride(Size size) { Place(size.Width, true); return size; }
}
