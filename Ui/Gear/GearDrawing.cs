using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using TrapShack.Core.Gear;

namespace TrapShack.Ui.Gear;

/// <summary>What the live drawings on the gear page share: the app's own colours, read fresh each time, and its font.</summary>
public abstract class GearDrawing : FrameworkElement
{
    protected GearDrawing() => IsVisibleChanged += (_, _) => InvalidateVisual();   // the colours may have changed meanwhile

    protected Brush Ink(string name) => (Brush)(TryFindResource(name) ?? Brushes.Gray);

    protected FormattedText Text(string s, double size, Brush ink, bool strong = false, double room = 0)
    {
        var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface((FontFamily)GetValue(System.Windows.Documents.TextElement.FontFamilyProperty), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (room > 0) { t.MaxTextWidth = room; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; }
        return t;
    }

    protected static void Middle(DrawingContext d, FormattedText t, Rect r) => d.DrawText(t, new Point(r.X + (r.Width - t.WidthIncludingTrailingWhitespace) / 2, r.Y + (r.Height - t.Height) / 2));
}

/// <summary>The mouse's report rate over the last ten seconds, as a filled line.</summary>
public sealed class RateGraph : GearDrawing
{
    const int Room = 100;   // ten seconds, ten readings each
    readonly List<double> _values = new();

    public void Add(double v) { _values.Add(v); if (_values.Count > Room) _values.RemoveAt(0); InvalidateVisual(); }
    public void Clear() { _values.Clear(); InvalidateVisual(); }

    /// <summary>The top of the graph: the first standard rate above everything in it.</summary>
    static double Top(double most) => new[] { 250.0, 500, 1000, 2000, 4000, 8000 }.FirstOrDefault(t => most <= t * 1.05, 8000) * 1.15;

    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 80 || ActualHeight < 60) return;
        var area = new Rect(54, 10, ActualWidth - 64, ActualHeight - 24);
        var top = Top(_values.Count == 0 ? 1000 : _values.Max());
        var rule = new Pen(Ink("QuietEdgeBrush"), 1);
        foreach (var share in new[] { 0, 0.5, 1 })
        {
            var y = Math.Round(area.Bottom - area.Height * share / 1.15) + 0.5;
            d.DrawLine(rule, new Point(area.X, y), new Point(area.Right, y));
            var t = Text($"{top / 1.15 * share:0}", 12.5, Ink("FaintBrush"));
            d.DrawText(t, new Point(area.X - 10 - t.Width, y - t.Height / 2));
        }
        if (_values.Count < 2) return;
        Point At(int i) => new(area.Right - (_values.Count - 1 - i) * area.Width / (Room - 1), area.Bottom - area.Height * Math.Min(1, _values[i] / top));
        var line = new StreamGeometry();
        using (var g = line.Open()) { g.BeginFigure(At(0), false, false); g.PolyLineTo(Enumerable.Range(1, _values.Count - 1).Select(At).ToList(), true, true); }
        var fill = new StreamGeometry();
        using (var g = fill.Open())
        {
            g.BeginFigure(new Point(At(0).X, area.Bottom), true, true);
            g.PolyLineTo(Enumerable.Range(0, _values.Count).Select(At).Append(new Point(area.Right, area.Bottom)).ToList(), false, false);
        }
        d.DrawGeometry(Ink("AccentSoftBrush"), null, fill);
        d.DrawGeometry(null, new Pen(Ink("AccentBrush"), 2.2) { LineJoin = PenLineJoin.Round }, line);
        d.DrawEllipse(Ink("AccentBrush"), null, At(_values.Count - 1), 4, 4);
    }
}

/// <summary>
/// A full keyboard whose keys light up. It goes by the key's place, so it is right for every language; the letters on it come
/// from the layout in use. Which keys were pressed is only kept for the drawing, never as text and never in order.
/// </summary>
public sealed class KeyboardView : GearDrawing
{
    /// <param name="Code">The key's scan code; 0x100 is added for the keys that send the extended mark.</param>
    sealed record KeyShape(int Code, double X, double Y, double W, double H, string Label);

    static readonly List<KeyShape> Keys = Build();
    static readonly HashSet<int> Known = Keys.Select(k => k.Code).ToHashSet();
    const double Wide = 22.5, High = 6.4;

