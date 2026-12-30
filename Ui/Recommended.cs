using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>
/// What "Apply recommended" means on each part of the app.
///
/// DEBLOAT pages: the standard set below is what "Apply recommended settings" applies. Add or remove tweak ids to change it.
/// OPTIMIZATIONS pages: tweaks whose id starts with "opt." and the ids in OptimizationRecommended count as recommended
/// (TrapShack's own picks); everything else is shown as Optional.
/// </summary>
public static class Recommended
{
    public static readonly HashSet<string> Standard = new()
    {
        "extra.activity",
        "extra.no-windows-consumer-features",
        "extra.explorer-autodiscovery",
        "extra.block-firmware-programs-startup",
        "extra.stop-device-companion-apps-installing",
        "extra.location",
        "extra.services",
        "extra.telemetry",
        "updates.delivery-optimization",
        "extra.disk-cleanup",
        "extra.delete-temp",
        "essential.end-task",
        // clutter and AI features nobody misses
        "debloat.no-suggestions",
        "debloat.no-lock-screen-hints",
        "debloat.no-edge-ads-suggestions-news-feed",
        "debloat.no-bing-copilot-windows-search",
        "clean.store-search",
        "ai.copilot",
        "ai.recall-policy",
        "debloat.no-click-to-do",
        "debloat.no-windows-ai-service",
        "clean.widgets",
        "debloat.hide-chat-meet-now-taskbar",
        "custom.file-ext",
        "debloat.no-network-asleep",
        // File Explorer opens on This PC, without the Home and Gallery entries
        "essential.hide-home", "advanced.hide-gallery",
    };

    /// <summary>
    /// Optimizations tweaks that are not named "opt.*" but are recommended all the same.
    /// They count as recommended on the Optimizations pages just like the "opt.*" ones.
    /// </summary>
    public static readonly HashSet<string> OptimizationRecommended = new()
    {
        "essential.remote-assist", "perf.foreground-boost", "perf.wallpaper-quality", "gaming.mmcss", "gaming.no-game-bar-hints",
        "privacy.search-history", "privacy.workplace-join", "updates.no-auto-restart", "updates.store-auto",
        "more.search-highlights", "more.scoobe-suggestions", "more.onedrive-backup-block", "more.mouse-hover-instant",
        "essential.no-wi-fi-sense", "privacy.language-list", "privacy.error-reporting", "privacy.cortana", "perf.startup-delay",
        "gaming.xbox-button", "custom.startup-sound", "updates.delay-features", "updates.delivery-optimization",
        "ai.recall-policy", "ai.copilot", "perf.background-apps", "essential.storage-sense", "extra.activity",
        // gaming: mouse acceleration off
        "custom.mouse-accel",
        // hibernation off (desktops; laptops keep their warning)
        "essential.hibernation",
        // telemetry tasks, AI in Notepad, and SysMain (only offered on SSDs with enough memory)
        "privacy.telemetry-tasks", "ai.notepad", "perf.sysmain",
    };

    /// <summary>Of the settings the debloat lists share with the Customization page: the ones worth recommending. The rest are Optional.</summary>
    public static readonly HashSet<string> CustomizeRecommended = new()
    {
        "custom.sticky-keys", "custom.taskview", "custom.hidden-files", "custom.dark-theme", "custom.classic-menu",
        "essential.long-paths", "clean.start-recommended", "extra.no-sign-in-blur",
    };

    /// <summary>
    /// Settings whose own verdict already checks the hardware, and only says Recommended where it helps (for example
    /// GPU scheduling on RTX 40/50 cards). That verdict is kept as it is instead of being turned into Optional.
    /// </summary>
    public static readonly HashSet<string> HardwareChecked = new()
    {
        // power throttling: recommended on Intel desktops, a choice on AMD
        "perf.no-intel-power-throttling",
        "gaming.hags", "gaming.windowed-opt", "gaming.game-dvr", "gaming.refresh-rate", "gaming.nvidia-low-latency",
        // only where the browser is installed, or Windows has the feature
        "browsers.edge-background", "browsers.chrome-background", "debloat.no-resume-phone",
        // BitLocker: recommended on desktops, never on laptops (each setting checks that itself)
        "clean.bitlocker",
    };

