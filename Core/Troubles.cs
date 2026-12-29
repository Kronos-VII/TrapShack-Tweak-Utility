namespace TrapShack.Core;

/// <summary>A setting that can be behind a problem, and how. Settings are listed likeliest first.</summary>
public sealed record Cause(string Id, string Why);

/// <summary>One thing that can stop working, the settings that can do that, and what helps when none of them did.</summary>
/// <param name="Words">What people type when they look for it.</param>
/// <param name="Tools">Repair tools for it, by id.</param>
/// <param name="Open">Windows' own settings page for it.</param>
public sealed record Trouble(string Key, string Title, string Glyph, string Words, Cause[] Causes, string[] Tools, string? Open = null, string OpenLabel = "");

/// <summary>
/// "Something stopped working?": which settings can cause which problem. Only settings that really touch the thing are
/// listed, each with the reason. It points at likely causes; trying is what proves one.
/// </summary>
public static class Troubles
{
    static Cause C(string id, string why) => new(id, why);

    const string NoDriverSearch = "Windows no longer looks online for a driver by itself, so a new device may not set itself up.";
    const string NoUpdateDrivers = "Drivers no longer come with Windows Update, so a new device may be missing its driver.";
    const string NoBackground = "Store apps can't do anything while they are closed.";
    const string NoUpdates = "Windows Update is off, and the Microsoft Store needs it to install apps.";

    /// <summary>The problems under what they are about, in the order of the page. Every problem is in exactly one.</summary>
    public static readonly (string Title, string[] Keys)[] Parts =
    {
        ("Internet and connecting", new[] { "internet", "browser", "vpn", "remote" }),
        ("Games", new[] { "game", "xbox", "gamebar" }),
        ("Sound and microphone", new[] { "sound", "mic" }),
        ("Devices", new[] { "bluetooth", "keys", "print", "phone", "battery" }),
        ("Windows", new[] { "slow", "taskbar", "search", "explorer", "windows", "notify", "sleep", "signin", "update" }),
        ("Apps", new[] { "store", "office" }),
    };

