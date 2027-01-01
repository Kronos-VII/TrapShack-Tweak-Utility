using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TrapShack.Ui;

/// <summary>What a <see cref="SectionDeck"/> needs from a section, whether it is written in a page or made from a list.</summary>
public interface ISection
{
    string Key { get; }
    bool Open { get; set; }
    /// <summary>The only one on its page: no header, just the rows.</summary>
    bool Solo { get; set; }
    /// <summary>What the page is opened for: always open, without a header, whatever else is there.</summary>
    bool Flat => false;
    /// <summary>It has something in it. One that hasn't is left out of the page.</summary>
    bool Shown { get; }
}

/// <summary>A section made from a list: what its header says, and its rows.</summary>
public class SectionVM : Notify, ISection
{
    public SectionVM(string title, List<object> items, string glyph = "", string about = "") { Title = title; Items = items; Glyph = glyph; About = about; }

    public string Key { get; init; } = "";
    string ISection.Key => Key.Length > 0 ? Key : Title;
    public string Title { get; }
    /// <summary>One plain line that says what is inside.</summary>
    public string About { get => _about; set => Set(ref _about, value); }
    string _about = "";
    public string Glyph { get; init; }
    public virtual List<object> Items { get => _items; set { if (Set(ref _items, value)) Raise(nameof(Laid)); } }
    List<object> _items = new();
    /// <summary>The rows as they are shown: with a few words between them where that helps.</summary>
    public virtual List<object> Laid => Items;
    /// <summary>Nothing in it is recommended: it is all up to the person.</summary>
    public bool Free { get => _free; set => Set(ref _free, value); }
    bool _free;
    /// <summary>Something of its own above the rows, for example "Tick all".</summary>
    public object? Extra { get; init; }
    public bool Shown => true;
    /// <summary>How many of its rows stand beside each other where there is room.</summary>
    public int Across { get; init; } = 1;
    /// <summary>Something in it is running: opening another section leaves this one open.</summary>
    public bool Pinned { get; set; }

    string _figure = "", _todo = "", _act = "", _actTip = ""; bool _hot, _quiet, _done, _warn, _open, _solo; double _level = -1;
    /// <summary>At the right: "6 of 8 on", "842 MB", "2 updates".</summary>
    public string Figure { get => _figure; set => Set(ref _figure, value); }
    /// <summary>There is something to do, so the figure is in the accent.</summary>
    public bool Hot { get => _hot; set => Set(ref _hot, value); }
    /// <summary>There is nothing in it, so its header steps back.</summary>
    public bool Quiet { get => _quiet; set => Set(ref _quiet, value); }
    /// <summary>How far the thin line under the figure goes, 0 to 1. Below 0 there is none.</summary>
    public double Level { get => _level; set => Set(ref _level, value); }
    /// <summary>"2 recommended", or nothing.</summary>
    public string Todo { get => _todo; set => Set(ref _todo, value); }
    /// <summary>Everything recommended in it is on.</summary>
    public bool Done { get => _done; set => Set(ref _done, value); }
    /// <summary>What it says beside the tick then.</summary>
    public string DoneSays { get => _doneSays; set => Set(ref _doneSays, value); }
    string _doneSays = "Recommended on";
    /// <summary><see cref="Todo"/> is a warning, so it is amber.</summary>
    public bool Warn { get => _warn; set => Set(ref _warn, value); }
    /// <summary>What the words of <see cref="Todo"/> become while it is open: a button.</summary>
    public string Act { get => _act; set => Set(ref _act, value); }
    /// <summary><see cref="Act"/> is the main thing to do on the page, so its button is the filled one.</summary>
    public bool ActMain { get => _actMain; set => Set(ref _actMain, value); }
    bool _actMain;
    public string ActTip { get => _actTip; set => Set(ref _actTip, value); }
    public bool Open { get => _open; set => Set(ref _open, value); }
    /// <summary>A list of settings says two things instead of a figure: whether what is recommended is on ("All on", "2 left"),</summary>
    public string Picks { get => _picksSay; set => Set(ref _picksSay, value); }
    public bool PicksOn { get => _picksOn; set => Set(ref _picksOn, value); }
    /// <summary>and how much of what is up to the person is ("1 of 4 optional").</summary>
    public string Rest { get => _rest; set => Set(ref _rest, value); }
    string _picksSay = "", _rest = ""; bool _picksOn;
    public bool Solo { get => _solo; set => Set(ref _solo, value); }
}

