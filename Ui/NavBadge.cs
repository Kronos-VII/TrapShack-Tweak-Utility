using System.Windows;

namespace TrapShack.Ui;

/// <summary>Lets a tab carry a small count that its template shows after the title.</summary>
public static class NavBadge
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.RegisterAttached("Text", typeof(string), typeof(NavBadge), new PropertyMetadata(""));

    /// <summary>In a narrow window the tabs drop their counts and sit closer together. Set on the strip; every tab in it follows.</summary>
    public static readonly DependencyProperty CompactProperty =
        DependencyProperty.RegisterAttached("Compact", typeof(bool), typeof(NavBadge), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetCompact(DependencyObject o) => (bool)o.GetValue(CompactProperty);
    public static void SetCompact(DependencyObject o, bool value) => o.SetValue(CompactProperty, value);

    public static string GetText(DependencyObject o) => (string)o.GetValue(TextProperty);
    public static void SetText(DependencyObject o, string value) => o.SetValue(TextProperty, value);
}