    /// <summary>
    /// Customization picks that are a matter of taste (taskbar look, Explorer layout and
    /// so on). They are Recommended on the Customization page, and its Apply recommended applies them, but the Home
    /// page's Apply recommended leaves them out so it never changes how someone's desktop looks.
    /// </summary>
    public static readonly HashSet<string> PersonalChoice = new()
    {
        "custom.taskbar-left",
        "cz.start-layout.more-pins",
        "cz.no-dynamic-lighting",
        "cz.stop-foreground-apps-controlling-lighting",
        "cz.stop-windows-changing-default-printer",
        "cz.show-file-icon-thumbnails",
        "cz.ask-before-merging-folders-same-name",
        "cz.no-file-previews-preview-pane",
        "cz.use-advanced-sharing-settings",
        "cz.no-desktop-in-this-pc",
        "cz.no-documents-in-this-pc",
        "cz.no-downloads-in-this-pc",
        "cz.no-music-in-this-pc",
        "cz.no-pictures-in-this-pc",
        "cz.no-videos-in-this-pc",
        "cz.no-tree-follow",
        "cz.taskbar-preview-delay.instant",
        "cz.use-small-taskbar-buttons",
    };

    /// <summary>
    /// "Best extras" on Custom setup: optional settings, chosen one by one, that are safe on every PC, undo cleanly and that
    /// hardly anyone misses. Nothing in here lowers protection, removes a program, costs speed or battery, or needs a warning.
    /// </summary>
    public static readonly HashSet<string> BestExtras = new()
    {
        // less of Microsoft's own promotion
        "extra.hide-settings-home-page", "clean.new-outlook", "cz.explorer-no-store-open-with", "opt.no-location-request-notices",
        // quicker and quieter
        "clean.lockscreen", "custom.startup-sound", "cz.no-auto-play",
        // more to see when it matters
        "custom.detailed-bsod", "cz.explorer-copy-details", "opt.tell-me-restart-needed",
        // services hardly any PC uses
        "opt.no-retail-demo-service", "opt.no-wallet-service", "opt.no-payments-nfc-se-manager",
    };

    /// <summary>
    /// "Most wanted" on Custom setup, in this order: what people ask for most and Apply recommended leaves out, because it is a
    /// choice with a downside. Only ever ticked by hand.
    /// </summary>
    public static readonly List<string> Popular = new()
    {
        "browsers.edge-remove", "debloat.onedrive", "opt.no-virtualization-based-security", "opt.no-memory-integrity",
        "advanced.notification-center", "opt.printing-on-demand", "more.overlay-compat", "clean.reserved-storage",
    };

    /// <summary>How well a setting suits this PC, and whether Apply recommended includes it.</summary>
    public static Verdict Judge(Tweak t, SystemInfo pc)
    {
        var v = Rules(t, pc);
        if (v.Fit is Fit.Unavailable or Fit.Caution) return v;
        // the hardware rules: these stay in the app, but no button applies them on this PC
        if (HardwareRules.HardwareReason(t, pc) is { } hardware) return Verdict.Warn(hardware);
        if (v.Fit == Fit.Recommended && HardwareRules.OptionalReason(t, pc) is { } optional) return Verdict.Opt(optional);
        return v;
    }

    /// <summary>What TrapShack recommends and each setting's own hardware checks.</summary>
    static Verdict Rules(Tweak t, SystemInfo pc)
    {
        var v = t.Evaluate(pc);
        if (pc.DomainJoined && t.UsesMachinePolicy && v.Fit == Fit.Recommended)
            return Verdict.Opt("This PC is joined to a domain, so your organisation's policies may override this.");

        // What counts as "recommended" depends on the section: the standard set for Debloat, the per-setting recommended values for Optimizations.
        var pageKey = PageDefs.KeyOf(t);
        if (pageKey == "customize")   // Customization sits under Optimizations but keeps its own verdicts
            return !TrapShack.Tweaks.Catalog.MovedToCustomize.Contains(t.Id) || v.Fit is not (Fit.Recommended or Fit.Optional) ? v
                 : CustomizeRecommended.Contains(t.Id) ? Verdict.Rec(v.Note) : Verdict.Opt(v.Note);
        var section = PageDefs.Get(pageKey).Section;
        if (section is PageDefs.Debloat or PageDefs.Optimizations)
        {
            // Debloat: the standard set above
            if (section == PageDefs.Debloat && Standard.Contains(t.Id)) return v.Fit == Fit.Optional ? Verdict.Rec(v.Note) : v;
            if (t.Id == "extra.revert-start-menu") return v;   // only works on some Windows versions, which it checks itself
            // recommended wherever the setting is shown (some sit on the Debloat page)
            if (t.Id.StartsWith("opt.")) return v;   // carries its own verdict
            if (OptimizationRecommended.Contains(t.Id)) return v.Fit == Fit.Optional ? Verdict.Rec(v.Note) : v;
            if (HardwareChecked.Contains(t.Id)) return v;
            if (v.Fit == Fit.Recommended) return Verdict.Opt(v.Note);
        }
        return v;
    }
}
