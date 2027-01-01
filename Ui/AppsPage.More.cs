using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Searching looks beyond TrapShack's own apps: everything in Windows' package list can be found, ticked and installed.</summary>
public partial class AppsPage
{
    internal const string MoreKey = "More apps";
    const int MostFound = 25;

    List<PackageList.Package>? _everything;
    DateTime _everythingAt;
    bool _readingEverything, _unreadable;
    /// <summary>A row for each app that was found, so its tick stays while you search for the next one.</summary>
    readonly Dictionary<string, AppCardVM> _foundCards = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The ones ticked at some point: they stay on the page when the search is cleared.</summary>
    readonly List<AppCardVM> _keptCards = new();

    /// <summary>Every app that has a row: TrapShack's own, those from a loaded list, and those found by a search.</summary>
    IEnumerable<AppCardVM> Every => _apps.Concat(_extra).Concat(_keptCards).Distinct();

    void Keep(AppCardVM a) { if (a.Def.Group == MoreKey && a.Selected && !_keptCards.Contains(a)) _keptCards.Add(a); }

    List<object> MoreRows(string q)
    {
        _more.Figure = "";
        if (q.Length < 2) return _keptCards.ToList<object>();
        if (_everything == null)
            return _unreadable ? new() { new RowNote("info", "Windows' package list couldn't be read", "Check the internet connection, then search again") }
                 : _readingEverything ? new() { _looking } : new();
        var own = _apps.Concat(_listShown ? _extra : new()).Select(a => a.Def.Winget).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = PackageList.Find(_everything, q).Where(p => !own.Contains(p.Id)).ToList();
        _more.Figure = all.Count > MostFound ? $"{MostFound} of {all.Count}" : Words.Count(all.Count, "app");
        var rows = all.Take(MostFound).Select(p => (object)CardOf(p)).ToList();
        if (all.Count > MostFound) rows.Add(_narrow);
        return rows;
    }
    readonly RowNote _looking = new("\uE721", "Looking in Windows' package list\u2026", "It takes about two seconds");
    readonly RowNote _narrow = new("info", "There are more. Type more of the name to find the right one", "");

    AppCardVM CardOf(PackageList.Package p)
    {
        if (_foundCards.TryGetValue(p.Id, out var card)) return card;
        card = new AppCardVM(new AppDef(p.Id, p.Name, $"Package {p.Id}, version {p.Version}", MoreKey, p.Id, false, false, null, Array.Empty<string>()));
        if (WingetService.WasHere(p.Id)) { card.Installed = true; _seenHere.Add(p.Id); }
        card.Changed = OnVmChanged;
        return _foundCards[p.Id] = card;
    }

    /// <summary>After a new look at this PC. One just installed from here stays "installed" even where Windows lists it under another name.</summary>
    void LookAtFound()
    {
        foreach (var (id, card) in _foundCards)
            if (WingetService.WasHere(id)) { card.Installed = true; _seenHere.Add(id); }
            else if (_seenHere.Remove(id)) card.Installed = false;
    }
    readonly HashSet<string> _seenHere = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads the list the first time someone searches, and again after a few hours.</summary>
    async Task ReadEverythingAsync()
    {
        if (_readingEverything || _everything != null && (DateTime.Now - _everythingAt).TotalHours < 4) return;
        if (_unreadable && (DateTime.Now - _everythingAt).TotalSeconds < 20 || !MainWindow.CheckMode && !WingetService.Available) return;
        _readingEverything = true; _unreadable = false;
        try
        {
            var all = MainWindow.CheckMode ? Pretend : await Task.Run(PackageList.Read);
            if (all != null) _everything = all;
            _unreadable = _everything == null;
        }
        catch (Exception ex) { Log.Error("Package list: " + ex); _unreadable = _everything == null; }
        finally { _readingEverything = false; _everythingAt = DateTime.Now; }
        if (Search.Text.Trim().Length >= 2) Rebuild();
    }

    static readonly List<PackageList.Package> Pretend = new()
    {
        new("ImageGlass", "DuongDieuPhap.ImageGlass", "9.4.1"), new("ImageMagick", "ImageMagick.ImageMagick", "7.1.2"), new("Image Composite Editor", "Microsoft.ImageCompositeEditor", "2.0.3"),
    };

    /// <summary>For the pictures: a search that finds apps outside TrapShack's own list, one of them ticked.</summary>
    internal void ExampleFound()
    {
        Search.Text = "image";
        if (_more.Items.OfType<AppCardVM>().FirstOrDefault() is { } first) first.Selected = true;
    }
}
