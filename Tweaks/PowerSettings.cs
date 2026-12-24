using TrapShack.Core;

namespace TrapShack.Tweaks;

// Power plan settings: every one with TrapShack's value and Windows' own,
// separately for plugged in (AC) and on battery (DC). Each setting is recommended for both plugged in and on battery; laptops are shown a note.
public static partial class Catalog
{
    static IEnumerable<Tweak> PowerSettings()
    {
        yield return Mk("opt.power.screen-off", Category.Performance, "Display",
            "Turn off the display",
            "Plugged in: 15 minutes. On battery: 5 minutes.",
            s => Verdict.Rec("The screen rests when you are away. It has no effect on games."),
            L(new PowerCfgAction("Turn off the display", "7516b95f-f776-4464-8c53-06167f40cc99", "3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", 900, 300, 600, 300)),
            detail: "How long you can leave the PC alone before the screen goes dark. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.drive-stops", Category.Performance, "Hard Disk",
            "Turn off hard disk after",
            "Plugged in: Never. On battery: 600 s.",
            Always,
            L(new PowerCfgAction("Turn off hard disk after", "0012ee47-9041-4b5d-9b77-535fba8b1442", "6738e2c4-e8a5-4a42-b16a-e040e769756e", 0, 600, 1200, 600)),
            detail: "A drive that has stopped needs a few seconds to spin up again. SSDs don't notice. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.changing-wallpaper", Category.Performance, "Desktop Background Settings",
            "Desktop Background Slide Show",
            "Plugged in: Available. On battery: Paused.",
            Always,
            L(new PowerCfgAction("Desktop Background Slide Show", "0d7dbae2-4294-402a-ba8e-26777e8488cd", "309dce9b-bef4-4119-9921-a851fb12f0f4", 0, 1, 0, 1)),
            detail: "Whether a wallpaper made of several pictures keeps changing. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.sleep-when-idle", Category.Performance, "Sleep",
            "Put the computer to sleep",
            "Plugged in: Never. On battery: 15 minutes.",
            s => Verdict.Rec("Downloads and long jobs are never cut off. The PC keeps using power while you are away."),
            L(new PowerCfgAction("Put the computer to sleep", "238c9fa8-0aad-41ed-83f4-97be242c8f20", "29f6c1db-86da-48c5-9fdb-f2b67b1f44da", 0, 900, 1800, 900)),
            detail: "How long you can leave the PC alone before it goes to sleep. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.planned-wake-ups", Category.Performance, "Sleep",
            "Allow wake timers",
            "Plugged in: Disable. On battery: Disable.",
            s => Verdict.Opt("Windows' own value (on) is the recommended one. Switch this on only if your PC wakes up by itself."),
            L(new PowerCfgAction("Allow wake timers", "238c9fa8-0aad-41ed-83f4-97be242c8f20", "bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d", 0, 0, 1, 0)),
            detail: "Whether an update or another planned job may wake the PC up. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.hibernate-when-idle", Category.Performance, "Sleep",
            "Hibernate after",
            "Plugged in: 0. On battery: 0.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Hibernate after", "238c9fa8-0aad-41ed-83f4-97be242c8f20", "9d7815a6-7ee4-497e-8888-515a05f02364", 0, 0, 0, 0)),
            detail: "Hibernating saves your open work to the drive and switches the PC off. 0 means it never does so by itself. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.sleep-with-backup", Category.Performance, "Sleep",
            "Allow hybrid sleep",
            "Plugged in: 0. On battery: 0.",
            s => Verdict.Opt("Windows' own value (on) is the recommended one: it keeps your open work safe if the power goes out during sleep."),
            L(new PowerCfgAction("Allow hybrid sleep", "238c9fa8-0aad-41ed-83f4-97be242c8f20", "94ac6d29-73ce-41a6-809f-6363ba21b47e", 0, 0, 1, 1)),
            detail: "The PC sleeps, but keeps a copy of your open work on the drive in case the power fails. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.usb-hub-wait", Category.Performance, "USB settings",
            "USB Hub Selective Suspend Timeout",
            "Plugged in: 0 ms. On battery: 50 ms.",
            s => Verdict.Opt("Windows' own value (50 ms) is the recommended one."),
            L(new PowerCfgAction("USB Hub Selective Suspend Timeout", "2a737441-1930-4402-8d77-b2bebba308a3", "0853a681-27c8-4100-a2fd-82013e970683", 0, 50, 50, 50)),
            detail: "How quickly an unused USB hub is switched off. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.usb-ports-awake", Category.Performance, "USB settings",
            "USB selective suspend setting",
            "Plugged in: Disabled. On battery: Enabled.",
            Always,
            L(new PowerCfgAction("USB selective suspend setting", "2a737441-1930-4402-8d77-b2bebba308a3", "48e6b7a6-50f5-4782-a5d4-53bb8f07e226", 0, 1, 1, 1)),
            detail: "When on, Windows cuts power to USB devices you aren't using. Some mice, headsets and audio boxes don't wake up properly from that. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.usb3-ports-awake", Category.Performance, "USB settings",
            "USB 3 Link Power Management",
            "Plugged in: Off. On battery: Moderate power savings.",
            Always,
            L(new PowerCfgAction("USB 3 Link Power Management", "2a737441-1930-4402-8d77-b2bebba308a3", "d4e98f31-5ffe-4ce1-be31-1b38b384c009", 0, 2, 2, 2)),
            detail: "The same idea for the fast USB ports: off keeps them awake. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.intel-graphics-speed", Category.Performance, "Intel(R) Graphics Settings",
            "Intel(R) Graphics Power Plan",
            "Plugged in: Maximum Performance. On battery: Balanced.",
            Always,
            L(new PowerCfgAction("Intel(R) Graphics Power Plan", "44f3beca-a7c0-460e-9df2-bb8b99e0cba6", "3619c3f2-afb2-4afc-b0e9-e7fef372de36", 2, 1, 1, 1)),
            detail: "Only for PCs that use the graphics inside an Intel processor. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.press-power-button", Category.Performance, "Power Buttons and Lid",
            "Power button action",
            "Plugged in: Do nothing. On battery: Do nothing.",
            s => Verdict.Opt("Windows' own value (shut down) is the recommended one. A personal choice if you keep bumping the button."),
            L(new PowerCfgAction("Power button action", "4f971e89-eebd-4455-a8de-9e59040e7347", "7648efa3-dd9c-4e3e-b566-50f929386280", 0, 0, 3, 3)),
            detail: "What a short press on the PC's power button does. Holding it down always switches the PC off. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.press-sleep-key", Category.Performance, "Power Buttons and Lid",
            "Sleep button action",
            "Plugged in: Do nothing. On battery: Do nothing.",
            s => Verdict.Opt("Windows' own value (sleep) is the recommended one. A personal choice if you keep bumping the button."),
            L(new PowerCfgAction("Sleep button action", "4f971e89-eebd-4455-a8de-9e59040e7347", "96996bc0-ad50-47ec-923b-6f41874dd9eb", 0, 0, 1, 1)),
            detail: "What the sleep key does, if your keyboard has one. Changes the power plan you use now. Undo brings back the values you had.");
        yield return Mk("opt.power.pcie-link-awake", Category.Performance, "PCI Express",
            "Link State Power Management",
            "Plugged in: Off. On battery: Maximum power savings.",
            Always,
            L(new PowerCfgAction("Link State Power Management", "501a4d13-42af-4429-9fd1-a8218c268e20", "ee12f906-d277-404b-b6da-e5fa1a576df5", 0, 2, 1, 2)),
            detail: "Off keeps the link to your graphics card and SSD fully awake. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-lowest-speed", Category.Performance, "Processor Power Management",
            "Minimum processor state",
            "Plugged in: 100%. On battery: 5%.",
            Always,
            L(new PowerCfgAction("Minimum processor state", "54533251-82be-4824-96c1-47b60b740d00", "893dee8e-2bef-41e0-89c6-b55d0929964c", 100, 5, 5, 5)),
            detail: "100% stops the processor slowing down between tasks. It uses more power when idle. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.fans-first", Category.Performance, "Processor Power Management",
            "System cooling policy",
            "Plugged in: Active. On battery: Active.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("System cooling policy", "54533251-82be-4824-96c1-47b60b740d00", "94d3a615-a899-4ac5-ae2b-e4d8f634367f", 1, 1, 1, 0)),
            detail: "Active turns the fans up first. Passive slows the processor down first. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-boost", Category.Performance, "Processor Power Management",
            "Processor performance boost mode",
            "Plugged in: Aggressive. On battery: Enabled.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Processor performance boost mode", "54533251-82be-4824-96c1-47b60b740d00", "be337238-0d82-4146-a960-4f3749d470c7", 2, 1, 2, 2)),
            detail: "How eagerly the processor goes past its normal speed. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-speed-up-style", Category.Performance, "Processor Power Management",
            "Processor Performance Increase Policy",
            "Plugged in: Rocket. On battery: Ideal.",
            Always,
            L(new PowerCfgAction("Processor Performance Increase Policy", "54533251-82be-4824-96c1-47b60b740d00", "465e1f50-b610-473a-ab58-00d1077dc418", 2, 0, 0, 0)),
            detail: "How quickly the processor speeds up when there is more to do. Rocket goes straight to full speed. Newer processors decide this themselves. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-slow-down-style", Category.Performance, "Processor Power Management",
            "Processor Performance Decrease Policy",
            "Plugged in: Single. On battery: Rocket.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Processor Performance Decrease Policy", "54533251-82be-4824-96c1-47b60b740d00", "40fbefc7-2e9d-4d25-a185-0cfd8574bac6", 1, 2, 0, 0)),
            detail: "How quickly the processor slows down once it has less to do. Newer processors decide this themselves. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-cores-awake", Category.Performance, "Processor Power Management",
            "CPU Core Parking Minimum Cores",
            "Plugged in: 100%. On battery: 10%.",
            s => s.IsAmdCpu && s.HasDualCcdX3D
                ? Verdict.Warn("Your dual-CCD Ryzen X3D chip relies on AMD's driver parking the cores without 3D V-Cache while you game. Leave this to Windows and AMD.")
                : Verdict.Rec("Keeps every core awake while plugged in, so games never wait for one to wake up."),
            L(new PowerCfgAction("CPU Core Parking Minimum Cores", "54533251-82be-4824-96c1-47b60b740d00", "0cc5b647-c1df-4637-891a-dec35c318583", 100, 10, 100, 10)),
            detail: "Windows can put cores to sleep. At 100% none of them do. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-speed-or-saving", Category.Performance, "Processor Power Management",
            "Processor Energy Performance Preference",
            "Plugged in: 0%. On battery: 50%.",
            Always,
            L(new PowerCfgAction("Processor Energy Performance Preference", "54533251-82be-4824-96c1-47b60b740d00", "36687f9e-e3a5-4dbf-b1dc-15eb381c6863", 0, 50, 33, 50)),
            detail: "A hint to newer processors: 0 asks for speed, 100 asks for saving power. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-speed-up-point", Category.Performance, "Processor Power Management",
            "Processor Performance Increase Threshold",
            "Plugged in: 30%. On battery: 30%.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Processor Performance Increase Threshold", "54533251-82be-4824-96c1-47b60b740d00", "06cadf0e-64ed-448a-8927-ce7bf90eb35d", 30, 30, 60, 90)),
            detail: "How busy the processor must be before it speeds up. A low number reacts sooner. Newer processors decide this themselves. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.cpu-slow-down-point", Category.Performance, "Processor Power Management",
            "Processor Performance Decrease Threshold",
            "Plugged in: 10%. On battery: 20%.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Processor Performance Decrease Threshold", "54533251-82be-4824-96c1-47b60b740d00", "12a0ab44-fe28-4fa9-b3bd-4b64f44960a6", 10, 20, 20, 30)),
            detail: "How idle the processor must be before it slows down. A low number keeps it fast for longer. Newer processors decide this themselves. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.awake-while-sharing", Category.Performance, "Multimedia Settings",
            "When Sharing Media",
            "Plugged in: Prevent idling to sleep. On battery: Prevent idling to sleep.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("When Sharing Media", "9596fb26-9850-41fd-ac3e-f7c3c00afd4b", "03680956-93bc-4294-bba6-4e0f09bb717f", 1, 1, 1, 0)),
            detail: "Keeps the PC awake while a TV or another device plays something from it. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.smooth-video", Category.Performance, "Multimedia Settings",
            "Video Playback Quality Bias",
            "Plugged in: Video playback performance bias. On battery: Video playback performance bias.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Video Playback Quality Bias", "9596fb26-9850-41fd-ac3e-f7c3c00afd4b", "10778347-1370-4ee0-8bbd-33bdacaade49", 1, 1, 1, 0)),
            detail: "Videos get what they need to play without stutter, even if that costs battery. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.best-video-picture", Category.Performance, "Multimedia Settings",
            "When Playing Video",
            "Plugged in: Optimize video quality. On battery: Optimize video quality.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("When Playing Video", "9596fb26-9850-41fd-ac3e-f7c3c00afd4b", "34c7b99f-9a6d-4b3c-8dc7-b6693b78cef4", 0, 0, 0, 1)),
            detail: "Shows videos at their best instead of saving power. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.amd-laptop-slider", Category.Performance, "AMD Power Slider",
            "Overlay",
            "Plugged in: Best Performance. On battery: Better Battery.",
            s => s.IsLaptop ? Verdict.Rec("Sets separate plugged-in and on-battery values, so it also changes how the laptop behaves on battery.") : Verdict.Rec(),
            L(new PowerCfgAction("Overlay", "c763b4ec-0e50-4b6b-9bed-2b92a6ee884e", "7ec1751b-60ed-4588-afb5-9819d3d77d90", 3, 1, 2, 2)),
            detail: "Only on laptops with an AMD processor that have this slider. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.old-radeon-speed", Category.Performance, "ATI PowerPlay",
            "ATI PowerPlay Setting",
            "Plugged in: Maximum Performance. On battery: Balanced.",
            Always,
            L(new PowerCfgAction("ATI PowerPlay Setting", "f693fb01-e858-4f00-b20f-f30e12ac06d6", "191f65b5-d45c-4a4f-8aae-1ab8bfd980e6", 2, 1, 1, 1)),
            detail: "Only does something with old Radeon cards. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.two-chip-graphics", Category.Performance, "Switchable Graphics",
            "GPU Preference",
            "Plugged in: Maximize Performance. On battery: Optimize Power Savings.",
            Always,
            L(new PowerCfgAction("GPU Preference", "e276e160-7cb0-43c6-b20b-73f5dce39954", "a1662ab2-9d34-4e53-ba8b-2639b9e20857", 2, 1, 1, 1)),
            detail: "For laptops with two graphics chips: the fast one when plugged in, the economical one on battery. Changes the power plan you use now. Undo brings back the values you had. Part of the recommended set.");
        yield return Mk("opt.power.no-fast-startup", Category.Performance, "Sleep",
            "Turn off Fast Startup",
            "Shut down fully instead of hibernating, so Windows starts from scratch each time.",
            Always,
            L(LM(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0, 1)),
            detail: "Shut down fully instead of hibernating, so Windows starts from scratch each time. Part of the recommended set.", restart: true);
        yield return Mk("opt.power.hide-lock-start-power-menu", Category.Performance, "Start Menu",
            "Hide Lock in the Start power menu",
            "Removes the Lock entry from the power button menu.",
            Always,
            L(LM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FlyoutMenuSettings", "ShowLockOption", 0, null)),
            detail: "Removes the Lock entry from the power button menu. Part of the recommended set.");
        yield return Mk("opt.power.hide-sleep-start-power-menu", Category.Performance, "Start Menu",
            "Hide Sleep in the Start power menu",
            "Removes the Sleep entry from the power button menu.",
            Always,
            L(LM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\FlyoutMenuSettings", "ShowSleepOption", 0, null)),
            detail: "Removes the Sleep entry from the power button menu. Part of the recommended set.");
    }
}
