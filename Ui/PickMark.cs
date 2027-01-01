using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrapShack.Ui;

/// <summary>
/// The T.T.U letters, tiny: this is recommended for this PC. In the accent once it is on, grey until then. What it means is
/// also in <see cref="Says"/>, for the mouse and for a screen reader, so the colour is never the only sign.
/// </summary>
public sealed class PickMark : FrameworkElement
{
    public static readonly DependencyProperty LitProperty = DependencyProperty.Register(nameof(Lit), typeof(bool), typeof(PickMark), new FrameworkPropertyMetadata(false, (d, _) => ((PickMark)d).Ink()));
    public static readonly DependencyProperty SaysProperty = DependencyProperty.Register(nameof(Says), typeof(string), typeof(PickMark), new FrameworkPropertyMetadata("", (d, e) => ((PickMark)d).ToolTip = e.NewValue is string { Length: > 0 } s ? s : null));
    static readonly DependencyProperty FaceProperty = DependencyProperty.Register("Face", typeof(Brush), typeof(PickMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty DeepProperty = DependencyProperty.Register("Deep", typeof(Brush), typeof(PickMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>It is on.</summary>
    public bool Lit { get => (bool)GetValue(LitProperty); set => SetValue(LitProperty, value); }
    public string Says { get => (string)GetValue(SaysProperty); set => SetValue(SaysProperty, value); }

    public PickMark() { (Height, VerticalAlignment) = (9.5, VerticalAlignment.Center); Ink(); }

    void Ink()
    {
        SetResourceReference(FaceProperty, Lit ? "AccentBrush" : "OffIconBrush");
        SetResourceReference(DeepProperty, Lit ? "AccentBrush" : "OffIconBrush");
    }

    protected override Size MeasureOverride(Size room) => new(Height * AccentLogo.Wide / AccentLogo.High, Height);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));   // the mouse finds it between the letters too
        var size = ActualHeight / AccentLogo.High;
        dc.PushTransform(new ScaleTransform(size, size));
        dc.PushOpacity(Lit ? 0.78 : 0.6);   // the lower parts are deeper, but this small they still have to be seen
        dc.DrawGeometry((Brush?)GetValue(DeepProperty), null, AccentLogo.Deep);
        dc.Pop();
        dc.DrawGeometry((Brush?)GetValue(FaceProperty), null, AccentLogo.Face);
        dc.Pop();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
    sealed class Peer : FrameworkElementAutomationPeer
    {
        public Peer(PickMark of) : base(of) { }
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(PickMark);
        protected override string GetNameCore() => ((PickMark)Owner).Says;
    }
}

/// <summary>A name with a small mark right after it. A long name wraps and leaves room for the mark, which stays on its first line, level with its capitals.</summary>
public sealed class NameLine : Panel
{
    const double Gap = 9, FirstLine = 20;

    protected override Size MeasureOverride(Size room)
    {
        if (InternalChildren.Count != 2) return default;
        var (name, mark) = (InternalChildren[0], InternalChildren[1]);
        mark.Measure(room);
        var side = mark.DesiredSize.Width > 0 ? mark.DesiredSize.Width + Gap : 0;
        name.Measure(new Size(Math.Max(0, room.Width - side), room.Height));
        return new(name.DesiredSize.Width + side, name.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size room)
    {
        if (InternalChildren.Count != 2) return room;
        var (name, mark) = (InternalChildren[0], InternalChildren[1]);
        var side = mark.DesiredSize.Width > 0 ? mark.DesiredSize.Width + Gap : 0;
        var wide = Math.Min(name.DesiredSize.Width, Math.Max(0, room.Width - side));
        name.Arrange(new Rect(0, 0, wide, room.Height));
        mark.Arrange(new Rect(new Point(wide + Gap, (FirstLine - mark.DesiredSize.Height) / 2 + 1.4), mark.DesiredSize));
        return room;
    }
}