/// <summary>The words over one part of a section, and how much of that part is on.</summary>
public sealed class PartHead : Notify
{
    public PartHead(string text, List<object> rows) { Text = text; Rows = rows; }
    public string Text { get; }
    public List<object> Rows { get; }
    string _count = "";
    public string Count { get => _count; set => Set(ref _count, value); }
}

/// <summary>
/// One section of a page: a header that says what is inside and how much of it is done, and the rows under it, which are only
/// built when it is opened. The whole header opens and closes it. Its look is in Theme.xaml, once, for every page.
/// </summary>
[TemplatePart(Name = "PART_Head", Type = typeof(ToggleButton)), TemplatePart(Name = "PART_Act", Type = typeof(Button))]
public sealed class Section : ContentControl, ISection
{
    static DependencyProperty Reg(string name, Type type, object? start, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, type, typeof(Section), new FrameworkPropertyMetadata(start, changed));

    public static readonly DependencyProperty TitleProperty = Reg(nameof(Title), typeof(string), "", Said);
    public static readonly DependencyProperty AboutProperty = Reg(nameof(About), typeof(string), "");
    public static readonly DependencyProperty GlyphProperty = Reg(nameof(Glyph), typeof(string), "");
    public static readonly DependencyProperty FigureProperty = Reg(nameof(Figure), typeof(string), "", Said);
    public static readonly DependencyProperty HotProperty = Reg(nameof(Hot), typeof(bool), false);
    public static readonly DependencyProperty QuietProperty = Reg(nameof(Quiet), typeof(bool), false);
    public static readonly DependencyProperty LevelProperty = Reg(nameof(Level), typeof(double), -1.0);
    public static readonly DependencyProperty TodoProperty = Reg(nameof(Todo), typeof(string), "", Said);
    public static readonly DependencyProperty DoneProperty = Reg(nameof(Done), typeof(bool), false, Said);
    public static readonly DependencyProperty FreeProperty = Reg(nameof(Free), typeof(bool), false, Said);
    public bool Free { get => (bool)GetValue(FreeProperty); set => SetValue(FreeProperty, value); }
    public static readonly DependencyProperty DoneSaysProperty = Reg(nameof(DoneSays), typeof(string), "Recommended on", Said);
    public static readonly DependencyProperty WarnProperty = Reg(nameof(Warn), typeof(bool), false, Said);
    public static readonly DependencyProperty ActMainProperty = Reg(nameof(ActMain), typeof(bool), false);
    public static readonly DependencyProperty ActProperty = Reg(nameof(Act), typeof(string), "");
    public static readonly DependencyProperty ActTipProperty = Reg(nameof(ActTip), typeof(string), "");
    public static readonly DependencyProperty SoloProperty = Reg(nameof(Solo), typeof(bool), false, (d, _) => ((Section)d).Round());
    /// <summary>What the page is opened for: always open, without a header.</summary>
    public bool Flat { get; set; }
    public static readonly DependencyProperty PicksProperty = Reg(nameof(Picks), typeof(string), "", Said);
    public static readonly DependencyProperty PicksOnProperty = Reg(nameof(PicksOn), typeof(bool), false);
    public static readonly DependencyProperty RestProperty = Reg(nameof(Rest), typeof(string), "", Said);
    public static readonly DependencyProperty PairedProperty = Reg(nameof(Paired), typeof(bool), false);
    public string Picks { get => (string)GetValue(PicksProperty); set => SetValue(PicksProperty, value); }
    public bool PicksOn { get => (bool)GetValue(PicksOnProperty); set => SetValue(PicksOnProperty, value); }
    public string Rest { get => (string)GetValue(RestProperty); set => SetValue(RestProperty, value); }
    /// <summary>It says <see cref="Picks"/> and <see cref="Rest"/> in place of a figure.</summary>
    public bool Paired { get => (bool)GetValue(PairedProperty); private set => SetValue(PairedProperty, value); }
    public static readonly DependencyProperty StuckProperty = Reg(nameof(Stuck), typeof(bool), false);
    public static readonly DependencyProperty SaysProperty = Reg(nameof(Says), typeof(string), "");
    public static readonly DependencyProperty OpenProperty = DependencyProperty.Register(nameof(Open), typeof(bool), typeof(Section),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string About { get => (string)GetValue(AboutProperty); set => SetValue(AboutProperty, value); }
    public string Glyph { get => (string)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public string Figure { get => (string)GetValue(FigureProperty); set => SetValue(FigureProperty, value); }
    public bool Hot { get => (bool)GetValue(HotProperty); set => SetValue(HotProperty, value); }
    public bool Quiet { get => (bool)GetValue(QuietProperty); set => SetValue(QuietProperty, value); }
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public string Todo { get => (string)GetValue(TodoProperty); set => SetValue(TodoProperty, value); }
    public bool Done { get => (bool)GetValue(DoneProperty); set => SetValue(DoneProperty, value); }
    public string DoneSays { get => (string)GetValue(DoneSaysProperty); set => SetValue(DoneSaysProperty, value); }
    public bool Warn { get => (bool)GetValue(WarnProperty); set => SetValue(WarnProperty, value); }
    public bool ActMain { get => (bool)GetValue(ActMainProperty); set => SetValue(ActMainProperty, value); }
    public string Act { get => (string)GetValue(ActProperty); set => SetValue(ActProperty, value); }
    public string ActTip { get => (string)GetValue(ActTipProperty); set => SetValue(ActTipProperty, value); }
    public bool Open { get => (bool)GetValue(OpenProperty); set => SetValue(OpenProperty, value); }
    public bool Solo { get => (bool)GetValue(SoloProperty); set => SetValue(SoloProperty, value); }
    /// <summary>Its header is held at the top of the list while its rows go by.</summary>
    public bool Stuck { get => (bool)GetValue(StuckProperty); private set => SetValue(StuckProperty, value); }
    /// <summary>What a screen reader says for the header: the name, the figure, and what is left to do.</summary>
    public string Says { get => (string)GetValue(SaysProperty); private set => SetValue(SaysProperty, value); }

    /// <summary>It has something in it. The page says so; the deck leaves out the ones that haven't.</summary>
    public bool Has { get; set; } = true;

    string ISection.Key => DataContext is SectionVM vm && ReferenceEquals(vm.Title, Title) ? ((ISection)vm).Key : Name.Length > 0 ? Name : Title;
    bool ISection.Shown => Visibility == Visibility.Visible;

    static void Said(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var s = (Section)d;
        s.Paired = s.Picks.Length + s.Rest.Length > 0;
        if (s.Paired)
        {
            s.Says = string.Join(", ", new[] { s.Title, s.Picks.Length > 0 ? "recommended " + s.Picks.ToLowerInvariant() : "", s.Rest, s.Warn ? s.Todo : "" }.Where(x => x.Length > 0));
            return;
        }
        s.Says = string.Join(", ", new[] { s.Title, s.Figure.Replace(" / ", " of "), s.Todo.Length > 0 ? s.Todo : s.Done ? s.DoneSays.ToLowerInvariant() : s.Free ? "optional" : "" }.Where(x => x.Length > 0));
    }

    /// <summary>Someone opened or closed it with its header.</summary>
    public static readonly RoutedEvent FoldedEvent = EventManager.RegisterRoutedEvent("Folded", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Section));
    /// <summary>The button in its header was pressed.</summary>
    public static readonly RoutedEvent ActedEvent = EventManager.RegisterRoutedEvent("Acted", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Section));
    public event RoutedEventHandler Acted { add => AddHandler(ActedEvent, value); remove => RemoveHandler(ActedEvent, value); }

