using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>
/// The list at the left of a page that has no pages beside it (System info, Settings): one place for each of its sections. Picking
/// one opens it and brings it to the top; it follows along when a section is opened or scrolled to in the page itself.
/// </summary>
public sealed class SectionRail
{
    readonly PageTabs _list;
    readonly SectionDeck _deck;
    readonly ScrollViewer _scroll;
    List<MainWindow.RailItem> _items = new();
    string? _went;

    public SectionRail(PageTabs list, SectionDeck deck, ScrollViewer scroll)
    {
        (_list, _deck, _scroll) = (list, deck, scroll);
        list.Picked += r => { _went = r.Key; if (_items.Contains(r)) { Mark(r.Key); _deck.GoTo(r.Key); } };
        deck.Changed += Fill;
        scroll.ScrollChanged += (_, _) => Follow();
        Fill();
    }

    static (string Title, string Glyph, string Figure) Of(ISection s) => s switch
    {
        SectionVM vm => (vm.Title, vm.Glyph, vm.Figure),
        Section own => (own.Title, own.Glyph, own.Figure),
        _ => (s.Key, "", ""),
    };

    readonly HashSet<Section> _watched = new();
    static readonly System.ComponentModel.DependencyPropertyDescriptor FigureOf = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Section.FigureProperty, typeof(Section));

    void Fill()
    {
        // what a section written in the page says at its right can change at any time; the page and this list live equally long
        foreach (var own in _deck.Sections.OfType<Section>()) if (_watched.Add(own)) FigureOf.AddValueChanged(own, (_, _) => Fill());
        var now = _deck.Sections.Where(s => s.Shown).Select(s => (s.Key, Is: Of(s))).ToList();
        if (!now.Select(n => (n.Key, n.Is.Figure)).SequenceEqual(_items.Select(i => (i.Key, i.Figure ?? ""))))
        {
            _items = now.Select(n => new MainWindow.RailItem { Key = n.Key, Title = n.Is.Title, Glyph = n.Is.Glyph, Figure = n.Is.Figure }).ToList();
            foreach (var i in _items) i.Refresh();
            Follow();
            _list.Show(_items);
        }
        else Follow();
    }

    void Mark(string? key) { foreach (var i in _items) i.Selected = i.Key == key; }

    /// <summary>The place to mark: the only section that is open, else the one just gone to while it is in view, else the one at the top.</summary>
    void Follow()
    {
        var shown = _deck.Sections.Where(s => s.Shown).ToList();
        var open = shown.Where(s => s.Open).ToList();
        if (open.Count == 1) { Mark(open[0].Key); return; }
        string? top = shown.FirstOrDefault()?.Key;
        foreach (var s in shown)
        {
            if (_deck.Shown(s) is not { IsLoaded: true } box || !box.IsDescendantOf(_scroll)) continue;
            var y = box.TranslatePoint(default, _scroll).Y;
            if (s.Key == _went && y > -8 && y < _scroll.ViewportHeight) { top = s.Key; break; }
            if (y <= 8) top = s.Key;
        }
        Mark(top);
    }
}