    public static readonly Trouble[] All =
    {
        new("print", "Printing", "\uE749", "printer print scan scanner spooler", new[]
        {
            C("opt.printing-on-demand", "Printing needs this service. On Manual it may not be running when you print."),
            C("clean.razer-block", NoDriverSearch),
            C("opt.no-drivers-from-windows-update", NoUpdateDrivers),
            C("cz.stop-windows-changing-default-printer", "Windows no longer switches to the printer you used last, so a job can go to another one."),
            C("extra.stop-device-companion-apps-installing", "The printer maker's own app no longer installs by itself."),
        }, new[] { "diagnose-pc", "repair-tweaks" }, "ms-settings:printers", "Printers in Windows Settings"),

        new("internet", "Wi-Fi or internet", "\uE701", "wifi wireless internet network connection website online slow dns", new[]
        {
            C("advanced.disable-ipv6", "Some networks, mobile connections and websites need IPv6."),
            C("clean.adobe-block", "This blocks a long list of Adobe addresses. Adobe pages and sign-ins can fail."),
            C("opt.no-remote-access-connection-manager", "Connections that dial in (some fibre and DSL lines, and VPNs) need this service."),
            C("network.prefer-ipv4", "Windows tries IPv4 first. On a network built around IPv6 that can be slower."),
            C("gaming.interrupt-moderation", "The network card interrupts the processor more often. A slow PC can struggle with that during big downloads."),
            C("debloat.no-network-asleep", "Laptops go offline while asleep and need a moment to reconnect."),
            C("clean.razer-block", NoDriverSearch),
            C("opt.no-drivers-from-windows-update", NoUpdateDrivers),
            C("essential.no-wi-fi-sense", "Windows no longer joins open hotspots by itself."),
        }, new[] { "diagnose-network", "wifi-check", "net-quick", "dns-auto", "net-reset" }, "ms-settings:network", "Network in Windows Settings"),

        new("vpn", "VPN or mobile hotspot", "\uE705", "vpn hotspot tethering share connection dial", new[]
        {
            C("opt.no-remote-access-connection-manager", "Windows' own VPN, and several VPN programs, can't connect without this service."),
            C("opt.no-telephony-service", "The VPN service can depend on this one."),
            C("opt.no-windows-mobile-hotspot-service", "Mobile hotspot is run by this service."),
            C("extra.services", "Among others, this turns off the service that shares your connection with other devices."),
            C("opt.no-remote-access-auto-connection-manager", "Windows no longer connects by itself when a program asks for a network it can't reach."),
            C("advanced.disable-ipv6", "Some VPNs connect over IPv6 and can't without it."),
        }, new[] { "diagnose-network", "net-reset" }, "ms-settings:network-vpn", "VPN in Windows Settings"),

        new("bluetooth", "Bluetooth devices", "\uE702", "bluetooth headset controller pair pairing airpods earbuds", new[]
        {
            C("clean.razer-block", NoDriverSearch),
            C("opt.no-drivers-from-windows-update", NoUpdateDrivers),
            C("opt.phone-linking-on-demand", "Links to your phone and nearby devices run through this service."),
            C("perf.background-apps", NoBackground + " A companion app may lose its device."),
        }, new[] { "diagnose-pc", "audio-restart" }, "ms-settings:bluetooth", "Bluetooth in Windows Settings"),

        new("xbox", "Xbox app and Game Pass", "\uE990", "xbox game pass gamepass sign in party multiplayer cloud save gaming services", new[]
        {
            C("opt.no-xbox-live-auth-manager", "Signing in to Xbox needs this service."),
            C("opt.no-xbox-live-networking-service", "Xbox multiplayer and party chat need this service."),
            C("opt.no-xbox-live-game-save", "Saves no longer sync with the Xbox cloud."),
            C("advanced.teredo", "Xbox party chat and some multiplayer games connect through Teredo."),
            C("advanced.disable-ipv6", "Teredo, which Xbox party chat uses, needs IPv6."),
            C("updates.disable-all", NoUpdates + " Game Pass games come from there."),
            C("updates.store-auto", "The Xbox app and Gaming Services only update when you do it in the Store."),
            C("perf.background-apps", NoBackground),
            C("opt.block-apps-account-info", "Apps can't read your account name and picture."),
        }, new[] { "xbox-fix", "gaming-services", "store-reset" }),

        new("gamebar", "Game Bar and recording", "\uE714", "game bar gamebar record recording clip capture xbox button guide win+g", new[]
        {
            C("gaming.game-dvr", "Recording and \"record that\" are off."),
            C("debloat.no-game-bar-pop-ups", "Windows no longer opens Game Bar by itself, and the Xbox button does nothing."),
            C("gaming.xbox-button", "The controller's Xbox button no longer opens Game Bar."),
        }, new[] { "open-gamebar" }),

        new("game", "A game crashes, flickers or won't start", "\uE7FC", "game crash flicker black screen stutter anti-cheat anticheat start launch vr", new[]
        {
            C("opt.no-virtualization-based-security", "A few games' anti-cheat asks for this protection."),
            C("opt.no-memory-integrity", "A few games' anti-cheat asks for this protection."),
            C("gaming.hags", "Some graphics cards and drivers flicker or crash with it."),
            C("more.overlay-full", "It cures flicker on some PCs, but can cause stutter or stop G-Sync and FreeSync in windowed games on others."),
            C("more.overlay-compat", "It cures flicker on some PCs, but can cause stutter or stop G-Sync and FreeSync in windowed games on others."),
            C("gaming.windowed-opt", "A few older games look wrong or flicker with it in a window."),
            C("opt.no-fullscreen-optimizations", "Most games run best with these optimizations. Switching between a game and Windows can turn slow or black."),
            C("gaming.refresh-rate", "A weak cable can show black flashes at the highest rate."),
            C("opt.compatibility-help-on-demand", "Windows no longer offers compatibility settings by itself to older games."),
            C("opt.vr-headset-on-demand", "Windows Mixed Reality headsets need this service."),
            C("opt.no-drivers-from-windows-update", "Graphics drivers no longer come with Windows Update. Yours may be old."),
        }, new[] { "diagnose-pc", "open-dxdiag", "gaming-services" }),

        new("sound", "Sound", "\uE767", "sound audio speaker headphones volume quiet no sound", new[]
        {
            C("clean.razer-block", NoDriverSearch),
            C("opt.no-drivers-from-windows-update", NoUpdateDrivers),
            C("opt.no-notification-sounds", "Notifications are silent."),
            C("opt.keep-volume-during-calls", "Other sounds no longer get quieter during a call."),
            C("custom.startup-sound", "Windows starts without its sound."),
            C("opt.no-accessibility-warning-sounds", "Warning sounds for accessibility features are off."),
            C("opt.no-accessibility-activation-sounds", "Sounds for turning accessibility features on are off."),
        }, new[] { "audio-restart", "open-sound" }, "ms-settings:sound", "Sound in Windows Settings"),

        new("mic", "Microphone, camera or location", "\uE720", "microphone mic camera webcam discord voice typing dictation location maps", new[]
        {
            C("opt.block-all-apps-using-microphone", "No app can use the microphone, including Discord and games."),
            C("opt.block-all-apps-using-camera", "No app can use the camera."),
            C("extra.location", "No app can see where you are. Maps and weather can't find you, and the time zone can't set itself."),
            C("extra.telemetry", "Online speech recognition is off, which voice typing (Win+H) needs."),
            C("opt.block-copilots-microphone-access", "Copilot can't hear you."),
            C("opt.no-voice-activation-apps", "Apps no longer listen for a spoken keyword."),
            C("opt.no-last-used-voice-activation", "Apps no longer listen for a spoken keyword."),
            C("debloat.no-find-my-device", "Windows no longer reports where this PC is."),
        }, new[] { "open-sound", "audio-restart" }, "ms-settings:privacy-microphone", "Microphone in Windows Settings"),

        new("notify", "Notifications", "\uEA8F", "notification notifications toast pop-up alerts reminder calendar mail bell", new[]
        {
            C("advanced.notification-center", "All notifications and the notification centre are off."),
            C("perf.background-apps", NoBackground + " Mail, calendar and chat apps can't notify you then."),
            C("opt.hide-notifications-lock-screen", "Notifications no longer show on the lock screen."),
            C("opt.hide-reminders-calls-lock-screen", "Reminders and calls no longer show on the lock screen."),
            C("opt.no-notification-sounds", "Notifications are silent, so they are easy to miss."),
            C("opt.hide-notification-bell-icon", "The bell in the taskbar is hidden."),
            C("opt.no-windows-security-notifications", "Windows Security no longer notifies you."),
            C("opt.no-security-maintenance-notifications", "Security and Maintenance no longer notifies you."),
            C("opt.hide-all-windows-update-notifications", "Windows Update no longer tells you about updates or restarts."),
            C("opt.no-startup-app-notifications", "Windows no longer tells you when an app adds itself to startup."),
            C("opt.no-capability-access-notifications", "Windows no longer tells you when an app asks for access to something."),
            C("opt.no-location-request-notices", "Windows no longer tells you when an app asks for your location."),
            C("cz.hide-badges-taskbar-apps", "Apps on the taskbar no longer show how many messages wait."),
            C("cz.stop-taskbar-apps-flashing", "Apps on the taskbar no longer flash for attention."),
        }, new[] { "restart-explorer" }, "ms-settings:notifications", "Notifications in Windows Settings"),

        new("search", "Windows Search", "\uE721", "search start find files results indexing", new[]
        {
            C("perf.search-indexing", "Without the index, search is slower and misses text inside files and emails."),
            C("debloat.search-on-taskbar.hidden", "The search box is hidden. Search still opens with the Windows key."),
            C("perf.background-apps", "On some versions of Windows the search panel counts as a background app and stays empty."),
            C("opt.no-webview2-windows-search", "This changes how the search panel is drawn. Parts of it can stay empty."),
            C("debloat.no-bing-copilot-windows-search", "Search no longer shows results from the web."),
            C("clean.store-search", "Search no longer shows apps from the Store."),
            C("privacy.search-history", "Search no longer remembers what you looked for or finds files in your accounts."),
            C("opt.search-whole-drive", "Searching the whole drive finds more, but takes longer."),
            C("more.search-highlights", "The daily picture and facts in Search are off."),
        }, new[] { "restart-explorer", "sfc" }, "ms-settings:search", "Search in Windows Settings"),

        new("taskbar", "Start menu or taskbar", "\uE8FC", "start menu taskbar icons missing pinned widgets clock tray hidden", new[]
        {
            C("cz.hide-taskbar-until-needed", "The taskbar hides until you move the mouse to the edge."),
            C("extra.revert-start-menu", "This brings back the older Start menu, which newer Windows builds may not draw properly."),
            C("cz.start-hide-pinned", "Your pinned apps are hidden in Start."),
            C("debloat.hide-all-apps-start", "The list of all apps is hidden in Start."),
            C("clean.start-recommended", "Recent files and new apps are hidden in Start."),
            C("cz.hide-recent-files-start", "Recent files are hidden in Start."),
            C("cz.hide-recently-added-apps-start", "New apps are hidden in Start."),
            C("cz.hide-most-used-apps-start", "The apps you use most are hidden in Start."),
            C("cz.start-hide-user", "Your name and picture are hidden in Start."),
            C("opt.power.hide-sleep-start-power-menu", "Sleep is hidden in the power menu."),
            C("opt.power.hide-lock-start-power-menu", "Lock is hidden in the power menu."),
            C("cz.show-taskbar-one-display-only", "The taskbar only shows on one screen."),
            C("cz.use-small-taskbar-buttons", "The taskbar's buttons are smaller."),
            C("cz.taskbar-shorter", "The taskbar is shorter, and Windows updates can change how it looks."),
            C("cz.taskbar-side.top", "The taskbar is at the top. Not every version of Windows 11 supports that."),
            C("cz.taskbar-side.left", "The taskbar is on the left. Not every version of Windows 11 supports that."),
            C("cz.taskbar-side.right", "The taskbar is on the right. Not every version of Windows 11 supports that."),
            C("debloat.taskbar-click-opens-last-window", "Clicking an app with several windows opens the last one instead of the previews."),
            C("clean.widgets", "Widgets, with the weather on the taskbar, are removed."),
            C("cz.hide-widgets-button", "The Widgets button, with the weather, is hidden."),
            C("custom.taskview", "The Task View button is hidden. Win+Tab still opens it."),
        }, new[] { "restart-explorer", "sfc" }, "ms-settings:taskbar", "Taskbar in Windows Settings"),

        new("explorer", "Files and folders", "\uE8B7", "file explorer folder files thumbnails preview right-click menu usb drive recycle bin", new[]
        {
            C("custom.classic-menu", "Some newer apps only add themselves to the new right-click menu."),
            C("cz.always-show-icons-never-thumbnails", "Pictures and videos show an icon instead of a preview."),
            C("cz.no-file-previews-preview-pane", "The preview pane no longer shows what is in a file."),
            C("debloat.drive-letters.hidden", "Drive letters are hidden."),
            C("cz.no-auto-play", "Nothing happens when you plug in a USB stick or insert a disc."),
            C("cz.hide-recycle-bin-desktop", "The Recycle Bin is hidden on the desktop."),
            C("extra.services", "Among others, this turns off offline files from a work network."),
            C("cz.opening-items.single-click-always-underlined", "One click opens files instead of selecting them."),
            C("cz.opening-items.single-click-underlined-hover", "One click opens files instead of selecting them."),
            C("cz.open-folder-windows-separate-process", "Every folder window runs on its own, which can make them open slower."),
            C("extra.explorer-autodiscovery", "Folders of pictures or music no longer get a view of their own."),
            C("essential.hide-home", "Home is hidden in File Explorer."),
            C("advanced.hide-gallery", "Gallery is hidden in File Explorer."),
            C("debloat.hide-onedrive-file-explorer", "OneDrive is hidden in File Explorer."),
            C("cz.drag-tray-off", "The tray for sharing a file you drag to the top is off."),
        }, new[] { "restart-explorer", "fix-icons", "sfc", "chkdsk" }),

        new("keys", "Keyboard, mouse or touch", "\uE765", "keyboard mouse touch pen touchscreen handwriting shortcut sticky keys layout print screen", new[]
        {
            C("opt.no-touch-keyboard-handwriting-panel-service", "The on-screen keyboard, pen, handwriting and emoji panel need this service."),
            C("custom.mouse-accel", "The pointer moves the same distance at any speed, which feels different."),
            C("cz.no-language-hotkeys", "Alt+Shift and Ctrl+Shift no longer switch the keyboard layout."),
            C("cz.print-screen-classic", "Print Screen copies the screen instead of opening the Snipping Tool."),
            C("custom.sticky-keys", "Pressing Shift five times no longer offers Sticky Keys."),
            C("opt.no-filter-keys-shortcut", "Holding Shift no longer offers Filter Keys."),
            C("opt.no-toggle-keys-shortcut", "Holding Num Lock no longer turns on Toggle Keys."),
            C("opt.no-mouse-keys-shortcut", "Its shortcut no longer turns on Mouse Keys."),
            C("opt.no-narrator-shortcut", "Win+Ctrl+Enter no longer starts Narrator."),
            C("opt.no-copilot-key", "The Copilot key does nothing."),
            C("clean.razer-block", NoDriverSearch + " Razer's own program can't install itself either."),
            C("clean.logi-block", "Logitech's own program no longer installs itself."),
            C("extra.stop-device-companion-apps-installing", "The maker's own app no longer installs by itself."),
        }, new[] { "diagnose-pc" }),

        new("sleep", "Sleep, waking up or shutting down", "\uE708", "sleep wake hibernate shutdown shut down power button lid screen off turns on", new[]
        {
            C("extra.classic-s3-sleep", "Some PCs aren't built for this kind of sleep and don't wake up properly, or can't sleep at all."),
            C("opt.power.sleep-when-idle", "The PC doesn't go to sleep by itself while it is plugged in."),
            C("opt.power.press-power-button", "The power button does nothing while Windows runs."),
            C("opt.power.press-sleep-key", "The sleep button does nothing."),
            C("essential.hibernation", "Hibernate and Fast Startup are gone. An empty battery during sleep loses open work."),
            C("opt.power.hibernate-when-idle", "A sleeping PC no longer saves itself to the drive after a while."),
            C("opt.power.sleep-with-backup", "Sleep no longer saves your open work to the drive as well, so a power cut loses it."),
            C("opt.power.no-fast-startup", "Windows starts from scratch each time, which can take a little longer."),
            C("opt.power.planned-wake-ups", "Alarms and planned jobs can't wake the PC."),
            C("opt.power.screen-off", "This sets when the screen turns off."),
            C("opt.power.hide-sleep-start-power-menu", "Sleep is hidden in the power menu."),
            C("debloat.no-network-asleep", "Messages and downloads wait until the laptop wakes up."),
            C("updates.no-auto-restart", "Windows waits for you to restart after updates."),
        }, new[] { "repair-tweaks", "diagnose-pc" }, "ms-settings:powersleep", "Power in Windows Settings"),

        new("signin", "Signing in or locking the PC", "\uE72E", "sign in login pin fingerprint face windows hello lock screen password work account", new[]
        {
            C("opt.no-windows-biometric-service", "Fingerprint and face sign-in need this service."),
            C("opt.stop-pc-being-locked", "The PC can't be locked, also not with Win+L."),
            C("opt.no-virtualization-based-security", "Fingerprint and face sign-in need it on some newer laptops."),
            C("clean.lockscreen", "Windows goes straight to the sign-in screen."),
            C("privacy.workplace-join", "Windows no longer lets apps add a work or school account to the PC."),
            C("opt.power.hide-lock-start-power-menu", "Lock is hidden in the power menu."),
            C("opt.never-ask-permission", "Windows no longer asks before a program changes the PC. Undo this to get the question back."),
        }, new[] { "repair-tweaks", "sfc" }, "ms-settings:signinoptions", "Sign-in options in Windows Settings"),

        new("update", "Windows Update", "\uE777", "windows update updates stuck failed error feature insider restart", new[]
        {
            C("updates.disable-all", "Windows Update is off completely."),
            C("updates.delay-features", "Big updates wait a year and security fixes a week. Updates also wait for you to download them."),
            C("opt.no-early-updates", "New features arrive later than on other PCs."),
            C("opt.no-updates-on-limited-data", "Nothing downloads on a connection marked as metered."),
            C("opt.hide-all-windows-update-notifications", "Windows no longer tells you that updates or a restart are waiting."),
            C("updates.no-auto-restart", "Updates that need a restart wait until you do it."),
            C("opt.no-drivers-from-windows-update", "Drivers no longer come with Windows Update."),
            C("opt.no-windows-insider-service", "The Insider Program needs this service."),
            C("updates.delivery-optimization", "Updates only come from Microsoft, not from other PCs. That can be slower."),
        }, new[] { "wu-reset", "repair-system", "diagnose-pc" }, "ms-settings:windowsupdate", "Windows Update in Windows Settings"),

        new("store", "Microsoft Store and its apps", "\uE719", "store microsoft app install apps update download", new[]
        {
            C("updates.disable-all", NoUpdates),
            C("updates.store-auto", "Apps only update when you do it in the Store."),
            C("perf.background-apps", NoBackground),
            C("opt.block-apps-account-info", "Apps can't read your account name and picture."),
            C("opt.block-apps-reading-other-apps-diagnostic", "Apps that show what other apps use can't read it."),
            C("cz.explorer-no-store-open-with", "Windows no longer offers the Store for a file it can't open."),
            C("advanced.disable-ipv6", "On a few networks the Store can't connect without IPv6."),
        }, new[] { "store-reset", "wu-reset" }),

        new("phone", "Phone Link and sharing between devices", "\uE8EA", "phone link android iphone nearby sharing share text messages calls continue", new[]
        {
            C("opt.phone-linking-on-demand", "Phone Link and nearby sharing run through this service."),
            C("opt.no-phone-service", "Calls and phone features need this service."),
            C("perf.background-apps", NoBackground + " Phone Link loses your phone then."),
            C("debloat.no-resume-phone", "Windows no longer offers to carry on with what you did on your phone."),
            C("debloat.no-phone-link-panel-start", "The phone panel in Start is off."),
            C("extra.activity", "Windows no longer passes on what you do to your other devices."),
            C("opt.no-microsoft-windows-sms-router-service", "Text messages through this PC need this service."),
        }, new[] { "diagnose-network" }, "ms-settings:mobile-devices", "Mobile devices in Windows Settings"),

        new("remote", "Remote Desktop or remote help", "\uE8AF", "remote desktop rdp assistance help connect", new[]
        {
            C("opt.no-remote-desktop-services", "Nobody can connect to this PC without this service."),
            C("opt.no-remote-desktop-configuration", "Remote Desktop needs this service for its setup."),
            C("opt.no-remote-desktop-services-usermode-port", "Printers and drives don't come along in a remote session."),
            C("essential.remote-assist", "Nobody can help you through Remote Assistance."),
        }, new[] { "diagnose-network" }, "ms-settings:remotedesktop", "Remote Desktop in Windows Settings"),

        new("office", "OneDrive, Office or Adobe", "\uE753", "onedrive office word excel outlook adobe photoshop sync cloud backup sign in", new[]
        {
            C("debloat.onedrive", "OneDrive is uninstalled. Files that are only online don't open from this PC."),
            C("clean.adobe-block", "This blocks a long list of Adobe addresses. Signing in, updates and cloud features can fail."),
            C("opt.no-office-connected-services", "Office can't use its online features, such as templates, dictation and translation."),
            C("more.onedrive-backup-block", "OneDrive can't back up your Desktop, Documents and Pictures."),
            C("debloat.hide-onedrive-file-explorer", "OneDrive is hidden in File Explorer, but still works."),
            C("clean.new-outlook", "Windows stays on classic Outlook."),
            C("opt.no-copilot-word", "Copilot is off in Word."),
            C("opt.no-copilot-excel", "Copilot is off in Excel."),
            C("opt.no-copilot-onenote", "Copilot is off in OneNote."),
        }, new[] { "diagnose-network" }),

        new("browser", "Edge or Chrome", "\uE774", "browser edge chrome managed organisation collections notifications webpage link", new[]
        {
            C("browsers.edge-remove", "Edge is uninstalled. A few Windows links only open in Edge."),
            C("browsers.edge-debloat", "The sidebar, Collections and shopping are off, and Edge says it is managed by your organization."),
            C("browsers.edge-background", "Websites can't notify you while Edge is closed, and it opens a little slower."),
            C("browsers.chrome-background", "Websites can't notify you while Chrome is closed."),
            C("debloat.no-edge-ads-suggestions-news-feed", "The news and suggestions in Edge are off."),
            C("debloat.no-ai-features-google-chrome", "Chrome's AI features are off, and Chrome says it is managed by your organization."),
            C("privacy.language-list", "Websites can't see your languages, so some open in English."),
        }, new[] { "diagnose-network", "dns-flush" }),

        new("windows", "How windows look or snap", "\uE737", "animation snap window shadow font blurry ugly transparency layout minimize alt tab", new[]
        {
            C("custom.snap-window", "Windows no longer snap to the sides of the screen."),
            C("debloat.no-snap-layout-pop-up", "The layouts above the maximise button are off."),
            C("debloat.no-app-suggestions-snapping", "Windows no longer suggests what to put beside a snapped window."),
            C("cz.snap-groups-off", "Groups of snapped windows no longer show on the taskbar."),
            C("cz.snap-edge-only", "A window only snaps at the very edge."),
            C("perf.visual-effects", "Animations and shadows are off."),
            C("opt.visual-effects.best-performance", "Animations and shadows are off, and text can look rough."),
            C("opt.no-minimise-maximise-animations", "Windows open and close without motion."),
            C("opt.no-animations-inside-windows", "Motion inside windows is off."),
            C("opt.no-shadows-under-windows", "Windows have no shadow."),
            C("opt.show-only-outline-dragging-windows", "Only an outline moves while you drag a window."),
            C("opt.no-desktop-composition-effects", "Window effects are off."),
            C("cz.open-maximized", "Apps open filling the whole screen."),
        }, new[] { "restart-explorer", "fix-icons", "sfc" }, "ms-settings:display", "Display in Windows Settings"),

        new("slow", "Windows or apps open slowly", "\uE916", "slow start boot loading opening hard drive disk", new[]
        {
            C("opt.power.no-fast-startup", "Windows starts from scratch each time. On a hard drive that takes clearly longer."),
            C("essential.hibernation", "This also removes Fast Startup, so Windows starts from scratch each time."),
            C("perf.sysmain", "Apps you use often are no longer loaded ahead. On a hard drive you can feel that."),
            C("opt.no-prefetch", "Windows no longer remembers what an app needs to start."),
            C("perf.search-indexing", "Searching for files takes longer without the index."),
            C("cz.explorer-no-preload", "The first folder window opens a little slower."),
            C("browsers.edge-background", "Edge opens a little slower."),
        }, new[] { "diagnose-pc", "optimize-all", "repair-system" }),

        new("battery", "Battery, heat or fan noise", "\uE83F", "battery heat hot fan loud noise temperature drain laptop", new[]
        {
            C("gaming.ultimate-power", "The processor never rests, which uses more power."),
            C("opt.power.cpu-lowest-speed", "The processor stays at full speed when there is little to do."),
            C("opt.power.cpu-cores-awake", "This keeps processor cores awake."),
            C("opt.power.cpu-boost", "The processor speeds up sooner and further."),
            C("opt.power.cpu-speed-or-saving", "This makes the processor choose speed over saving power."),
            C("opt.power.fans-first", "Fans speed up before the processor slows down."),
            C("perf.no-intel-power-throttling", "Background apps no longer run in the power-saving mode."),
            C("opt.power.pcie-link-awake", "Graphics cards and SSDs no longer save power on their link."),
            C("opt.power.usb-ports-awake", "USB devices no longer rest."),
            C("opt.power.screen-off", "This sets when the screen turns off."),
        }, new[] { "battery-report", "repair-tweaks" }, "ms-settings:powersleep", "Power in Windows Settings"),
    };
}
