using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using TrapShack.Core.Gear;

namespace TrapShack.Ui.Gear;

/// <summary>Every screen that is on, laid out the way Windows has them arranged. A click, or the arrow keys, picks the one to test.</summary>
public sealed class ScreenMap : GearDrawing
{
    List<ScreenPlace> _all = new();
    string? _chosen;
    int _over = -1;

    public event Action<ScreenPlace>? Chosen;

    public ScreenMap()
    {
        Focusable = true;
        FocusVisualStyle = null;   // the chosen screen shows it
        AutomationProperties.SetName(this, "Your screens");
        MouseMove += (_, e) => Over(At(e.GetPosition(this)));
        MouseLeave += (_, _) => Over(-1);
        MouseLeftButtonUp += (_, e) => { if (At(e.GetPosition(this)) is var i and >= 0) { Focus(); Pick(i); } };
        GotKeyboardFocus += (_, _) => InvalidateVisual();
        LostKeyboardFocus += (_, _) => InvalidateVisual();
        KeyDown += (_, e) =>
        {
            var step = e.Key switch { Key.Left or Key.Up => -1, Key.Right or Key.Down => 1, _ => 0 };
            if (step == 0 || _all.Count < 2) return;
            e.Handled = true;
            Pick(Math.Clamp(_all.FindIndex(s => s.Device == _chosen) + step, 0, _all.Count - 1));
        };
    }

    void Over(int i) { if (i == _over) return; _over = i; Cursor = i >= 0 ? Cursors.Hand : null; InvalidateVisual(); }
    void Pick(int i) { if (_all[i].Device != _chosen) Chosen?.Invoke(_all[i]); }

    /// <summary>Left to right, which is also the order the arrow keys go in.</summary>
    public void Set(IEnumerable<ScreenPlace> screens, string chosen)
    {
        var all = screens.OrderBy(s => s.Area.Left).ThenBy(s => s.Area.Top).ToList();
        if (chosen == _chosen && all.SequenceEqual(_all)) return;
        (_all, _chosen) = (all, chosen);
        AutomationProperties.SetHelpText(this, "Testing " + (all.FirstOrDefault(s => s.Device == chosen)?.Title ?? "this screen"));
        InvalidateVisual();
    }

    int At(Point p) { var r = Places(_all, new Size(ActualWidth, ActualHeight)); return r.FindLastIndex(x => x.Contains(p)); }

    /// <summary>Where each screen goes in the room there is, in the same proportions and places as on the desk.</summary>
    internal static List<Rect> Places(List<ScreenPlace> all, Size room)
    {
        if (all.Count == 0 || room.Width < 20 || room.Height < 20) return new();
        double left = all.Min(s => s.Area.Left), top = all.Min(s => s.Area.Top), wide = all.Max(s => s.Area.Right) - left, high = all.Max(s => s.Area.Bottom) - top;
        var by = Math.Min((room.Width - 4) / wide, (room.Height - 4) / high);
        double x = (room.Width - wide * by) / 2, y = (room.Height - high * by) / 2;
        return all.Select(s => new Rect(x + (s.Area.Left - left) * by + 2, y + (s.Area.Top - top) * by + 2,
            Math.Max(1, (s.Area.Right - s.Area.Left) * by - 4), Math.Max(1, (s.Area.Bottom - s.Area.Top) * by - 4))).ToList();
    }

    protected override void OnRender(DrawingContext d)
    {
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));   // so the pointer is seen everywhere
        var places = Places(_all, new Size(ActualWidth, ActualHeight));
        for (var i = 0; i < places.Count; i++)
        {
            var (s, r) = (_all[i], places[i]);
            var on = s.Device == _chosen;
            var edge = on ? new Pen(Ink("AccentBrush"), IsKeyboardFocused ? 3 : 2) : new Pen(Ink(i == _over ? "AccentPanelBorderBrush" : "KeyEdgeBrush"), 1.2);
            d.DrawRoundedRectangle(Ink(on ? "AccentSoftBrush" : "KeyFillBrush"), edge, r, 6, 6);
            var lines = new List<FormattedText> { Text(s.Title, 15, Ink("TextBrush"), true, Math.Max(10, r.Width - 16)), Text(s.Facts, 13.5, Ink(on ? "TextBrush" : "MutedBrush"), false, Math.Max(10, r.Width - 16)) };
            if (lines.Sum(l => l.Height) > r.Height - 6)   // a very flat screen has room for one line: everything if it fits, else its name
            {
                var whole = Text($"{s.Title}, {s.Facts}", 13, Ink("TextBrush"), true);
                lines = new() { whole.Width <= r.Width - 12 ? whole : lines[0] };
            }
            if (lines[0].Height > r.Height) continue;
            var y = r.Y + (r.Height - lines.Sum(l => l.Height)) / 2;
            foreach (var l in lines) { d.DrawText(l, new Point(r.X + (r.Width - l.Width) / 2, y)); y += l.Height; }
        }
    }
}
