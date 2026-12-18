using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>
/// What "Apply recommended" means on each part of the app.
///
/// DEBLOAT pages: the standard set below is what "Apply recommended settings" applies. Add or remove tweak ids to change it.
/// OPTIMIZATIONS pages: tweaks whose id starts with "opt." and the ids in OptimizationRecommended count as recommended
/// (they carry the published recommended values); everything else is shown as Optional.
/// </summary>
public static class Recommended
{
    public static readonly HashSet<string> Standard = new()
    {
        "extra.activity",
        "extra.tweaksconsumerfeatures",
        "extra.explorer-autodiscovery",
        "extra.tweakswpbt",
        "extra.tweakspreventdevicemetadatafromnetwork",
        "extra.location",
        "extra.services",
        "extra.telemetry",
        "updates.delivery-optimization",
        "extra.disk-cleanup",
        "extra.delete-temp",
        "essential.end-task",
        // the safe-for-everyone defaults of the second debloat source
        "rd.suggestions",
        "rd.lockscreen-tips",
        "rd.edge-ads",
        "rd.bing-search",
        "clean.store-search",
        "ai.copilot",
        "ai.recall-policy",
        "rd.click-to-do",
        "rd.ai-service",
        "clean.widgets",
        "rd.hide-chat",
        "custom.file-ext",
        "rd.standby-network",
    };

    /// <summary>
    /// Optimizations tweaks that are not named "opt.*" but whose values are the published recommended values for that setting.
    /// They count as recommended on the Optimizations pages just like the "opt.*" ones.
    /// </summary>
    public static readonly HashSet<string> OptimizationRecommended = new()
    {
        "essential.remote-assist", "perf.foreground-boost", "perf.wallpaper-quality", "gaming.mmcss", "gaming.game-bar-tips",
        "privacy.search-history", "privacy.workplace-join", "updates.no-auto-restart", "updates.store-auto",
        "more.search-highlights", "more.scoobe-suggestions", "more.onedrive-backup-block", "more.mouse-hover-instant",
        "essential.wifi-sense", "privacy.language-list", "privacy.error-reporting", "privacy.cortana", "perf.startup-delay",
        "gaming.xbox-button", "custom.startup-sound", "updates.delay-features", "updates.delivery-optimization",
        "ai.recall-policy", "ai.copilot", "perf.background-apps", "essential.storage-sense", "extra.activity",
        // gaming picks of the same source: power throttling off (only offered on Intel desktops) and mouse acceleration off
        "perf.power-throttling", "custom.mouse-accel",
        // hibernation off (desktops; laptops keep their warning)
        "essential.hibernation",
        // telemetry tasks, AI in Notepad, and SysMain (only offered on SSDs with enough memory)
        "privacy.telemetry-tasks", "ai.notepad", "perf.sysmain",
    };

    /// <summary>Of the settings the debloat lists share with the Customization page: the published picks. The rest are Optional.</summary>
    public static readonly HashSet<string> CustomizeRecommended = new()
    {
        "custom.sticky-keys", "custom.taskview", "custom.hidden-files", "custom.dark-theme", "custom.classic-menu",
        "essential.long-paths", "clean.start-recommended",
    };

    /// <summary>
    /// Settings whose own verdict already checks the hardware, and only says Recommended where it helps (for example
    /// GPU scheduling on RTX 40/50 cards). That verdict is kept as it is instead of being turned into Optional.
    /// </summary>
    public static readonly HashSet<string> HardwareChecked = new()
    {
        "gaming.hags", "gaming.windowed-opt", "gaming.game-dvr", "gaming.refresh-rate", "gaming.nvidia-low-latency",
        // only where the browser is installed, or Windows has the feature
        "browsers.edge-background", "browsers.chrome-background", "rd.resume",
        // BitLocker: recommended on desktops, never on laptops (each setting checks that itself)
        "clean.bitlocker",
    };

    /// <summary>
    /// Customization picks the optimisation source marks as a personal preference (taskbar look, Explorer layout and
    /// so on). They are Recommended on the Customization page, and its Apply recommended applies them, but the Home
    /// page's Apply recommended leaves them out so it never changes how someone's desktop looks.
    /// </summary>
    public static readonly HashSet<string> PersonalChoice = new()
    {
        "custom.taskbar-left",
        "cz.start-menu-layout.more-pins",
        "cz.devices-dynamic-lighting-ambient",
        "cz.devices-dynamic-lighting-foreground-app",
        "cz.devices-default-printer-management",
        "cz.explorer-customization-icon-thumbnails",
        "cz.explorer-customization-hide-merge-conflicts",
        "cz.explorer-customization-preview-handlers",
        "cz.explorer-customization-sharing-wizard",
        "cz.explorer-customization-thispc-folder-desktop-win10",
        "cz.explorer-customization-thispc-folder-documents-win10",
        "cz.explorer-customization-thispc-folder-downloads-win10",
        "cz.explorer-customization-thispc-folder-music-win10",
        "cz.explorer-customization-thispc-folder-pictures-win10",
        "cz.explorer-customization-thispc-folder-videos-win10",
        "cz.explorer-customization-nav-expand-current",
        "cz.taskbar-extended-hover-time.instant",
        "cz.taskbar-system-tray-icons",
        "cz.taskbar-small",
    };

    /// <summary>How well a setting suits this PC, and whether Apply recommended includes it.</summary>
    public static Verdict Judge(Tweak t, SystemInfo pc)
    {
        var v = Rules(t, pc);
        if (v.Fit is Fit.Unavailable or Fit.Caution) return v;
        // the hardware rules: these stay in the app, but no button applies them on this PC
        if (HardwareRules.HardwareReason(t, pc) is { } hardware) return Verdict.Warn(hardware);
        return v;
    }

    /// <summary>The published recommendations and each setting's own hardware checks.</summary>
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
            // Debloat: the standard set of the two debloat sources
            if (section == PageDefs.Debloat && Standard.Contains(t.Id)) return v.Fit == Fit.Optional ? Verdict.Rec(v.Note) : v;
            if (t.Id == "extra.revert-start-menu") return v;   // only works on some Windows versions, which it checks itself
            // the optimisation source's recommended values, wherever the setting is shown (some sit on the Debloat page)
            if (t.Id.StartsWith("opt.")) return v;   // carries its own verdict
            if (OptimizationRecommended.Contains(t.Id)) return v.Fit == Fit.Optional ? Verdict.Rec(v.Note) : v;
            if (HardwareChecked.Contains(t.Id)) return v;
            if (v.Fit == Fit.Recommended) return Verdict.Opt(v.Note);
        }
        return v;
    }
}
