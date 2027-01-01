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

    /// <summary>The live graphic on the key's tile: "ring", "bars", "chip" or "temps" (see LiveMark).</summary>
    public static readonly DependencyProperty KindProperty =
        DependencyProperty.RegisterAttached("Kind", typeof(string), typeof(Dest), new PropertyMetadata("ring"));
    public static string GetKind(DependencyObject o) => (string)o.GetValue(KindProperty);
    public static void SetKind(DependencyObject o, string value) => o.SetValue(KindProperty, value);

    /// <summary>The figure the graphic shows, 0 to 1 (below 0: none yet).</summary>
    public static readonly DependencyProperty LevelProperty =
        DependencyProperty.RegisterAttached("Level", typeof(double), typeof(Dest), new PropertyMetadata(-1.0));
    public static double GetLevel(DependencyObject o) => (double)o.GetValue(LevelProperty);
    public static void SetLevel(DependencyObject o, double value) => o.SetValue(LevelProperty, value);

    /// <summary>There is something to do there, by the same measure as its line on the Dashboard: its figure is in the accent.</summary>
    public static readonly DependencyProperty NeedsProperty =
        DependencyProperty.RegisterAttached("Needs", typeof(bool), typeof(Dest), new PropertyMetadata(false));
    public static bool GetNeeds(DependencyObject o) => (bool)o.GetValue(NeedsProperty);
    public static void SetNeeds(DependencyObject o, bool value) => o.SetValue(NeedsProperty, value);

    /// <summary>A second figure: the graphics card's temperature.</summary>
    public static readonly DependencyProperty Level2Property =
        DependencyProperty.RegisterAttached("Level2", typeof(double), typeof(Dest), new PropertyMetadata(-1.0));
    public static double GetLevel2(DependencyObject o) => (double)o.GetValue(Level2Property);
    public static void SetLevel2(DependencyObject o, double value) => o.SetValue(Level2Property, value);
}
