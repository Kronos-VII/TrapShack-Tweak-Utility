using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace TrapShack.Ui;

/// <summary>
/// The figure on the card above a list: "45 of 77 on" with a slanted meter under it, or just "7 tools".
/// With nothing to count it goes away.
/// </summary>
public static class Chapter
{
    /// <summary>How far the meter under the figure is lit, 0 to 1; below 0 there is no meter.</summary>
    public static readonly DependencyProperty LevelProperty = DependencyProperty.RegisterAttached("Level", typeof(double), typeof(Chapter), new PropertyMetadata(-1.0));
    public static double GetLevel(DependencyObject o) => (double)o.GetValue(LevelProperty);
    public static void SetLevel(DependencyObject o, double v) => o.SetValue(LevelProperty, v);

    public static void Count(TextBlock t, int done, int total, string word) => Show(t, $"{done:N0}", $" of {total:N0} {word}".TrimEnd(), total > 0 ? (double)done / total : -1);

    /// <summary>The same figure beside a ring that already shows the share, so without the meter.</summary>
    public static void Score(TextBlock t, int done, int total, string word) => Show(t, $"{done:N0}", $" of {total:N0} {word}".TrimEnd(), -1);

    public static void Total(TextBlock t, int n, string one, string many) => Show(t, $"{n:N0}", " " + (n == 1 ? one : many), -1);

    public static void Hide(TextBlock t) => Show(t, "", "", -1);

    static void Show(TextBlock t, string figure, string rest, double level)
    {
        if (AutomationProperties.GetName(t) != figure + rest)   // the same figure again: nothing to draw
        {
            AutomationProperties.SetName(t, figure + rest);   // read out as one piece
            t.Inlines.Clear();
            var big = new Run(figure) { FontSize = 25, FontWeight = FontWeights.Bold };
            big.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
            var small = new Run(rest);
            small.SetResourceReference(TextElement.ForegroundProperty, "SoftTextBrush");
            t.Inlines.Add(big); t.Inlines.Add(small);
        }
        if (t.Parent is not FrameworkElement pill) return;
        SetLevel(pill, level);
        pill.Visibility = figure == "" ? Visibility.Collapsed : Visibility.Visible;
    }
}
