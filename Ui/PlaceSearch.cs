using System.ComponentModel;
using System.Globalization;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Somewhere the search can take you: a page, a repair tool, a Windows tool or an app. <paramref name="Key"/> is what GoTo opens.</summary>
public sealed record Place(string Kind, string Title, string Sub, string Glyph, string Key, string Words = "")
{
    public string Button => "Open";
}

/// <summary>Everything the search finds besides settings.</summary>
public static class PlaceSearch
{
    public const string Pages = "Pages", Tools = "Repair tools", Troubles = "Something stopped working?", WindowsTools = "Windows tools",
                        Apps = "Apps you can install", WinApps = "Windows apps you can remove";

    /// <summary>The parts the results can be narrowed down to.</summary>
    public const string Settings = "Settings", ToolsPart = "Tools", AppsPart = "Apps";
    public static string Part(string kind) => kind switch { Pages => Pages, Apps or WinApps => AppsPart, _ => ToolsPart };

    const int PerKind = 12;   // enough to find it, without pushing the settings off the page

    static readonly Place[] Fixed =
    {
        P("Dashboard", "How this PC is doing, and Apply recommended", "\uE80F", "home", "home start overview score"),
        P("Tweaks", "Settings for performance, privacy and power", "\uE945", "optimize", "optimize optimise settings"),
        P("Debloat", "Turn off what you don't use in Windows", "\uE74D", "debloat", "bloatware ads clean windows settings"),
        P("Custom setup", "Tick your own debloat, tweaks and customization, and apply them in one go", "pick", "custom", "advanced debloat pick choose own manual extras best safe auto apply everything"),
        P("Debloat apps", "Remove the apps Windows came with", "\uE71D", "winapps", "uninstall bloatware preinstalled"),
        P("Removed Windows apps", "Get an app back that was removed", "\uE81C", "winapps:removed", "reinstall restore bring back missing calculator photos store"),
        P("PC Cleaner", "Free up space from temporary files and caches", "\uEA99", "cleaner", "clean junk disk space storage cache delete"),
        P("Drive space", "The biggest folders and files on a drive", "\uEDA2", "cleaner:drive", "disk full storage big large files folders what is filling my drive space treesize free up"),
        P("Drivers", "Find newer drivers for this PC", "\uE950", "drivers", "driver update chipset wifi bluetooth motherboard bios roll back rollback older previous saved"),
        P("Startup apps", "Choose what starts with Windows", "\uE7E8", "startup", "boot autostart slow start sign-in"),
        P("Install apps", "Game launchers, runtimes and everyday apps", "\uE719", "apps", "download programs software"),
        P("App updates", "Newer versions of the programs you have", "\uE895", "apps:updates", "update programs upgrade"),
        P("Uninstall programs", "Remove a program and what it leaves behind", "\uE74D", "apps:uninstall", "uninstall delete remove programs leftovers folders installed list size"),
        P("Save my list of apps", "Install the same apps on another PC", "\uE8F1", "apps:list", "export import new pc apps list move transfer"),
        P("Repair tools", "Fix Windows, the network, sound and more", "wrench", "utilities", "utilities repair fix broken"),
        P("Find the setting that causes a problem", "Switches settings off and on until one is left", "\uE721", "hunt", "bisect culprit which tweak broke broken problem cause narrow down half troubleshoot"),
        P("Restore points", "Go back to how Windows was before", "\uE81C", "restore", "undo backup system restore registry rollback"),
        P("Registry backups", "Pick one by date and put it back", "\uE8B7", "restore:backups", "undo reg restore"),
        P("PC Health", "What is wrong with this PC, and a fix for each problem", "\uEA18", "health", "crash blue screen problem error diagnose check"),
        P("Health history", "What changed on this PC before a problem", "\uE81C", "health:history", "changes log crash undo what trapshack did batch"),
        P("FPS check", "Finds what is holding your games back", "\uEC4A", "fps", "frames frame rate slow game performance refresh"),
        P("Test my gear", "Mouse, keyboard, controller, screen and headset", "\uE962", "gear", "polling rate stick drift dead pixels microphone tester"),
        P("Temperatures", "Processor, graphics card and drives", "\uE9CA", "temps", "temps heat hot cpu gpu ssd cooling monitor load"),
        P("System info", "This PC's hardware and Windows", "\uE950", "system", "specs hardware model serial"),
        P("Accent colour, background and light theme", "In Settings, Appearance", "\uE790", "settings:Appearance", "color dark mode look theme black oled charcoal"),
        P("Profiles", "Save your settings, or load someone else's", "\uE8F1", "settings:Profiles", "export import share backup file"),
        P("Restore point question", "In Settings, Safety", "\uEA18", "settings:Safety", "ask"),
        P("Too hot warning", "In Settings, Safety", "\uE9CA", "settings:heat", "temperature overheating notification alert hot"),
        P("Update TrapShack", "In Settings, Updates", "\uE895", "settings:Updates", "new version shortcut"),
    };

