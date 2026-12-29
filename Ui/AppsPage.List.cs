using System.Windows;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>"My list": save which apps this PC has to a file, and pick the apps from such a file on another PC.</summary>
public partial class AppsPage
{
    const string ListKey = "My list";
    /// <summary>Apps from a loaded list that TrapShack's own catalog doesn't have. Shown by their id.</summary>
    readonly List<AppCardVM> _extra = new();
    /// <summary>Everything in the loaded list, known or not.</summary>
    List<AppCardVM> _fromFile = new();
    bool _listing;

    /// <summary>"My list" was pressed, or a list was loaded. Until then the page does without the section.</summary>
    bool _listShown;
    RowNote? _save, _load;

    List<object> ListRows()
    {
        _save ??= new("\uE74E", "Save my list", "Writes which apps this PC has to a file, to install them on another PC", "Save", SaveList);
        _load ??= new("\uE8B7", "Load a list", "Ticks the apps from a list you saved, on this or another PC", "Load", LoadList);
        var rows = new List<object> { _save, _load };
        if (_fromFile.Count > 0) rows.Add(_fromList ??= new("From your list"));
        rows.AddRange(_fromFile);
        return rows;
    }
    RowHead? _fromList;

    void OnMyList(object sender, RoutedEventArgs e)
    {
        if (_listShown && _list.Open && Search.Text.Length == 0 && _fromFile.Count == 0) { _listShown = false; Rebuild(); PageList.ScrollToTop(); }
        else ShowList();
    }

    /// <summary>Opens "My list", where saving and loading are.</summary>
    public void ShowList()
    {
        _listShown = true;
        if (Search.Text.Length > 0) Search.Text = ""; else Rebuild();
        Deck.GoTo(ListKey);
    }

    /// <summary>Made-up list for the pictures.</summary>
    internal void ExampleList() => UseList(AppList.Create(new[] { "Valve.Steam", "Discord.Discord", "VideoLAN.VLC", "7zip.7zip", "OBSProject.OBSStudio", "Example.PhotoTool", "Example.NotesApp" }), new() { "Example.NotesApp" });

    async void SaveList()
    {
        if (_host == null || _working || _listing || _host.Busy || MainWindow.CheckMode) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = "Save my list of apps", Filter = "TrapShack app list (*.tsapps)|*.tsapps", FileName = "My apps.tsapps" };
        if (dlg.ShowDialog(_host.Win) != true) return;
        SetListing(_save, true, "Looking at the apps on this PC. This takes about ten seconds");
        string? said;
        try
        {
            if (!Scanned) await ScanAsync(true);
            var known = _apps.Where(a => a.Installed).Select(a => a.Def.Winget).ToList();
            var all = await Task.Run(AppList.Installed);
            var catalog = _apps.Select(a => a.Def.Winget).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var list = AppList.Create(known.Concat((all ?? new()).Where(i => catalog.Contains(i) || !AppList.IsPart(i))));
            if (list.Apps.Count == 0) said = "No apps were found that can be installed again, so nothing was saved.";
            else
            {
                await Task.Run(() => SafeFile.Write(dlg.FileName, list.ToJson()));
                said = $"Saved {Words.Count(list.Apps.Count, "app")} to {System.IO.Path.GetFileName(dlg.FileName)}. Load it on another PC to install them there" + (all == null ? ". Only apps TrapShack knows, because winget didn't answer" : "");
            }
        }
        catch (Exception ex) { Log.Error("Save app list: " + ex); said = "It couldn't be saved there. " + ex.Message; }
        SetListing(_save, false, said);
    }

    async void LoadList()
    {
        if (_host == null || _working || _listing || _host.Busy || MainWindow.CheckMode) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Load a list of apps", Filter = "TrapShack app list (*.tsapps)|*.tsapps|All files|*.*" };
        if (dlg.ShowDialog(_host.Win) != true) return;
        AppList list;
        try { list = AppList.Load(dlg.FileName); }
        catch (FormatException ex) { SetListing(_load, false, ex.Message); return; }
        catch (Exception ex) { Log.Error("Load app list: " + ex); SetListing(_load, false, "That file couldn't be read. " + ex.Message); return; }
        SetListing(_load, true, "Comparing the list with the apps on this PC");
        List<string>? here = null;
        try
        {
            if (!Scanned) await ScanAsync(true);
            // only needed for apps the catalog doesn't have
            if (list.Apps.Any(i => _apps.All(a => !Same(a, i)))) here = await Task.Run(AppList.Installed);
        }
        catch (Exception ex) { Log.Error("Load app list: " + ex); }
        SetListing(_load, false, "Ticks the apps from a list you saved, on this or another PC");
        UseList(list, here ?? new());
    }

    static bool Same(AppCardVM a, string id) => a.Def.Winget.Equals(id, StringComparison.OrdinalIgnoreCase);

    /// <summary>Shows the list in its own section with everything ticked that isn't here yet. Nothing is installed before Install is pressed.</summary>
    internal void UseList(AppList list, List<string> here)
    {
        _building = true;
        foreach (var a in _fromFile) a.Selected = false;   // the list before this one
        _extra.Clear();
        _fromFile = new();
        foreach (var id in list.Apps)
        {
            var a = _apps.FirstOrDefault(x => Same(x, id));
            if (a == null)
            {
                a = new AppCardVM(new AppDef(id, id, "Not in TrapShack's own list. Installed by this name", "From your list", id, false, false, null, Array.Empty<string>())) { Changed = OnVmChanged };
                a.Installed = here.Contains(id, StringComparer.OrdinalIgnoreCase);
                _extra.Add(a);
            }
            a.Selected = !a.Installed;
            _fromFile.Add(a);
        }
        _building = false;
        SavePicks();
        ShowList();
    }

    void SetListing(RowNote? row, bool on, string? said)
    {
        _listing = on;
        foreach (var r in new[] { _save, _load }) if (r != null) r.Ready = !on;
        if (row != null && said != null) row.Sub = Words.Line(said);
    }
}