    readonly HashSet<int> _held = new(), _seen = new();
    Dictionary<int, string>? _names;

    public int Held => _held.Count;
    public int Seen => _seen.Count;
    public int Most { get; private set; }
    /// <summary>Keys this drawing doesn't have, such as volume keys.</summary>
    public List<string> Others { get; } = new();

    static List<KeyShape> Build()
    {
        var keys = new List<KeyShape>();
        void Row(double x, double y, params (int Code, double W, string Label)[] row) { foreach (var (c, w, l) in row) { if (c != 0) keys.Add(new(c, x, y, w, 1, l)); x += w; } }
        Row(0, 0, (0x01, 1, "Esc"), (0, 1, ""), (0x3B, 1, "F1"), (0x3C, 1, "F2"), (0x3D, 1, "F3"), (0x3E, 1, "F4"), (0, 0.5, ""), (0x3F, 1, "F5"), (0x40, 1, "F6"), (0x41, 1, "F7"), (0x42, 1, "F8"),
            (0, 0.5, ""), (0x43, 1, "F9"), (0x44, 1, "F10"), (0x57, 1, "F11"), (0x58, 1, "F12"), (0, 0.25, ""), (0x137, 1, "Print"), (0x46, 1, "Scroll"), (0x45, 1, "Pause"));
        Row(0, 1.4, (0x29, 1, ""), (0x02, 1, ""), (0x03, 1, ""), (0x04, 1, ""), (0x05, 1, ""), (0x06, 1, ""), (0x07, 1, ""), (0x08, 1, ""), (0x09, 1, ""), (0x0A, 1, ""), (0x0B, 1, ""), (0x0C, 1, ""), (0x0D, 1, ""), (0x0E, 2, "Backspace"),
            (0, 0.25, ""), (0x152, 1, "Ins"), (0x147, 1, "Home"), (0x149, 1, "PgUp"), (0, 0.25, ""), (0x145, 1, "Num"), (0x135, 1, "/"), (0x37, 1, "*"), (0x4A, 1, "-"));
        Row(0, 2.4, (0x0F, 1.5, "Tab"), (0x10, 1, ""), (0x11, 1, ""), (0x12, 1, ""), (0x13, 1, ""), (0x14, 1, ""), (0x15, 1, ""), (0x16, 1, ""), (0x17, 1, ""), (0x18, 1, ""), (0x19, 1, ""), (0x1A, 1, ""), (0x1B, 1, ""), (0x2B, 1.5, ""),
            (0, 0.25, ""), (0x153, 1, "Del"), (0x14F, 1, "End"), (0x151, 1, "PgDn"), (0, 0.25, ""), (0x47, 1, "7"), (0x48, 1, "8"), (0x49, 1, "9"));
        Row(0, 3.4, (0x3A, 1.75, "Caps"), (0x1E, 1, ""), (0x1F, 1, ""), (0x20, 1, ""), (0x21, 1, ""), (0x22, 1, ""), (0x23, 1, ""), (0x24, 1, ""), (0x25, 1, ""), (0x26, 1, ""), (0x27, 1, ""), (0x28, 1, ""), (0x1C, 2.25, "Enter"),
            (0, 3.5, ""), (0x4B, 1, "4"), (0x4C, 1, "5"), (0x4D, 1, "6"));
        Row(0, 4.4, (0x2A, 2.25, "Shift"), (0x2C, 1, ""), (0x2D, 1, ""), (0x2E, 1, ""), (0x2F, 1, ""), (0x30, 1, ""), (0x31, 1, ""), (0x32, 1, ""), (0x33, 1, ""), (0x34, 1, ""), (0x35, 1, ""), (0x36, 2.75, "Shift"),
            (0, 1.25, ""), (0x148, 1, "Up"), (0, 1.25, ""), (0x4F, 1, "1"), (0x50, 1, "2"), (0x51, 1, "3"));
        Row(0, 5.4, (0x1D, 1.25, "Ctrl"), (0x15B, 1.25, "Win"), (0x38, 1.25, "Alt"), (0x39, 6.25, "Space"), (0x138, 1.25, "Alt"), (0x15C, 1.25, "Win"), (0x15D, 1.25, "Menu"), (0x11D, 1.25, "Ctrl"),
            (0, 0.25, ""), (0x14B, 1, "Left"), (0x150, 1, "Down"), (0x14D, 1, "Right"), (0, 0.25, ""), (0x52, 2, "0"), (0x53, 1, "."));
        keys.Add(new(0x4E, 21.5, 2.4, 1, 2, "+"));
        keys.Add(new(0x11C, 21.5, 4.4, 1, 2, "Enter"));
        return keys;
    }

