using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>
/// The app's small touches of motion: a page that settles into place as it opens, and a switch whose knob glides across.
/// Both are short, and neither makes anything wait: the page is there and usable from the first frame.
/// </summary>
public static class Fx
{
    static readonly CubicEase Ease = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    static readonly DoubleAnimation FadeIn = Frozen(new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)) { FillBehavior = FillBehavior.Stop });
    static readonly DoubleAnimation Settle = Frozen(new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });

    static T Frozen<T>(T x) where T : Freezable { x.Freeze(); return x; }

    static TranslateTransform Mover(UIElement e)
    {
        if (e.RenderTransform is TranslateTransform { IsFrozen: false } have) return have;
        var made = new TranslateTransform();
        e.RenderTransform = made;
        return made;
    }

    /// <summary>A page or list that has just been opened fades in and settles into place.</summary>
    public static void Appear(UIElement page)
    {
        if (MainWindow.CheckMode && !MainWindow.CheckMotion) return;   // the page check takes its pictures at once
        page.BeginAnimation(UIElement.OpacityProperty, FadeIn);
        Mover(page).BeginAnimation(TranslateTransform.YProperty, Settle);
    }

    /// <summary>A switch's knob glides across when you flip it. Switches that load already on don't move.</summary>
    public static readonly DependencyProperty SlideProperty =
        DependencyProperty.RegisterAttached("Slide", typeof(bool), typeof(Fx), new PropertyMetadata(false, OnSlideChanged));
    public static void SetSlide(DependencyObject d, bool v) => d.SetValue(SlideProperty, v);
    public static bool GetSlide(DependencyObject d) => (bool)d.GetValue(SlideProperty);

    static void OnSlideChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ToggleButton b) return;
        b.Checked -= Glide; b.Unchecked -= Glide;
        if (e.NewValue is true) { b.Checked += Glide; b.Unchecked += Glide; }
    }

    static void Glide(object sender, RoutedEventArgs e)
    {
        var b = (ToggleButton)sender;
        if (!b.IsLoaded || !(b.IsMouseOver || b.IsKeyboardFocused)) return;
        if (b.Template?.FindName("Thumb", b) is not FrameworkElement thumb) return;
        // the knob is already in its new place: start it where it was and let it glide over
        var from = (b.IsChecked == true ? -1 : 1) * Math.Max(0, b.ActualWidth - thumb.ActualWidth - 8);
        Mover(thumb).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = Ease, FillBehavior = FillBehavior.Stop });
    }
}