    public Section() => SetResourceReference(StyleProperty, "Section");

    ToggleButton? _head;
    FrameworkElement? _top, _body;
    readonly TranslateTransform _hold = new(), _slide = new();

    internal ToggleButton? Head => _head;
    internal double HeadHeight => _top?.ActualHeight ?? 0;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _head = GetTemplateChild("PART_Head") as ToggleButton;
        _top = GetTemplateChild("PART_Top") as FrameworkElement;
        _body = GetTemplateChild("PART_Body") as FrameworkElement;
        if (_top != null) _top.RenderTransform = _hold;
        if (_body != null) _body.RenderTransform = _slide;
        if (_body != null) _body.SizeChanged += (_, _) => Round();
        Round();
        if (_head != null) _head.Click += (_, e) => { e.Handled = true; RaiseEvent(new RoutedEventArgs(FoldedEvent, this)); };
        if (GetTemplateChild("PART_Act") is Button act) act.Click += (_, e) => { e.Handled = true; RaiseEvent(new RoutedEventArgs(ActedEvent, this)); };
    }

    /// <summary>Without a header the first row is at the top of the panel: the line over it goes, and it follows the round corners.</summary>
    void Round()
    {
        if (_body == null) return;
        var (w, h) = (_body.ActualWidth, _body.ActualHeight);
        _body.Margin = new Thickness(0, Solo ? -1 : 0, 0, 0);
        _body.Clip = Solo && w > 0 && h > 1 ? new RectangleGeometry(new Rect(0, 1, w, h - 1), 12.2, 12.2) : null;
    }

    /// <summary>The rows fade in and settle, unless Windows' animation effects are off.</summary>
    internal void Unfold()
    {
        if (_body == null || !SystemParameters.ClientAreaAnimation) return;
        var time = TimeSpan.FromMilliseconds(180);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        _body.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }

    /// <summary>Holds the header this far below its own place.</summary>
    internal void Hold(double by)
    {
        if (Math.Abs(_hold.Y - by) > 0.01) _hold.Y = by;
        if (Stuck != by > 0) Stuck = by > 0;
    }
}

