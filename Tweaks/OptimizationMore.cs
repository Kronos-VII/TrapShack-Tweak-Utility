using TrapShack.Core;
using Microsoft.Win32;

namespace TrapShack.Tweaks;

// More privacy, sound and gaming settings, each with Windows' own value for undo.
public static partial class Catalog
{
    static IEnumerable<Tweak> OptimizationMore()
    {
        yield return Mk("opt.gpu-priority-games", Category.Gaming, "Graphics",
            "GPU priority for games",
            "Makes sure games have GPU priority 8, the value Windows ships with.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "Software\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "GPU Priority", 8, RegistryValueKind.DWord, 8)),
            detail: "Windows itself gives games GPU priority 8, so this is usually on from the start. It puts 8 back when another program changed it. Microsoft's own documentation says Windows doesn't use this value yet, so don't expect a difference. Restore puts your previous value back.");

        yield return Mk("opt.no-advertising-id", Category.Privacy, "Privacy & security",
            "Turn off the advertising ID",
            "Apps no longer get an ID of yours to pick ads with.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\CPSS\\Store\\AdvertisingInfo", "Value", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Windows\\AdvertisingInfo", "DisabledByGroupPolicy", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\AdvertisingInfo", "DisabledByGroupPolicy", 1, RegistryValueKind.DWord, null)),
            detail: "Apps no longer get an ID of yours to pick ads with. Restore puts your previous values back.");

        yield return Mk("opt.no-personal-typing-dictionary", Category.Privacy, "Speech & inking",
            "Stop the personal typing dictionary",
            "Stops Windows building a personal dictionary from what you type and write.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\CPSS\\Store\\InkingAndTypingPersonalization", "Value", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Personalization\\Settings", "AcceptedPrivacyPolicy", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection", 1, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\InputPersonalization\\TrainedDataStore", "HarvestContacts", 0, RegistryValueKind.DWord, 1)),
            detail: "Stops Windows building a personal dictionary from what you type and write. Restore puts your previous values back.");

        yield return Mk("opt.least-diagnostic-data", Category.Privacy, "Diagnostics & feedback",
            "Set diagnostic data to the minimum",
            "Sets the diagnostic data level to the lowest Windows allows and turns off app telemetry.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Diagnostics\\DiagTrack", "ShowedToastAtLevel", 1, RegistryValueKind.DWord, 3),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry", 1, RegistryValueKind.DWord, null, AtMostRequired),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection", "AllowTelemetry", 1, RegistryValueKind.DWord, 3, AtMostRequired),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection", "AllowTelemetry", 1, RegistryValueKind.DWord, 3, AtMostRequired),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection", "MaxTelemetryAllowed", 1, RegistryValueKind.DWord, 3, AtMostRequired),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection", "MaxTelemetryAllowed", 1, RegistryValueKind.DWord, 3, AtMostRequired),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry", 1, RegistryValueKind.DWord, null, AtMostRequired),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "AITEnable", 0, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "AITEnable", 0, RegistryValueKind.DWord, null)),
            detail: "Sets the diagnostic data level to the lowest Windows allows and turns off app telemetry. Restore puts your previous values back.");

        yield return Mk("opt.no-typing-data-to-microsoft", Category.Privacy, "Diagnostics & feedback",
            "Don't send inking and typing data",
            "Stops inking and typing samples being sent to improve Windows.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Input\\TIPC", "Enabled", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\CPSS\\Store\\ImproveInkingAndTyping", "Value", 0, RegistryValueKind.DWord, 1)),
            detail: "Stops inking and typing samples being sent to improve Windows. Restore puts your previous values back.");

        yield return Mk("opt.no-feedback-questions", Category.Privacy, "Diagnostics & feedback",
            "Stop Windows asking for feedback",
            "Turns off the feedback pop-ups.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "DoNotShowFeedbackNotifications", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "DoNotShowFeedbackNotifications", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Microsoft\\Siuf\\Rules", "NumberOfSIUFInPeriod", 0, RegistryValueKind.DWord, null)),
            detail: "Turns off the feedback pop-ups. Restore puts your previous values back.");

        yield return Mk("opt.keep-volume-during-calls", Category.Customize, "Sound",
            "Don't lower other sounds during calls",
            "Stops Windows turning down your music and games when it detects a call.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Multimedia\\Audio", "UserDuckingPreference", 3, RegistryValueKind.DWord, 1)),
            detail: "The same as Control Panel > Sound > Communications > Do nothing. By default Windows lowers everything else by 80%.");

        yield return Mk("opt.no-drivers-from-windows-update", Category.Updates, "Update behaviour",
            "Keep drivers out of Windows Update",
            "Stops Windows Update installing hardware drivers with quality updates.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", 1, RegistryValueKind.DWord, null)),
            detail: "A driver you installed yourself is no longer replaced by an older one from Windows Update. Install graphics and other drivers from the maker's own site or with the Drivers page instead. Restore removes the policy.");
    }
}