    static Place P(string title, string sub, string glyph, string key, string words) => new(Pages, title, sub, glyph, key, words);

    /// <summary>Everything there is to find on this PC. <paramref name="removable"/> are the Windows apps still installed.</summary>
    public static List<Place> All(bool isLaptop, IEnumerable<WinAppDef> removable)
    {
        var all = Fixed.ToList();
        all.AddRange(PageDefs.AreaOrder.Select(PageDefs.Get).Select(p => new Place(Pages, p.Title, Words.Line(p.Subtitle), p.Glyph, p.Key)));
        all.AddRange(UtilityCatalog.Tools.Where(t => !t.LaptopOnly || isLaptop).Select(t => new Place(Tools, t.Title, t.Desc, t.Glyph, "tool:" + t.Id, t.Section)));
        all.AddRange(Core.Troubles.All.Select(t => new Place(Troubles, t.Title, "Settings and tools that can be behind it", t.Glyph, "trouble:" + t.Key, t.Words)));
        all.AddRange(UtilityCatalog.WindowsTools.Select(t => new Place(WindowsTools, t.Name, new WinToolVM(t).Sub, t.Glyph, "wintool:" + t.Name)));
        all.AddRange(AppCatalog.All.Select(a => new Place(Apps, a.Name, a.Desc, "\uE719", "app:" + a.Id)));
        all.AddRange(removable.Select(a => new Place(WinApps, a.Name, a.Desc, "\uE74D", "winapp:" + a.Name)));
        return all;
    }

    /// <summary>What matches, best first inside each kind, with how well it matches (0 is best, see <see cref="SettingSearch"/>).</summary>
    public static List<(Place Place, int Rank)> Find(IEnumerable<Place> all, string q) => all
        .Select(p => (Place: p, Rank: SettingSearch.Rank(p.Title, $"{p.Title}\n{p.Sub}\n{p.Words}", q)))
        // there are a lot of apps, and their descriptions mention everything: those only count by name
        .Where(x => x.Rank < (x.Place.Kind is Apps or WinApps ? 2 : 4))
        .GroupBy(x => x.Place.Kind).SelectMany(g => g.OrderBy(x => x.Rank).Take(PerKind)).ToList();

    /// <summary>One list for the page: the kinds and the settings, whichever matches best on top.</summary>
    public static List<object> Order(List<(Place Place, int Rank)> places, List<(TweakVM Vm, int Rank)> settings, string typed = "")
    {
        // page by page, the best match first; when several match equally well, the page with that name leads ("power": the Power settings)
        settings = settings.GroupBy(x => x.Vm.PageTitle).OrderBy(g => g.Min(x => x.Rank))
                           .ThenBy(g => typed.Length > 0 && g.Key.Contains(typed, StringComparison.OrdinalIgnoreCase) ? 0 : 1).SelectMany(g => g.OrderBy(x => x.Rank)).ToList();
        var order = new[] { Pages, Tools, Troubles, WindowsTools, "", Apps, WinApps };   // "" is where the settings go when all match equally well
        var groups = places.GroupBy(x => x.Place.Kind).Select(g => (Kind: g.Key, Best: g.Min(x => x.Rank), Rows: g.Select(x => (object)x.Place).ToList())).ToList();
        if (settings.Count > 0) groups.Add(("", settings.Min(x => x.Rank), settings.Select(x => (object)x.Vm).ToList()));
        return groups.OrderBy(g => g.Best).ThenBy(g => Array.IndexOf(order, g.Kind)).SelectMany(g => g.Rows).ToList();
    }
}

/// <summary>Puts the search results under headings: a setting under its page, anything else under its kind.</summary>
public sealed class ResultGroups : GroupDescription
{
    public override object GroupNameFromItem(object item, int level, CultureInfo culture) => item switch
    {
        Place p => p.Kind,
        TweakVM v => v.PageTitle + " settings",
        _ => "",
    };
}
