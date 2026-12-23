using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// How the info boxes behave all over the app: they come up almost at once, the next one follows without a wait, and they
/// stay for as long as the mouse does. A box that would only repeat words already in full view does not open.
/// </summary>
public static class InfoBoxes
{
    public static void SetUp()
    {
        ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(120));
        ToolTipService.BetweenShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(400));
        ToolTipService.ShowDurationProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(int.MaxValue));
        EventManager.RegisterClassHandler(typeof(TextBlock), ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler(OnOpening));
    }

    static void OnOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is TextBlock t && t.ToolTip is string says && says == t.Text && !IsCut(t)) e.Handled = true;
    }

    /// <summary>True when the text is longer than the room it has, so it ends in "…".</summary>
    internal static bool IsCut(TextBlock t)
    {
        var full = new FormattedText(t.Text, System.Globalization.CultureInfo.CurrentCulture, t.FlowDirection,
            new Typeface(t.FontFamily, t.FontStyle, t.FontWeight, t.FontStretch), t.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(t).PixelsPerDip);
        if (t.TextWrapping == TextWrapping.NoWrap) return full.WidthIncludingTrailingWhitespace > t.ActualWidth + 1;
        full.MaxTextWidth = Math.Max(1, t.ActualWidth);
        return full.Height > t.ActualHeight + 2;
    }
}