/// <summary>The header of a section. To a screen reader it is something that opens and closes, not a switch.</summary>
public sealed class SectionHead : ToggleButton
{
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsCheckedProperty && UIElementAutomationPeer.FromElement(this) is { } peer)
            peer.RaisePropertyChangedEvent(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, State(e.OldValue is true), State(e.NewValue is true));
    }

    static ExpandCollapseState State(bool open) => open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    sealed class Peer(SectionHead owner) : ButtonBaseAutomationPeer(owner), IExpandCollapseProvider
    {
        protected override string GetClassNameCore() => "SectionHead";
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        public override object GetPattern(PatternInterface pattern) => pattern == PatternInterface.ExpandCollapse ? this : base.GetPattern(pattern);
        public ExpandCollapseState ExpandCollapseState => State(owner.IsChecked == true);
        public void Expand() { if (owner.IsChecked != true) owner.OnClick(); }
        public void Collapse() { if (owner.IsChecked == true) owner.OnClick(); }
    }
}

/// <summary>A thin line, filled as far as something is done.</summary>
public sealed class LevelLine : FrameworkElement
{
    static DependencyProperty Reg(string name, Type type, object? start) =>
        DependencyProperty.Register(name, type, typeof(LevelLine), new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LevelProperty = Reg(nameof(Level), typeof(double), 0.0);
    public static readonly DependencyProperty FillProperty = Reg(nameof(Fill), typeof(Brush), null);
    public static readonly DependencyProperty TrackProperty = Reg(nameof(Track), typeof(Brush), null);
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, r = h / 2, on = w * Math.Clamp(Level, 0, 1);
        if (w <= 0 || h <= 0) return;
        dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), r, r);
        if (on > 0) dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Math.Max(h, on), h), r, r);   // one of many still shows
    }
}
