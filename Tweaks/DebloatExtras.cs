using TrapShack.Core;
using Microsoft.Win32;

namespace TrapShack.Tweaks;

// Smaller switches that are one or two registry values each. On is always the changed state, off is Windows' own.
public static partial class Catalog
{
    static IEnumerable<Tweak> DebloatExtras()
    {
        yield return Mk("extra.block-firmware-programs-startup", Category.Debloat, AdvancedGroup,
            "Block firmware programs at startup (WPBT)",
            "Stops the PC's firmware running its maker's programs (anti-theft tools, driver installers) every time Windows starts.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\Session Manager", "DisableWpbtExecution", 1, RegistryValueKind.DWord, null)),
            detail: "PC makers can store a program in the motherboard that Windows runs at every start, even after a clean install. Leave this off if you rely on a laptop's built-in anti-theft tracking.");

        yield return Mk("extra.no-windows-consumer-features", Category.Debloat, Essential,
            "Turn off Windows consumer features",
            "Windows no longer adds sponsored apps to your PC, and suggests fewer of them.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent", "DisableWindowsConsumerFeatures", 1, RegistryValueKind.DWord, null)),
            detail: "Windows no longer adds sponsored apps to your PC, and suggests fewer of them.");

        yield return Mk("extra.no-warnings-unsigned-remote-desktop-files", Category.Customize, "Remote Desktop",
            "Turn off warnings for unsigned Remote Desktop files",
            "No more warning when you open a Remote Desktop (.rdp) file that isn't signed.",
            _ => Verdict.Warn("Those warnings protect against booby-trapped .rdp files sent by email. Only for people who open their own .rdp files."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows NT\\Terminal Services\\Client", "RedirectionWarningDialogVersion", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Microsoft\\Terminal Server Client", "RdpLaunchConsentAccepted", 1, RegistryValueKind.DWord, null)),
            detail: "Windows started asking before it opens such a file in 2026. This brings back the old behaviour.");

        yield return Mk("extra.stop-device-companion-apps-installing", Category.Privacy, "Tracking",
            "Stop device companion apps installing",
            "Plugging in a device (a monitor, a mouse) no longer downloads its maker's app and icons from the internet.",
            Sometimes,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\Device Metadata", "PreventDeviceMetadataFromNetwork", 1, RegistryValueKind.DWord, null)),
            detail: "The device works as before with its normal driver. You can still get the maker's app yourself.");

        yield return Mk("extra.show-battery-percentage-taskbar", Category.Customize, "Taskbar",
            "Show the battery percentage in the taskbar",
            "The exact charge is written beside the battery icon.",
            Sometimes,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "IsBatteryPercentageEnabled", 1, RegistryValueKind.DWord, null)),
            detail: "The exact charge is written beside the battery icon.");

        yield return Mk("extra.always-show-scrollbars", Category.Customize, "Appearance",
            "Always show scrollbars",
            "Scrollbars stay visible instead of hiding when you're not using them.",
            Sometimes,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Accessibility", "DynamicScrollbars", 0, RegistryValueKind.DWord, 1)),
            detail: "By default they shrink to a thin line until you point at them.");

        yield return Mk("extra.no-bing-results-start-search", Category.Customize, "Search",
            "Turn off Bing results in Start search",
            "Searching from Start only shows what's on this PC, not Bing web results.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Search", "BingSearchEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Sets BingSearchEnabled to 0 for your account. Switch it off to bring web results back.");

        yield return Mk("extra.no-sign-in-blur", Category.Customize, "Lock screen",
            "Turn off the sign-in screen blur",
            "The sign-in screen shows your lock screen picture sharp instead of blurred.",
            Sometimes,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\System", "DisableAcrylicBackgroundOnLogon", 1, RegistryValueKind.DWord, null)),
            detail: "You see your picture clearly behind the password or PIN box. Switching it off brings back Windows' default, a blurred picture.");

        yield return Mk("extra.hide-settings-home-page", Category.Customize, "Settings app",
            "Hide the Settings Home page",
            "Settings opens straight on System instead of the Home page with its suggestions.",
            Sometimes,
            L(new SettingsPageAction(RegistryHive.CurrentUser, "home"),
              new SettingsPageAction(RegistryHive.LocalMachine, "home")),   // a machine-wide list, when there is one, wins over the personal one
            detail: "Adds the Home page to the list of hidden Settings pages. Switching it off takes just that page out of the list again.");

        yield return Mk("extra.classic-s3-sleep", Category.Customize, "Power",
            "Use classic S3 sleep instead of Modern Standby",
            "Sleep fully powers down the processor instead of staying half-awake, so laptops don't drain or heat up in a bag.",
            _ => Verdict.Warn("Only works if the PC's firmware supports S3. If it doesn't, Sleep disappears from the power menu until you switch this off again."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\Power", "PlatformAoAcOverride", 0, RegistryValueKind.DWord, null)),
            detail: "The PC uses almost no power while it sleeps, takes a second or two longer to wake, and gets no mail or updates meanwhile. It only works if your PC's firmware still has S3 sleep. Needs a restart. Switching it off brings Modern Standby back.", restart: true);

        yield return Mk("extra.no-network-during-modern-standby", Category.Customize, "Power",
            "No network during Modern Standby (plugged in)",
            "While asleep on Modern Standby, the PC stops using the network when plugged in.",
            Sometimes,
            L(new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\f15576e8-98b7-4186-b944-eafa664402d9", "ACSettingIndex", 0, RegistryValueKind.DWord, null),
              // Windows only reads this policy machine-wide; the per-user value above stays so older backups still undo
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Power\\PowerSettings\\f15576e8-98b7-4186-b944-eafa664402d9", "ACSettingIndex", 0, RegistryValueKind.DWord, null)),
            detail: "Sets the plugged-in value of the \"network connectivity in standby\" power policy to off. Switching it off removes the policy.");
    }
}
