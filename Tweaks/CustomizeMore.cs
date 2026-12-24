using System.IO;
using TrapShack.Core;
using Microsoft.Win32;

namespace TrapShack.Tweaks;

/// <summary>
/// Where the settings that came with the debloat lists are shown, and the rest of the look-and-feel options.
/// </summary>
public static partial class Catalog
{
    /// <summary>
    /// Settings shown somewhere other than where they are written: the page, the group on it, and the ids
    /// ("@Name" = every option of that drop-down). Looks and personal taste go on Customization; what makes the PC
    /// faster, quieter or more private goes with the Optimizations.
    /// </summary>
    static readonly (Category Page, string Group, string[] Ids)[] Placement =
    {
        (Category.Customize, "Start menu", new[] { "clean.start-recommended", "debloat.no-phone-link-panel-start", "debloat.hide-all-apps-start", "@All apps view in Start" }),
        (Category.Customize, TaskbarGroup, new[]
        {
            "custom.taskview", "debloat.taskbar-click-opens-last-window", "extra.show-battery-percentage-taskbar", "@Taskbar search", "@Combine taskbar buttons",
            "@Combine buttons on other screens", "@Show taskbar apps on",
        }),
        (Category.Customize, "Desktop", new[] { "custom.dark-theme", "@Desktop spotlight" }),
        (Category.Customize, ExplorerGroup, new[] { "custom.hidden-files", "@Drive letters", "essential.long-paths" }),
        (Category.Customize, "Navigation pane", new[] { "debloat.hide-onedrive-file-explorer" }),
        (Category.Customize, "This PC folders", new[] { "debloat.folders-in-this-pc" }),
        (Category.Customize, "Context menu", new[] { "custom.classic-menu" }),
        (Category.Customize, "Lock screen", new[] { "clean.lockscreen", "extra.no-sign-in-blur" }),
        (Category.Customize, "Windows and snapping", new[] { "custom.snap-window", "debloat.no-app-suggestions-snapping", "debloat.no-snap-layout-pop-up", "@Browser tabs in Alt+Tab", "extra.always-show-scrollbars" }),
        (Category.Customize, "Accessibility shortcuts", new[] { "custom.sticky-keys" }),
        (Category.Customize, InputGroup, new[] { "custom.numlock" }),
        (Category.Customize, BehaviourGroup, new[]
        {
            "extra.hide-settings-home-page", "custom.detailed-bsod", "custom.verbose-logon", "extra.classic-s3-sleep", "clean.new-outlook",
            "cz.auto-sign-in-option",
        }),
        (Category.Gaming, GameExperience, new[] { "opt.game-mode", "custom.mouse-accel" }),
        (Category.Gaming, "Graphics", new[] { "more.overlay-compat", "more.overlay-full", "more.overlay-minfps" }),
        (Category.Performance, SystemGroup, new[] { "perf.background-apps", "essential.storage-sense" }),
        (Category.Privacy, "Windows AI", new[] { "ai.notepad" }),
    };

    /// <summary>For the recommended lists: ids that Placement puts on the Customization page.</summary>
    public static readonly HashSet<string> MovedToCustomize =
        Placement.Where(p => p.Page == Category.Customize).SelectMany(p => p.Ids).Where(i => i[0] != '@').ToHashSet();

    static void ApplyPlacement(List<Tweak> all)
    {
        foreach (var (page, group, ids) in Placement)
            foreach (var t in all.Where(t => ids.Contains(t.Id) || (t.ChoiceGroup != null && ids.Contains("@" + t.ChoiceGroup))))
            {
                t.Category = page;
                t.Group = group;
            }
    }

    /// <summary>
    /// The newest Start menu, taskbar and Explorer options arrived with the August 2026 update (26100.9278 / 26200.9278).
    /// Windows switches them on PC by PC, which can't be read, so the note says so.
    /// </summary>
    static Func<SystemInfo, Verdict> Newest(Func<Verdict>? ok = null) =>
        s => s.Build >= 26300 || (s.Build >= 26100 && s.Ubr >= 9278)
            ? ok?.Invoke() ?? Verdict.Opt("New in Windows 11. Microsoft turns it on PC by PC, so it may do nothing until yours has it.")
            : Verdict.No("Needs Windows 11 24H2 or newer with the August 2026 update.");

    static Func<SystemInfo, Verdict> On11(Func<Verdict>? ok = null) => s => W11(s, ok?.Invoke() ?? Verdict.Opt());

