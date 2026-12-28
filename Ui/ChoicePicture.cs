using System.Windows;
using System.Windows.Media;
using TrapShack.Ui.Gear;

namespace TrapShack.Ui;

/// <summary>
/// A small drawing of what one option of a drop-down does to Start or the taskbar. In the app's own colours: accent is what the
/// option is about, grey is the rest of the screen.
/// </summary>
public sealed class ChoicePicture : GearDrawing
{
    public static readonly DependencyProperty GroupProperty = DependencyProperty.Register(nameof(Group), typeof(string), typeof(ChoicePicture), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty OptionProperty = DependencyProperty.Register(nameof(Option), typeof(string), typeof(ChoicePicture), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Group { get => (string)GetValue(GroupProperty); set => SetValue(GroupProperty, value); }
    public string Option { get => (string)GetValue(OptionProperty); set => SetValue(OptionProperty, value); }

    /// <summary>Everything is laid out on this many points and scaled to the room there is.</summary>
    const double W = 64, H = 40;

    /// <summary>The drop-downs that have pictures, each with a word that tells its options apart.</summary>
    static readonly Dictionary<string, string[]> Drawn = new()
    {
        ["Start layout"] = new[] { "Default", "pins", "recommendations" },
        ["Start menu size"] = new[] { "Automatic", "Small", "Large" },
        ["All apps view in Start"] = new[] { "category", "Grid", "List" },
        ["Taskbar position"] = new[] { "Bottom", "Top", "Left", "Right" },
        ["Taskbar button size"] = new[] { "Always", "when full", "Never" },
        ["Combine taskbar buttons"] = new[] { "Always", "is full", "Never" },
        ["Combine buttons on other screens"] = new[] { "Always", "is full", "Never" },
        ["Taskbar search"] = new[] { "box", "label", "only", "Hidden" },
        ["Show taskbar apps on"] = new[] { "All", "Main", "Only" },
        ["Taskbar transparency"] = new[] { "default", "Transparent", "Solid" },
    };

    public static bool Has(string group) => Drawn.ContainsKey(group);

    /// <summary>Which of the group's options this is, or -1.</summary>
    public static int IndexOf(string group, string option) =>
        Drawn.TryGetValue(group, out var words) ? Array.FindIndex(words, w => option.Contains(w, StringComparison.Ordinal)) : -1;

    DrawingContext _d = null!;
    Brush _accent = null!, _soft = null!, _grey = null!, _edge = null!, _desk = null!;

    void Box(Brush? fill, double x, double y, double w, double h, double r = 1.2, Pen? line = null) => _d.DrawRoundedRectangle(fill, line, new Rect(x, y, w, h), r, r);

    protected override void OnRender(DrawingContext d)
    {
        var at = IndexOf(Group ?? "", Option ?? "");
        if (at < 0 || ActualWidth < 8) return;
        _d = d;
        (_accent, _soft, _grey, _edge, _desk) = (Ink("AccentBrush"), Ink("AccentSoftBrush"), Ink("FaintBrush"), Ink("KeyEdgeBrush"), Ink("KeyFillBrush"));
        var s = Math.Min(ActualWidth / W, ActualHeight / H);
        d.PushTransform(new TranslateTransform((ActualWidth - W * s) / 2, (ActualHeight - H * s) / 2));
        d.PushTransform(new ScaleTransform(s, s));
        switch (Group)
        {
            case "Show taskbar apps on": TwoScreens(at); break;
            case "Start layout": Screen(); Bar(); StartLayout(at); break;
            case "Start menu size": Screen(); Bar(); StartSize(at); break;
            case "All apps view in Start": Screen(); Bar(); AllApps(at); break;
            case "Taskbar position": Screen(); Position(at); break;
            case "Taskbar button size": ButtonSize(at); break;
            case "Taskbar search": Search(at); break;
            case "Taskbar transparency": Screen(); Clear(at); break;
            default: Combine(at); break;
        }
        d.Pop(); d.Pop();
    }

    Pen Line => new(_edge, 1);
    void Screen(double x = 0, double w = W) => Box(_desk, x + 0.5, 0.5, w - 1, H - 1, 4, Line);

    /// <summary>The ordinary taskbar along the bottom, with a few apps in the middle.</summary>
    void Bar()
    {
        Box(Ink("BarTrackBrush"), 2, 33, W - 4, 5, 1.5);
        for (var i = 0; i < 4; i++) Box(i == 0 ? _accent : _grey, 23.5 + i * 4.6, 34.2, 2.6, 2.6, 0.7);
    }

    void Panel(double w, double h, Pen? line = null, bool fill = true) => Box(fill ? Ink("CardBrush") : null, (W - w) / 2, 31 - h, w, h, 2.5, line ?? new Pen(Ink("AccentPanelBorderBrush"), 0.8));

    void StartLayout(int at)
    {
        Panel(38, 27);
        int pins = at switch { 0 => 2, 1 => 3, _ => 1 }, rows = at switch { 0 => 2, 1 => 1, _ => 3 };
        var y = 7.0;
        for (var r = 0; r < pins; r++, y += 5.4) for (var i = 0; i < 6; i++) Box(_accent, 16.4 + i * 5.4, y, 3.4, 3.4, 0.9);
        y += 0.8;
        for (var r = 0; r < rows; r++, y += 4.6) for (var i = 0; i < 2; i++) { Box(_grey, 16.4 + i * 16, y, 2.4, 2.4, 0.6); Box(_grey, 20.2 + i * 16, y + 0.6, 9.4, 1.2, 0.6); }
    }

    void StartSize(int at)
    {
        void Pins(double w, double top, int across, int down) { for (var r = 0; r < down; r++) for (var i = 0; i < across; i++) Box(_accent, (W - w) / 2 + 2.6 + i * 5.2, top + r * 5.2, 3.2, 3.2, 0.8); }
        if (at == 0)
        {
            Panel(50, 28, new Pen(_grey, 0.8) { DashStyle = new DashStyle(new double[] { 2, 2 }, 0) }, false);
            Panel(26, 20); Pins(26, 14, 4, 3);
        }
        else if (at == 1) { Panel(26, 20); Pins(26, 14, 4, 3); }
        else { Panel(52, 28); Pins(52, 6, 9, 4); }
    }

    void AllApps(int at)
    {
        Panel(42, 27);
        if (at == 0)
            for (var g = 0; g < 6; g++)
            {
                double x = 14 + g % 3 * 12.4, y = 6.6 + g / 3 * 12;
                Box(_soft, x, y, 10.8, 10.4, 2);
                for (var i = 0; i < 4; i++) Box(_accent, x + 1.8 + i % 2 * 4, y + 1.6 + i / 2 * 4, 3.2, 3.2, 0.8);
            }
        else if (at == 1) for (var i = 0; i < 28; i++) Box(_accent, 13.8 + i % 7 * 5.3, 6.8 + i / 7 * 5.9, 3.6, 3.6, 0.9);
        else for (var i = 0; i < 5; i++) { Box(_accent, 14.4, 6.6 + i * 4.8, 3.2, 3.2, 0.8); Box(_grey, 20, 7.6 + i * 4.8, i % 2 == 0 ? 22 : 16, 1.4, 0.7); }
    }

    void Position(int at)
    {
        const double thick = 6;
        var side = at >= 2;
        var bar = at switch { 0 => new Rect(2, H - 2 - thick, W - 4, thick), 1 => new Rect(2, 2, W - 4, thick), 2 => new Rect(2, 2, thick, H - 4), _ => new Rect(W - 2 - thick, 2, thick, H - 4) };
        _d.DrawRoundedRectangle(_accent, null, bar, 2, 2);
        var on = Ink("OnAccentBrush");
        for (var i = 0; i < 4; i++)
            Box(on, side ? bar.X + 1.6 : W / 2 - 9 + i * 5, side ? H / 2 - 9 + i * 5 : bar.Y + 1.6, 2.8, 2.8, 0.7);
    }

    /// <summary>A taskbar on its own, seen from close by.</summary>
    void Strip(double y, double h) => Box(_desk, 0.5, y, W - 1, h, 3, Line);

    void ButtonSize(int at)
    {
        void Icons(double y, double h, int n, double size) { Strip(y, h); var step = size * 1.5; var x = (W - (n * step - size * 0.5)) / 2; for (var i = 0; i < n; i++) Box(_accent, x + i * step, y + (h - size) / 2, size, size, size * 0.22); }
        if (at == 0) Icons(13, 14, 5, 5);
        else if (at == 2) Icons(13, 14, 5, 8);
        else { Icons(4, 14, 3, 8); Icons(22, 14, 8, 5); }
    }

    void Combine(int at)
    {
        void Alone(double y, int n) { Strip(y, 14); var x = (W - (n * 9 - 2)) / 2.0; for (var i = 0; i < n; i++) { Box(_accent, x + i * 9, y + 3, 7, 7, 1.6); Box(_grey, x + i * 9 + 1.8, y + 11.4, 3.4, 1.1, 0.5); } }
        void Named(double y) { Strip(y, 14); for (var i = 0; i < 3; i++) { Box(_soft, 3 + i * 19.8, y + 2.4, 18.4, 9.2, 2); Box(_accent, 4.8 + i * 19.8, y + 4.6, 4.8, 4.8, 1.1); Box(_grey, 11.4 + i * 19.8, y + 6.3, 7.8, 1.5, 0.7); } }
        if (at == 0) Alone(13, 4);
        else if (at == 2) Named(13);
        else { Named(4); Alone(22, 6); }
    }

    void Search(int at)
    {
        Strip(12, 16);
        void Glass(double x) { _d.DrawEllipse(null, new Pen(_accent, 1.3), new Point(x + 2.6, 19.4), 2.3, 2.3); _d.DrawLine(new Pen(_accent, 1.3) { EndLineCap = PenLineCap.Round }, new Point(x + 4.3, 21.1), new Point(x + 6, 22.8)); }
        void Apps(double x, int n) { for (var i = 0; i < n; i++) Box(_grey, x + i * 8, 17, 6, 6, 1.4); }
        // Start, then the search, then the apps
        void Start(double x) { for (var i = 0; i < 4; i++) Box(_grey, x + i % 2 * 3.2, 17 + i / 2 * 3.2, 2.7, 2.7, 0.4); }
        switch (at)
        {
            case 0: Start(5); Box(_soft, 14, 15, 31, 10, 5, new Pen(_accent, 0.8)); Glass(17); Box(_grey, 26, 19.3, 14, 1.4, 0.7); Apps(48, 2); break;
            case 1: Start(8); Box(_soft, 17, 15, 21, 10, 5, new Pen(_accent, 0.8)); Glass(20); Box(_grey, 28.4, 19.3, 6, 1.4, 0.7); Apps(41, 2); break;
            case 2: Start(14); Glass(23.5); Apps(33, 2); break;
            default: Start(18.5); Apps(28, 2); break;
        }
    }

    /// <summary>One program is open on each screen; the bars show where its button is.</summary>
    void TwoScreens(int at)
    {
        for (var side = 0; side < 2; side++)
        {
            var x = side * 33.0;
            Box(_desk, x + 0.5, 4.5, 30, 31, 3, Line);
            Box(side == 0 ? _accent : _grey, x + 6, 9, 19, 13, 1.6);
            Box(Ink("BarTrackBrush"), x + 2, 28, 27, 6, 1.5);
            var first = at == 0 || side == 0;                  // the button of the program on the left screen
            var second = at != 2 || side == 1;                 // and of the one on the right
            var n = (first ? 1 : 0) + (second ? 1 : 0);
            var at0 = x + 15.5 - (n * 5 - 1.4) / 2;
            if (first) { Box(_accent, at0, 29.2, 3.6, 3.6, 0.9); at0 += 5; }
            if (second) Box(_grey, at0, 29.2, 3.6, 3.6, 0.9);
        }
    }

    void Clear(int at)
    {
        for (var i = 0; i < 6; i++) Box(_soft, 4 + i * 10, 4, 5, H - 8, 1);   // something behind it to see through
        if (at == 1) Box(null, 2, 29, W - 4, 8.5, 1.5, new Pen(_accent, 0.9));
        else { _d.PushOpacity(at == 0 ? 0.6 : 1); Box(_accent, 2, 29, W - 4, 8.5, 1.5); _d.Pop(); }
    }
}
