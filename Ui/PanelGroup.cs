using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>One section panel on a page: its heading, how many rows it has, and the rows.</summary>
public sealed record PanelGroup(string Title, string? Count, string About, List<object> Items)
{
    public bool HasTitle => Title.Length > 0;

    /// <summary>A list with headings between its rows, as panels: each heading starts the next one.</summary>
    public static List<PanelGroup> Of(IEnumerable<object> rows)
    {
        var groups = new List<PanelGroup>();
        foreach (var row in rows)
        {
            if (row is RowHead h) { groups.Add(new(h.Text, h.Count, "", new())); continue; }
            if (groups.Count == 0) groups.Add(new("", null, "", new()));
            groups[^1].Items.Add(row);
        }
        return groups;
    }
}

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

    /// <summary>Shows these panels. One without a heading of its own joins the strip above it, and so does an empty list's note.</summary>
    public static void Show(ItemsControl list, FrameworkElement around, List<PanelGroup> groups)
    {
        SetJoined(around, groups.All(g => !g.HasTitle));
        list.ItemsSource = groups;
    }

    /// <summary>The row that shows this item, whichever panel it is in.</summary>
    public static FrameworkElement? RowOf(DependencyObject list, object item)
    {
        if (list is ItemsControl c && c.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement row) return row;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(list); i++)
            if (RowOf(VisualTreeHelper.GetChild(list, i), item) is { } found) return found;
        return null;
    }
}