    /// <summary>One number for each key, from a Windows key message. 0: something the keyboard adds by itself, not a key.</summary>
    public static int CodeOf(long lParam)
    {
        var scan = (int)(lParam >> 16) & 0xFF;
        var extended = (lParam >> 24 & 1) != 0;
        if (scan == 0x2A && extended) return 0;                 // sent along with arrows and the like while Num Lock is on
        if (scan == 0x36) return scan;                          // right Shift, marked as extended by some drivers
        if (scan == 0x54) return 0x137;                         // Print Screen while Alt is held
        if (scan == 0x46 && extended) return 0x45;              // Pause while Ctrl is held
        return scan == 0 ? 0 : scan | (extended ? 0x100 : 0);
    }

    public void Down(int code, string name)
    {
        if (code == 0) return;
        _held.Add(code); _seen.Add(code);
        Most = Math.Max(Most, _held.Count);
        if (!Known.Contains(code) && !Others.Contains(name)) Others.Add(name);
        InvalidateVisual();
    }

    public void Up(int code)
    {
        if (code == 0x137) _seen.Add(code);   // Windows keeps the press of Print Screen to itself and only passes on the release
        _held.Remove(code);
        InvalidateVisual();
    }

    /// <summary>Takes back a key the keyboard layout pressed by itself (AltGr also presses Ctrl).</summary>
    public void Forget(int code, bool wasSeen, int most) { _held.Remove(code); if (!wasSeen) _seen.Remove(code); Most = most; InvalidateVisual(); }
    public bool HasSeen(int code) => _seen.Contains(code);

    public void LetGo() { _held.Clear(); InvalidateVisual(); }
    public void Clear() { _held.Clear(); _seen.Clear(); Others.Clear(); Most = 0; _names = null; InvalidateVisual(); }

    /// <summary>The letter on a key in the layout in use.</summary>
    string NameOf(KeyShape k)
    {
        if (k.Label.Length > 0) return k.Label;
        _names ??= new();
        if (_names.TryGetValue(k.Code, out var n)) return n;
        var ch = MapVirtualKey(MapVirtualKey((uint)k.Code, 3), 2) & 0x7FFF;   // place to key, then key to its letter
        return _names[k.Code] = ch > 32 ? char.ToUpperInvariant((char)ch).ToString() : "";
    }

    protected override Size MeasureOverride(Size room)
    {
        var w = double.IsInfinity(room.Width) ? 1000 : room.Width;
        return new Size(w, Math.Min(w, 1180) / Wide * High);
    }

