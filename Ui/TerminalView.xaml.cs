using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One line in the terminal.</summary>
public sealed class TermLine : Notify
{
    string _text = "";
    bool _live;
    public TermKind Kind { get; init; }
    public string Text
    {
        get => _text;
        set { if (Set(ref _text, value)) Raise(nameof(DisplayText)); }
    }

    // A bare return redraws the current line (for example, winget's spinner).
    // Preserve CRLF boundaries and keep Text intact for Copy everything.
    public string DisplayText
    {
        get
        {
            if (!Text.Contains('\r')) return Text;
            var lines = Text.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                int start = lines[i].LastIndexOf('\r') + 1;
                if (start > 0) lines[i] = lines[i][start..].TrimEnd();
            }
            return string.Join("\n", lines);
        }
    }
    public bool IsLive { get => _live; set => Set(ref _live, value); }
    public string Mark => Kind switch
    {
        TermKind.Command => "",   // chevron
        TermKind.Success => "",   // tick
        TermKind.Error => "",     // cross
        TermKind.Warning => "",   // warning
        TermKind.Info => "",      // info
        _ => "",
    };
}

/// <summary>
/// The app's own terminal: shows commands and their live output in the app's colours instead of a plain console
/// window. Lines can be added from any thread.
/// </summary>
public partial class TerminalView : UserControl
{
    const int MaxLines = 4000;
    readonly ObservableCollection<TermLine> _lines = new();
    TermLine? _live;
    ScrollViewer? _scroller;

    public TerminalView()
    {
        InitializeComponent();
        Lines.ItemsSource = _lines;
        Loaded += (_, _) =>
        {
            Lines.ApplyTemplate();
            _scroller = Lines.Template.FindName("Scroller", Lines) as ScrollViewer;
        };
    }

    // ------------------------------------------------------------------------------------------ writing
    public void Command(string text) => Add(text, TermKind.Command);
    public void Note(string text, TermKind kind = TermKind.Info) => Add(text, kind);

    /// <summary>A line from a running program. Live lines (a progress bar redrawing itself) replace each other.</summary>
    public void Line(string text, bool live, TermKind kind)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Line(text, live, kind))); return; }
        text = text.TrimEnd();
        if (_live != null)
        {
            if (live) { _live.Text = text; return; }
            if (text.Length > 0) _live.Text = text;
            _live.IsLive = false; _live = null;
            if (text.Length == 0) return;
            Scroll();
            return;
        }
        if (text.Length == 0 && !live) { if (_lines.Count > 0 && _lines[^1].Text.Length == 0) return; }
        var l = new TermLine { Kind = kind, Text = text, IsLive = live };
        Push(l);
        if (live) _live = l;
    }

    void Add(string text, TermKind kind)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Add(text, kind))); return; }
        if (_live != null) { _live.IsLive = false; _live = null; }
        Push(new TermLine { Kind = kind, Text = text });
    }

    void Push(TermLine l)
    {
        _lines.Add(l);
        while (_lines.Count > MaxLines) _lines.RemoveAt(0);
        Scroll();
    }

    void Scroll()
    {
        // keep following the output unless the user scrolled up to read something
        if (_scroller == null) return;
        if (_scroller.VerticalOffset >= _scroller.ScrollableHeight - 2)
            Dispatcher.BeginInvoke(new Action(() => _scroller.ScrollToEnd()), System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>Goes to the newest line (it can't scroll along while it is hidden).</summary>
    public void ToEnd() => Dispatcher.BeginInvoke(new Action(() => _scroller?.ScrollToEnd()), System.Windows.Threading.DispatcherPriority.Background);

    public void Clear() { _lines.Clear(); _live = null; }

    /// <summary>Everything in it, to copy.</summary>
    public string All => string.Join(Environment.NewLine, _lines.Select(l => l.Text));
}
