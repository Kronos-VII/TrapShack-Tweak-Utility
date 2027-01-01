using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The one thing to know about a row, as a small mark: a triangle for a downside, a star for recommended, an arrow for a restart.
/// What it means is in the box that opens when the mouse is on it, when it is clicked, or when it is reached with Tab.
/// Without a <see cref="Word"/> there is no mark.
/// </summary>
public sealed class RowMark : Border
{
    static DependencyProperty Text_(string name) => DependencyProperty.Register(name, typeof(string), typeof(RowMark), new FrameworkPropertyMetadata("", (d, _) => ((RowMark)d).Draw()));
    /// <summary>"warn", "rec", "good", "goes" or "info": decides the colour, and the drawing where none is asked for.</summary>
    public static readonly DependencyProperty KindProperty = Text_(nameof(Kind));
    public static readonly DependencyProperty GlyphProperty = Text_(nameof(Glyph));
    /// <summary>The two or three words at the top of the box.</summary>
    public static readonly DependencyProperty WordProperty = Text_(nameof(Word));
    public static readonly DependencyProperty SaysProperty = Text_(nameof(Says));
    /// <summary>A second thing to know, under a line.</summary>
    public static readonly DependencyProperty MoreProperty = Text_(nameof(More));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public string Word { get => (string)GetValue(WordProperty); set => SetValue(WordProperty, value); }
    public string Says { get => (string)GetValue(SaysProperty); set => SetValue(SaysProperty, value); }
    public string More { get => (string)GetValue(MoreProperty); set => SetValue(MoreProperty, value); }

    /// <summary>It stands on its own, with no row whose details say the same: it can be reached with Tab too.</summary>
    public bool Alone { get => _alone; set { _alone = value; Draw(); } }
    bool _alone;

    readonly SectionIcon _icon = new() { Width = 18, Height = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    // one box for every mark: only one can be open
    [ThreadStatic] static ToolTip? _box;
    internal static ToolTip Box => _box ??= new() { Placement = PlacementMode.Custom, CustomPopupPlacementCallback = Place, ContentTemplate = null };

    public RowMark()
    {
        (Width, Height, CornerRadius, Child) = (34, 36, new(9), _icon);
        (Background, Visibility) = (Brushes.Transparent, Visibility.Collapsed);
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(FocusVisualStyleProperty, "FocusRing");
        ToolTip = Box;
        ToolTipOpening += (_, _) => Fill();
        MouseEnter += (_, _) => SetResourceReference(BackgroundProperty, "KeyHoverFillBrush");
        MouseLeave += (_, _) => { Background = Brushes.Transparent; Close(); };
        LostKeyboardFocus += (_, _) => Close();
        Unloaded += (_, _) => Close();
        // a click reads it; it never ticks or switches the row it is on
        MouseLeftButtonUp += (_, e) => { Open(); e.Handled = true; };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) { Open(); e.Handled = true; } };
    }

    internal string Drawn => _icon.Glyph;

    string Ink => Kind switch { "warn" => "AmberBrush", "rec" or "goes" => "AccentHotBrush", "good" => "GreenBrush", _ => "MutedBrush" };

    void Draw()
    {
        Visibility = string.IsNullOrEmpty(Word) ? Visibility.Collapsed : Visibility.Visible;
        _icon.Glyph = !string.IsNullOrEmpty(Glyph) ? Glyph : Kind switch { "warn" => "\uE7BA", "rec" => "pick", "good" => "tick", "goes" => "\uE74D", _ => "info" };
        _icon.SetResourceReference(SectionIcon.ForegroundProperty, Ink);
        // what has a downside can be reached with Tab; the rest is in the details of its row
        Focusable = Alone || Kind == "warn";
        AutomationProperties.SetName(this, Word ?? "");
        AutomationProperties.SetHelpText(this, string.Join(" ", new[] { Says, More }.Where(s => !string.IsNullOrEmpty(s))));
        if (Box.IsOpen && Box.PlacementTarget == this) { if (Visibility == Visibility.Visible) Fill(); else Close(); }
    }

    internal void Open() { Fill(); Box.PlacementTarget = this; Box.IsOpen = true; }
    void Close() { if (Box.IsOpen && Box.PlacementTarget == this) Box.IsOpen = false; }

    /// <summary>Writes this mark's words in the box.</summary>
    internal void Fill()
    {
        var head = new DockPanel();
        var icon = new SectionIcon { Glyph = _icon.Glyph, Width = 16, Height = 16, Margin = new(0, 2, 9, 0), VerticalAlignment = VerticalAlignment.Top };
        icon.SetResourceReference(SectionIcon.ForegroundProperty, Ink);
        head.Children.Add(icon);
        head.Children.Add(Line(Word, 14.6, "TextBrush", FontWeights.SemiBold));
        var words = new StackPanel { Margin = new(13, 3, 3, 4) };
        words.Children.Add(head);
        if (!string.IsNullOrEmpty(Says)) { var says = Line(Says, 13.6, "AboutBrush"); says.Margin = new(0, 5, 0, 0); words.Children.Add(says); }
        if (!string.IsNullOrEmpty(More))
        {
            var more = new Border { BorderThickness = new(0, 1, 0, 0), Margin = new(0, 9, 0, 0), Padding = new(0, 8, 0, 0), Child = Line(More, 13.6, "AboutBrush") };
            more.SetResourceReference(BorderBrushProperty, "PanelEdgeBrush");
            words.Children.Add(more);
        }
        // the same line at the side as on a row that is picked, in the colour of the mark
        var edge = new Border { Width = 3, CornerRadius = new(1.5), Margin = new(-3, 4, 0, 5), HorizontalAlignment = HorizontalAlignment.Left };
        edge.SetResourceReference(BackgroundProperty, Ink);
        Box.Content = new Grid { MaxWidth = 330, Children = { edge, words } };
    }

    static TextBlock Line(string text, double size, string ink, FontWeight? weight = null)
    {
        var t = new TextBlock { Text = text, FontSize = size, LineHeight = size * 1.4, TextWrapping = TextWrapping.Wrap, FontWeight = weight ?? FontWeights.Normal };
        t.SetResourceReference(TextBlock.ForegroundProperty, ink);
        return t;
    }

    /// <summary>Under the mark and centred on it, or above it where there is no room.</summary>
    static CustomPopupPlacement[] Place(Size box, Size mark, Point offset) => new[]
    {
        new CustomPopupPlacement(new((mark.Width - box.Width) / 2, mark.Height + 4), PopupPrimaryAxis.Horizontal),
        new CustomPopupPlacement(new((mark.Width - box.Width) / 2, -box.Height - 4), PopupPrimaryAxis.Horizontal),
    };

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer : FrameworkElementAutomationPeer
    {
        public Peer(RowMark of) : base(of) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(RowMark);
    }
}
