using TrapShack.Core;

namespace TrapShack.Tweaks;

/// <summary>
/// The Debloat page: one page with four sections, in this order. A tweak listed here is shown on the Debloat page
/// under that section, and nowhere else. Anything not listed stays on its Optimizations / Customization / Apps page.
/// </summary>
public static partial class Catalog
{
    // "@Name" places every option of that drop-down (see DebloatPlus.cs) at that spot.
    public static readonly (string Section, string Glyph, string[] Ids)[] DebloatLayout =
    {
        ("Privacy & suggested content", "\uE72E", new[]
        {
            "clean.oosu", "extra.telemetry", "extra.activity", "debloat.no-suggestions", "debloat.no-lock-screen-hints", "extra.location", "debloat.no-find-my-device",
            "extra.no-windows-consumer-features",
        }),
        ("Windows AI", "\uE794", new[]
        {
            "ai.copilot", "ai.copilot-app", "ai.recall-policy", "ai.recall-feature", "debloat.no-click-to-do", "debloat.no-windows-ai-service", "ai.hide-settings-page", "debloat.no-ai-features-google-chrome",
        }),
        ("Start menu & search", "\uE71D", new[] { "debloat.no-bing-copilot-windows-search", "clean.store-search", "extra.revert-start-menu" }),
        ("Taskbar", "\uE75B", new[] { "clean.widgets", "debloat.hide-chat-meet-now-taskbar", "debloat.no-resume-phone", "essential.end-task" }),
        ("File Explorer", "\uEC50", new[] { "custom.file-ext", "extra.explorer-autodiscovery", "essential.hide-home", "advanced.hide-gallery" }),
        ("System", "gpu", new[]
        {
            "extra.services", "essential.hibernation", "debloat.no-network-asleep", "clean.bitlocker", "extra.block-firmware-programs-startup",
            "perf.svchost-split", "perf.search-indexing", "perf.visual-effects", "advanced.notification-center", "advanced.utc-clock",
            "clean.reserved-storage", "extra.no-warnings-unsigned-remote-desktop-files", "extra.restore-point",
        }),
        ("Windows Update", "\uE895", new[] { "updates.delivery-optimization", "extra.stop-device-companion-apps-installing" }),
        ("Gaming", "\uE7FC", new[] { "debloat.no-game-bar-pop-ups", "gaming.ultimate-power" }),
        ("Browsers & apps", "\uE774", new[]
        {
            "browsers.edge-debloat", "debloat.no-edge-ads-suggestions-news-feed", "browsers.edge-background", "browsers.chrome-background", "browsers.edge-remove", "browsers.brave-debloat", "debloat.onedrive",
            "clean.razer-block", "clean.logi-block", "clean.adobe-block",
        }),
        ("Network", "\uE701", new[] { "network.prefer-ipv4", "advanced.teredo", "advanced.disable-ipv6" }),
        ("Clean up", "\uE74D", new[] { "extra.disk-cleanup", "extra.delete-temp" }),
    };

    /// <summary>Debloat's Safe list, in the order it is shown: a way back first, one-time clean-ups last.</summary>
    public static readonly string[] DebloatSafe =
    {
        "extra.restore-point",
        // tracking, ads and suggestions
        "extra.telemetry", "extra.activity", "debloat.no-find-my-device", "debloat.no-suggestions", "debloat.no-lock-screen-hints", "extra.no-windows-consumer-features",
        // Windows AI
        "ai.copilot", "ai.copilot-app", "ai.recall-policy", "debloat.no-click-to-do", "debloat.no-windows-ai-service", "ai.hide-settings-page",
        // search, Start and the taskbar
        "debloat.no-bing-copilot-windows-search", "extra.revert-start-menu", "clean.widgets", "debloat.hide-chat-meet-now-taskbar", "debloat.no-resume-phone", "essential.end-task",
        // File Explorer
        "custom.file-ext", "extra.explorer-autodiscovery", "essential.hide-home", "advanced.hide-gallery",
        // browsers
        "browsers.edge-debloat", "debloat.no-edge-ads-suggestions-news-feed", "browsers.edge-background", "browsers.chrome-background", "debloat.no-ai-features-google-chrome", "browsers.brave-debloat",
        // speed, network and updates
        "extra.services", "perf.visual-effects", "debloat.no-network-asleep", "network.prefer-ipv4", "updates.delivery-optimization", "extra.stop-device-companion-apps-installing",
        // one-time clean-ups
        "extra.delete-temp", "extra.disk-cleanup",
    };

