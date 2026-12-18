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
            "clean.oosu", "extra.telemetry", "extra.activity", "rd.suggestions", "rd.lockscreen-tips", "extra.location", "rd.find-my-device",
            "extra.tweaksconsumerfeatures",
        }),
        ("Windows AI", "\uE794", new[]
        {
            "ai.copilot", "ai.copilot-app", "ai.recall-policy", "ai.recall-feature", "rd.click-to-do", "rd.ai-service", "ai.hide-settings-page", "rd.chrome-ai",
        }),
        ("Start menu & search", "\uE721", new[] { "rd.bing-search", "clean.store-search", "extra.revert-start-menu" }),
        ("Taskbar", "\uE75B", new[] { "clean.widgets", "rd.hide-chat", "rd.resume", "essential.end-task" }),
        ("File Explorer", "\uEC50", new[] { "custom.file-ext", "extra.explorer-autodiscovery", "essential.hide-home", "advanced.hide-gallery" }),
        ("System", "\uE770", new[]
        {
            "extra.services", "essential.hibernation", "rd.standby-network", "clean.bitlocker", "extra.tweakswpbt",
            "perf.svchost-split", "perf.search-indexing", "perf.visual-effects", "advanced.notification-center", "advanced.utc-clock",
            "clean.reserved-storage", "extra.tweaksdisablewarningforunsignedrdp", "extra.restore-point",
        }),
        ("Windows Update", "\uE895", new[] { "updates.delivery-optimization", "extra.tweakspreventdevicemetadatafromnetwork" }),
        ("Gaming", "\uE7FC", new[] { "rd.gamebar-integration", "gaming.ultimate-power" }),
        ("Browsers & apps", "\uE774", new[]
        {
            "browsers.edge-debloat", "rd.edge-ads", "browsers.edge-background", "browsers.chrome-background", "browsers.edge-remove", "browsers.brave-debloat", "debloat.onedrive",
            "clean.razer-block", "clean.logi-block", "clean.adobe-block",
        }),
        ("Network", "\uE701", new[] { "network.prefer-ipv4", "advanced.teredo", "advanced.disable-ipv6" }),
        ("Clean up", "\uE74D", new[] { "extra.disk-cleanup", "extra.delete-temp" }),
    };

    /// <summary>Settings that another one in the app already covers, so they are left out: every change has one switch.</summary>
    static readonly HashSet<string> Superseded = new()
    {
        "custom.taskbar-search",
        "opt.gaming-ai-fabric-service",                  // rd.ai-service
        "rd.paint-ai",                                   // the five Paint switches under Privacy & Security
        "rd.fast-startup",                               // opt.power-fast-startup
        "rd.edge-diagnostics",                           // part of extra.telemetry
        "extra.togglebingsearch",                        // part of rd.bing-search
        "extra.togglestandbyfix",                        // part of rd.standby-network
        "opt.show-thumbnails",                           // cz.explorer-customization-show-thumbnails
        "cz.explorer-customization-show-drive-letters",  // the Drive letters drop-down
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
