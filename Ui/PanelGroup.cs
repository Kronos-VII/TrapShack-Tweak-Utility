using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>How the panels of a page sit together.</summary>
public static class Pane
{
    /// <summary>
    /// Set round a page's top strip and the one list under it: they become a single panel, the strip its heading. Without it
    /// they are panels of their own with space between.
    /// </summary>
    public static readonly DependencyProperty JoinedProperty =
        DependencyProperty.RegisterAttached("Joined", typeof(bool), typeof(Pane), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));
    public static bool GetJoined(DependencyObject o) => (bool)o.GetValue(JoinedProperty);
    public static void SetJoined(DependencyObject o, bool value) => o.SetValue(JoinedProperty, value);

    /// <summary>The row that shows this item, whichever panel it is in.</summary>
    public static FrameworkElement? RowOf(DependencyObject list, object item)
    {
        if (list is ItemsControl c && c.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement row) return row;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(list); i++)
            if (RowOf(VisualTreeHelper.GetChild(list, i), item) is { } found) return found;
        return null;
    }
}
