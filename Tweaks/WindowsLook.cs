using Microsoft.Win32;
using TrapShack.Core;

namespace TrapShack.Tweaks;

// How Windows looks and feels: visual effects, Start, the taskbar and File Explorer. A switch that is off means the value a
// clean Windows installation has; on means the change its title describes.
public static partial class Catalog
{
    /// <summary>Windows 11 took the hover delay out of its taskbar with version 24H2.</summary>
    static Verdict HoverDelay(SystemInfo pc, Verdict ok) =>
        pc.Is24H2OrNewer ? Verdict.No("Windows 11 no longer uses this setting since version 24H2.") : ok;

    static IEnumerable<Tweak> WindowsLook()
    {
        yield return Mk("opt.get-updates-other-microsoft-products", Category.Updates, "Update behaviour",
            "Get updates for other Microsoft products",
            "Office and other Microsoft software update together with Windows.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"Software\Microsoft\WindowsUpdate\UX\Settings", @"AllowMUUpdateService", 1, RegistryValueKind.DWord, 0)),
            detail: "Office and other Microsoft software update together with Windows. Without it, Office waits for its own updater.");

        yield return Mk("opt.hide-all-windows-update-notifications", Category.Updates, "Update behaviour",
            "Hide all Windows Update notifications",
            "No pop-ups about available updates or update progress, including restart warnings.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", @"SetUpdateNotificationLevel", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", @"SetUpdateNotificationLevel", 1, RegistryValueKind.DWord, null),
              // the policy is two values: the one above turns it on, this one says how much to hide (2 = restart warnings too)
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", @"UpdateNotificationLevel", 2, RegistryValueKind.DWord, null)),
            detail: "No pop-ups about available updates or update progress, including restart warnings. Updates still install on their own, so a restart can come as a surprise.");

        yield return Mk("opt.tell-me-restart-needed", Category.Updates, "Update behaviour",
            "Tell me when a restart is needed for updates",
            "Shows a notification when your PC needs a restart to finish updating.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"Software\Microsoft\WindowsUpdate\UX\Settings", @"RestartNotificationsAllowed2", 1, RegistryValueKind.DWord, 0)),
            detail: "Shows a notification when your PC needs a restart to finish updating. Gives you time to save your work first.");

        yield return Mk("opt.search-whole-drive", Category.Performance, "Responsiveness",
            "Search the whole drive, not just indexed places",
            "More complete search results, but searching is much slower.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Search\Preferences", @"WholeFileSystem", 1, RegistryValueKind.DWord, 0)),
            detail: "More complete search results, but searching is much slower. Finds files in places Windows hasn't indexed. Your drive works harder during a search.");

        yield return Mk("opt.open-menus-instantly", Category.Performance, "Responsiveness",
            "Open menus instantly",
            "Removes the pause before sub-menus open (400 ms by default).",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"MenuShowDelay", @"0", RegistryValueKind.String, @"400")),
            detail: "Removes the pause before sub-menus open (400 ms by default). You notice it most in right-click menus with arrows.");

        yield return Mk("opt.no-fullscreen-optimizations", Category.Gaming, "Graphics",
            "Turn off fullscreen optimizations",
            "Can fix stutter in some older fullscreen games. Leave it off for most games.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"System\GameConfigStore", @"GameDVR_FSEBehaviorMode", 2, RegistryValueKind.DWord, 0)),
            detail: "Can fix stutter in some older fullscreen games. Leave it off for most games. Windows normally shows a fullscreen game as a borderless window, which makes Alt+Tab quick. Try this only if one game stutters.");

        yield return Mk("opt.no-desktop-composition-effects", Category.Gaming, "Graphics",
            "Turn off desktop composition effects",
            "Only for very old hardware: removes window effects for a tiny speed-up.",
            s => s.IsWindows11 ? Verdict.No("Windows 11 no longer uses this setting.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\DWM", @"CompositionPolicy", 0, RegistryValueKind.DWord, null)),
            detail: "Only for very old hardware: removes window effects for a tiny speed-up. Current versions of Windows always draw the desktop this way, so expect little or no change.");

        yield return Mk("opt.no-network-throttling-media", Category.Performance, "Network",
            "Turn off network throttling for media",
            "Removes Windows' packet limit while media plays. The default is better for most connections.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", @"NetworkThrottlingIndex", -1, RegistryValueKind.DWord, 10)),
            detail: "Removes Windows' packet limit while media plays. The default is better for most connections. Windows holds back other network traffic a little while sound or video plays, so playback stays smooth. Games rarely gain from removing that, and it can add latency.");

        yield return Choice("Visual effects", "Let Windows choose (default)", Mk("opt.visual-effects.let-windows-choose", Category.Performance, "Visual effects",
            "Visual effects: Let Windows choose (default)",
            "Which visual effects set Windows uses. Custom keeps the effects you choose below.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", @"VisualFXSetting", 0, RegistryValueKind.DWord, 0)),
            detail: "Which visual effects set Windows uses. Custom keeps the effects you choose below. This is the same list as Performance Options in Windows' advanced system settings.", restart: true));

        yield return Choice("Visual effects", "Best appearance", Mk("opt.visual-effects.best-appearance", Category.Performance, "Visual effects",
            "Visual effects: Best appearance",
            "Which visual effects set Windows uses. Custom keeps the effects you choose below.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", @"VisualFXSetting", 1, RegistryValueKind.DWord, 0)),
            detail: "Which visual effects set Windows uses. Custom keeps the effects you choose below. This is the same list as Performance Options in Windows' advanced system settings.", restart: true));

        yield return Choice("Visual effects", "Best performance", Mk("opt.visual-effects.best-performance", Category.Performance, "Visual effects",
            "Visual effects: Best performance",
            "Which visual effects set Windows uses. Custom keeps the effects you choose below.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", @"VisualFXSetting", 2, RegistryValueKind.DWord, 0)),
            detail: "Which visual effects set Windows uses. Custom keeps the effects you choose below. This is the same list as Performance Options in Windows' advanced system settings.", restart: true));

        yield return Choice("Visual effects", "Custom", Mk("opt.visual-effects.custom", Category.Performance, "Visual effects",
            "Visual effects: Custom",
            "Which visual effects set Windows uses. Custom keeps the effects you choose below.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", @"VisualFXSetting", 3, RegistryValueKind.DWord, 0)),
            detail: "Which visual effects set Windows uses. Custom keeps the effects you choose below. This is the same list as Performance Options in Windows' advanced system settings.", restart: true));

        yield return Mk("opt.no-animations-inside-windows", Category.Performance, "Visual effects",
            "Turn off animations inside windows",
            "Buttons and controls appear without animating.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 4, 0x02, false, true)),
            detail: "Buttons and controls appear without animating. This covers buttons, check boxes and lists in ordinary programs.");

        yield return Mk("opt.no-minimise-maximise-animations", Category.Performance, "Visual effects",
            "Turn off minimise and maximise animations",
            "Windows open, close and minimise instantly.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Control Panel\Desktop\WindowMetrics", @"MinAnimate", @"0", RegistryValueKind.String, @"1")),
            detail: "Windows open, close and minimise instantly. You see it each time a window shrinks to the taskbar or fills the screen.");

        yield return Mk("opt.no-taskbar-animations", Category.Performance, "Visual effects",
            "Turn off taskbar animations",
            "Taskbar buttons appear and change without animating.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarAnimations", 0, RegistryValueKind.DWord, 1)),
            detail: "Taskbar buttons appear and change without animating. Includes the way buttons slide aside when a program opens or closes.", restart: true);

        yield return Mk("opt.no-desktop-peek", Category.Performance, "Visual effects",
            "Turn off Peek",
            "Hovering the Show desktop corner no longer previews the desktop.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\DWM", @"EnableAeroPeek", 0, RegistryValueKind.DWord, 1)),
            detail: "Hovering the Show desktop corner no longer previews the desktop. Clicking that corner still minimises everything.", restart: true);

        yield return Mk("opt.no-menu-fade-slide", Category.Performance, "Visual effects",
            "Turn off menu fade and slide",
            "Menus appear instantly.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 0, 0x02, false, true)),
            detail: "Menus appear instantly. Applies to the classic menus most desktop programs use.");

        yield return Mk("opt.no-tooltip-fade-slide", Category.Performance, "Visual effects",
            "Turn off tooltip fade and slide",
            "Tooltips appear instantly.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 1, 0x08, false, true)),
            detail: "Tooltips appear instantly. Tooltips are the small explanations beside the pointer.");

        yield return Mk("opt.no-fading-menu-items-click", Category.Performance, "Visual effects",
            "Turn off fading menu items after a click",
            "Menus close straight away after you click.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 1, 0x04, false, true)),
            detail: "Menus close straight away after you click. Normally the item you picked lingers for a moment.");

        yield return Mk("opt.keep-taskbar-thumbnail-previews-saved", Category.Performance, "Visual effects",
            "Keep taskbar thumbnail previews saved",
            "Saves window previews so they show faster when you hover the taskbar.",
            s => s.IsWindows11 ? Verdict.No("Windows 11 no longer uses this setting.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\DWM", @"AlwaysHibernateThumbnails", 1, RegistryValueKind.DWord, 0)),
            detail: "Saves window previews so they show faster when you hover the taskbar. Uses a little drive space.", restart: true);

        yield return Mk("opt.no-mouse-pointer-shadow", Category.Performance, "Visual effects",
            "Turn off the mouse pointer shadow",
            "No shadow under the cursor.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 1, 0x20, false, true)),
            detail: "No shadow under the cursor. The pointer can look sharper this way on a white page.");

        yield return Mk("opt.no-shadows-under-windows", Category.Performance, "Visual effects",
            "Turn off shadows under windows",
            "Windows are drawn without drop shadows.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 2, 0x04, false, true)),
            detail: "Windows are drawn without drop shadows. Overlapping windows are harder to tell apart without them.");

        yield return Mk("opt.show-icons-instead-thumbnails", Category.Performance, "Visual effects",
            "Show icons instead of thumbnails",
            "Files show their type icon instead of a picture preview.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"IconsOnly", 1, RegistryValueKind.DWord, 0)),
            detail: "Files show their type icon instead of a picture preview. Quicker on a slow PC, but photos all look alike.", restart: true);

        yield return Mk("opt.no-see-through-selection-box", Category.Performance, "Visual effects",
            "Turn off the see-through selection box",
            "Dragging to select shows a plain outline.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ListviewAlphaSelect", 0, RegistryValueKind.DWord, 1)),
            detail: "Dragging to select shows a plain outline. The blue filled rectangle on the desktop and in folders becomes a dotted one.", restart: true);

        yield return Mk("opt.show-only-outline-dragging-windows", Category.Performance, "Visual effects",
            "Show only an outline while dragging windows",
            "Windows don't redraw their contents while you move them.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"DragFullWindows", @"0", RegistryValueKind.String, @"1")),
            detail: "Windows don't redraw their contents while you move them. The contents appear again when you let go.");

        yield return Mk("opt.no-drop-down-list-animation", Category.Performance, "Visual effects",
            "Turn off drop-down list animation",
            "Drop-down lists open instantly.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 0, 0x04, false, true)),
            detail: "Drop-down lists open instantly. These are the lists that unfold from a box with an arrow.");

        yield return Mk("opt.no-smooth-scrolling-lists", Category.Performance, "Visual effects",
            "Turn off smooth scrolling in lists",
            "Lists jump straight to the new position.",
            s => Verdict.Rec(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Control Panel\Desktop", @"UserPreferencesMask", 0, 0x08, false, true)),
            detail: "Lists jump straight to the new position. Web pages and most modern apps scroll the way they did.");

        yield return Mk("opt.no-drop-shadows-desktop-icon-labels", Category.Performance, "Visual effects",
            "Turn off drop shadows on desktop icon labels",
            "Icon names on the desktop are drawn without a shadow.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ListviewShadow", 0, RegistryValueKind.DWord, 1)),
            detail: "Icon names on the desktop are drawn without a shadow. Names can be hard to read on a bright wallpaper.", restart: true);

        yield return Mk("opt.no-high-contrast-shortcut", Category.Customize, "Accessibility shortcuts",
            "Turn off the High Contrast shortcut (Left Alt+Left Shift+Print Screen)",
            "Stops that key combination switching High Contrast on by accident.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Control Panel\Accessibility\HighContrast", @"Flags", @"4194", RegistryValueKind.String, @"126")),
            detail: "Stops that key combination switching High Contrast on by accident. You can still turn a contrast theme on in Settings under Accessibility.");

        yield return Mk("opt.developer-mode-on", Category.Privacy, "Security",
            "Turn on Developer Mode",
            "Lets apps be installed from any source, including loose files.",
            s => Verdict.Warn("Lets apps install from any source, including unsigned files. Only for app developers."),
            L(new RegistryAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\AppModelUnlock", @"AllowDevelopmentWithoutDevLicense", 1, RegistryValueKind.DWord, 0)),
            detail: "Lets apps be installed from any source, including loose files. Made for people who write apps. Only install files you trust.");

        yield return Mk("opt.block-all-apps-using-camera", Category.Privacy, "App permissions",
            "Block all apps from using the camera",
            "No app can use your camera until you switch this off again.",
            s => Verdict.Warn("Video calls and webcam apps stop working until you switch this off."),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\webcam", @"Value", @"Deny", RegistryValueKind.String, @"Allow")),
            detail: "No app can use your camera until you switch this off again. Video calls show no picture of you.");

        yield return Mk("opt.block-all-apps-using-microphone", Category.Privacy, "App permissions",
            "Block all apps from using the microphone",
            "No app can use your microphone, including Discord and games, until you switch this off.",
            s => Verdict.Warn("Voice chat in Discord and games stops working until you switch this off."),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone", @"Value", @"Deny", RegistryValueKind.String, @"Allow")),
            detail: "No app can use your microphone, including Discord and games, until you switch this off. Voice chat, dictation and recording go silent too.");

        yield return Mk("opt.no-location-request-notices", Category.Customize, "Notifications",
            "Don't notify when apps ask for your location",
            "Apps can no longer pop up a location request notification.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", @"ShowGlobalPrompts", 0, RegistryValueKind.DWord, 1)),
            detail: "Apps can no longer pop up a location request notification. Your location choices in Settings stay the same.");

        yield return Mk("opt.no-windows-security-notifications", Category.Customize, "Notifications",
            "Turn off Windows Security notifications",
            "No notifications about threats, scans or protection status.",
            s => Verdict.Warn("You would no longer hear about threats Windows Security finds."),
            L(new RegistryAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows Defender Security Center\Notifications", @"DisableNotifications", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows Defender Security Center\Notifications", @"DisableNotifications", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.LocalMachine, @"Software\Policies\Microsoft\Windows Defender Security Center\Notifications", @"DisableNotifications", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows Defender Security Center\Notifications", @"DisableEnhancedNotifications", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.LocalMachine, @"Software\Policies\Microsoft\Windows Defender Security Center\Notifications", @"DisableEnhancedNotifications", 1, RegistryValueKind.DWord, 0)),
            detail: "No notifications about threats, scans or protection status. Protection itself keeps running. Open Windows Security to see what it found.");

        yield return Mk("opt.no-security-maintenance-notifications", Category.Customize, "Notifications",
            "Turn off Security and Maintenance notifications",
            "No notifications from Security and Maintenance.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.SecurityAndMaintenance", @"Enabled", 0, RegistryValueKind.DWord, 1)),
            detail: "No notifications from Security and Maintenance. This is the Control Panel page that warns about backups, the firewall and similar things.");

        yield return Choice("Start layout", "Default", Mk("cz.start-layout.default", Category.Customize, "Start menu",
            "Start layout: Default",
            "More pinned apps or more recommendations in Start.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : s.Build < 22000 ? Verdict.No("Needs a newer version of Windows.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"Start_Layout", 0, RegistryValueKind.DWord, 0)),
            detail: "More pinned apps or more recommendations in Start. Same choice as Settings > Personalization > Start."));

        yield return Choice("Start layout", "More pins", Mk("cz.start-layout.more-pins", Category.Customize, "Start menu",
            "Start layout: More pins",
            "More pinned apps or more recommendations in Start.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : s.Build < 22000 ? Verdict.No("Needs a newer version of Windows.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"Start_Layout", 1, RegistryValueKind.DWord, 0)),
            detail: "More pinned apps or more recommendations in Start. Same choice as Settings > Personalization > Start."));

        yield return Choice("Start layout", "More recommendations", Mk("cz.start-layout.more-recommendations", Category.Customize, "Start menu",
            "Start layout: More recommendations",
            "More pinned apps or more recommendations in Start.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : s.Build < 22000 ? Verdict.No("Needs a newer version of Windows.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"Start_Layout", 2, RegistryValueKind.DWord, 0)),
            detail: "More pinned apps or more recommendations in Start. Same choice as Settings > Personalization > Start."));

        yield return Mk("cz.hide-recently-added-apps-start", Category.Customize, "Start menu",
            "Hide recently added apps in Start",
            "New installs no longer appear at the top of All apps.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", @"ShowRecentList", 0, RegistryValueKind.DWord, 1)),
            detail: "New installs no longer appear at the top of All apps. You still find them in the alphabetical list.");

        yield return Mk("cz.hide-most-used-apps-start", Category.Customize, "Start menu",
            "Hide most used apps in Start",
            "Your most launched apps no longer appear at the top of All apps.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", @"ShowFrequentList", 0, RegistryValueKind.DWord, 0)),
            detail: "Your most launched apps no longer appear at the top of All apps. Windows no longer has to count what you open for this list.");

        yield return Mk("cz.hide-recent-files-start", Category.Customize, "Start menu",
            "Hide recent files in Start",
            "Recently opened files no longer appear in Start's Recommended section.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"Start_TrackDocs", 0, RegistryValueKind.DWord, 1),
              // newer versions of Windows have a switch of their own for it
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Start", @"ShowSuggestedFiles", 0, RegistryValueKind.DWord, null, applicable: HasNewStartSwitches)),
            detail: "Recently opened files no longer appear in Start's Recommended section. Handy when others can see your screen. Jump lists and Quick Access can lose their recent files too.");

        yield return Choice("Shortcut names", "Add \" - Shortcut\" (default)", Mk("cz.shortcut-names.add-shortcut", Category.Customize, "Desktop",
            "Shortcut names: Add \" - Shortcut\" (default)",
            "Whether new shortcuts get \" - Shortcut\" added to their name.",
            s => Verdict.Opt(),
            L(new RegistryDeleteAction(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", @"link", RegistryValueKind.Binary, null)),
            detail: "Whether new shortcuts get \" - Shortcut\" added to their name. Shortcuts you already have keep their names.", restart: true));

        yield return Choice("Shortcut names", "Plain name", Mk("cz.shortcut-names.plain-name", Category.Customize, "Desktop",
            "Shortcut names: Plain name",
            "Whether new shortcuts get \" - Shortcut\" added to their name.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", @"link", new byte[] { 0x00, 0x00, 0x00, 0x00 }, RegistryValueKind.Binary, null)),
            detail: "Whether new shortcuts get \" - Shortcut\" added to their name. Shortcuts you already have keep their names.", restart: true));

        yield return Mk("cz.this-pc-on-desktop", Category.Customize, "Desktop",
            "Show This PC on the desktop",
            "Adds the This PC icon to the desktop.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", @"{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\ClassicStartMenu", @"{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0, RegistryValueKind.DWord, 1)),
            detail: "Adds the This PC icon to the desktop. A quick way to your drives.", restart: true);

        yield return Mk("cz.hide-recycle-bin-desktop", Category.Customize, "Desktop",
            "Hide the Recycle Bin from the desktop",
            "Removes the Recycle Bin icon from the desktop.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", @"{645FF040-5081-101B-9F08-00AA002F954E}", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\ClassicStartMenu", @"{645FF040-5081-101B-9F08-00AA002F954E}", 1, RegistryValueKind.DWord, 0)),
            detail: "Removes the Recycle Bin icon from the desktop. Deleted files still go there. Bring the icon back to empty it.", restart: true);

        yield return Mk("cz.show-user-folder-desktop", Category.Customize, "Desktop",
            "Show your user folder on the desktop",
            "Adds your profile folder icon to the desktop.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", @"{59031A47-3F72-44A7-89C5-5595FE6B30EE}", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\ClassicStartMenu", @"{59031A47-3F72-44A7-89C5-5595FE6B30EE}", 0, RegistryValueKind.DWord, 1)),
            detail: "Adds your profile folder icon to the desktop. It opens the folder that holds Documents, Downloads and the rest.", restart: true);

        yield return Mk("cz.show-control-panel-desktop", Category.Customize, "Desktop",
            "Show Control Panel on the desktop",
            "Adds the Control Panel icon to the desktop.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", @"{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\ClassicStartMenu", @"{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", 0, RegistryValueKind.DWord, 1)),
            detail: "Adds the Control Panel icon to the desktop. For the older settings that haven't moved to the Settings app.", restart: true);

        yield return Mk("cz.show-network-desktop", Category.Customize, "Desktop",
            "Show Network on the desktop",
            "Adds the Network icon to the desktop.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", @"{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\ClassicStartMenu", @"{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}", 0, RegistryValueKind.DWord, 1)),
            detail: "Adds the Network icon to the desktop. It opens the list of other PCs and devices on your network.", restart: true);

        yield return Mk("cz.remove-open-terminal-right-click-menu", Category.Customize, "Context menu",
            "Remove \"Open in Terminal\" from the right-click menu",
            "Hides Windows Terminal from the folder right-click menu.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked", @"{9F156763-7844-4DC4-B2B1-901F640F5155}", @"", RegistryValueKind.String, null)),
            detail: "Hides Windows Terminal from the folder right-click menu. You can still open Terminal from Start.");

        yield return Mk("cz.no-dynamic-lighting", Category.Customize, "Devices",
            "Turn off Dynamic Lighting",
            "Windows stops controlling the RGB lighting on your devices, so your own lighting software is in charge.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Lighting", @"AmbientLightingEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Windows stops controlling the RGB lighting on your devices, so your own lighting software is in charge. Useful when Windows and a program such as OpenRGB or iCUE fight over the same lights.");

        yield return Mk("cz.stop-foreground-apps-controlling-lighting", Category.Customize, "Devices",
            "Stop foreground apps controlling lighting",
            "Apps in front no longer take over your RGB lighting.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Lighting", @"ControlledByForegroundApp", 0, RegistryValueKind.DWord, 1)),
            detail: "Apps in front no longer take over your RGB lighting. Otherwise the program you are using may change the colours while it is in front.");

        yield return Mk("cz.stop-windows-changing-default-printer", Category.Customize, "Devices",
            "Stop Windows changing your default printer",
            "Your default printer stays the one you picked.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows NT\CurrentVersion\Windows", @"LegacyDefaultPrinterMode", 1, RegistryValueKind.DWord, 0)),
            detail: "Your default printer stays the one you picked. Otherwise Windows switches to whichever printer you used last at this place.");

        yield return Choice("Opening folders", "Same window (default)", Mk("cz.opening-folders.same-window", Category.Customize, "File Explorer",
            "Opening folders: Same window (default)",
            "Whether a folder opens in the same window or a new one.",
            s => Verdict.Opt(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState", @"Settings", 4, 0x20, false, false)),
            detail: "Whether a folder opens in the same window or a new one. A separate window for every folder fills the taskbar quickly.", restart: true));

        yield return Choice("Opening folders", "New window each time", Mk("cz.opening-folders.new-window-each-time", Category.Customize, "File Explorer",
            "Opening folders: New window each time",
            "Whether a folder opens in the same window or a new one.",
            s => Verdict.Opt(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState", @"Settings", 4, 0x20, true, false)),
            detail: "Whether a folder opens in the same window or a new one. A separate window for every folder fills the taskbar quickly.", restart: true));

        yield return Choice("Opening items", "Double-click (default)", Mk("cz.opening-items.double-click-default", Category.Customize, "File Explorer",
            "Opening items: Double-click (default)",
            "Double-click or single-click to open files and folders.",
            s => Verdict.Opt(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShellState", 4, 0x20, true, false),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"IconUnderline", 3, RegistryValueKind.DWord, 3)),
            detail: "Double-click or single-click to open files and folders. With a single click, you select an item by resting the pointer on it.", restart: true));

        yield return Choice("Opening items", "Single-click, always underlined", Mk("cz.opening-items.single-click-always-underlined", Category.Customize, "File Explorer",
            "Opening items: Single-click, always underlined",
            "Double-click or single-click to open files and folders.",
            s => Verdict.Opt(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShellState", 4, 0x20, false, false),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"IconUnderline", 3, RegistryValueKind.DWord, 3)),
            detail: "Double-click or single-click to open files and folders. With a single click, you select an item by resting the pointer on it.", restart: true));

        yield return Choice("Opening items", "Single-click, underlined on hover", Mk("cz.opening-items.single-click-underlined-hover", Category.Customize, "File Explorer",
            "Opening items: Single-click, underlined on hover",
            "Double-click or single-click to open files and folders.",
            s => Verdict.Opt(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShellState", 4, 0x20, false, false),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"IconUnderline", 2, RegistryValueKind.DWord, 3)),
            detail: "Double-click or single-click to open files and folders. With a single click, you select an item by resting the pointer on it.", restart: true));

        yield return Mk("cz.hide-recent-files-file-explorer", Category.Customize, "File Explorer",
            "Hide recent files in File Explorer",
            "Quick Access stops listing recently used files.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShowRecent", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShowRecommendations", 0, RegistryValueKind.DWord, 1)),
            detail: "Quick Access stops listing recently used files. The files themselves aren't touched.");

        yield return Mk("cz.hide-frequent-folders-file-explorer", Category.Customize, "File Explorer",
            "Hide frequent folders in File Explorer",
            "Quick Access stops listing your most used folders.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShowFrequent", 0, RegistryValueKind.DWord, 1)),
            detail: "Quick Access stops listing your most used folders. Folders you pinned yourself stay.");

        yield return Mk("cz.hide-office-com-files-file-explorer", Category.Customize, "File Explorer",
            "Hide Office.com files in File Explorer",
            "Quick Access stops showing cloud files from your Office account.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShowCloudFilesInQuickAccess", 0, RegistryValueKind.DWord, null)),
            detail: "Quick Access stops showing cloud files from your Office account. They stay available in Office and OneDrive.");

        yield return Mk("cz.always-show-icons-never-thumbnails", Category.Customize, "File Explorer",
            "Always show icons, never thumbnails",
            "File Explorer shows type icons instead of picture previews.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"IconsOnly", 1, RegistryValueKind.DWord, 0)),
            detail: "File Explorer shows type icons instead of picture previews. Folders full of photos open faster, but you can't see what is in them.");

        yield return Mk("cz.always-show-menus", Category.Customize, "File Explorer",
            "Always show menus",
            "Shows the File / Edit menu bar in windows that have one.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"AlwaysShowMenus", 1, RegistryValueKind.DWord, 0)),
            detail: "Shows the File / Edit menu bar in windows that have one. Without it, pressing Alt brings the bar up for a moment.");

        yield return Mk("cz.use-compact-view-file-explorer", Category.Customize, "File Explorer",
            "Use compact view in File Explorer",
            "Less space between files and folders, so more fit on screen.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"UseCompactMode", 1, RegistryValueKind.DWord, 0)),
            detail: "Less space between files and folders, so more fit on screen. Good for a mouse. Touch screens are easier with the wider rows.");

        yield return Mk("cz.show-file-icon-thumbnails", Category.Customize, "File Explorer",
            "Show the file icon on thumbnails",
            "A small type icon in the corner of each picture preview.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowTypeOverlay", 1, RegistryValueKind.DWord, 1)),
            detail: "A small type icon in the corner of each picture preview. So you can tell a video from a photo at a glance.");

        yield return Choice("Icon cache size", "Windows default", Mk("cz.icon-cache-size.windows-default", Category.Customize, "File Explorer",
            "Icon cache size: Windows default",
            "How many icons File Explorer keeps ready, so big folders load faster.",
            s => Verdict.Opt(),
            L(new RegistryDeleteAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", @"Max Cached Icons", RegistryValueKind.String, null)),
            detail: "How many icons File Explorer keeps ready, so big folders load faster. Windows keeps about 500 by default. More only helps in folders with a great many different icons.", restart: true));

        yield return Choice("Icon cache size", "Large (4,096 icons)", Mk("cz.icon-cache-size.large-4-096-icons", Category.Customize, "File Explorer",
            "Icon cache size: Large (4,096 icons)",
            "How many icons File Explorer keeps ready, so big folders load faster.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", @"Max Cached Icons", @"4096", RegistryValueKind.String, null)),
            detail: "How many icons File Explorer keeps ready, so big folders load faster. Windows keeps about 500 by default. More only helps in folders with a great many different icons.", restart: true));

        yield return Choice("Icon cache size", "Very large (8,192 icons)", Mk("cz.icon-cache-size.very-large", Category.Customize, "File Explorer",
            "Icon cache size: Very large (8,192 icons)",
            "How many icons File Explorer keeps ready, so big folders load faster.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", @"Max Cached Icons", @"8192", RegistryValueKind.String, null)),
            detail: "How many icons File Explorer keeps ready, so big folders load faster. Windows keeps about 500 by default. More only helps in folders with a great many different icons.", restart: true));

        yield return Mk("cz.keep-thumbnail-cache", Category.Customize, "File Explorer",
            "Keep the thumbnail cache",
            "Windows maintenance stops deleting cached thumbnails, so folders don't rebuild them.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Thumbnail Cache", @"Autorun", 0, RegistryValueKind.DWord, 3),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\Thumbnail Cache", @"Autorun", 0, RegistryValueKind.DWord, 3)),
            detail: "Windows maintenance stops deleting cached thumbnails, so folders don't rebuild them. The saved pictures can grow to a few hundred MB over time.");

        yield return Mk("cz.hide-folder-size-folder-tooltips", Category.Customize, "File Explorer",
            "Hide folder size in folder tooltips",
            "Hovering a folder no longer shows its size and file count.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"FolderContentsInfoTip", 0, RegistryValueKind.DWord, null)),
            detail: "Hovering a folder no longer shows its size and file count. Adding it up can take a moment for big folders.");

        yield return Choice("Folder path in the title bar", "Full path", Mk("cz.full-path-in-title-bar", Category.Customize, "File Explorer",
            "Folder path in the title bar: Full path",
            "How Explorer windows name the folder they show.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState", @"FullPath", 1, RegistryValueKind.DWord, 0)),
            detail: "The full path is the whole way to a folder, not just its name. On Windows 11 you see it on the tab and when you hover the taskbar button. Windows shows only the name."));

        yield return Choice("Folder path in the title bar", "Folder name only (default)", Mk("cz.folder-name-in-title-bar", Category.Customize, "File Explorer",
            "Folder path in the title bar: Folder name only (default)",
            "How Explorer windows name the folder they show.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\CabinetState", @"FullPath", 0, RegistryValueKind.DWord, 0)),
            detail: "The full path is the whole way to a folder, not just its name. On Windows 11 you see it on the tab and when you hover the taskbar button. Windows shows only the name."));

        yield return Mk("cz.show-empty-drives", Category.Customize, "File Explorer",
            "Show empty drives",
            "Card readers and disc drives with nothing in them stay visible.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"HideDrivesWithNoMedia", 0, RegistryValueKind.DWord, null)),
            detail: "Card readers and disc drives with nothing in them stay visible. It explains why a drive letter you expect is missing.");

        yield return Mk("cz.show-lnk-extension-shortcuts", Category.Customize, "File Explorer",
            "Show the .lnk extension on shortcuts",
            "Makes shortcuts disguised as folders or documents easy to spot (with file extensions shown).",
            s => Verdict.Opt(),
            L(new RegistryDeleteAction(RegistryHive.ClassesRoot, @"lnkfile", @"NeverShowExt", RegistryValueKind.String, @"")),
            detail: "Makes shortcuts disguised as folders or documents easy to spot (with file extensions shown). A file called \"Invoice\" that ends in .lnk starts something instead of opening a document. Names in Start can keep the ending after you switch this off.", restart: true);

        yield return Mk("cz.ask-before-merging-folders-same-name", Category.Customize, "File Explorer",
            "Ask before merging folders with the same name",
            "Copying a folder onto one with the same name asks first instead of merging straight away.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"HideMergeConflicts", 0, RegistryValueKind.DWord, null)),
            detail: "Copying a folder onto one with the same name asks first instead of merging straight away. Files with the same name always get their own question.");

        yield return Mk("cz.show-protected-windows-system-files", Category.Customize, "File Explorer",
            "Show protected Windows system files",
            "Shows files Windows hides to protect itself. Don't delete them.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowSuperHidden", 1, RegistryValueKind.DWord, 0)),
            detail: "Shows files Windows hides to protect itself. Don't delete them. Things like desktop.ini and pagefile.sys show up in your folders.");

        yield return Mk("cz.open-folder-windows-separate-process", Category.Customize, "File Explorer",
            "Open folder windows in a separate process",
            "One crashed Explorer window can't close the others.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"SeparateProcess", 1, RegistryValueKind.DWord, 0)),
            detail: "One crashed Explorer window can't close the others. Each window needs some memory of its own.");

        yield return Mk("cz.reopen-folders-at-sign-in", Category.Customize, "File Explorer",
            "Reopen folder windows when you sign in",
            "Explorer windows open at shutdown come back.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"PersistBrowsers", 1, RegistryValueKind.DWord, 0)),
            detail: "Explorer windows open at shutdown come back. Only folders come back, not the programs you had open.");

        yield return Mk("cz.hide-drive-letters", Category.Customize, "File Explorer",
            "Hide drive letters",
            "Drives show their names without C:, D: and so on.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"ShowDriveLettersFirst", 2, RegistryValueKind.DWord, null)),
            detail: "Drives show their names without C:, D: and so on. The letters still work when you type them.");

        yield return Choice("Encrypted and compressed files", "In colour", Mk("cz.colour-for-encrypted-files", Category.Customize, "File Explorer",
            "Encrypted and compressed files: In colour",
            "The colour of their names in File Explorer.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowEncryptCompressedColor", 1)),
            detail: "In colour, encrypted files have green names and compressed ones blue. The files themselves don't change. Windows shows both in the normal colour."));

        yield return Choice("Encrypted and compressed files", "Normal colour (default)", Mk("cz.no-colour-for-encrypted-files", Category.Customize, "File Explorer",
            "Encrypted and compressed files: Normal colour (default)",
            "The colour of their names in File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowEncryptCompressedColor", 0)),
            detail: "In colour, encrypted files have green names and compressed ones blue. The files themselves don't change. Windows shows both in the normal colour."));

        yield return Mk("cz.no-pop-up-descriptions", Category.Customize, "File Explorer",
            "Turn off pop-up descriptions",
            "Hovering files and folders no longer shows a details tooltip.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowInfoTip", 0, RegistryValueKind.DWord, 1)),
            detail: "Hovering files and folders no longer shows a details tooltip. Size, type and date remain visible in the Details view.");

        yield return Mk("cz.no-file-previews-preview-pane", Category.Customize, "File Explorer",
            "Turn off file previews in the preview pane",
            "The preview pane stops opening file contents.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowPreviewHandlers", 0, RegistryValueKind.DWord, null)),
            detail: "The preview pane stops opening file contents. Helps when one broken file keeps crashing the folder window.");

        yield return Mk("cz.hide-status-bar-file-explorer", Category.Customize, "File Explorer",
            "Hide the status bar in File Explorer",
            "Removes the item count and size bar at the bottom.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ShowStatusBar", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes the item count and size bar at the bottom. You lose the two small buttons that switch between views as well.");

        yield return Mk("cz.use-check-boxes-select-files", Category.Customize, "File Explorer",
            "Use check boxes to select files",
            "Adds tick boxes for selecting several items.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"AutoCheckSelect", 1, RegistryValueKind.DWord, 0)),
            detail: "Adds tick boxes for selecting several items. Easier than holding Ctrl, above all on a touch screen.");

        yield return Mk("cz.use-advanced-sharing-settings", Category.Customize, "File Explorer",
            "Use advanced sharing settings",
            "Sharing opens the full permissions dialog instead of the simple wizard.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"SharingWizardOn", 0, RegistryValueKind.DWord, null)),
            detail: "Sharing opens the full permissions dialog instead of the simple wizard. You then set exactly who may read or change a folder.");

        yield return Choice("Typing in a folder", "Jump to the matching item (default)", Mk("cz.typing-folder.jump-matching-item", Category.Customize, "File Explorer",
            "Typing in a folder: Jump to the matching item (default)",
            "What happens when you start typing in a File Explorer folder.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TypeAhead", 0, RegistryValueKind.DWord, 0)),
            detail: "What happens when you start typing in a File Explorer folder. The first option is quickest when you know how the name begins."));

        yield return Choice("Typing in a folder", "Type into the search box", Mk("cz.typing-folder.type-into-search-box", Category.Customize, "File Explorer",
            "Typing in a folder: Type into the search box",
            "What happens when you start typing in a File Explorer folder.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TypeAhead", 1, RegistryValueKind.DWord, 0)),
            detail: "What happens when you start typing in a File Explorer folder. The first option is quickest when you know how the name begins."));

        yield return Mk("cz.no-desktop-in-this-pc", Category.Customize, "This PC folders",
            "Hide Desktop from This PC",
            "Removes the Desktop folder from This PC.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", false)),
            detail: "Removes the Desktop folder from This PC. The folder and what is in it stay where they are.", restart: true);

        yield return Mk("cz.no-documents-in-this-pc", Category.Customize, "This PC folders",
            "Hide Documents from This PC",
            "Removes the Documents folder from This PC.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{D3162B92-9365-467A-956B-92703ACA08AF}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{D3162B92-9365-467A-956B-92703ACA08AF}", false)),
            detail: "Removes the Documents folder from This PC. The folder and what is in it stay where they are.", restart: true);

        yield return Mk("cz.no-downloads-in-this-pc", Category.Customize, "This PC folders",
            "Hide Downloads from This PC",
            "Removes the Downloads folder from This PC.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{088E3905-0323-4B02-9826-5D99428E115F}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{088E3905-0323-4B02-9826-5D99428E115F}", false)),
            detail: "Removes the Downloads folder from This PC. The folder and what is in it stay where they are.", restart: true);

        yield return Mk("cz.no-music-in-this-pc", Category.Customize, "This PC folders",
            "Hide Music from This PC",
            "Removes the Music folder from This PC.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{3DFDF296-DBEC-4FB4-81D1-6A3438BCF4DE}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{3DFDF296-DBEC-4FB4-81D1-6A3438BCF4DE}", false)),
            detail: "Removes the Music folder from This PC. The folder and what is in it stay where they are.", restart: true);

        yield return Mk("cz.no-pictures-in-this-pc", Category.Customize, "This PC folders",
            "Hide Pictures from This PC",
            "Removes the Pictures folder from This PC.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{24AD3AD4-A569-4530-98E1-AB02F9417AA8}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{24AD3AD4-A569-4530-98E1-AB02F9417AA8}", false)),
            detail: "Removes the Pictures folder from This PC. The folder and what is in it stay where they are.", restart: true);

        yield return Mk("cz.no-videos-in-this-pc", Category.Customize, "This PC folders",
            "Hide Videos from This PC",
            "Removes the Videos folder from This PC.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{F86FA3AB-70D2-4FC7-9C99-FCBF05467F3A}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{F86FA3AB-70D2-4FC7-9C99-FCBF05467F3A}", false)),
            detail: "Removes the Videos folder from This PC. The folder and what is in it stay where they are.", restart: true);

        yield return Mk("cz.no-3d-objects-in-this-pc", Category.Customize, "This PC folders",
            "Hide 3D Objects from This PC",
            "Removes the 3D Objects folder.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryKeyAction(RegistryHive.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{0DB7E03F-FC29-4DC6-9020-FF41B59E513A}", false),
              new RegistryKeyAction(RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{0DB7E03F-FC29-4DC6-9020-FF41B59E513A}", false)),
            detail: "Removes the 3D Objects folder. Only Windows 10 put it there. Nothing inside is deleted.");

        yield return Mk("cz.always-show-onedrive-sync-status", Category.Customize, "Navigation pane",
            "Always show OneDrive sync status",
            "Shows cloud status icons for every file in the navigation pane.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"NavPaneShowAllCloudStates", 1, RegistryValueKind.DWord, 0)),
            detail: "Shows cloud status icons for every file in the navigation pane. A cloud means online only, a tick means it is also on this PC.");

        yield return Mk("cz.no-tree-follow", Category.Customize, "Navigation pane",
            "Don't expand to the open folder",
            "The navigation pane stops following the folder you're in.",
            s => Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"NavPaneExpandToCurrentFolder", 0)),
            detail: "The navigation pane stops following the folder you're in. The tree on the left stays the way you left it.");

        yield return Mk("cz.show-all-folders-navigation-pane", Category.Customize, "Navigation pane",
            "Show all folders in the navigation pane",
            "Shows every folder, including Control Panel and Recycle Bin.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"NavPaneShowAllFolders", 1, RegistryValueKind.DWord, 0)),
            detail: "Shows every folder, including Control Panel and Recycle Bin. Your whole user folder is listed there as well.", restart: true);

        yield return Mk("cz.hide-desktop-navigation-pane", Category.Customize, "Navigation pane",
            "Hide Desktop from the navigation pane",
            "Removes the Desktop shortcut on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}", @"HiddenByDefault", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the Desktop shortcut on the left of File Explorer. Only the link goes. Your files stay.");

        yield return Mk("cz.hide-documents-navigation-pane", Category.Customize, "Navigation pane",
            "Hide Documents from the navigation pane",
            "Removes the Documents shortcut on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{A8CDFF1C-4878-43be-B5FD-F8091C1C60D0}", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{A8CDFF1C-4878-43be-B5FD-F8091C1C60D0}", @"HiddenByDefault", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the Documents shortcut on the left of File Explorer. Only the link goes. Your files stay.");

        yield return Mk("cz.hide-downloads-navigation-pane", Category.Customize, "Navigation pane",
            "Hide Downloads from the navigation pane",
            "Removes the Downloads shortcut on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{374DE290-123F-4565-9164-39C4925E467B}", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{374DE290-123F-4565-9164-39C4925E467B}", @"HiddenByDefault", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the Downloads shortcut on the left of File Explorer. Only the link goes. Your files stay.");

        yield return Mk("cz.hide-music-navigation-pane", Category.Customize, "Navigation pane",
            "Hide Music from the navigation pane",
            "Removes the Music shortcut on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{1CF1260C-4DD0-4ebb-811F-33C572699FDE}", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{1CF1260C-4DD0-4ebb-811F-33C572699FDE}", @"HiddenByDefault", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the Music shortcut on the left of File Explorer. Only the link goes. Your files stay.");

        yield return Mk("cz.hide-pictures-navigation-pane", Category.Customize, "Navigation pane",
            "Hide Pictures from the navigation pane",
            "Removes the Pictures shortcut on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{3ADD1653-EB32-4cb0-BBD7-DFA0ABB5ACCA}", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{3ADD1653-EB32-4cb0-BBD7-DFA0ABB5ACCA}", @"HiddenByDefault", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the Pictures shortcut on the left of File Explorer. Only the link goes. Your files stay.");

        yield return Mk("cz.hide-videos-navigation-pane", Category.Customize, "Navigation pane",
            "Hide Videos from the navigation pane",
            "Removes the Videos shortcut on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{A0953C92-50DC-43bf-BE83-3742FED03C9C}", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{A0953C92-50DC-43bf-BE83-3742FED03C9C}", @"HiddenByDefault", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the Videos shortcut on the left of File Explorer. Only the link goes. Your files stay.");

        yield return Mk("cz.show-libraries-navigation-pane", Category.Customize, "Navigation pane",
            "Show Libraries in the navigation pane",
            "Pins Libraries on the left of File Explorer.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Classes\CLSID\{031E4825-7B94-4dc3-B131-E946B44C8DD5}", @"System.IsPinnedToNameSpaceTree", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\NonEnum", @"{031E4825-7B94-4dc3-B131-E946B44C8DD5}", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\{031E4825-7B94-4dc3-B131-E946B44C8DD5}", @"HiddenByDefault", 0, RegistryValueKind.DWord, 1)),
            detail: "Pins Libraries on the left of File Explorer. You won't see a difference while the navigation pane lists all folders, because Libraries are in there already.", restart: true);

        yield return Mk("cz.auto-sign-in-option", Category.Customize, "Network",
            "Show the automatic sign-in option in User Accounts",
            "Brings back the \"Users must enter a user name and password\" tick box in netplwiz.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\PasswordLess\Device", @"DevicePasswordLessBuildVersion", 0, RegistryValueKind.DWord, 2)),
            detail: "Brings back the \"Users must enter a user name and password\" tick box in netplwiz. Untick that box to start Windows without typing a password. Anyone who turns on the PC then gets in.");

        yield return Mk("cz.no-auto-play", Category.Customize, "Devices",
            "Turn off AutoPlay",
            "Nothing opens or runs by itself when you plug in a USB drive, disc or SD card.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", @"DisableAutoplay", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", @"NoDriveTypeAutoRun", 255, RegistryValueKind.DWord, null)),
            detail: "Nothing opens or runs by itself when you plug in a USB drive, disc or SD card. Open the drive in File Explorer instead.");

        yield return Mk("cz.hide-taskbar-until-needed", Category.Customize, "Taskbar & clock",
            "Automatically hide the taskbar",
            "The taskbar slides away until you point at the bottom of the screen.",
            s => Verdict.Opt(),
            L(new RegistryBitAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3", @"Settings", 8, 0x01, true, false)),
            detail: "The taskbar slides away until you point at the bottom of the screen. Gives you a little more room, for example on a laptop screen.");

        yield return Choice("Taskbar preview delay", "Instant", Mk("cz.taskbar-preview-delay.instant", Category.Customize, "Taskbar & clock",
            "Taskbar preview delay: Instant",
            "How long you hover a taskbar button before its preview appears.",
            s => HoverDelay(s, Verdict.Rec()),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ExtendedUIHoverTime", 1, RegistryValueKind.DWord, 400)),
            detail: "How long you hover a taskbar button before its preview appears. Shorter feels quicker. Longer stops previews popping up when the mouse only passes by.", restart: true));

        yield return Choice("Taskbar preview delay", "10 ms", Mk("cz.taskbar-preview-delay.10-ms", Category.Customize, "Taskbar & clock",
            "Taskbar preview delay: 10 ms",
            "How long you hover a taskbar button before its preview appears.",
            s => HoverDelay(s, Verdict.Opt()),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ExtendedUIHoverTime", 10, RegistryValueKind.DWord, 400)),
            detail: "How long you hover a taskbar button before its preview appears. Shorter feels quicker. Longer stops previews popping up when the mouse only passes by.", restart: true));

        yield return Choice("Taskbar preview delay", "50 ms", Mk("cz.taskbar-preview-delay.50-ms", Category.Customize, "Taskbar & clock",
            "Taskbar preview delay: 50 ms",
            "How long you hover a taskbar button before its preview appears.",
            s => HoverDelay(s, Verdict.Opt()),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ExtendedUIHoverTime", 50, RegistryValueKind.DWord, 400)),
            detail: "How long you hover a taskbar button before its preview appears. Shorter feels quicker. Longer stops previews popping up when the mouse only passes by.", restart: true));

        yield return Choice("Taskbar preview delay", "100 ms", Mk("cz.taskbar-preview-delay.100-ms", Category.Customize, "Taskbar & clock",
            "Taskbar preview delay: 100 ms",
            "How long you hover a taskbar button before its preview appears.",
            s => HoverDelay(s, Verdict.Opt()),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ExtendedUIHoverTime", 100, RegistryValueKind.DWord, 400)),
            detail: "How long you hover a taskbar button before its preview appears. Shorter feels quicker. Longer stops previews popping up when the mouse only passes by.", restart: true));

        yield return Choice("Taskbar preview delay", "200 ms", Mk("cz.taskbar-preview-delay.200-ms", Category.Customize, "Taskbar & clock",
            "Taskbar preview delay: 200 ms",
            "How long you hover a taskbar button before its preview appears.",
            s => HoverDelay(s, Verdict.Opt()),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ExtendedUIHoverTime", 200, RegistryValueKind.DWord, 400)),
            detail: "How long you hover a taskbar button before its preview appears. Shorter feels quicker. Longer stops previews popping up when the mouse only passes by.", restart: true));

        yield return Choice("Taskbar preview delay", "400 ms (default)", Mk("cz.taskbar-preview-delay.400-ms", Category.Customize, "Taskbar & clock",
            "Taskbar preview delay: 400 ms (default)",
            "How long you hover a taskbar button before its preview appears.",
            s => HoverDelay(s, Verdict.Opt()),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"ExtendedUIHoverTime", 400, RegistryValueKind.DWord, 400)),
            detail: "How long you hover a taskbar button before its preview appears. Shorter feels quicker. Longer stops previews popping up when the mouse only passes by.", restart: true));

        yield return Mk("cz.hide-badges-taskbar-apps", Category.Customize, "Taskbar & clock",
            "Hide badges on taskbar apps",
            "No unread counters on taskbar icons.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarBadges", 0, RegistryValueKind.DWord, 1)),
            detail: "No unread counters on taskbar icons. You have to open the app to see whether something new came in.");

        yield return Mk("cz.stop-taskbar-apps-flashing", Category.Customize, "Taskbar & clock",
            "Stop taskbar apps flashing",
            "Taskbar icons no longer flash for attention.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarFlashing", 0, RegistryValueKind.DWord, 1)),
            detail: "Taskbar icons no longer flash for attention. A program waiting for an answer is easier to miss.");

        yield return Mk("cz.show-taskbar-one-display-only", Category.Customize, "Taskbar & clock",
            "Show the taskbar on one display only",
            "Other monitors no longer get a taskbar.",
            s => Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"MMTaskbarEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Other monitors no longer get a taskbar. Start and the clock are then only on your main screen.", restart: true);

        yield return Mk("cz.no-share-window-taskbar", Category.Customize, "Taskbar & clock",
            "Turn off \"Share this window\" on the taskbar",
            "Removes the share button that appears on taskbar previews during calls.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarSn", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes the share button that appears on taskbar previews during calls. You can still share from inside Teams or another calling app.");

        yield return Mk("cz.no-show-desktop-taskbar-corner", Category.Customize, "Taskbar & clock",
            "Turn off Show desktop in the taskbar corner",
            "Clicking the far corner no longer minimises everything.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarSd", 0, RegistryValueKind.DWord, 1)),
            detail: "Clicking the far corner no longer minimises everything. Win+D does the same job.");

        yield return Choice("Taskbar button size", "Always small", Mk("cz.size-of-taskbar-buttons.always-small", Category.Customize, "Taskbar & clock",
            "Taskbar button size: Always small",
            "When the taskbar uses smaller buttons.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : s.Build < 26100 ? Verdict.No("Needs a newer version of Windows.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"IconSizePreference", 0, RegistryValueKind.DWord, 2)),
            detail: "When the taskbar uses smaller buttons. Not every Windows 11 version keeps this choice.", restart: true));

        yield return Choice("Taskbar button size", "Small when full (default)", Mk("cz.size-of-taskbar-buttons.small-when-full-default", Category.Customize, "Taskbar & clock",
            "Taskbar button size: Small when full (default)",
            "When the taskbar uses smaller buttons.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : s.Build < 26100 ? Verdict.No("Needs a newer version of Windows.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"IconSizePreference", 2, RegistryValueKind.DWord, 2)),
            detail: "When the taskbar uses smaller buttons. Not every Windows 11 version keeps this choice.", restart: true));

        yield return Choice("Taskbar button size", "Never small", Mk("cz.size-of-taskbar-buttons.never-small", Category.Customize, "Taskbar & clock",
            "Taskbar button size: Never small",
            "When the taskbar uses smaller buttons.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : s.Build < 26100 ? Verdict.No("Needs a newer version of Windows.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"IconSizePreference", 1, RegistryValueKind.DWord, 2)),
            detail: "When the taskbar uses smaller buttons. Not every Windows 11 version keeps this choice.", restart: true));

        yield return Mk("cz.always-show-all-system-tray-icons", Category.Customize, "Taskbar & clock",
            "Always show all system tray icons",
            "Every tray icon sits on the taskbar instead of the overflow menu.",
            s => Verdict.Opt(),   // a choice: most people want the tray the way Windows has it
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer", @"EnableAutoTray", 0, RegistryValueKind.DWord, 1, applicable: () => !SystemInfo.Current.IsWindows11),
              TrayIcons.ShowAll()),
            detail: "Every tray icon sits on the taskbar instead of the overflow menu. Pick single icons in Settings > Personalization > Taskbar if this shows too many.", restart: true);

        yield return Mk("cz.hide-copilot-companion-button", Category.Customize, "Taskbar & clock",
            "Hide the Copilot companion button",
            "Removes the newer Copilot button from the taskbar.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarCompanion", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes the newer Copilot button from the taskbar. Copilot itself stays installed.", restart: true);

        yield return Mk("cz.unpin-copilot-app-taskbar", Category.Customize, "Taskbar & clock",
            "Unpin the Copilot app from the taskbar",
            "Removes the Copilot web app pin.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"CopilotPWAPin", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes the Copilot web app pin. The app itself stays installed.", restart: true);

        yield return Mk("cz.unpin-recall-taskbar", Category.Customize, "Taskbar & clock",
            "Unpin Recall from the taskbar",
            "Removes the Recall pin.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"RecallPin", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes the Recall pin. Recall's own settings don't change.", restart: true);

        yield return Mk("cz.hide-widgets-button", Category.Customize, "Taskbar & clock",
            "Hide the Widgets button",
            "Removes news, weather and widgets from the taskbar.",
            s => !s.IsWindows11 ? Verdict.No("This setting only exists on Windows 11.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Dsh", @"AllowNewsAndInterests", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.LocalMachine, @"Software\Policies\Microsoft\Dsh", @"AllowNewsAndInterests", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes news, weather and widgets from the taskbar. Win+W no longer opens the board either.", restart: true);

        yield return Mk("cz.hide-news-interests", Category.Customize, "Taskbar & clock",
            "Hide News and Interests",
            "Removes the news and weather widget from the taskbar.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Policies\Microsoft\Windows\Windows Feeds", @"EnableFeeds", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.LocalMachine, @"Software\Policies\Microsoft\Windows\Windows Feeds", @"EnableFeeds", 0, RegistryValueKind.DWord, 1)),
            detail: "Removes the news and weather widget from the taskbar. This is Windows 10's version of Widgets.", restart: true);

        yield return Choice("Taskbar transparency", "Windows default", Mk("cz.taskbar-transparency.windows-default", Category.Customize, "Taskbar & clock",
            "Taskbar transparency: Windows default",
            "How see-through the taskbar is.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Opt(),
            L(new RegistryDeleteAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarAcrylicOpacity", RegistryValueKind.DWord, null)),
            detail: "How see-through the taskbar is. You only see a difference while transparency effects are on under Settings > Personalization > Colors.", restart: true));

        yield return Choice("Taskbar transparency", "Transparent", Mk("cz.taskbar-transparency.transparent", Category.Customize, "Taskbar & clock",
            "Taskbar transparency: Transparent",
            "How see-through the taskbar is.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarAcrylicOpacity", 0, RegistryValueKind.DWord, null)),
            detail: "How see-through the taskbar is. You only see a difference while transparency effects are on under Settings > Personalization > Colors.", restart: true));

        yield return Choice("Taskbar transparency", "Solid", Mk("cz.taskbar-transparency.solid", Category.Customize, "Taskbar & clock",
            "Taskbar transparency: Solid",
            "How see-through the taskbar is.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Opt(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarAcrylicOpacity", 255, RegistryValueKind.DWord, null)),
            detail: "How see-through the taskbar is. You only see a difference while transparency effects are on under Settings > Personalization > Colors.", restart: true));

        yield return Mk("cz.use-small-taskbar-buttons", Category.Customize, "Taskbar & clock",
            "Use small taskbar buttons",
            "A thinner taskbar with smaller icons.",
            s => s.IsWindows11 ? Verdict.No("Only on Windows 10.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", @"TaskbarSmallIcons", 1, RegistryValueKind.DWord, 0)),
            detail: "A thinner taskbar with smaller icons. For Windows 10. Leaves more of the screen for your programs.", restart: true);

    }
}
