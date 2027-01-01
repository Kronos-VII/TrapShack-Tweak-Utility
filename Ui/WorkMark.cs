using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace TrapShack.Ui;

public enum WorkState { Busy, Good, Warn, Ask }

/// <summary>
/// The mark at the head of a progress window: it turns while something runs, and says how it ended. The same size and drawing as
/// in the panel that shows settings being applied.
/// </summary>
public sealed class WorkMark : Grid
{
    readonly RotateTransform _turn = new();
    readonly Ellipse _spin = new() { Width = 24, Height = 24, StrokeThickness = 3, StrokeDashArray = new() { 3.4, 1.9 }, RenderTransformOrigin = new(0.5, 0.5) };
    readonly SectionIcon _glyph = new() { Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    WorkState _state;

    public WorkMark()
    {
        _spin.RenderTransform = _turn;
        _spin.SetResourceReference(Shape.StrokeProperty, "AccentBrush");
        Children.Add(_spin); Children.Add(_glyph);
        IsVisibleChanged += (_, _) => Turn();
        State = WorkState.Busy;
    }

    public WorkState State
    {
        get => _state;
        set
        {
            _state = value;
            _spin.Visibility = value == WorkState.Busy ? Visibility.Visible : Visibility.Collapsed;
            _glyph.Visibility = value == WorkState.Busy ? Visibility.Collapsed : Visibility.Visible;
            _glyph.Glyph = value switch { WorkState.Good => "\uE73E", WorkState.Ask => "help", _ => "\uE7BA" };
            _glyph.SetResourceReference(SectionIcon.ForegroundProperty, value == WorkState.Warn ? "AmberBrush" : "AccentBrush");
            Turn();
        }
    }

    bool _turning;
    /// <summary>Only while it is on the screen and something runs.</summary>
    void Turn()
    {
        var on = _state == WorkState.Busy && IsVisible;
        if (on == _turning) return;
        _turning = on;
        _turn.BeginAnimation(RotateTransform.AngleProperty, on ? new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1)) { RepeatBehavior = RepeatBehavior.Forever } : null);
    }
}
