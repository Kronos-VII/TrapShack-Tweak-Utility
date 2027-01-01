using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// Lays cards out in columns like a pin board: each card goes into the shortest column, so cards of different
/// heights pack tightly with no gaps. Uses <see cref="Columns"/> columns, fewer when a column would be narrower
/// than <see cref="MinColumnWidth"/>.
/// </summary>
public sealed class MasonryPanel : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(MasonryPanel),
        new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
        nameof(MinColumnWidth), typeof(double), typeof(MasonryPanel),
        new FrameworkPropertyMetadata(280.0, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(MasonryPanel),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int Columns { get => (int)GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public double MinColumnWidth { get => (double)GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    readonly List<Rect> _slots = new();

    int ColumnsFor(double width)
    {
        var want = Math.Max(1, Columns);
        if (double.IsInfinity(width) || double.IsNaN(width)) return want;
        return Math.Max(1, Math.Min(want, (int)Math.Floor((width + Gap) / (MinColumnWidth + Gap))));
    }

    protected override Size MeasureOverride(Size available)
    {
        _slots.Clear();
        var width = double.IsInfinity(available.Width) ? Columns * MinColumnWidth + (Columns - 1) * Gap : available.Width;
        var cols = ColumnsFor(width);
        var colW = Math.Max(0, (width - Gap * (cols - 1)) / cols);
        var kids = InternalChildren.Cast<UIElement>().ToList();
        foreach (var k in kids) k.Measure(k.Visibility == Visibility.Collapsed ? new Size(0, 0) : new Size(colW, double.PositiveInfinity));

        // Balance the columns: biggest cards first, each into the shortest column. Inside a column the cards keep
        // their original order, so the page still reads top to bottom.
        var columns = Enumerable.Range(0, cols).Select(_ => new List<int>()).ToArray();
        var sums = new double[cols];
        foreach (var i in Enumerable.Range(0, kids.Count).Where(i => kids[i].Visibility != Visibility.Collapsed)
                                    .OrderByDescending(i => kids[i].DesiredSize.Height))
        {
            var c = Array.IndexOf(sums, sums.Min());
            columns[c].Add(i);
            sums[c] += kids[i].DesiredSize.Height + Gap;
        }
        // keep the first card (and the general order) on the left
        columns = columns.Where(c => c.Count > 0).OrderBy(c => c.Min()).Concat(columns.Where(c => c.Count == 0)).ToArray();

        for (var i = 0; i < kids.Count; i++) _slots.Add(Rect.Empty);
        var tallest = columns.Select(c => c.Sum(i => kids[i].DesiredSize.Height) + Gap * Math.Max(0, c.Count - 1)).DefaultIfEmpty(0).Max();
        for (var c = 0; c < columns.Length; c++)
        {
            var list = columns[c].OrderBy(i => i).ToList();
            double y = 0;
            for (var n = 0; n < list.Count; n++)
            {
                var h = kids[list[n]].DesiredSize.Height;
                // the last card in each column grows so every column ends on the same line
                if (n == list.Count - 1) h = Math.Max(h, tallest - y);
                _slots[list[n]] = new Rect(c * (colW + Gap), y, colW, h);
                y += h + Gap;
            }
        }
        return new Size(width, tallest);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var i = 0;
        foreach (UIElement child in InternalChildren)
        {
            var r = i < _slots.Count ? _slots[i] : Rect.Empty;
            child.Arrange(r.IsEmpty ? new Rect(0, 0, 0, 0) : r);
            i++;
        }
        return finalSize;
    }
}

/// <summary>Picks the row template for a Debloat card: a switch row for a setting, or a drop-down row for a choice.</summary>
public sealed class DebloatRowSelector : DataTemplateSelector
{
    public DataTemplate? TweakTemplate { get; set; }
    public DataTemplate? ChoiceTemplate { get; set; }
    public override DataTemplate? SelectTemplate(object item, DependencyObject container) =>
        item is ChoiceVM ? ChoiceTemplate : item is PartHead ? null : TweakTemplate;
}

/// <summary>One option inside a drop-down.</summary>
public sealed class ChoiceOptionVM : Notify
{
    public ChoiceOptionVM(ChoiceVM parent, TweakVM vm) { Parent = parent; Vm = vm; }
    public ChoiceVM Parent { get; }
    public TweakVM Vm { get; }
    public string Label => Vm.T.ChoiceLabel ?? Vm.Title;
    bool _current;
    public bool IsCurrent { get => _current; set => Set(ref _current, value); }
    /// <summary>The one Apply recommended would pick on this PC.</summary>
    public bool IsPick => Vm.V.Fit == TrapShack.Core.Fit.Recommended;
    public string Says => IsPick ? Label + ", recommended" : Label;
    internal void Refresh() { Raise(nameof(IsPick)); Raise(nameof(Says)); }
    public bool IsDefault => Label.Contains("default", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A drop-down made of several settings that write the same value (only one can be in effect).</summary>
public sealed class ChoiceVM : DetailRow
{
    /// <summary>What the panel at the right says: what it is for, what is chosen, and Windows' own choice.</summary>
    public override Details Details => new(Title, Options.FirstOrDefault()?.Vm.DetailText is { Length: > 0 } more ? more : Sub,
        new("Chosen now", SelectedLabel),
        new("Recommended for this PC", PickLeft ? Words.Names(Options.Where(o => o.IsPick && !o.Vm.IsOn).Select(o => o.Label)) : ""),
        new("Needed afterwards", Options.Any(o => o.Vm.T.RestartRequired) ? "Restart your PC for a new choice to take effect." : Options.Any(o => o.Vm.T.SignOutRequired) ? "Sign out of Windows and back in for a new choice to take effect." : ""),
        new("Restore", Options.FirstOrDefault(o => o.IsDefault)?.Label is { } def ? "Windows' own choice is " + def.Replace(" (default)", "") + ". Pick it to go back." : ""),
        DetailPart.Technical("What you can choose", Options.Select(o => o.Label).ToList()));

    public ChoiceVM(string title, IEnumerable<TweakVM> options)
    {
        Title = title;
        Options = options.Select(o => new ChoiceOptionVM(this, o)).ToList();
        Refresh();
    }

    public string Title { get; }
    public List<ChoiceOptionVM> Options { get; }
    /// <summary>There are small drawings of what its options look like.</summary>
    public bool HasPicture => ChoicePicture.Has(Title);
    public bool CanPick => Options.Any(o => o.Vm.CanToggle);
    /// <summary>More about it, without what is only true for its first option, and whether it is as Windows ships it.</summary>
    public string Tip => string.Join("\n\n", new[] { Options.FirstOrDefault()?.Vm.DetailText ?? "", Words.Line(Now) }.Where(t => t.Length > 0));
    public string Glyph => Options.Count > 0 ? TweakGlyph.For(Options[0].Vm.T) : "\uE713";
    /// <summary>The line under the name: what it changes.</summary>
    public string Sub => Words.Line(ChoiceTexts.For(Title) ?? Now);
    string Now
    {
        get
        {
            var def = Options.FirstOrDefault(o => o.IsDefault)?.Label;
            var named = def is not (null or "Default" or "Windows default") ? def.Replace(" (default)", "") : null;
            if (IsChanged) return named == null ? "Changed from Windows' default" : "Changed. Windows' default is " + named;
            var others = Options.Where(o => !o.IsCurrent && !o.IsDefault).Select(o => o.Label).ToList();
            return "Windows' default" + (others.Count > 0 ? ". Also: " + Words.Names(others, 4) : "");
        }
    }

    /// <summary>Something else than Windows' own choice is in effect.</summary>
    public bool IsChanged => Options.FirstOrDefault(o => o.IsCurrent) is { IsDefault: false };

    /// <summary>Apply recommended would pick another option than the one in effect: its mark is grey until then.</summary>
    public bool PickLeft => Options.Any(o => o.IsPick && !o.Vm.IsOn);
    public string PickTip => "Recommended for this PC: " + Words.Names(Options.Where(o => o.IsPick && !o.Vm.IsOn).Select(o => o.Label));
    /// <summary>What a screen reader adds to the drop-down's name.</summary>
    public string PickSays => PickLeft ? PickTip : "";
    /// <summary>One of its options is recommended for this PC.</summary>
    public bool HasPick => Options.Any(o => o.IsPick);
    public bool PickOn => HasPick && !PickLeft;
    public string PickMark => !HasPick ? "" : PickLeft ? PickTip : "Recommended for this PC, and chosen";

    string _selected = "";
    public string SelectedLabel { get => _selected; private set => Set(ref _selected, value); }

    /// <summary>Shows the option that is in effect now. When no option's value is set, Windows is using its default.</summary>
    public void Refresh()
    {
        var on = Options.FirstOrDefault(o => o.Vm.IsOn && !o.IsDefault) ?? Options.FirstOrDefault(o => o.Vm.IsOn)
                 ?? Options.FirstOrDefault(o => o.IsDefault);
        foreach (var o in Options) { o.IsCurrent = ReferenceEquals(o, on); o.Refresh(); }
        SelectedLabel = on?.Label ?? "No change";
        Raise(nameof(CanPick)); Raise(nameof(Sub)); Raise(nameof(Tip)); Raise(nameof(IsChanged));
        Raise(nameof(PickLeft)); Raise(nameof(PickTip)); Raise(nameof(PickSays)); Raise(nameof(HasPick)); Raise(nameof(PickOn)); Raise(nameof(PickMark));
        Raise(nameof(Details));
    }
}
