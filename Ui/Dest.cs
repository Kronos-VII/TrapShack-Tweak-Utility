using System.Windows;

namespace TrapShack.Ui;

/// <summary>What a place in the top bar shows under its name: what is there right now ("2 to do", "44° and 39°").</summary>
public static class Dest
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.RegisterAttached("Value", typeof(string), typeof(Dest), new PropertyMetadata(""));

    public static string GetValue(DependencyObject o) => (string)o.GetValue(ValueProperty);
    public static void SetValue(DependencyObject o, string value) => o.SetValue(ValueProperty, value);

    /// <summary>The place's icon, shown on its tile.</summary>
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.RegisterAttached("Glyph", typeof(string), typeof(Dest), new PropertyMetadata(""));

    public static string GetGlyph(DependencyObject o) => (string)o.GetValue(GlyphProperty);
    public static void SetGlyph(DependencyObject o, string value) => o.SetValue(GlyphProperty, value);
}
