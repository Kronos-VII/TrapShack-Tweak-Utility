using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>A row lights up softly under the mouse and dims again when it leaves. Without Windows' animation effects it does so at once.</summary>
public static class Hover
{
    /// <summary>How long every hover, press and tick in the app takes. Nothing where Windows' animation effects are off.</summary>
    public static readonly Duration In = Of(120), Out = Of(180);
    static Duration Of(int ms) => TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms : 0);

    public static readonly DependencyProperty FadeProperty =
        DependencyProperty.RegisterAttached("Fade", typeof(bool), typeof(Hover), new PropertyMetadata(false, OnFadeChanged));
    public static bool GetFade(DependencyObject o) => (bool)o.GetValue(FadeProperty);
    public static void SetFade(DependencyObject o, bool value) => o.SetValue(FadeProperty, value);

    static void OnFadeChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not Border row) return;
        row.MouseEnter -= Enter; row.MouseLeave -= Leave;
        if (e.NewValue is true) { row.MouseEnter += Enter; row.MouseLeave += Leave; }
    }

    /// <summary>The brush this row fades with. Never one of the theme's own, which other rows share.</summary>
    static readonly DependencyProperty MineProperty = DependencyProperty.RegisterAttached("Mine", typeof(SolidColorBrush), typeof(Hover));

    static void Enter(object sender, MouseEventArgs e)
    {
        var row = (Border)sender;
        var mine = (SolidColorBrush?)row.GetValue(MineProperty);
        if (mine == null || !ReferenceEquals(row.Background, mine))
        {
            if (row.Background is not SolidColorBrush { Color.A: 0 }) return;   // a picked row keeps its own colour
            mine = new SolidColorBrush(Colors.Transparent);
            row.SetValue(MineProperty, mine);
            // the current value, not a local one: the row's own style can still give it another colour while the mouse is on it
            row.SetCurrentValue(Border.BackgroundProperty, mine);
        }
        if (row.TryFindResource("RowHoverBrush") is not SolidColorBrush lit) return;
        if (mine.Color.A == 0) { mine.BeginAnimation(SolidColorBrush.ColorProperty, null); mine.Color = Clear(lit.Color); }
        To(mine, lit.Color, In);
    }

    static void Leave(object sender, MouseEventArgs e)
    {
        if (((Border)sender).GetValue(MineProperty) is SolidColorBrush mine) To(mine, Clear(mine.Color), Out);
    }

    static Color Clear(Color c) => Color.FromArgb(0, c.R, c.G, c.B);

    static void To(SolidColorBrush brush, Color colour, Duration time)
    {
        if (SystemParameters.ClientAreaAnimation) { brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(colour, time)); return; }
        brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
        brush.Color = colour;
    }
}
