using System.Windows;
using System.Windows.Media;
using TrapShack.Core;

namespace TrapShack.Ui.Gear;

/// <summary>A mouse seen from above. Each button lights up while it is held and keeps a soft colour once it has worked; the wheel turns with yours.</summary>
public sealed class MouseView : GearDrawing
{
    public static readonly string[] Names = { "Left", "Right", "Middle", "Back", "Forward" };
    const double Wide = 440, High = 290;

    int[] _clicks = new int[5], _bounces = new int[5];
    bool[] _down = new bool[5];
    int _wheel, _way;

    /// <param name="way">Which way the wheel is turning right now: 1 up, -1 down, 0 not at all.</param>
    public void Set(int[] clicks, int[] bounces, bool[] down, int wheel, int way)
    {
        (_clicks, _bounces, _down, _wheel, _way) = (clicks, bounces, down, wheel, way);
        InvalidateVisual();
    }

    /// <summary>What is written beside a button.</summary>
    public static string Say(int clicks, int doubles) => clicks == 0 ? "Not pressed yet" : Words.Count(clicks, "click") + (doubles > 0 ? $", {doubles} double" : "");

    // ---- drawn on a grid of its own
    static readonly Geometry Body = Fixed(Geometry.Parse("M220,44 C258,44 281,64 283,108 C285,144 279,164 281,200 C283,250 258,276 220,276 C182,276 157,250 159,200 C161,164 155,144 157,108 C159,64 182,44 220,44 Z"));
    static readonly Rect Well = new(207, 62, 26, 76), Roll = new(212, 77, 16, 46);
    static readonly Geometry LeftKey = Key(new Rect(140, 40, 77.5, 106)), RightKey = Key(new Rect(222.5, 40, 77.5, 106));

    static Geometry Fixed(Geometry g) { g.Freeze(); return g; }

    /// <summary>The piece of the top shell inside a rectangle, a little in from the edge and with room for the wheel.</summary>
    static Geometry Key(Rect part)
    {
        var shell = Body.Clone();
        shell.Transform = new ScaleTransform(0.935, 0.96, 220, 160);
        var piece = Geometry.Combine(shell, new RectangleGeometry(part), GeometryCombineMode.Intersect, null);
        return Fixed(Geometry.Combine(piece, new RectangleGeometry(new Rect(Well.X - 4, Well.Y - 4, Well.Width + 8, Well.Height + 8), 16, 16), GeometryCombineMode.Exclude, null));
    }

    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 100 || ActualHeight < 100) return;
        var scale = Math.Min(ActualWidth / Wide, ActualHeight / High);
        d.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - Wide * scale) / 2, (ActualHeight - High * scale) / 2));

        (Brush Fill, Pen Edge) Look(int b) => _down[b] ? (Ink("AccentBrush"), new Pen(Ink("AccentBrush"), 1.2))
            : _clicks[b] > 0 ? (Ink("AccentSoftBrush"), new Pen(Ink("AccentPanelBorderBrush"), 1.2))
            : (Ink("KeyFillBrush"), new Pen(Ink("KeyEdgeBrush"), 1.2));

        // the side buttons stick out from under the shell
        foreach (var (b, y) in new[] { (4, 154.0), (3, 190.0) }) { var (fill, edge) = Look(b); d.DrawRoundedRectangle(_down[b] || _clicks[b] > 0 ? fill : Ink("BarTrackBrush"), edge, new Rect(148, y, 19, 32), 5, 5); }
        d.DrawGeometry(Ink("GearBodyBrush"), new Pen(Ink("BarTrackBrush"), 2.4), Body);
        foreach (var (b, shape) in new[] { (0, LeftKey), (1, RightKey) }) { var (fill, edge) = Look(b); d.DrawGeometry(fill, edge, shape); }

        // the wheel, with ridges that move along as it turns
        d.DrawRoundedRectangle(Ink("BarTrackBrush"), null, Well, 13, 13);
        var (tread, rim) = Look(2);
        d.DrawRoundedRectangle(tread, rim, Roll, 8, 8);
        d.PushClip(new RectangleGeometry(Roll, 8, 8));
        var ridge = new Pen(Ink(_down[2] ? "OnAccentBrush" : _clicks[2] > 0 || _way != 0 ? "AccentBrush" : "MutedBrush"), 1.6);
        for (var y = Roll.Y - 8 + (_wheel % 2 != 0 ? 4 : 0); y < Roll.Bottom; y += 8) d.DrawLine(ridge, new Point(Roll.X + 4, y), new Point(Roll.Right - 4, y));
        d.Pop();
        foreach (var way in new[] { 1, -1 })
        {
            var y = way > 0 ? Well.Y + 9 : Well.Bottom - 9;
            var sign = new Pen(Ink(_way == way ? "AccentBrush" : "FaintBrush"), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            d.DrawLine(sign, new Point(215.5, y + way * 2), new Point(220, y - way * 2)); d.DrawLine(sign, new Point(220, y - way * 2), new Point(224.5, y + way * 2));
        }

        // each name beside its button, on a line that leads to it
        Label(d, 0, 104, false, new(128, 104), new(180, 104));
        Label(d, 4, 160, false, new(128, 160), new(140, 160), new(152, 170));
        Label(d, 3, 216, false, new(128, 216), new(140, 216), new(152, 206));
        Label(d, 2, 20, true, new(312, 20), new(220, 20), new(220, 60));
        Label(d, 1, 104, true, new(312, 104), new(260, 104));
        d.Pop();
    }

    void Label(DrawingContext d, int b, double y, bool right, params Point[] line)
    {
        var used = _clicks[b] > 0;
        var pen = new Pen(Ink(_down[b] || used ? "AccentBrush" : "FaintBrush"), 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        for (var i = 1; i < line.Length; i++) d.DrawLine(pen, line[i - 1], line[i]);
        d.DrawEllipse(pen.Brush, null, line[^1], 3, 3);
        var name = Text(Names[b], 15, Ink("TextBrush"), true, 120);
        var count = Text(Say(_clicks[b], _bounces[b]), 13.5, Ink(_bounces[b] > 0 ? "TextBrush" : "MutedBrush"), false, 122);
        var top = y - (name.Height + count.Height) / 2;
        d.DrawText(name, new Point(right ? 320 : 120 - name.Width, top));
        d.DrawText(count, new Point(right ? 320 : 120 - count.Width, top + name.Height));
    }
}
