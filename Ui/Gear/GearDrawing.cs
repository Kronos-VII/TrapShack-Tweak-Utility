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
        d.DrawRoundedRectangle(Ink("InsetFillBrush"), new Pen(Ink("PanelEdgeBrush"), 1), new Rect(0.5, 0.5, ActualWidth - 1, ActualHeight - 1), 8, 8);
        var area = new Rect(54, 10, ActualWidth - 74, ActualHeight - 42);
        var top = Top(_values.Count == 0 ? 1000 : _values.Max());
        var rule = new Pen(Ink("QuietEdgeBrush"), 1);
        foreach (var share in new[] { 0, 0.5, 1 })
        {
            var y = Math.Round(area.Bottom - area.Height * share / 1.15) + 0.5;
            d.DrawLine(rule, new Point(area.X, y), new Point(area.Right, y));
            var t = Text($"{top / 1.15 * share:0}", 12.5, Ink("FaintBrush"));
            d.DrawText(t, new Point(area.X - 10 - t.Width, y - t.Height / 2));
        }
        foreach (var (share, words) in new[] { (0.0, "10 s ago"), (0.5, "5 s"), (1.0, "Now") })
        {
            var x = Math.Round(area.X + area.Width * share) + 0.5;
            if (share == 0.5) d.DrawLine(rule, new Point(x, area.Y), new Point(x, area.Bottom));
            var t = Text(words, 12.5, Ink("FaintBrush"));
            d.DrawText(t, new Point(x - t.Width * share, area.Bottom + 8));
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
        var wash = Ink("AccentSoftBrush");
        if (Ink("AccentBrush") is SolidColorBrush { Color: var a })
            wash = new LinearGradientBrush(Color.FromArgb(0x5A, a.R, a.G, a.B), Color.FromArgb(0x08, a.R, a.G, a.B), 90) { MappingMode = BrushMappingMode.Absolute, StartPoint = area.TopLeft, EndPoint = area.BottomLeft };
        d.DrawGeometry(wash, null, fill);
        d.DrawGeometry(null, new Pen(Ink("AccentBrush"), 2.2) { LineJoin = PenLineJoin.Round }, line);
        d.DrawEllipse(Ink("AccentSoftBrush"), null, At(_values.Count - 1), 8, 8);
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

    /// <summary>The sizes keyboards come in, by the names they are sold under.</summary>
    public static readonly (string Name, string About)[] Sizes =
    {
        ("Full size", "With a number pad"), ("No number pad", "Also called tenkeyless or 80%"), ("75%", "The function keys and arrows, closely packed"),
        ("65%", "No function keys, but with arrows"), ("60%", "Only the main keys"),
    };
    const int Fn = -1;                    // drawn, but no app can see it
    const double Unit = 1180 / 22.5;      // a key's width at its largest, the same in every size

    List<KeyShape> _keys = Build("");
    HashSet<int> _known = Build("").Select(k => k.Code).ToHashSet();
    double _wide = 22.5, _high = 6.4;
    string _size = Sizes[0].Name;

    /// <summary>Which keyboard is drawn. What was pressed so far stays.</summary>
    public string KeySize
    {
        get => _size;
        set
        {
            _size = Sizes.Any(s => s.Name == value) ? value : Sizes[0].Name;
            _keys = Build(_size);
            _known = _keys.Select(k => k.Code).ToHashSet();
            _wide = _keys.Max(k => k.X + k.W); _high = _keys.Max(k => k.Y + k.H);
            InvalidateMeasure(); InvalidateVisual();
        }
    }

    /// <summary>For the checks: every key of a size with its place.</summary>
    internal static List<(int Code, Rect At)> Places(string size) => Build(size).Select(k => (k.Code, new Rect(k.X, k.Y, k.W, k.H))).ToList();

    readonly HashSet<int> _held = new(), _seen = new();
    Dictionary<int, string>? _names;

    public int Held => _held.Count;
    public int Seen => _seen.Count;
    public int Most { get; private set; }
    readonly List<(int Code, string Name)> _others = new();
    /// <summary>Keys this drawing doesn't have, such as volume keys.</summary>
    public List<string> Others => _others.Select(o => o.Name).ToList();

    static List<KeyShape> Build(string size) => size switch
    {
        "No number pad" => Full().Where(k => k.X < 18.2).ToList(),
        "75%" => Small(true, 16), "65%" => Small(false, 16), "60%" => Small(false, 15),
        _ => Full(),
    };

    /// <summary>The main keys with, or without, a row of function keys above and a column of others on the right.</summary>
    static List<KeyShape> Small(bool functions, double wide)
    {
        var keys = new List<KeyShape>();
        var top = functions ? 1.0 : 0;
        void Add(double x, double y, int code, string label, double w = 1) => keys.Add(new(code, x, y, w, 1, label));
        // the four rows of letters and figures are the same on every keyboard
        foreach (var k in Full().Where(k => k.X < 15 && k.Y is > 1 and < 5))
            keys.Add(k with { Y = k.Y - 1.4 + top });
        if (functions)
        {
            Add(0, 0, 0x01, "Esc");
            for (var i = 0; i < 12; i++) Add(1 + i, 0, i < 10 ? 0x3B + i : 0x57 + i - 10, "F" + (i + 1));
            Add(13, 0, 0x137, "Print"); Add(14, 0, 0x152, "Ins"); Add(15, 0, 0x153, "Del");
            Add(15, 1, 0x147, "Home"); Add(15, 2, 0x149, "PgUp"); Add(15, 3, 0x151, "PgDn"); Add(15, 4, 0x14F, "End");
        }
        else
        {
            keys[keys.FindIndex(k => k.Code == 0x29)] = new(0x01, 0, 0, 1, 1, "Esc");   // Esc sits where the key under it would be
            if (wide > 15) { Add(15, 0, 0x153, "Del"); Add(15, 1, 0x149, "PgUp"); Add(15, 2, 0x151, "PgDn"); Add(15, 3, 0x14F, "End"); }
        }
        var low = top + 4;
        Add(0, low, 0x1D, "Ctrl", 1.25); Add(1.25, low, 0x15B, "Win", 1.25); Add(2.5, low, 0x38, "Alt", 1.25); Add(3.75, low, 0x39, "Space", 6.25);
        if (wide > 15)
        {
            var shift = keys.FindIndex(k => k.Code == 0x36);
            keys[shift] = keys[shift] with { W = 1.75 };   // the right Shift makes room for the arrows
            Add(10, low, 0x138, "Alt"); Add(11, low, Fn, "Fn"); Add(12, low, 0x11D, "Ctrl");
            Add(14, low - 1, 0x148, "Up"); Add(13, low, 0x14B, "Left"); Add(14, low, 0x150, "Down"); Add(15, low, 0x14D, "Right");
        }
        else { Add(10, low, 0x138, "Alt", 1.25); Add(11.25, low, Fn, "Fn", 1.25); Add(12.5, low, 0x15D, "Menu", 1.25); Add(13.75, low, 0x11D, "Ctrl", 1.25); }
        return keys;
    }

    static List<KeyShape> Full()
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

    /// <summary>A key any of the drawings has is never kept by name, only as a place that lit up.</summary>
    static readonly HashSet<int> Everything = Full().Select(k => k.Code).ToHashSet();

    /// <summary>Keys that worked but aren't on the size that is drawn: pressed with Fn, or it is the wrong size.</summary>
    public int NotShown => _seen.Count(c => Everything.Contains(c) && !_known.Contains(c));

    public void Down(int code, string name)
    {
        if (code == 0) return;
        _held.Add(code); _seen.Add(code);
        Most = Math.Max(Most, _held.Count);
        if (!Everything.Contains(code) && _others.All(o => o.Code != code)) _others.Add((code, name));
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
    public void Clear() { _held.Clear(); _seen.Clear(); _others.Clear(); Most = 0; _names = null; InvalidateVisual(); }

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
        return new Size(w, Math.Min(w / _wide, Unit) * _high);
    }

    protected override void OnRender(DrawingContext d)
    {
        var u = Math.Min(ActualWidth / _wide, Unit);
        var left = (ActualWidth - u * _wide) / 2;
        Brush rest = Ink("KeyFillBrush"), seen = Ink("AccentSoftBrush"), held = Ink("AccentBrush"), text = Ink("MutedBrush"), lit = Ink("TextBrush"), on = Ink("OnAccentBrush");
        Pen edge = new(Ink("KeyEdgeBrush"), 1), seenEdge = new(Ink("AccentPanelBorderBrush"), 1);
        foreach (var k in _keys)
        {
            if (k.Code == Fn) d.PushOpacity(0.45);
            var r = new Rect(left + k.X * u + 2, k.Y * u + 2, k.W * u - 4, k.H * u - 4);
            bool h = _held.Contains(k.Code), s = _seen.Contains(k.Code);
            d.DrawRoundedRectangle(h ? held : s ? seen : rest, h ? null : s ? seenEdge : edge, r, 5, 5);
            if (k.Code == Fn) d.Pop();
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
    /// <summary>How far each stick has been pushed in every direction.</summary>
    public StickReach Left { get; } = new();
    public StickReach Right { get; } = new();

    public void Set(PadState? s)
    {
        if (s != null && s.Kind != _kind) { _kind = s.Kind; Forget(); }
        if (s != null) { _seen.UnionWith(s.Buttons); Left.Add(s.LX, s.LY); if (s.RightStick) Right.Add(s.RX, s.RY); }
        _state = s;
        InvalidateVisual();
    }

    void Forget() { _seen.Clear(); Left.Clear(); Right.Clear(); }
    public void Clear() { Forget(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext d)
    {
        if (_state is not { } s || ActualWidth < 300) return;
        if (s.Kind == PadKind.Other) { Plain(d, s); return; }

        // the controller in the middle, and beside it how far each stick really is
        var stick = Math.Min(ActualHeight * 0.56, ActualWidth * 0.17);
        var scale = Math.Min((ActualHeight - 4) / PadHigh, (ActualWidth - 2 * (stick + 40)) / PadWide);
        if (scale < 0.4) { Plain(d, s); return; }
        var side = ((ActualWidth - PadWide * scale) / 2 - stick) / 2;   // halfway between the controller and the edge
        var y = (ActualHeight - 48 - stick) / 2;
        Stick(d, new Rect(side, y, stick, stick), s.LX, s.LY, "Left stick", Left);
        if (s.RightStick) Stick(d, new Rect(ActualWidth - side - stick, y, stick, stick), s.RX, s.RY, "Right stick", Right);
        d.PushTransform(new MatrixTransform(scale, 0, 0, scale, (ActualWidth - PadWide * scale) / 2, (ActualHeight - PadHigh * scale) / 2));
        Controller(d, s);
        d.Pop();
    }

    // ---- the controller, drawn on a grid of its own
    const double PadWide = 400, PadHigh = 256;
    static readonly Geometry Body = Shape("M118,52 C100,44 78,44 66,58 C40,88 14,170 14,208 C14,238 34,252 54,244 C78,234 92,206 112,194 C120,189 130,187 142,187 H258 C270,187 280,189 288,194 " +
                                          "C308,206 322,234 346,244 C366,252 386,238 386,208 C386,170 360,88 334,58 C322,44 300,44 282,52 C268,58 132,58 118,52 Z");
    static readonly Geometry Triangle = Shape("M0,-5.6 L5.8,4.4 H-5.8 Z"), Cross = Shape("M-4.6,-4.6 L4.6,4.6 M4.6,-4.6 L-4.6,4.6"), Square = Shape("M-4.8,-4.8 H4.8 V4.8 H-4.8 Z"), Circle = Shape("M5.4,0 A5.4,5.4 0 1 1 -5.4,0 A5.4,5.4 0 1 1 5.4,0 Z");
    static Geometry Shape(string data) { var g = Geometry.Parse(data); g.Freeze(); return g; }

    void Controller(DrawingContext d, PadState s)
    {
        var names = PadReader.ButtonsOf(s.Kind);
        bool On(string name) => s.Buttons.Contains(Array.IndexOf(names, name));
        // red while it is held; a soft red stays on what was pressed before, so nothing is tried twice
        (Brush Fill, Pen? Edge, Brush Word) Look(string name) => On(name) ? (Ink("AccentBrush"), null, Ink("OnAccentBrush"))
            : _seen.Contains(Array.IndexOf(names, name)) ? (Ink("AccentSoftBrush"), new Pen(Ink("AccentPanelBorderBrush"), 1.2), Ink("TextBrush"))
            : (Ink("KeyFillBrush"), new Pen(Ink("KeyEdgeBrush"), 1.2), Ink("MutedBrush"));
        void Pill(string name, Rect r, double round, string word = "", double size = 10.5)
        {
            var (fill, edge, ink) = Look(name);
            d.DrawRoundedRectangle(fill, edge, r, round, round);
            if (word.Length > 0) Middle(d, Text(word, size, ink, true), r);
        }
        void Round(string name, double x, double y, double r, string word = "", Geometry? sign = null)
        {
            var (fill, edge, ink) = Look(name);
            d.DrawEllipse(fill, edge, new Point(x, y), r, r);
            if (word.Length > 0) Middle(d, Text(word, 13, ink, true), new Rect(x - r, y - r, 2 * r, 2 * r));
            if (sign == null) return;
            d.PushTransform(new TranslateTransform(x, y));
            d.DrawGeometry(null, new Pen(ink, 1.8) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, sign);
            d.Pop();
        }
        void Thumb(string press, double x, double y, double dx, double dy, bool known)
        {
            const double r = 27;
            d.DrawEllipse(Ink("BarTrackBrush"), new Pen(Ink("KeyEdgeBrush"), 1.2), new Point(x, y), r, r);
            var (fill, edge, _) = Look(press);
            var moved = known && Math.Sqrt(dx * dx + dy * dy) > 0.12;
            var at = known ? new Point(x + dx * 9, y - dy * 9) : new Point(x, y);
            d.DrawEllipse(fill, moved ? new Pen(Ink("AccentBrush"), 2.4) : edge ?? new Pen(Ink("AccentBrush"), 1.2), at, 18, 18);
            d.DrawEllipse(null, new Pen(Ink("QuietEdgeBrush"), 1), at, 11, 11);
        }
        void Arrows(double x, double y)
        {
            const double w = 15, len = 14;
            d.DrawRectangle(Ink("KeyFillBrush"), null, new Rect(x - w / 2, y - w / 2, w, w));
            Pill("Up", new Rect(x - w / 2, y - w / 2 - len, w, len), 3);
            Pill("Down", new Rect(x - w / 2, y + w / 2, w, len), 3);
            Pill("Left", new Rect(x - w / 2 - len, y - w / 2, len, w), 3);
            Pill("Right", new Rect(x + w / 2, y - w / 2, len, w), 3);
        }

        var sony = s.Kind == PadKind.PlayStation;
        // triggers behind the body, filled as far as they are pulled
        foreach (var (left, name, how) in new[] { (true, sony ? "L2" : "LT", s.LT), (false, sony ? "R2" : "RT", s.RT) })
        {
            var r = new Rect(left ? 84 : 254, 2, 62, 27);
            if (!s.Triggers) { Pill(name, r, 8, name); continue; }
            d.DrawRoundedRectangle(Ink("KeyFillBrush"), new Pen(Ink("KeyEdgeBrush"), 1.2), r, 8, 8);
            if (how > 0.01)
            {
                d.PushClip(new RectangleGeometry(r, 8, 8));
                d.DrawRectangle(Ink("AccentBrush"), null, new Rect(r.X, r.Bottom - r.Height * how, r.Width, r.Height * how));
                d.Pop();
            }
            Middle(d, Text(name, 11.5, Ink(how > 0.6 ? "OnAccentBrush" : "TextBrush"), true), r);
            var t = Text($"{how * 100:0}%", 12.5, Ink(how > 0.01 ? "TextBrush" : "MutedBrush"), true);
            d.DrawText(t, new Point(left ? r.X - 8 - t.Width : r.Right + 8, r.Y + (r.Height - t.Height) / 2));
        }
        Pill(sony ? "L1" : "LB", new Rect(72, 32, 82, 17), 7, sony ? "L1" : "LB");
        Pill(sony ? "R1" : "RB", new Rect(246, 32, 82, 17), 7, sony ? "R1" : "RB");
        d.DrawGeometry(Ink("GearBodyBrush"), new Pen(Ink("KeyEdgeBrush"), 1.8) { LineJoin = PenLineJoin.Round }, Body);

        if (sony)
        {
            Arrows(96, 104);
            Round("Triangle", 304, 78, 13, sign: Triangle); Round("Cross", 304, 130, 13, sign: Cross); Round("Square", 278, 104, 13, sign: Square); Round("Circle", 330, 104, 13, sign: Circle);
            Pill("Touchpad", new Rect(156, 64, 88, 44), 7);
            Pill("Share", new Rect(138, 66, 9, 18), 4); Pill("Options", new Rect(253, 66, 9, 18), 4);
            Round("PS", 200, 146, 8);
            Thumb("L3", 146, 152, s.LX, s.LY, true); Thumb("R3", 254, 152, s.RX, s.RY, s.RightStick);
        }
        else
        {
            Thumb("Left stick", 102, 102, s.LX, s.LY, true); Thumb("Right stick", 250, 152, s.RX, s.RY, s.RightStick);
            Arrows(150, 150);
            Round("Y", 298, 76, 13, "Y"); Round("A", 298, 128, 13, "A"); Round("X", 272, 102, 13, "X"); Round("B", 324, 102, 13, "B");
            Round("View", 176, 100, 8); Round("Menu", 224, 100, 8);
        }
    }

    /// <summary>A controller that only numbers its buttons: where they sit isn't known, so they are listed instead of drawn.</summary>
    void Plain(DrawingContext d, PadState s)
    {
        var size = Math.Min(ActualHeight - 30, ActualWidth * 0.24);
        var y = (ActualHeight - 30 - size) / 2;
        var pad = 16.0;
        Stick(d, new Rect(pad, y, size, size), s.LX, s.LY, "Left stick", Left);
        if (s.RightStick) Stick(d, new Rect(ActualWidth - pad - size, y, size, size), s.RX, s.RY, "Right stick", Right);
        var room = new Rect(pad + size + 30, 0, ActualWidth - 2 * (pad + size + 30), ActualHeight);
        if (s.Triggers)
        {
            var w = (room.Width - 20) / 2;
            Trigger(d, new Rect(room.X, 8, w, 30), s.LT, "LT");
            Trigger(d, new Rect(room.X + w + 20, 8, w, 30), s.RT, "RT");
        }
        Buttons(d, s, new Rect(room.X, s.Triggers ? 52 : 8, room.Width, ActualHeight - (s.Triggers ? 60 : 16)));
    }

    void Stick(DrawingContext d, Rect r, double x, double y, string name, StickReach reach)
    {
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var radius = r.Width / 2 - 2;
        d.DrawEllipse(Ink("KeyFillBrush"), new Pen(Ink("KeyEdgeBrush"), 1.4), c, radius, radius);
        var rule = new Pen(Ink("QuietEdgeBrush"), 1);
        d.DrawLine(rule, new Point(c.X - radius, c.Y), new Point(c.X + radius, c.Y));
        d.DrawLine(rule, new Point(c.X, c.Y - radius), new Point(c.X, c.Y + radius));
        d.DrawEllipse(null, rule, c, radius / 2, radius / 2);
        // where it has been: a full circle when nothing is worn
        if (reach.Any)
        {
            var part = 2 * Math.PI / StickReach.Parts;
            Point Edge(double angle, double far) => new(c.X + Math.Cos(angle) * far * (radius - 1), c.Y - Math.Sin(angle) * far * (radius - 1));
            var trace = new StreamGeometry();
            using (var g = trace.Open())
                for (var i = 0; i < StickReach.Parts; i++)
                {
                    if (reach[i] <= 0) continue;
                    var far = reach[i];
                    g.BeginFigure(c, true, true);
                    g.LineTo(Edge((i - 0.5) * part, far), false, false);
                    g.ArcTo(Edge((i + 0.5) * part, far), new Size(far * (radius - 1), far * (radius - 1)), 0, false, SweepDirection.Counterclockwise, false, false);
                }
            trace.Freeze();
            d.DrawGeometry(Ink("AccentSoftBrush"), null, trace);
        }
        var at = new Point(c.X + x * (radius - 9), c.Y - y * (radius - 9));
        d.DrawLine(new Pen(Ink("AccentBrush"), 2), c, at);
        d.DrawEllipse(Ink("AccentBrush"), null, at, 9, 9);
        var t = Text($"{name}  {Math.Min(1, Math.Sqrt(x * x + y * y)) * 100:0}%", 14, Ink("MutedBrush"), true);
        d.DrawText(t, new Point(c.X - t.Width / 2, r.Bottom + 8));
        var how = Text(reach.Say(), 13.5, Ink(reach.Any ? "TextBrush" : "FaintBrush"));
        d.DrawText(how, new Point(c.X - how.Width / 2, r.Bottom + 28));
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
        // rows as even as can be, each as wide as the others: no row ends in a gap
        var columns = r.Width > 620 ? 7 : 5;
        var rows = (names.Length + columns - 1) / columns;
        double gap = 8, h = Math.Min(rows < 3 ? 56 : 44, (r.Height - gap * (rows - 1)) / rows);
        for (int row = 0, i = 0; row < rows; row++)
        for (int across = (names.Length - i + rows - row - 1) / (rows - row), at = 0; at < across; at++, i++)
        {
            var w = (r.Width - gap * (across - 1)) / across;
            if (w < 20 || h < 10) return;
            var k = new Rect(r.X + at * (w + gap), r.Y + row * (h + gap), w, h);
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
