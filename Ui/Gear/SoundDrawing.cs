using System.Windows;
using System.Windows.Media;
using TrapShack.Core.Gear;

namespace TrapShack.Ui.Gear;

/// <summary>A headset the way you wear it, left on the left. The side that plays lights up and gives off sound waves.</summary>
public sealed class HeadsetView : GearDrawing
{
    const double Wide = 260, High = 176;
    bool _left, _right, _leftHeard, _rightHeard, _listening;
    double _at;

    /// <param name="at">Seconds since the sound began.</param>
    public void Play(bool left, bool right, double at)
    {
        (_left, _right, _at) = (left, right, at);
        _leftHeard |= left; _rightHeard |= right;
        InvalidateVisual();
    }

    /// <summary>The microphone on its arm lights up while it listens.</summary>
    public void Listen(bool on) { if (_listening != on) { _listening = on; InvalidateVisual(); } }
    public void Rest() { if (_left || _right) { _left = _right = false; InvalidateVisual(); } }
    public void Clear() { _left = _right = _leftHeard = _rightHeard = _listening = false; InvalidateVisual(); }

    static readonly Geometry Band = Fixed("M66,104 V92 C66,46 94,20 130,20 C166,20 194,46 194,92 V104"), Arm = Fixed("M62,146 C62,162 80,166 102,164");
    static Geometry Fixed(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }

    /// <summary>How many waves show at a moment: they spread out with each of the two notes.</summary>
    public static int Waves(double at)
    {
        if (at < 0 || at >= TestTone.Seconds) return 0;
        return Math.Min(3, 1 + (int)(at % (TestTone.Seconds / 2) / 0.1));
    }

    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 60 || ActualHeight < 40) return;
        var scale = Math.Min(ActualWidth / Wide, ActualHeight / High);
        d.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - Wide * scale) / 2, (ActualHeight - High * scale) / 2));
        static Pen Round(Brush b, double w) => new(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

        d.DrawGeometry(null, Round(Ink("BarTrackBrush"), 11), Band);
        d.DrawGeometry(null, Round(Ink("BarTrackBrush"), 4), Arm);
        d.DrawRoundedRectangle(Ink(_listening ? "AccentBrush" : "BarTrackBrush"), new Pen(Ink(_listening ? "AccentBrush" : "KeyEdgeBrush"), 1.4), new Rect(98, 158, 22, 12), 6, 6);

        foreach (var left in new[] { true, false })
        {
            bool on = left ? _left : _right, heard = left ? _leftHeard : _rightHeard;
            double x = left ? 66 : 194, way = left ? -1 : 1;
            d.DrawRoundedRectangle(Ink("BarTrackBrush"), null, new Rect(x - way * 13 - 6, 96, 12, 46), 6, 6);   // the cushion, against the ear
            var cup = new Rect(x - 17, 88, 34, 62);
            d.DrawRoundedRectangle(Ink("GearBodyBrush"), null, cup, 13, 13);
            d.DrawRoundedRectangle(Ink(on ? "AccentBrush" : heard ? "AccentSoftBrush" : "KeyFillBrush"), new Pen(Ink(on ? "AccentBrush" : heard ? "AccentPanelBorderBrush" : "BarTrackBrush"), 2), cup, 13, 13);
            Middle(d, Text(left ? "L" : "R", 16, Ink(on ? "OnAccentBrush" : heard ? "TextBrush" : "MutedBrush"), true), cup);
            if (!on) continue;
            for (var i = 0; i < Waves(_at); i++)
            {
                double r = 15 + i * 11, cx = x + way * 12, dy = r * 0.72, dx = Math.Sqrt(r * r - dy * dy);
                var arc = new StreamGeometry();
                using (var g = arc.Open())
                {
                    g.BeginFigure(new Point(cx + way * dx, 119 - dy), false, false);
                    g.ArcTo(new Point(cx + way * dx, 119 + dy), new Size(r, r), 0, false, left ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, true);
                }
                arc.Freeze();
                d.PushOpacity(1 - i * 0.28);
                d.DrawGeometry(null, Round(Ink("AccentBrush"), 3), arc);
                d.Pop();
            }
        }
        d.Pop();
    }
}

/// <summary>What the microphone heard as a wave, from the first moment on the left to ten seconds on the right. It fills up while you talk and follows along when it is played back.</summary>
public sealed class WaveStrip : GearDrawing
{
    public const int Bars = MicMeter.LongestSeconds * MicMeter.PerSecond;
    IReadOnlyList<float> _levels = Array.Empty<float>();
    double _playing = double.NaN;

    public void Set(IReadOnlyList<float> levels) { _levels = levels; _playing = double.NaN; InvalidateVisual(); }

    /// <summary>Seconds into playing it back; NaN when it isn't playing.</summary>
    public double Playing { get => _playing; set { if (!_playing.Equals(value)) { _playing = value; InvalidateVisual(); } } }

    /// <summary>A bar's share of the full height. The loudness follows the ear, so a quiet room already reads about a third: this keeps it low and leaves speech room to show.</summary>
    public static double Tall(double level) => Math.Pow(Math.Clamp(level, 0, 1), 2.2);

    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 100 || ActualHeight < 10) return;
        double step = ActualWidth / Bars, w = Math.Max(1.5, step * 0.56), middle = ActualHeight / 2;
        Brush ink = Ink("AccentBrush"), empty = Ink("BarTrackBrush");
        for (var i = 0; i < Bars; i++)
        {
            var on = i < _levels.Count;
            var h = on ? Math.Max(4, Tall(_levels[i]) * ActualHeight) : 4;
            var later = on && !double.IsNaN(_playing) && i >= _playing * MicMeter.PerSecond;
            if (later) d.PushOpacity(0.35);
            d.DrawRoundedRectangle(on ? ink : empty, null, new Rect(i * step + (step - w) / 2, middle - h / 2, w, h), w / 2, w / 2);
            if (later) d.Pop();
        }
    }
}