    /// <summary>
    /// Debloat's Advanced list, in the order it is shown: each removes something, stops something that some people use, or touches
    /// security. This only decides where a setting is listed, not what is recommended.
    /// </summary>
    public static readonly string[] DebloatAdvanced =
    {
        // how Windows works
        "essential.hibernation", "clean.bitlocker", "extra.block-firmware-programs-startup", "perf.search-indexing", "perf.svchost-split", "clean.reserved-storage",
        // gaming: Game Bar users; more power and heat
        "gaming.ultimate-power", "debloat.no-game-bar-pop-ups",
        // apps that go away
        "debloat.onedrive", "browsers.edge-remove", "ai.recall-feature",
        // features that stop
        "extra.location", "advanced.notification-center", "clean.store-search",
        // other makers' software
        "clean.razer-block", "clean.logi-block", "clean.adobe-block",
        // network: Xbox party chat, some networks
        "advanced.teredo", "advanced.disable-ipv6",
        // for a few people
        "extra.no-warnings-unsigned-remote-desktop-files", "advanced.utc-clock",
    };

    static readonly HashSet<string> IsAdvanced = DebloatAdvanced.ToHashSet();
    static readonly Dictionary<string, int> DebloatPlace = DebloatSafe.Concat(DebloatAdvanced).Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);

    /// <summary>The privacy tool on the Debloat page: it has its own box beside the two lists.</summary>
    public const string DebloatTool = "clean.oosu";

    /// <summary>The list a Debloat setting is under: "Safe" or "Advanced", or "Tool" for the box beside them.</summary>
    public static string DebloatList(string id) => id == DebloatTool ? "Tool" : IsAdvanced.Contains(id) ? "Advanced" : "Safe";

    /// <summary>The headings in the two lists, each with the first setting under it.</summary>
    static readonly (string From, string Heading)[] DebloatHeadings =
    {
        ("extra.restore-point", "Start here"), ("extra.telemetry", "Tracking, ads & suggestions"), ("ai.copilot", "Windows AI"), ("debloat.no-bing-copilot-windows-search", "Search, Start & taskbar"),
        ("custom.file-ext", "File Explorer"), ("browsers.edge-debloat", "Browsers"), ("extra.services", "Speed, network & updates"), ("extra.delete-temp", "One-time clean-ups"),
        ("essential.hibernation", "How Windows works"), ("gaming.ultimate-power", "Gaming"), ("debloat.onedrive", "Removes apps"), ("extra.location", "Turns features off"),
        ("clean.razer-block", "Other makers' software"), ("advanced.teredo", "Network"), ("extra.no-warnings-unsigned-remote-desktop-files", "For a few people"),
    };

    /// <summary>The heading a setting is under in its list.</summary>
    public static string DebloatHeading(string id)
    {
        var at = DebloatRank(id);
        return at == int.MaxValue ? "More" : DebloatHeadings.Last(h => DebloatPlace[h.From] <= at).Heading;
    }

    /// <summary>Its place in that list; one that has none yet goes to the end.</summary>
    public static int DebloatRank(string id) => DebloatPlace.GetValueOrDefault(id, int.MaxValue);

    /// <summary>Settings that another one in the app already covers, so they are left out: every change has one switch.</summary>
    static readonly HashSet<string> Superseded = new()
    {
        "custom.hide-search-box-taskbar",
        "opt.no-ai-fabric-service",                  // debloat.no-windows-ai-service
        "debloat.no-paint-ai",                                   // the five Paint switches under Privacy & Security
        "debloat.no-fast-startup",                               // opt.power.no-fast-startup
        "debloat.no-edge-diagnostics",                           // part of extra.telemetry
        "extra.no-bing-results-start-search",                        // part of debloat.no-bing-copilot-windows-search
        "extra.no-network-during-modern-standby",                        // part of debloat.no-network-asleep
        "opt.show-icons-instead-thumbnails",                           // cz.always-show-icons-never-thumbnails
        "cz.hide-drive-letters",  // the Drive letters drop-down
    };

    /// <summary>The settings left out above. Originals saved for them are handed to the setting that replaced them.</summary>
    public static IReadOnlyList<Tweak> Retired { get; private set; } = Array.Empty<Tweak>();

    /// <summary>Moves the listed tweaks onto the Debloat page, in the order above.</summary>
    static List<Tweak> ApplyDebloatLayout(List<Tweak> all)
    {
        Retired = all.Where(t => Superseded.Contains(t.Id)).ToList();
        all = all.Where(t => !Superseded.Contains(t.Id)).ToList();
        ApplyPlacement(all);
        var byId = all.ToDictionary(t => t.Id);
        var placed = new List<Tweak>();
        foreach (var (section, _, ids) in DebloatLayout)
            foreach (var id in ids)
            {
                var hits = id.StartsWith('@')
                    ? all.Where(t => t.ChoiceGroup == id[1..]).ToList()
                    : byId.TryGetValue(id, out var one) ? new List<Tweak> { one } : new List<Tweak>();
                foreach (var t in hits)
                {
                    t.Category = Category.Debloat;
                    t.Group = section;
                    placed.Add(t);
                }
            }
        var placedIds = placed.Select(t => t.Id).ToHashSet();
        return placed.Concat(all.Where(t => !placedIds.Contains(t.Id))).ToList();
    }
}