    static IEnumerable<Tweak> CustomizeMore()
    {
        const string start = @"Software\Microsoft\Windows\CurrentVersion\Start";
        const string startMenu = "Start menu", windows = "Windows and snapping";

        // ---------------------------------------------------------------- Start menu
        Tweak StartSize(string id, string label, int value) => Choice("Start menu size", label, Mk("cz.start-size." + id, Category.Customize, startMenu,
            "Start menu size: " + label, "Choose a small or large Start menu.", Newest(), L(CU(start, "StartMenuSize", value))));
        yield return StartSize("automatic-default", "Automatic (default)", 0);
        yield return StartSize("small", "Small", 1);
        yield return StartSize("large", "Large", 2);

        yield return Mk("cz.start-hide-pinned", Category.Customize, startMenu, "Hide the Pinned section",
            "Start no longer shows the apps you pinned.", Newest(), L(CU(start, "ShowPinnedSection", 0)));
        yield return Mk("cz.start-hide-user", Category.Customize, startMenu, "Hide your name and picture in Start",
            "Your account name and picture no longer show in the Start menu.", Newest(), L(CU(start, "HideUserInformation", 1)));

        Tweak PowerDialog(string id, string label, int value) => Choice("Alt+F4 shut down window", label, Mk("cz.shut-down-default." + id, Category.Customize, startMenu,
            "Alt+F4 shut down window: " + label, "The choice Windows starts with in its shut-down window (Alt+F4 on the desktop).", Sometimes, L(CU(Adv, "Start_PowerButtonAction", value))));
        yield return PowerDialog("shut-down-default", "Shut down (default)", 2);
        yield return PowerDialog("restart", "Restart", 4);
        yield return PowerDialog("sleep", "Sleep", 16);
        yield return PowerDialog("sign-out", "Sign out", 1);
        yield return PowerDialog("switch-user", "Switch user", 256);

        // ---------------------------------------------------------------- Taskbar
        Tweak Position(string id, string label, int value) => Choice("Taskbar position", label, Mk("cz.taskbar-side." + id, Category.Customize, TaskbarGroup,
            "Taskbar position: " + label, "Put the taskbar on any side of the screen.", Newest(), L(CU(Adv, "TaskbarLocation", value)), signOut: true));
        yield return Position("bottom-default", "Bottom (default)", 3);
        yield return Position("top", "Top", 1);
        yield return Position("left", "Left", 0);
        yield return Position("right", "Right", 2);

        yield return Mk("cz.taskbar-shorter", Category.Customize, TaskbarGroup, "Shorter taskbar",
            "A lower taskbar with small icons.", Newest(), L(CU(Adv, "TaskbarSize", 1)), signOut: true);
        yield return Mk("cz.clock-with-seconds", Category.Customize, TaskbarGroup, "Show seconds in the taskbar clock",
            "Adds seconds to the time. Laptops use slightly more battery.", Sometimes, L(CU(Adv, "ShowSecondsInSystemClock", 1)));
        yield return Mk("cz.taskbar-all-desktops", Category.Customize, TaskbarGroup, "Taskbar shows windows from every desktop",
            "Windows on your other virtual desktops show on the taskbar too.",
            Sometimes, L(CU(Adv, "VirtualDesktopTaskbarFilter", 0)));

        // ---------------------------------------------------------------- Colours and desktop
        yield return Mk("cz.accent-start-taskbar", Category.Customize, "Desktop", "Accent colour on Start and the taskbar",
            "Colours Start and the taskbar with your Windows accent colour. Works in dark mode.", Sometimes, L(CU(Personalize, "ColorPrevalence", 1)));
        yield return Mk("cz.accent-title-bars", Category.Customize, "Desktop", "Accent colour on title bars",
            "Colours window title bars and borders with your Windows accent colour.", Sometimes, L(CU(@"Software\Microsoft\Windows\DWM", "ColorPrevalence", 1)));
        yield return Mk("cz.no-transparency", Category.Customize, "Desktop", "Turn off transparency effects",
            "The taskbar, Start and other windows are solid instead of see-through.", Always, L(CU(Personalize, "EnableTransparency", 0, 1)),
            detail: "The same switch as Transparency effects in Windows' own Settings. A little less work for the graphics card.");
        yield return Mk("cz.shortcut-arrow", Category.Customize, "Desktop", "Remove the arrow on shortcuts",
            "Desktop shortcuts lose the small arrow in the corner.", Always,
            L(new CustomAction($"{BlankIcon}  →  an empty icon is saved (restore deletes it)",
                isApplied: () => File.Exists(BlankIcon), apply: () => File.WriteAllBytes(BlankIcon, EmptyIcon()), revert: _ => File.Delete(BlankIcon)),
              LMs(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons", "29", BlankIcon)),
            detail: "Windows draws the arrow from an icon file; this points it at an empty one. Restore puts the arrow back. Sign out and back in to see it.",
            signOut: true);

        // ---------------------------------------------------------------- File Explorer
        Tweak OpensTo(string id, string label, int value, bool rec = false) => Choice("File Explorer opens to", label, Mk("cz.explorer-opens-to." + id, Category.Customize, ExplorerGroup,
            "File Explorer opens to: " + label, "What you see first when you open File Explorer.", rec ? Always : Sometimes, L(CU(Adv, "LaunchTo", value))));
        yield return OpensTo("home-default", "Home (default)", 2);
        yield return OpensTo("this-pc", "This PC", 1, rec: true);
        yield return OpensTo("downloads", "Downloads", 3);
        yield return OpensTo("onedrive", "OneDrive", 4);

        yield return Mk("cz.explorer-no-preload", Category.Customize, ExplorerGroup, "Don't preload File Explorer",
            "Windows no longer keeps File Explorer loaded in the background. Saves a little memory; Explorer opens slightly slower.",
            Newest(), L(CU(Adv, "ShouldPrelaunchFileExplorer", 0), LM(@"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableFileExplorerPrelaunch", 1)));
        yield return Mk("cz.explorer-no-duplicate-drives", Category.Customize, "Navigation pane", "Don't list USB drives twice",
            "Removable drives only show under This PC, not as a second entry in the sidebar.", Always,
            L(new RegistryKeyAction(RegistryHive.LocalMachine, DuplicateDrives(@"SOFTWARE\"), false),
              new RegistryKeyAction(RegistryHive.LocalMachine, DuplicateDrives(@"SOFTWARE\WOW6432Node\"), false)));

        yield return Mk("cz.explorer-recycle-bin-in-sidebar", Category.Customize, "Navigation pane", "Recycle Bin in the sidebar",
            "Shows the Recycle Bin in File Explorer's list on the left, so you can reach it from any folder.", Sometimes,
            L(CU(@"Software\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}", "System.IsPinnedToNameSpaceTree", 1)), signOut: true);
        yield return Mk("cz.explorer-confirm-delete", Category.Customize, ExplorerGroup, "Ask before deleting files",
            "Windows asks \u201cAre you sure?\u201d before a file goes to the Recycle Bin.", Sometimes,
            L(CU(@"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "ConfirmFileDelete", 1)),
            detail: "Sets Windows' own policy \u201cDisplay confirmation dialog when deleting files\u201d. Sign out and back in to see it.", signOut: true);
        yield return Mk("cz.explorer-copy-details", Category.Customize, ExplorerGroup, "Always show copy details",
            "The copy window opens with its speed graph and time left, instead of the small version.", Sometimes,
            L(CU(@"Software\Microsoft\Windows\CurrentVersion\Explorer\OperationStatusManager", "EnthusiastMode", 1)));
        yield return Mk("cz.take-ownership-menu", Category.Customize, "Context menu", "Add \u201cTake ownership\u201d to the right-click menu",
            "Right-click a file or folder that Windows won't let you change to make it yours.", Always,
            L(OwnershipEntry(@"SOFTWARE\Classes\*\shell\runas", OwnFile).Concat(OwnershipEntry(@"SOFTWARE\Classes\Directory\shell\runas", OwnFolder)).ToArray()),
            detail: "It asks for administrator rights each time and only runs when you pick it. Don't use it on Windows' own folders: Windows relies on their permissions, and switching this off doesn't give files back to their old owner.");
        yield return Mk("cz.explorer-no-store-open-with", Category.Customize, "Context menu", "Don't offer the Store for unknown files",
            "\u201cOpen with\u201d no longer suggests looking for an app in the Microsoft Store.", Sometimes,
            L(LM(@"SOFTWARE\Policies\Microsoft\Windows\Explorer", "NoUseStoreOpenWith", 1)),
            detail: "Sets Windows' own policy \u201cTurn off access to the Store\u201d for the Open with window. The Store itself keeps working.");

        // ---------------------------------------------------------------- Windows and snapping
        yield return Mk("cz.drag-tray-off", Category.Customize, windows, "Turn off the drag tray",
            "The sharing tray no longer drops down from the top of the screen when you drag a file.",
            s => s.Build >= 26100 ? Verdict.Opt() : Verdict.No("Needs Windows 11 24H2 or newer."),
            L(CU(@"Software\Microsoft\Windows\CurrentVersion\CDP", "DragTrayEnabled", 0)));
        yield return Mk("cz.snap-groups-off", Category.Customize, windows, "Don't show snap groups",
            "Snapped windows no longer show as a group on the taskbar, in Task View and in Alt+Tab.", On11(), L(CU(Adv, "EnableTaskGroups", 0)));
        yield return Mk("cz.snap-edge-only", Category.Customize, windows, "Only snap at the very edge",
            "Windows waits until the pointer touches the edge before it snaps a window.", On11(), L(CU(Adv, "DITest", 0)));
        yield return Mk("cz.window-shake", Category.Customize, windows, "Shake a window to minimise the others",
            "Shaking a window by its title bar clears away all the others.", On11(), L(CU(Adv, "DisallowShaking", 0)));
        yield return Mk("cz.open-maximized", Category.Customize, windows, "Open apps maximised",
            "New app windows open filling the screen.", Newest(), L(CU(@"Software\Microsoft\Accessibility", "MaximizeWindowsByDefault", 1)));
        yield return Mk("cz.alt-tab-all-desktops", Category.Customize, windows, "Alt+Tab shows windows from every desktop",
            "Windows on your other virtual desktops show in Alt+Tab too.",
            Sometimes, L(CU(Adv, "VirtualDesktopAltTabFilter", 0)));
        yield return Mk("cz.print-screen-classic", Category.Customize, InputGroup, "Print Screen copies the whole screen",
            "The Print Screen key copies the screen straight away instead of opening the Snipping Tool.", On11(),
            L(CU(@"Control Panel\Keyboard", "PrintScreenKeyForSnippingEnabled", 0)),
            detail: "Windows key + Shift + S still opens the Snipping Tool.", signOut: true);
        yield return Mk("cz.no-language-hotkeys", Category.Customize, InputGroup, "Turn off the keyboard language shortcuts",
            "Alt+Shift and Ctrl+Shift no longer switch your keyboard layout, which often happens by accident in games.", Sometimes,
            L(CUs(@"Keyboard Layout\Toggle", "Hotkey", "3"), CUs(@"Keyboard Layout\Toggle", "Language Hotkey", "3"), CUs(@"Keyboard Layout\Toggle", "Layout Hotkey", "3")),
            detail: "Only matters with more than one keyboard language or layout. Windows key + Space still switches between them.", signOut: true);
        yield return Mk("cz.clipboard-history", Category.Customize, InputGroup, "Clipboard history",
            "Keeps a list of what you copied. Open it with the Windows key + V.", Sometimes, L(CU(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", 1)));
    }

    static string DuplicateDrives(string root) =>
        root + @"Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\DelegateFolders\{F5FB2C77-0E2F-4A16-A381-3E560C68BC83}";

    // takeown wants "yes" as a letter in Windows' own language, and refuses any other one straight away
    static string OwnFolder => "cmd.exe /c " + string.Join(" || ", "YJOSTKAIE".Select(yes => $"takeown /f \"%1\" /r /skipsl /d {yes}")) +
                                       " & icacls \"%1\" /grant *S-1-3-4:F /t /c /l /q";
    const string OwnFile = "cmd.exe /c takeown /f \"%1\" && icacls \"%1\" /grant *S-1-3-4:F /c /l /q";

    /// <summary>One right-click entry. Windows itself asks for administrator rights for a verb with this name.</summary>
    static TweakAction[] OwnershipEntry(string key, string command) => new TweakAction[]
    {
        new RegistryKeyAction(RegistryHive.LocalMachine, key, true),
        LMs(key, "", "Take ownership"),
        LMs(key, "HasLUAShield", ""),
        LMs(key, "NoWorkingDirectory", ""),
        new RegistryKeyAction(RegistryHive.LocalMachine, key + @"\command", true),
        LMs(key + @"\command", "", command),
    };

    static readonly string BlankIcon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "blank.ico");

    /// <summary>A valid 16 x 16 icon with nothing in it.</summary>
    static byte[] EmptyIcon()
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        const int size = 16, pixels = size * size * 4, mask = size * 4;
        w.Write((short)0); w.Write((short)1); w.Write((short)1);                                     // one icon
        w.Write((byte)size); w.Write((byte)size); w.Write((short)0); w.Write((short)1); w.Write((short)32);
        w.Write(40 + pixels + mask); w.Write(22);
        w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32);         // bitmap header
        w.Write(0); w.Write(pixels + mask); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        w.Write(new byte[pixels]);                                                                    // fully see-through
        w.Write(Enumerable.Repeat((byte)0xFF, mask).ToArray());
        return m.ToArray();
    }
}
