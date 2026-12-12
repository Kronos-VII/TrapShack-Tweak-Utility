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
    /// ("@Name" = every option of that drop-down). Looks and personal taste go on Customization; what the published
    /// optimization values cover goes with the Optimizations.
    /// </summary>
    static readonly (Category Page, string Group, string[] Ids)[] Placement =
    {
        (Category.Customize, "Start menu", new[] { "clean.start-recommended", "rd.start-phone-link", "rd.start-all-apps", "@All apps view in Start" }),
        (Category.Customize, TaskbarGroup, new[]
        {
            "custom.taskview", "rd.last-active-click", "extra.togglebatterypercentage", "@Taskbar search", "@Combine taskbar buttons",
            "@Combine buttons on other screens", "@Show taskbar apps on",
        }),
        (Category.Customize, "Desktop", new[] { "custom.dark-theme", "@Desktop spotlight" }),
        (Category.Customize, ExplorerGroup, new[] { "custom.hidden-files", "@Drive letters", "essential.long-paths" }),
        (Category.Customize, "Navigation pane", new[] { "rd.hide-onedrive" }),
        (Category.Customize, "This PC folders", new[] { "rd.this-pc-folders" }),
        (Category.Customize, "Context menu", new[] { "custom.classic-menu" }),
        (Category.Customize, "Lock screen", new[] { "clean.lockscreen", "extra.toggleloginblur" }),
        (Category.Customize, "Windows and snapping", new[] { "custom.snap-window", "rd.snap-assist", "rd.snap-layouts", "@Browser tabs in Alt+Tab", "extra.togglescrollbars" }),
        (Category.Customize, "Accessibility shortcuts", new[] { "custom.sticky-keys" }),
        (Category.Customize, InputGroup, new[] { "custom.numlock" }),
        (Category.Customize, BehaviourGroup, new[]
        {
            "extra.togglehidesettingshome", "custom.detailed-bsod", "custom.verbose-logon", "extra.toggles3sleep", "clean.new-outlook",
            "cz.explorer-customization-netplwiz-auto-login",
        }),
        (Category.Gaming, GameExperience, new[] { "opt.gaming-game-mode", "custom.mouse-accel" }),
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
        Tweak StartSize(string id, string label, int value) => Choice("Start menu size", label, Mk("cz.start-menu-size." + id, Category.Customize, startMenu,
            "Start menu size: " + label, "How big the Start menu opens.", Newest(), L(CU(start, "StartMenuSize", value))));
        yield return StartSize("automatic-default", "Automatic (default)", 0);
        yield return StartSize("small", "Small", 1);
        yield return StartSize("large", "Large", 2);

        yield return Mk("cz.start-hide-pinned", Category.Customize, startMenu, "Hide the Pinned section",
            "Start no longer shows the apps you pinned.", Newest(), L(CU(start, "ShowPinnedSection", 0)));
        yield return Mk("cz.start-hide-user", Category.Customize, startMenu, "Hide your name and picture in Start",
            "Your account name and picture no longer show in the Start menu.", Newest(), L(CU(start, "HideUserInformation", 1)));

        Tweak PowerDialog(string id, string label, int value) => Choice("Alt+F4 shut down window", label, Mk("cz.shut-down-default." + id, Category.Customize, startMenu,
            "Alt+F4 shut down window: " + label, "What is already picked when you press Alt+F4 on the desktop.", Sometimes, L(CU(Adv, "Start_PowerButtonAction", value))));
        yield return PowerDialog("shut-down-default", "Shut down (default)", 2);
        yield return PowerDialog("restart", "Restart", 4);
        yield return PowerDialog("sleep", "Sleep", 16);
        yield return PowerDialog("sign-out", "Sign out", 1);
        yield return PowerDialog("switch-user", "Switch user", 256);

        // ---------------------------------------------------------------- Taskbar
        Tweak Position(string id, string label, int value) => Choice("Taskbar position", label, Mk("cz.taskbar-position." + id, Category.Customize, TaskbarGroup,
            "Taskbar position: " + label, "Which edge of the screen the taskbar sits on.", Newest(), L(CU(Adv, "TaskbarLocation", value)), signOut: true));
        yield return Position("bottom-default", "Bottom (default)", 3);
        yield return Position("top", "Top", 1);
        yield return Position("left", "Left", 0);
        yield return Position("right", "Right", 2);

        yield return Mk("cz.taskbar-shorter", Category.Customize, TaskbarGroup, "Shorter taskbar",
            "Makes the whole taskbar shorter, with smaller icons.", Newest(), L(CU(Adv, "TaskbarSize", 1)), signOut: true);
        yield return Mk("cz.taskbar-clock-seconds", Category.Customize, TaskbarGroup, "Show seconds in the taskbar clock",
            "The clock also shows seconds. Uses a little more power.", Sometimes, L(CU(Adv, "ShowSecondsInSystemClock", 1)));
        yield return Mk("cz.taskbar-all-desktops", Category.Customize, TaskbarGroup, "Taskbar shows windows from every desktop",
            "Windows on your other virtual desktops show on the taskbar too.",
            Sometimes, L(CU(Adv, "VirtualDesktopTaskbarFilter", 0)));

        // ---------------------------------------------------------------- Colours and desktop
        yield return Mk("cz.accent-start-taskbar", Category.Customize, "Desktop", "Accent colour on Start and the taskbar",
            "Colours Start and the taskbar with your Windows accent colour. Works in dark mode.", Sometimes, L(CU(Personalize, "ColorPrevalence", 1)));
        yield return Mk("cz.accent-title-bars", Category.Customize, "Desktop", "Accent colour on title bars",
            "Colours window title bars and borders with your Windows accent colour.", Sometimes, L(CU(@"Software\Microsoft\Windows\DWM", "ColorPrevalence", 1)));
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

        // ---------------------------------------------------------------- Windows and snapping
        yield return Mk("cz.snap-groups-off", Category.Customize, windows, "Don't show snap groups",
            "Snapped windows no longer show as a group on the taskbar, in Task View and in Alt+Tab.", On11(), L(CU(Adv, "EnableTaskGroups", 0)));
        yield return Mk("cz.snap-edge-only", Category.Customize, windows, "Only snap at the very edge",
            "A window only snaps when you drag it all the way to the screen edge.", On11(), L(CU(Adv, "DITest", 0)));
        yield return Mk("cz.window-shake", Category.Customize, windows, "Shake a window to minimise the others",
            "Grab a title bar and shake it to minimise every other window.", On11(), L(CU(Adv, "DisallowShaking", 0)));
        yield return Mk("cz.open-maximized", Category.Customize, windows, "Open apps maximised",
            "New app windows open filling the screen.", Newest(), L(CU(@"Software\Microsoft\Accessibility", "MaximizeWindowsByDefault", 1)));
        yield return Mk("cz.alt-tab-all-desktops", Category.Customize, windows, "Alt+Tab shows windows from every desktop",
            "Windows on your other virtual desktops show in Alt+Tab too.",
            Sometimes, L(CU(Adv, "VirtualDesktopAltTabFilter", 0)));
        yield return Mk("cz.clipboard-history", Category.Customize, InputGroup, "Clipboard history",
            "Keeps a list of what you copied. Open it with the Windows key + V.", Sometimes, L(CU(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", 1)));
    }

    static string DuplicateDrives(string root) =>
        root + @"Microsoft\Windows\CurrentVersion\Explorer\Desktop\NameSpace\DelegateFolders\{F5FB2C77-0E2F-4A16-A381-3E560C68BC83}";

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
