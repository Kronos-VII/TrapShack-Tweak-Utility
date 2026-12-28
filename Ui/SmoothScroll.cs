using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The mouse wheel glides instead of jumping, on every page. The list answers on the very next frame and does most of the way at once,
/// so it never feels held back; turning the wheel the other way turns it round straight away. The scroll bar, the keyboard and the
/// app's own jumps are untouched, and any of them ends a glide. Nothing runs while nothing moves.
/// </summary>
public static class SmoothScroll
{
    /// <summary>How far one notch goes with Windows' usual three lines, about what a browser does.</summary>
    public const double Notch = 96;
    /// <summary>How quickly the rest of the way shrinks, in seconds: nine tenths are done after a little over twice this.</summary>
    public const double Ease = 0.055;
    /// <summary>A touchpad sends many small steps and is smooth by itself: it is followed much closer.</summary>
    public const double FineEase = 0.022;

    public static bool On { get; set; } = true;
    static bool _installed;

    public static void Install()
    {
        if (_installed) return;
        _installed = true;
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent, new MouseWheelEventHandler(OnWheel));
    }

    /// <summary>How far this turn of the wheel goes: down is positive. Follows the number of lines set in Windows, or a page at a time.</summary>
    public static double Distance(int delta, int lines, double page) =>
        lines == 0 ? 0 : -delta / 120.0 * (lines < 0 ? page * 0.9 : Math.Min(Notch * lines / 3, page * 0.9));

    /// <summary>Where the list is after this frame.</summary>
    public static double Step(double at, double target, double seconds, double ease) => target + (at - target) * Math.Exp(-Math.Max(0, seconds) / ease);

    sealed class Glide
    {
        public required ScrollViewer Viewer;
        public double At, Target, Set, Ease = SmoothScroll.Ease;
        public TimeSpan Last;
    }
    static Glide? _now;   // one wheel, one list at a time
    internal static bool Moving => _now != null;

    static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var v = (ScrollViewer)sender;
        // text boxes and lists that scroll item by item have their own way
        if (e.Handled || !On || v.CanContentScroll || v.TemplatedParent is TextBoxBase || RenderCapability.Tier >> 16 == 0) return;
        if (v.ScrollableHeight <= 0)
        {
            // a small list that fits has nothing to scroll: the page behind it does
            if (Outer(v) is not { } outer) return;
            e.Handled = true;
            outer.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = outer });
            return;
        }
        e.Handled = true;
        Turn(v, e.Delta, SystemParameters.WheelScrollLines);
    }

    static ScrollViewer? Outer(DependencyObject from)
    {
        for (var p = VisualTreeHelper.GetParent(from); p != null; p = VisualTreeHelper.GetParent(p))
            if (p is ScrollViewer { ScrollableHeight: > 0, CanContentScroll: false } s) return s;
        return null;
    }

    static void Turn(ScrollViewer v, int delta, int lines)
    {
        var by = Distance(delta, lines, v.ViewportHeight);
        if (by == 0) return;
        if (_now?.Viewer != v || Moved(_now))
        {
            Stop();
            _now = new Glide { Viewer = v, At = v.VerticalOffset, Target = v.VerticalOffset, Set = v.VerticalOffset };
            CompositionTarget.Rendering += OnFrame;
        }
        var g = _now;
        if (Math.Sign(g.Target - g.At) == -Math.Sign(by)) g.Target = g.At;   // turned round: from here, not from where it was going
        g.Ease = delta % 120 == 0 ? Ease : FineEase;
        g.Target = Math.Clamp(g.Target + by, 0, v.ScrollableHeight);
    }

    /// <summary>Something else has moved the list since the last frame: the scroll bar, a key, a jump, or a shorter page.</summary>
    static bool Moved(Glide g) => Math.Abs(g.Viewer.VerticalOffset - g.Set) > 1.5;

    static void OnFrame(object? sender, EventArgs e)
    {
        if (_now is not { } g) { Stop(); return; }
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (time == g.Last) return;   // the same frame, told twice
        if (!g.Viewer.IsVisible || Moved(g)) { Stop(); return; }
        // the first frame counts as one at 60 Hz, and a long pause doesn't turn into a leap
        var seconds = g.Last == default ? 1 / 60.0 : Math.Min((time - g.Last).TotalSeconds, 0.05);
        g.Last = time;
        g.Target = Math.Clamp(g.Target, 0, g.Viewer.ScrollableHeight);
        g.At = Step(g.At, g.Target, seconds, g.Ease);
        var there = Math.Abs(g.Target - g.At) < 0.5;
        g.Set = g.At = there ? g.Target : g.At;
        g.Viewer.ScrollToVerticalOffset(g.At);
        if (there) Stop();
    }

    static void Stop()
    {
        _now = null;
        CompositionTarget.Rendering -= OnFrame;
    }
}