    protected override void OnRender(DrawingContext d)
    {
        var u = Math.Min(ActualWidth, 1180) / Wide;
        var left = (ActualWidth - u * Wide) / 2;
        Brush rest = Ink("KeyFillBrush"), seen = Ink("AccentSoftBrush"), held = Ink("AccentBrush"), text = Ink("MutedBrush"), lit = Ink("TextBrush"), on = Ink("OnAccentBrush");
        Pen edge = new(Ink("KeyEdgeBrush"), 1), seenEdge = new(Ink("AccentPanelBorderBrush"), 1);
        foreach (var k in Keys)
        {
            var r = new Rect(left + k.X * u + 2, k.Y * u + 2, k.W * u - 4, k.H * u - 4);
            bool h = _held.Contains(k.Code), s = _seen.Contains(k.Code);
            d.DrawRoundedRectangle(h ? held : s ? seen : rest, h ? null : s ? seenEdge : edge, r, 5, 5);
            var name = NameOf(k);
            if (name.Length == 0) continue;
            var size = Math.Clamp(u * (name.Length > 1 ? 0.27 : 0.34), 8, 16);
            var t = Text(name, size, h ? on : s ? lit : text, true);
            if (t.Width > r.Width - 4) t = Text(name, Math.Max(6.5, size * (r.Width - 4) / t.Width), h ? on : s ? lit : text, true);
            Middle(d, t, r);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint MapVirtualKey(uint code, uint how);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameText(int lParam, StringBuilder text, int size);
    public static string NameFrom(long lParam)
    {
        var b = new StringBuilder(64);
        return GetKeyNameText((int)lParam, b, b.Capacity) > 0 ? b.ToString() : $"Key {CodeOf(lParam):X}";
    }
}

/// <summary>A controller's sticks, triggers and buttons as they are right now.</summary>
public sealed class PadView : GearDrawing
{
    PadState? _state;
    readonly HashSet<int> _seen = new();
    PadKind _kind;

    public void Set(PadState? s)
    {
        if (s != null && s.Kind != _kind) { _kind = s.Kind; _seen.Clear(); }
        if (s != null) _seen.UnionWith(s.Buttons);
        _state = s;
        InvalidateVisual();
    }

    public void Clear() { _seen.Clear(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        if (_state is not { } s || ActualWidth < 300) return;
        var size = Math.Min(ActualHeight - 30, ActualWidth * 0.24);
        var y = (ActualHeight - 30 - size) / 2;
        var pad = 16.0;
        Stick(d, new Rect(pad, y, size, size), s.LX, s.LY, "Left stick");
        if (s.RightStick) Stick(d, new Rect(ActualWidth - pad - size, y, size, size), s.RX, s.RY, "Right stick");
        var room = new Rect(pad + size + 30, 0, ActualWidth - 2 * (pad + size + 30), ActualHeight);
        if (s.Triggers)
        {
            var w = (room.Width - 20) / 2;
            Trigger(d, new Rect(room.X, 8, w, 30), s.LT, "LT");
            Trigger(d, new Rect(room.X + w + 20, 8, w, 30), s.RT, "RT");
        }
        Buttons(d, s, new Rect(room.X, s.Triggers ? 52 : 8, room.Width, ActualHeight - (s.Triggers ? 60 : 16)));
    }

    void Stick(DrawingContext d, Rect r, double x, double y, string name)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var radius = r.Width / 2 - 2;
        d.DrawEllipse(Ink("KeyFillBrush"), new Pen(Ink("KeyEdgeBrush"), 1.4), c, radius, radius);
        var rule = new Pen(Ink("QuietEdgeBrush"), 1);
        d.DrawLine(rule, new Point(c.X - radius, c.Y), new Point(c.X + radius, c.Y));
        d.DrawLine(rule, new Point(c.X, c.Y - radius), new Point(c.X, c.Y + radius));
        d.DrawEllipse(null, rule, c, radius / 2, radius / 2);
        var at = new Point(c.X + x * (radius - 9), c.Y - y * (radius - 9));
        d.DrawLine(new Pen(Ink("AccentBrush"), 2), c, at);
        d.DrawEllipse(Ink("AccentBrush"), null, at, 9, 9);
        var t = Text($"{name}  {Math.Min(1, Math.Sqrt(x * x + y * y)) * 100:0}%", 14, Ink("MutedBrush"), true);
        d.DrawText(t, new Point(c.X - t.Width / 2, r.Bottom + 8));
    }

    void Trigger(DrawingContext d, Rect r, double v, string name)
    {
        var t = Text(name, 14, Ink("MutedBrush"), true);
        d.DrawText(t, new Point(r.X, r.Y + (r.Height - t.Height) / 2));
        var bar = new Rect(r.X + 34, r.Y + r.Height / 2 - 6, Math.Max(20, r.Width - 34 - 52), 12);
        d.DrawRoundedRectangle(Ink("BarTrackBrush"), null, bar, 6, 6);
        if (v > 0.01) d.DrawRoundedRectangle(Ink("AccentBrush"), null, new Rect(bar.X, bar.Y, Math.Max(12, bar.Width * v), bar.Height), 6, 6);
        var p = Text($"{v * 100:0}%", 14, Ink("TextBrush"), true);
        d.DrawText(p, new Point(r.Right - p.Width, r.Y + (r.Height - p.Height) / 2));
    }

    void Buttons(DrawingContext d, PadState s, Rect r)
    {
        var names = PadReader.ButtonsOf(s.Kind);
        // as many to a row as fill every row, if the names still fit
        var columns = new[] { 5, 6, 7, 8 }.FirstOrDefault(c => names.Length % c == 0 && (r.Width - 8 * (c - 1)) / c >= 78);
        if (columns == 0) columns = r.Width > 620 ? 5 : 4;
        var rows = (names.Length + columns - 1) / columns;
        double gap = 8, w = (r.Width - gap * (columns - 1)) / columns, h = Math.Min(rows < 3 ? 56 : 44, (r.Height - gap * (rows - 1)) / rows);
        if (w < 20 || h < 10) return;
        for (var i = 0; i < names.Length; i++)
        {
            var k = new Rect(r.X + i % columns * (w + gap), r.Y + i / columns * (h + gap), w, h);
            bool on = s.Buttons.Contains(i), seen = _seen.Contains(i);
            d.DrawRoundedRectangle(Ink(on ? "AccentBrush" : seen ? "AccentSoftBrush" : "KeyFillBrush"), on ? null : new Pen(Ink(seen ? "AccentPanelBorderBrush" : "KeyEdgeBrush"), 1), k, 7, 7);
            Middle(d, Text(names[i], Math.Clamp(h * 0.42, 9, 14.5), Ink(on ? "OnAccentBrush" : seen ? "TextBrush" : "MutedBrush"), true, k.Width - 6), k);
        }
    }
}

/// <summary>
/// Moving bars that show what a refresh rate looks like, above a row of squares that lights one square for each picture. It also
/// counts the pictures the app itself drew late, so the screen is never blamed for them.
/// </summary>
public sealed class MotionStrip : GearDrawing
{
    public const int Squares = 40;
    double _hz = 60;
    TimeSpan _last;
    double _time;
    bool _on;
    long _picture;
    int _drawn, _missed;
    double _since;

    /// <summary>Pictures per second the app draws, and the share it missed, once a second.</summary>
    public event Action<double, double>? Measured;

    public void Start(double hz)
    {
        _hz = Math.Clamp(hz, 24, 1000);
        if (_on) return;
        _on = true; _last = default; _drawn = _missed = 0; _since = 0;
        CompositionTarget.Rendering += OnFrame;
    }

    public void Stop() { if (_on) { _on = false; CompositionTarget.Rendering -= OnFrame; } }

    void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _last) return;   // called twice for one picture
        if (_last != default)
        {
            var step = (now - _last).TotalSeconds;
            if (step < 0.5)
            {
                _time += step; _since += step; _drawn++;
                var pictures = Math.Max(1, (int)Math.Round(step * _hz));
                _missed += pictures - 1; _picture += pictures;
            }
            if (_since >= 1) { Measured?.Invoke(_drawn / _since, (double)_missed / (_drawn + _missed)); _drawn = _missed = 0; _since = 0; }
        }
        _last = now;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        if (ActualWidth < 200) return;
        var rates = _hz > 75 ? new[] { _hz, 60.0 } : _hz > 45 ? new[] { _hz, 30.0 } : new[] { _hz };
        double lane = 64, y = 0;
        foreach (var hz in rates)
        {
            var r = new Rect(0, y, ActualWidth, lane - 8);
            d.DrawRoundedRectangle(Ink("KeyFillBrush"), new Pen(Ink("KeyEdgeBrush"), 1), r, 8, 8);
            var t = Text($"{hz:0} Hz", 15, Ink("TextBrush"), true);
            d.DrawText(t, new Point(16, y + (r.Height - t.Height) / 2));
            const double start = 96, bar = 46;
            var width = ActualWidth - start - bar - 12;
            if (width > 50)
            {
                var time = hz == _hz ? _time : Math.Floor(_time * hz) / hz;   // the slower lane only moves as often as a slower screen would
                var x = start + time * 720 % width;
                d.DrawRoundedRectangle(Ink("AccentBrush"), null, new Rect(x, y + 10, bar, r.Height - 20), 5, 5);
            }
            y += lane;
        }
        y += 6;
        double gap = 4, w = (ActualWidth - gap * (Squares - 1)) / Squares;
        for (var i = 0; i < Squares; i++)
            d.DrawRoundedRectangle(Ink(i == _picture % Squares ? "AccentBrush" : "BarTrackBrush"), null, new Rect(i * (w + gap), y, w, 26), 3, 3);
    }
}
