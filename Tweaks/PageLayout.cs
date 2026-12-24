namespace TrapShack.Tweaks;

/// <summary>
/// How each Tweaks page is laid out: its headings and the settings under them, in the order they are shown. What people change
/// most comes first, settings about the same thing sit together, and the drastic ones come last. A drop-down is named by the
/// first part of its options' ids, ending in a dot. This only decides where a setting is listed: nothing about what it does,
/// what is recommended or how it is undone.
/// </summary>
public static partial class Catalog
{
    public static readonly (string Page, string Heading, string[] Ids)[] PageLayout =
    {
        // ---------- Gaming & Performance ----------
        ("gaming", "Gaming", new[]
        {
            "opt.game-mode", "gaming.game-dvr", "gaming.windowed-opt", "gaming.mmcss", "custom.mouse-accel", "gaming.interrupt-moderation",
            "gaming.no-game-bar-hints", "gaming.xbox-button",
        }),
        ("gaming", "Graphics", new[]
        {
            "gaming.hags", "opt.gpu-priority-games", "gaming.refresh-rate", "gaming.nvidia-low-latency", "gaming.amd-anti-lag", "gaming.intel-low-latency",
            "opt.no-fullscreen-optimizations", "more.overlay-compat", "more.overlay-full", "more.overlay-minfps", "opt.no-desktop-composition-effects", "opt.older-nvidia-sharpening",
        }),
        ("gaming", "System & responsiveness", new[]
        {
            "perf.foreground-boost", "perf.background-apps", "perf.startup-delay", "opt.open-menus-instantly", "opt.no-network-throttling-media",
            // search
            "opt.search-only-when-needed", "opt.no-webview2-windows-search", "opt.search-whole-drive",
            // drives and memory
            "perf.sysmain", "opt.no-prefetch", "essential.storage-sense", "opt.keep-system-restore-on",
        }),
        ("gaming", "Visual effects", new[]
        {
            "opt.visual-effects.",
            // animations
            "opt.no-animations-inside-windows", "opt.no-minimise-maximise-animations", "opt.no-taskbar-animations", "opt.no-menu-fade-slide", "opt.no-tooltip-fade-slide",
            "opt.no-fading-menu-items-click", "opt.no-drop-down-list-animation", "opt.no-smooth-scrolling-lists",
            // shadows
            "opt.no-shadows-under-windows", "opt.no-mouse-pointer-shadow", "opt.no-drop-shadows-desktop-icon-labels",
            // the rest
            "opt.no-see-through-selection-box", "opt.show-only-outline-dragging-windows", "opt.no-desktop-peek", "opt.keep-taskbar-thumbnail-previews-saved",
            "opt.smooth-text", "perf.wallpaper-quality",
        }),
        ("gaming", "System services", new[]
        {
            "opt.service-start-wait",
            // started only when something asks for them
            "opt.printing-on-demand", "opt.phone-linking-on-demand", "opt.vr-headset-on-demand", "opt.compatibility-help-on-demand",
            // rarely used
            "opt.no-retail-demo-service", "opt.no-windows-insider-service", "opt.no-parental-controls-service", "opt.no-spot-verifier-service",
            "opt.no-windows-media-player-network-sharing", "opt.no-windows-mobile-hotspot-service",
            // phone and payments
            "opt.no-phone-service", "opt.no-telephony-service", "opt.no-microsoft-windows-sms-router-service", "opt.no-wallet-service", "opt.no-payments-nfc-se-manager",
            // sensors, touch and sign-in
            "opt.no-sensor-monitoring-service", "opt.no-sensor-data-service", "opt.no-touch-keyboard-handwriting-panel-service", "opt.no-windows-biometric-service",
            // Xbox
            "opt.no-xbox-live-auth-manager", "opt.no-xbox-live-game-save", "opt.no-xbox-live-networking-service",
            // remote connections
            "opt.no-remote-desktop-services", "opt.no-remote-desktop-configuration", "opt.no-remote-desktop-services-usermode-port",
            "opt.no-remote-access-connection-manager", "opt.no-remote-access-auto-connection-manager",
        }),

        // ---------- Privacy & Security ----------
        ("privacy", "Tracking & feedback", new[]
        {
            "opt.least-diagnostic-data", "opt.no-advertising-id", "opt.no-typing-data-to-microsoft", "opt.no-personal-typing-dictionary", "opt.no-feedback-questions",
            "privacy.error-reporting", "privacy.search-history", "more.search-highlights", "privacy.cortana", "privacy.language-list",
            "opt.no-narrator-online-services", "opt.no-narrator-scripting-support",
        }),
        ("privacy", "Ads & promotional content", new[]
        {
            "opt.no-subscribed-promotional-content", "opt.no-windows-content-delivery", "opt.no-promotional-feature-management",
            "opt.stop-suggested-apps-installing-themselves", "opt.stop-pc-maker-apps-installing-themselves", "opt.stop-tracking-pre-installed-apps",
            "opt.no-suggested-apps-sharing", "opt.no-get-started-app", "opt.no-settings-app-notifications", "more.onedrive-backup-block", "privacy.workplace-join",
        }),
        ("privacy", "App permissions", new[]
        {
            "opt.block-apps-account-info", "opt.block-apps-reading-other-apps-diagnostic", "opt.block-all-apps-using-camera", "opt.block-all-apps-using-microphone",
        }),
        ("privacy", "Windows AI", new[]
        {
            // Recall and Copilot
            "opt.no-recall-snapshots", "opt.make-copilot-unavailable-windows", "opt.no-copilot-runtime", "opt.no-copilot-key", "opt.no-copilot-nudges",
            "opt.block-copilots-microphone-access", "opt.no-bing-chat-eligibility",
            // AI in Windows
            "opt.no-ai-consumer-content", "opt.no-input-insights", "opt.block-apps-generative-ai", "opt.block-apps-windows-ai-models",
            "opt.no-ai-agent-settings", "opt.no-ai-agent-connectors", "opt.no-remote-ai-agent-connectors", "opt.no-ai-agent-workspaces",
            // Notepad and Paint
            "ai.notepad", "opt.no-paint-image-creator", "opt.no-paint-cocreator", "opt.no-paint-generative-fill", "opt.no-paint-generative-erase", "opt.no-paint-background-removal",
        }),
        ("privacy", "AI in Edge & Office", new[]
        {
            "opt.no-edge-sidebar", "opt.hide-m365-copilot-icon-edge", "opt.no-edge-copilot-page-reading", "opt.no-edge-copilot-page-reading-cdp", "opt.no-edge-copilot-page-reading-work",
            "opt.stop-edge-sharing-history-copilot", "opt.no-edge-ai-history-search", "opt.no-edge-inline-ai-writing", "opt.no-edge-on-device-ai", "opt.no-edge-ai-for-websites",
            "opt.no-edge-ai-generated-themes", "opt.no-ai-edge-devtools",
            "opt.no-copilot-word", "opt.no-copilot-excel", "opt.no-copilot-onenote", "opt.stop-office-ai-training-content", "opt.no-office-connected-services", "opt.no-office-ai-content-safety",
        }),
        ("privacy", "Telemetry scheduled tasks", new[]
        {
            "privacy.telemetry-tasks", "opt.no-error-reporting-queue-task", "opt.no-software-quality-metrics-task", "opt.no-disk-diagnostic-data-collector-task",
            "opt.no-power-efficiency-diagnostics-task", "opt.no-autochk-proxy-task", "opt.no-mar-backup-task", "opt.no-startup-app-task", "opt.no-maps-update-task",
            "opt.no-family-safety-monitor-task", "opt.no-windows-ai-tasks", "opt.no-office-actions-server-task",
        }),
        ("privacy", "Security", new[]
        {
            "essential.remote-assist", "essential.no-wi-fi-sense", "opt.no-bitlocker-automatic-encryption", "opt.no-automatic-maintenance", "opt.no-smart-app-control",
            "opt.allow-own-powershell-scripts", "opt.developer-mode-on",
            // each of these lowers protection
            "opt.no-virtualization-based-security", "opt.no-memory-integrity", "opt.never-ask-permission",
        }),

        // ---------- Notifications ----------
        ("notifications", "Notifications", new[]
        {
            "opt.no-pop-up-notifications", "opt.no-notification-sounds", "opt.hide-notification-bell-icon",
            "opt.hide-notifications-lock-screen", "opt.hide-reminders-calls-lock-screen",
            "more.scoobe-suggestions", "opt.no-startup-app-notifications", "opt.no-capability-access-notifications", "opt.no-location-request-notices",
            "opt.no-clock-change-notifications", "opt.no-security-maintenance-notifications", "opt.no-windows-security-notifications",
        }),

        // ---------- Power ----------
        ("power", "Processor", new[]
        {
            "opt.power.cpu-lowest-speed", "opt.power.cpu-cores-awake", "opt.power.cpu-boost", "opt.power.cpu-speed-or-saving",
            "opt.power.cpu-speed-up-point", "opt.power.cpu-speed-up-style", "opt.power.cpu-slow-down-point", "opt.power.cpu-slow-down-style",
            "opt.power.fans-first", "perf.no-intel-power-throttling",
        }),
        ("power", "Graphics & devices", new[]
        {
            "opt.power.pcie-link-awake", "opt.power.usb-ports-awake", "opt.power.usb3-ports-awake", "opt.power.usb-hub-wait",
            "opt.power.smooth-video", "opt.power.best-video-picture", "opt.power.awake-while-sharing",
            "opt.power.two-chip-graphics", "opt.power.intel-graphics-speed", "opt.power.amd-laptop-slider", "opt.power.old-radeon-speed",
        }),
        ("power", "Sleep, screen & buttons", new[]
        {
            "opt.power.sleep-when-idle", "opt.power.hibernate-when-idle", "opt.power.sleep-with-backup", "opt.power.planned-wake-ups", "opt.power.no-fast-startup",
            "opt.power.screen-off", "opt.power.drive-stops", "opt.power.changing-wallpaper",
            "opt.power.press-power-button", "opt.power.press-sleep-key", "opt.power.hide-lock-start-power-menu", "opt.power.hide-sleep-start-power-menu",
        }),

        // ---------- Sound ----------
        ("sound", "Sound", new[]
        {
            "opt.keep-volume-during-calls", "opt.no-narrator-audio-ducking", "opt.no-voice-activation-apps", "opt.no-last-used-voice-activation",
            "opt.no-accessibility-activation-sounds", "opt.no-accessibility-warning-sounds",
        }),

        // ---------- Update ----------
        ("updates", "Update behaviour", new[]
        {
            // restarts
            "updates.no-auto-restart", "opt.no-early-restart", "opt.tell-me-restart-needed",
            // which updates, and when
            "updates.delay-features", "opt.no-early-updates", "opt.no-drivers-from-windows-update", "opt.no-device-extra-installers", "opt.get-updates-other-microsoft-products",
            "opt.no-updates-on-limited-data", "updates.store-auto", "opt.hide-all-windows-update-notifications",
        }),
        ("updates", "Danger zone", new[] { "updates.disable-all" }),

        // ---------- Customization ----------
        ("customize", "Start menu", new[]
        {
            "cz.start-layout.", "cz.start-size.", "debloat.all-apps-view-start.",
            "clean.start-recommended", "cz.hide-recently-added-apps-start", "cz.hide-most-used-apps-start", "cz.hide-recent-files-start",
            "cz.start-hide-pinned", "debloat.hide-all-apps-start", "debloat.no-phone-link-panel-start", "cz.start-hide-user", "cz.shut-down-default.",
        }),
        ("customize", "Taskbar & clock", new[]
        {
            // where it is and how it looks
            "custom.taskbar-left", "cz.taskbar-side.", "cz.size-of-taskbar-buttons.", "cz.use-small-taskbar-buttons", "cz.taskbar-shorter", "cz.taskbar-transparency.", "cz.hide-taskbar-until-needed",
            // what is on it
            "debloat.search-on-taskbar.", "custom.taskview", "cz.hide-widgets-button", "cz.hide-news-interests", "cz.hide-copilot-companion-button", "cz.unpin-copilot-app-taskbar", "cz.unpin-recall-taskbar",
            // its buttons
            "debloat.combine-taskbar-buttons.", "debloat.taskbar-click-opens-last-window", "cz.taskbar-preview-delay.", "cz.hide-badges-taskbar-apps", "cz.stop-taskbar-apps-flashing", "cz.no-share-window-taskbar",
            // several screens and desktops
            "cz.show-taskbar-one-display-only", "debloat.show-taskbar-apps.", "debloat.combine-buttons-other-screens.", "cz.taskbar-all-desktops",
            // the corner with the clock
            "cz.clock-with-seconds", "extra.show-battery-percentage-taskbar", "cz.always-show-all-system-tray-icons", "cz.no-show-desktop-taskbar-corner",
        }),
        ("customize", "Desktop & lock screen", new[]
        {
            // colours
            "custom.dark-theme", "cz.accent-start-taskbar", "cz.accent-title-bars", "cz.no-transparency",
            // desktop icons
            "cz.this-pc-on-desktop", "cz.show-user-folder-desktop", "cz.show-network-desktop", "cz.show-control-panel-desktop", "cz.hide-recycle-bin-desktop",
            "debloat.desktop-spotlight.", "cz.shortcut-names.", "cz.shortcut-arrow",
            // locking and signing in
            "clean.lockscreen", "opt.no-windows-spotlight-lock-screen", "extra.no-sign-in-blur", "opt.stop-pc-being-locked",
        }),
        ("customize", "File Explorer", new[]
        {
            // opening it
            "cz.explorer-opens-to.", "cz.opening-folders.", "cz.opening-items.", "cz.reopen-folders-at-sign-in", "cz.explorer-no-preload", "cz.open-folder-windows-separate-process",
            // what Home lists
            "cz.hide-recent-files-file-explorer", "cz.hide-frequent-folders-file-explorer", "cz.hide-office-com-files-file-explorer",
            // what is hidden
            "custom.hidden-files", "cz.show-protected-windows-system-files", "cz.show-lnk-extension-shortcuts", "cz.show-empty-drives", "debloat.drive-letters.",
            // how files look
            "cz.use-compact-view-file-explorer", "cz.use-check-boxes-select-files", "cz.full-path-in-title-bar", "cz.folder-name-in-title-bar", "cz.colour-for-encrypted-files", "cz.no-colour-for-encrypted-files", "cz.hide-status-bar-file-explorer",
            "cz.always-show-menus", "cz.no-pop-up-descriptions", "cz.hide-folder-size-folder-tooltips", "cz.no-file-previews-preview-pane", "cz.typing-folder.",
            // pictures and icons
            "cz.always-show-icons-never-thumbnails", "cz.show-file-icon-thumbnails", "cz.keep-thumbnail-cache", "cz.icon-cache-size.",
            // copying, deleting and sharing
            "cz.explorer-copy-details", "cz.explorer-confirm-delete", "cz.ask-before-merging-folders-same-name", "essential.long-paths", "cz.use-advanced-sharing-settings",
        }),
        ("customize", "Right-click menu", new[]
        {
            "custom.classic-menu", "cz.take-ownership-menu", "cz.remove-open-terminal-right-click-menu", "cz.explorer-no-store-open-with",
        }),
        ("customize", "Navigation pane & This PC", new[]
        {
            "cz.show-all-folders-navigation-pane", "cz.no-tree-follow", "cz.show-libraries-navigation-pane", "cz.explorer-recycle-bin-in-sidebar", "cz.explorer-no-duplicate-drives",
            "debloat.hide-onedrive-file-explorer", "cz.always-show-onedrive-sync-status",
            "cz.hide-desktop-navigation-pane", "cz.hide-documents-navigation-pane", "cz.hide-downloads-navigation-pane", "cz.hide-music-navigation-pane", "cz.hide-pictures-navigation-pane", "cz.hide-videos-navigation-pane",
            "debloat.folders-in-this-pc", "cz.no-3d-objects-in-this-pc", "cz.no-desktop-in-this-pc", "cz.no-documents-in-this-pc", "cz.no-downloads-in-this-pc",
            "cz.no-music-in-this-pc", "cz.no-pictures-in-this-pc", "cz.no-videos-in-this-pc",
        }),
        ("customize", "Windows & snapping", new[]
        {
            "custom.snap-window", "cz.snap-edge-only", "debloat.no-snap-layout-pop-up", "debloat.no-app-suggestions-snapping", "cz.snap-groups-off", "cz.drag-tray-off",
            "debloat.browser-tabs-alt-tab.", "cz.alt-tab-all-desktops", "cz.window-shake", "cz.open-maximized", "extra.always-show-scrollbars",
        }),
        ("customize", "Mouse, keyboard & accessibility", new[]
        {
            "more.mouse-hover-instant", "custom.numlock", "cz.clipboard-history", "cz.print-screen-classic", "cz.no-language-hotkeys",
            "custom.sticky-keys", "opt.no-filter-keys-shortcut", "opt.no-toggle-keys-shortcut", "opt.no-mouse-keys-shortcut", "opt.no-high-contrast-shortcut", "opt.no-narrator-shortcut",
        }),
        ("customize", "Starting up & devices", new[]
        {
            "custom.startup-sound", "custom.verbose-logon", "custom.detailed-bsod", "cz.auto-sign-in-option", "extra.classic-s3-sleep",
            "cz.no-auto-play", "cz.stop-windows-changing-default-printer", "cz.no-dynamic-lighting", "cz.stop-foreground-apps-controlling-lighting",
            "clean.new-outlook", "extra.hide-settings-home-page",
        }),
    };

    static readonly (string Id, string Page, string Heading, int Place)[] _places =
        PageLayout.SelectMany(s => s.Ids.Select(id => (Id: id, s.Page, s.Heading))).Select((x, i) => (x.Id, x.Page, x.Heading, i)).ToArray();
    static readonly Dictionary<string, (string Heading, int Place)> _placeOf = _places.ToDictionary(x => x.Page + "|" + x.Id, x => (x.Heading, x.Place));

    /// <summary>The heading a setting is under on its page and its place there; null for one that has none yet, which goes last.</summary>
    public static (string Heading, int Place)? PlaceOf(string page, string id)
    {
        if (_placeOf.TryGetValue(page + "|" + id, out var p)) return p;
        var dot = id.LastIndexOf('.');   // an option of a drop-down
        return dot > 0 && _placeOf.TryGetValue(page + "|" + id[..(dot + 1)], out p) ? p : null;
    }
}
