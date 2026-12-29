using System.Windows.Input;
using System.Windows.Threading;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>
/// The way back: the mouse's side buttons, Alt+Left and Alt+Right move through the pages and tabs that were open before,
/// as they do in a browser and in File Explorer. Settings themselves are never touched by it.
/// </summary>
public partial class MainWindow
{
    const int MostSteps = 50;
    readonly List<(string Place, double At)> _before = new(), _after = new();
    bool _stepping;

    /// <summary>Where you are: a page, or a tab of Tweaks or Debloat.</summary>
    internal string Here => _page == null ? _open : (IsOptimizations ? "optimize|" : "debloat|") + _cat;

    /// <summary>Called just before another page or tab opens.</summary>
    void Leaving()
    {
        if (_stepping || !_loaded || Here.Length == 0) return;
        Note(_before);
        _after.Clear();
    }

    void Note(List<(string Place, double At)> way)
    {
        var at = _page == null ? 0 : TweakScroll.VerticalOffset;
        if (way.Count > 0 && way[^1].Place == Here) way.RemoveAt(way.Count - 1);
        way.Add((Here, at));
        if (way.Count > MostSteps) way.RemoveAt(0);
    }

    /// <summary>Opens the page that was open before this one, or the one you came back from.</summary>
    internal bool Step(bool back)
    {
        if (_busy || !_loaded) return false;
        var (way, other) = back ? (_before, _after) : (_after, _before);
        while (way.Count > 0 && way[^1].Place == Here) way.RemoveAt(way.Count - 1);
        if (way.Count == 0) return false;
        var (place, at) = way[^1];
        way.RemoveAt(way.Count - 1);
        Note(other);
        _stepping = true;
        try
        {
            var cut = place.IndexOf('|');
            var tab = cut < 0 ? "" : place[(cut + 1)..];
            if (cut < 0) SelectNav(place);
            else if (place.StartsWith("optimize")) SelectNav(tab);
            else
            {
                SelectNav("debloat");
                if (tab.Length > 0 && tab != _cat) { _cat = tab; ApplyPageView(); }
            }
        }
        finally { _stepping = false; }
        // back to the same spot in the list, once its rows are there
        if (at > 0) Dispatcher.BeginInvoke(() => { if (Here == place) TweakScroll.ScrollToVerticalOffset(at); }, DispatcherPriority.Loaded);
        return true;
    }

    void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2) || GearPanel.TestsButtons) return;
        e.Handled = true;
        Step(e.ChangedButton == MouseButton.XButton1);
    }

    bool OnBackKey(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var back = key == Key.BrowserBack || key == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt;
        var forward = key == Key.BrowserForward || key == Key.Right && Keyboard.Modifiers == ModifierKeys.Alt;
        if (!back && !forward || GearPanel.TestsButtons) return false;
        e.Handled = true;
        Step(back);
        return true;
    }
}
