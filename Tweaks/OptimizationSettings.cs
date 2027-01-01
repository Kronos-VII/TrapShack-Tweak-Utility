using TrapShack.Core;
using Microsoft.Win32;

namespace TrapShack.Tweaks;

// Gaming, privacy, notification, sound and update settings, each with Windows' own value for undo. Every setting with a recommended value is part of the recommended set, and a few that
// weaken security or break common features are marked Caution and never applied by "Apply recommended".
public static partial class Catalog
{
    static IEnumerable<Tweak> OptimizationSettings()
    {
        yield return Mk("opt.game-mode", Category.Gaming, "Game experience",
            "Game Mode",
            "Windows puts the game you are playing first and holds back updates and other background work",
            s => s.PriorityManager != null
                ? Verdict.Opt($"{s.PriorityManager} manages your games' priorities itself, so Apply recommended leaves Game Mode as you have it.")
                : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\GameBar", "AutoGameModeEnabled", 1, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\GameBar", "AllowAutoGameMode", 1, RegistryValueKind.DWord, null)),
            detail: "Windows puts the game you are playing first and holds back updates and other background work. Recommended for most PCs.");

        yield return Mk("opt.no-webview2-windows-search", Category.Performance, "Performance tweaks",
            "Turn off WebView2 in Windows Search",
            "Windows Search stops starting Edge processes to show its results, which saves memory.",
            _ => Verdict.Rec("Uses an undocumented Windows feature override that a Windows update may change."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\FeatureManagement\\Overrides\\8\\1694661260", "EnabledState", 1),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\FeatureManagement\\Overrides\\8\\1694661260", "EnabledStateOptions", 0, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\FeatureManagement\\Overrides\\8\\1694661260", "Variant", 0, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\FeatureManagement\\Overrides\\8\\1694661260", "VariantPayload", 0, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\FeatureManagement\\Overrides\\8\\1694661260", "VariantPayloadKind", 0, RegistryValueKind.DWord, null)),
            detail: "Windows Search stops starting Edge processes to show its results, which saves memory. It flips one of Windows' hidden feature switches (number 37926450). Microsoft doesn't describe it, so an update could make it do nothing. Recommended for most PCs.");

        yield return Mk("opt.older-nvidia-sharpening", Category.Gaming, "Graphics",
            "NVIDIA's older sharpening filter",
            "Brings back the older NVIDIA image sharpening filter. Only older drivers use it; newer ones have sharpening in their own control panel.",
            s => s.HasNvidiaGpu ? Verdict.Rec() : Verdict.No("Needs an NVIDIA graphics card."),
            L(new RegistryAction(RegistryHive.LocalMachine, "Software\\NVIDIA Corporation\\Global\\FTS", "EnableGR535", 0, RegistryValueKind.DWord, 1)),
            detail: "Brings back the older NVIDIA image sharpening filter. Only older drivers use it; newer ones have sharpening in their own control panel. Part of the recommended set.");

        yield return Mk("opt.no-virtualization-based-security", Category.Privacy, "Security",
            "Turn off Virtualization Based Security (VBS)",
            "VBS keeps Windows' secrets in a walled-off part of memory. Without it some games run a little faster, but malware has an easier time",
            _ => Verdict.Warn("Turns off a Windows security feature (VBS). Some anti-cheats (Vanguard, FACEIT) require it and will block their games without it."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\DeviceGuard", "EnableVirtualizationBasedSecurity", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\DeviceGuard", "RequirePlatformSecurityFeatures", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\DeviceGuard", "Locked", 0, RegistryValueKind.DWord, 0)),
            detail: "VBS keeps Windows' secrets in a walled-off part of memory. Without it some games run a little faster, but malware has an easier time. TrapShack never applies this automatically.", restart: true, risk: Risk.Advanced);

        yield return Mk("opt.no-memory-integrity", Category.Privacy, "Security",
            "Turn off Memory Integrity (HVCI)",
            "Memory Integrity checks every driver before it may run. Without it some games run a little faster, but a bad driver can do more harm",
            _ => Verdict.Warn("Turns off Memory Integrity, a Windows security feature. Some anti-cheats (Vanguard, FACEIT) require it and will block their games without it."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity", "Enabled", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity", "Locked", 0, RegistryValueKind.DWord, 0),
              new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity", "WasEnabledBy", 0, RegistryValueKind.DWord, 2)),
            detail: "Memory Integrity checks every driver before it may run. Without it some games run a little faster, but a bad driver can do more harm. TrapShack never applies this automatically.", restart: true, risk: Risk.Advanced);

        yield return Mk("opt.service-start-wait", Category.Performance, "System services",
            "Standard waiting time for services",
            "Sets how long Windows waits for a service to start back to its standard 30 seconds",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control", "ServicesPipeTimeout", 30000, RegistryValueKind.DWord, null)),
            detail: "A service that hangs while Windows starts is given up on after 30 seconds. This replaces a longer wait another tool may have set. Switching it off puts back what was there.");

        yield return Mk("opt.no-prefetch", Category.Performance, "System services",
            "Turn off Prefetch",
            "Windows stops loading often-used apps into memory ahead of time. Meant for SSDs; a hard drive is better off with it.",
            s => s.SystemDriveIsSsd switch
            {
                true => Verdict.Rec("Windows is on an SSD, where Prefetch gives almost nothing."),
                false => Verdict.Warn("Slows app launches on a hard disk."),
                _ => Verdict.Opt(),
            },
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "EnablePrefetcher", 0, RegistryValueKind.DWord, 3)),
            detail: "Windows stops loading often-used apps into memory ahead of time. Meant for SSDs; a hard drive is better off with it. Recommended only when Windows is on an SSD.", risk: Risk.Advanced);

        yield return Mk("opt.printing-on-demand", Category.Performance, "System services",
            "Don't start the print service with Windows",
            "The print service no longer starts with Windows. Only for PCs that never print.",
            _ => Verdict.Warn("Printing stops working until the spooler is started. Only use if you never print."),
            L(new ServiceAction("Spooler", "demand", "auto")),
            detail: "The print service no longer starts with Windows. Only for PCs that never print. Windows calls it \"Print Spooler\". TrapShack never applies this automatically.", restart: true, risk: Risk.Advanced);

        yield return Mk("opt.phone-linking-on-demand", Category.Performance, "System services",
            "Start phone linking only when it's needed",
            "The service behind phone linking and nearby sharing starts only when something needs it.",
            Always,
            L(new ServiceAction("CDPSvc", "demand", "delayed-auto"),
              new ServiceAction("CDPUserSvc", "demand", "auto")),
            detail: "The service behind phone linking and nearby sharing starts only when something needs it. Windows calls it \"Connected Devices Platform Service\". Part of the recommended set.", restart: true, confirm: "Night light may stop working, and Phone Link, nearby sharing and the shared clipboard can take a moment longer to connect. Leave this off if you use Night light.");

        yield return Mk("opt.vr-headset-on-demand", Category.Performance, "System services",
            "Start Mixed Reality only when it's needed",
            "Its service starts only when a Windows Mixed Reality headset needs it.",
            Always,
            L(new ServiceAction("MixedRealityOpenXRSvc", "demand", "demand")),
            detail: "Its service starts only when a Windows Mixed Reality headset needs it. Windows calls it \"Windows Mixed Reality OpenXR Service\". Recommended for most PCs.", restart: true);

        yield return Mk("opt.no-ai-fabric-service", Category.Performance, "System services",
            "Windows AI Fabric Service",
            "The service that runs Windows' AI features (WSAIFabricSvc). Nothing else needs it",
            Always,
            L(new ServiceAction("WSAIFabricSvc", ServiceAction.Disabled, "auto")),
            detail: "The service that runs Windows' AI features (WSAIFabricSvc). Nothing else needs it. Recommended for most PCs.", restart: true);

        yield return Mk("opt.no-disk-diagnostic-data-collector-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Disk Diagnostic data collector task",
            "Windows no longer gathers your drives' health readings to send to Microsoft",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\DiskDiagnostic\\Microsoft-Windows-DiskDiagnosticDataCollector")),
            detail: "Windows no longer gathers your drives' health readings to send to Microsoft. Recommended for most PCs.");

        yield return Mk("opt.no-error-reporting-queue-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Error Reporting queue task",
            "Stops the task that sends waiting crash reports to Microsoft.",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Windows Error Reporting\\QueueReporting")),
            detail: "Stops the task that sends waiting crash reports to Microsoft. Recommended for most PCs.");

        yield return Mk("opt.no-software-quality-metrics-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Software Quality Metrics task",
            "Windows no longer sends Microsoft figures on how well its programs run",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\PI\\Sqm-Tasks")),
            detail: "Windows no longer sends Microsoft figures on how well its programs run. Recommended for most PCs.");

        yield return Mk("opt.no-mar-backup-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the program list backup task",
            "Windows no longer keeps a spare list of the programs you installed",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Application Experience\\MareBackup")),
            detail: "Windows no longer keeps a spare list of the programs you installed. Windows calls it \"MareBackup\". Recommended for most PCs.");

        yield return Mk("opt.no-startup-app-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Startup App task",
            "Windows no longer checks in the background which programs start with it",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Application Experience\\StartupAppTask")),
            detail: "Windows no longer checks in the background which programs start with it. Recommended for most PCs.");

        yield return Mk("opt.no-maps-update-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Maps update task",
            "Downloaded maps are no longer refreshed by themselves. You only notice it if you use maps offline",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Maps\\MapsUpdateTask", shippedOff: true)),
            detail: "Downloaded maps are no longer refreshed by themselves. You only notice it if you use maps offline. Recommended for most PCs.");

        yield return Mk("opt.no-autochk-proxy-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the AutoChk Proxy task",
            "Windows no longer uploads results of its start-up drive check. The check itself still runs",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Autochk\\Proxy")),
            detail: "Windows no longer uploads results of its start-up drive check. The check itself still runs. Recommended for most PCs.");

        yield return Mk("opt.no-family-safety-monitor-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Family Safety monitor task",
            "The background check for Family Safety stops. Leave it on if a child's account on this PC has limits",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Shell\\FamilySafetyMonitor")),
            detail: "The background check for Family Safety stops. Leave it on if a child's account on this PC has limits. Part of the recommended set.");

        yield return Mk("opt.no-power-efficiency-diagnostics-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Power Efficiency Diagnostics task",
            "Windows no longer measures now and then what uses the most power on this PC",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\Power Efficiency Diagnostics\\AnalyzeSystem")),
            detail: "Windows no longer measures now and then what uses the most power on this PC. Recommended for most PCs.");

        yield return Mk("opt.no-windows-ai-tasks", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Windows AI (Recall) tasks",
            "The background jobs that set up Recall and other Windows AI no longer start",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Windows\\WindowsAI\\RecallConfiguration"),
              new ScheduledTaskAction("\\Microsoft\\Windows\\WindowsAI\\RecallPipeline")),
            detail: "The background jobs that set up Recall and other Windows AI no longer start. Recommended for most PCs.");

        yield return Mk("opt.no-office-actions-server-task", Category.Privacy, "Telemetry scheduled tasks",
            "Turn off the Office Actions Server task",
            "Office no longer starts its AI helper in the background",
            Always,
            L(new ScheduledTaskAction("\\Microsoft\\Office\\Office Actions Server")),
            detail: "Office no longer starts its AI helper in the background. Recommended for most PCs.");

        yield return Mk("opt.smooth-text", Category.Performance, "Visual effects",
            "Smooth text",
            "Letters are drawn with soft edges, which makes them easier to read",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Desktop", "FontSmoothing", "2", RegistryValueKind.String, "2")),
            detail: "Letters are drawn with soft edges, which makes them easier to read. Part of the recommended set.", restart: true);

        yield return Mk("opt.no-narrator-shortcut", Category.Customize, "Accessibility shortcuts",
            "Turn off the Narrator shortcut (Win+Ctrl+Enter)",
            "Win+Ctrl+Enter no longer starts Narrator by accident.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Narrator\\NoRoam", "WinEnterLaunchEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Win+Ctrl+Enter no longer starts Narrator by accident. Part of the recommended set.");

        yield return Mk("opt.no-filter-keys-shortcut", Category.Customize, "Accessibility shortcuts",
            "Turn off the Filter Keys shortcut (hold Right Shift 8 s)",
            "A long press on right Shift no longer offers Filter Keys, which ignores quick key presses.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Accessibility\\Keyboard Response", "Flags", "2", RegistryValueKind.String, "126")),
            detail: "A long press on right Shift no longer offers Filter Keys, which ignores quick key presses. Part of the recommended set.");

        yield return Mk("opt.no-toggle-keys-shortcut", Category.Customize, "Accessibility shortcuts",
            "Turn off the Toggle Keys shortcut (hold Num Lock 5 s)",
            "Holding Num Lock for 5 seconds no longer turns on Toggle Keys and its beeps.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Accessibility\\ToggleKeys", "Flags", "34", RegistryValueKind.String, "62")),
            detail: "Holding Num Lock for 5 seconds no longer turns on Toggle Keys and its beeps. Part of the recommended set.");

        yield return Mk("opt.no-mouse-keys-shortcut", Category.Customize, "Accessibility shortcuts",
            "Turn off the Mouse Keys shortcut (Alt+Shift+Num Lock)",
            "Alt+Shift+Num Lock no longer lets the number pad move the mouse pointer.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Accessibility\\MouseKeys", "Flags", "58", RegistryValueKind.String, "62",
                // 58 = Windows' 62 with only the shortcut bit (4) cleared
                matcher: v => v is string f && int.TryParse(f, out var n) && (n & 4) == 0)),
            detail: "Alt+Shift+Num Lock no longer lets the number pad move the mouse pointer. Part of the recommended set.");

        yield return Mk("opt.never-ask-permission", Category.Privacy, "Security",
            "Never ask for permission (UAC)",
            "Programs get administrator rights without Windows asking you first.",
            _ => Verdict.Warn("A security setting: Windows would stop asking before programs make admin-level changes, which lowers protection from malware. Never applied automatically."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", "ConsentPromptBehaviorAdmin", 0, RegistryValueKind.DWord, 5),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", "PromptOnSecureDesktop", 0, RegistryValueKind.DWord, 1)),
            detail: "Programs get administrator rights without Windows asking you first, so malware you open gets them too. TrapShack never applies this automatically.", risk: Risk.Advanced);

        yield return Mk("opt.no-bitlocker-automatic-encryption", Category.Privacy, "Security",
            "Turn off BitLocker automatic encryption",
            "Stops Windows encrypting drives with BitLocker by itself. A drive that is already encrypted stays encrypted.",
            s => s.IsLaptop ? Verdict.Warn("Automatic encryption protects your files if the laptop is lost or stolen. Leave this off.")
               : s.IsVirtualMachine ? Verdict.Opt("A virtual machine's drive is protected by the host instead.")
               : Verdict.Rec("Stops Windows encrypting this desktop's drive by itself, for example after a reset or reinstall."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\BitLocker", "PreventDeviceEncryption", 1, RegistryValueKind.DWord, 0)),
            detail: "Stops Windows encrypting drives with BitLocker by itself. A drive that is already encrypted stays encrypted. Part of the recommended set.", risk: Risk.Advanced);

        yield return Mk("opt.no-automatic-maintenance", Category.Privacy, "Security",
            "Turn off Automatic Maintenance",
            "Windows no longer runs its maintenance tasks while the PC is idle.",
            _ => Verdict.Opt("Windows also stops optimizing your drives by itself. Do that now and then with Windows' own Optimize Drives."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Schedule\\Maintenance", "MaintenanceDisabled", 1, RegistryValueKind.DWord, 0)),
            detail: "Windows no longer runs its maintenance tasks while the PC is idle. That includes drive optimizing (TRIM on an SSD) and system diagnostics. Windows already stops this work as soon as you use the PC, so turning it off won't make games faster. Windows updates and Defender's live protection carry on.", risk: Risk.Advanced);

        yield return Mk("opt.no-smart-app-control", Category.Privacy, "Security",
            "Turn off Smart App Control",
            "Windows no longer blocks apps it doesn't know or trust.",
            _ => Verdict.Warn("Turns off Smart App Control for good. Windows cannot switch it back on without a reset."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SYSTEM\\CurrentControlSet\\Control\\CI\\Policy", "VerifiedAndReputablePolicyState", 0, RegistryValueKind.DWord, 2)),
            confirm: "This can't be undone: once Smart App Control is off, Windows only lets it back on after a reset or reinstall.",
            detail: "Windows no longer blocks apps it doesn't know or trust. TrapShack never applies this automatically.", risk: Risk.Advanced);

        yield return Mk("opt.allow-own-powershell-scripts", Category.Privacy, "Security",
            "Allow your own PowerShell scripts",
            "Lets PowerShell scripts made on this PC run. Downloaded ones still need a signature.",
            _ => Verdict.Warn("A security setting: lets local PowerShell scripts run (downloaded ones must be signed). Never applied automatically."),
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\PowerShell\\1\\ShellIds\\Microsoft.PowerShell", "ExecutionPolicy", "RemoteSigned", RegistryValueKind.String, "Restricted"),
              new RegistryAction(RegistryHive.LocalMachine, "Software\\Microsoft\\PowerShell\\1\\ShellIds\\Microsoft.PowerShell", "ExecutionPolicy", "RemoteSigned", RegistryValueKind.String, "Restricted")),
            detail: "Lets PowerShell scripts made on this PC run. Downloaded ones still need a signature. TrapShack never applies this automatically.", risk: Risk.Advanced);

        yield return Mk("opt.no-suggested-apps-sharing", Category.Privacy, "Ads & promotional content",
            "Turn off suggested apps when sharing",
            "No more Store apps among the places you can share to.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\CDP", "EnablePromotionalAppsForShare", 0, RegistryValueKind.DWord, null)),
            detail: "Sharing itself keeps working. Recommended for most PCs.");

        yield return Mk("opt.no-get-started-app", Category.Privacy, "Ads & promotional content",
            "Turn off the Get Started app",
            "Windows' Get Started app is switched off, so it doesn't open after a new account signs in.",
            s => s.Build >= 22000 ? Verdict.Rec() : Verdict.No("The Get Started app is part of Windows 11."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent", "DisableGetStarted", 1, RegistryValueKind.DWord, null)),
            detail: "The app with tips for a new PC no longer opens by itself. Restore brings it back. Recommended for most PCs.");

        yield return Mk("opt.no-subscribed-promotional-content", Category.Privacy, "Ads & promotional content",
            "Turn off subscribed promotional content",
            "Stops promotional content from Microsoft and its partners across Windows.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContentEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Stops promotional content from Microsoft and its partners across Windows. Recommended for most PCs.");

        yield return Mk("opt.no-windows-content-delivery", Category.Privacy, "Ads & promotional content",
            "Turn off Windows content delivery",
            "Stops Windows delivering promotional content and installing suggested apps on its own.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "ContentDeliveryAllowed", 0, RegistryValueKind.DWord, 1)),
            detail: "No more apps you didn't ask for appearing in Start. Windows Spotlight lock-screen pictures can stop changing while this is on. Recommended for most PCs.");

        yield return Mk("opt.no-promotional-feature-management", Category.Privacy, "Ads & promotional content",
            "Turn off promotional feature management",
            "Microsoft can no longer turn on promotions and app installs for your account from afar.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "FeatureManagementEnabled", 0, RegistryValueKind.DWord, 0)),
            detail: "You keep every feature you have now. Only what Microsoft would switch on for your account later is stopped. Recommended for most PCs.");

        yield return Mk("opt.stop-pc-maker-apps-installing-themselves", Category.Privacy, "Ads & promotional content",
            "Stop PC-maker apps installing themselves",
            "Stops your PC's manufacturer from automatically installing its apps.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "OemPreInstalledAppsEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Your PC's maker can no longer add its own apps to your account. Apps already installed stay; remove them on the Debloat apps page. Recommended for most PCs.");

        yield return Mk("opt.stop-suggested-apps-installing-themselves", Category.Privacy, "Ads & promotional content",
            "Stop suggested apps installing themselves",
            "Stops Microsoft automatically installing suggested apps.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "PreInstalledAppsEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "No new games or trial apps appear in Start by themselves. Apps already installed stay; remove them on the Debloat apps page. Recommended for most PCs.");

        yield return Mk("opt.stop-tracking-pre-installed-apps", Category.Privacy, "Ads & promotional content",
            "Stop tracking pre-installed apps",
            "Windows forgets whether the apps it came with were ever added to your account.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "PreInstalledAppsEverEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "You won't see a difference by itself: it goes with the two settings that stop apps installing themselves. Switching it off goes back to Windows' default. Recommended for most PCs.");

        yield return Mk("opt.stop-pc-being-locked", Category.Customize, "Lock screen",
            "Stop the PC from being locked (Win+L)",
            "Win+L, the Start menu and Ctrl+Alt+Del can no longer lock this PC.",
            _ => Verdict.Warn("Blocks Win+L, so you can no longer lock the PC."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon", "DisableLockWorkstation", 1, RegistryValueKind.DWord, 0)),
            detail: "Win+L, the Start menu and Ctrl+Alt+Del can no longer lock this PC. TrapShack never applies this automatically.", risk: Risk.Advanced);

        yield return Mk("opt.no-windows-spotlight-lock-screen", Category.Customize, "Lock screen",
            "Turn off Windows Spotlight on the lock screen",
            "The lock screen keeps one picture in place of the changing Windows Spotlight ones.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "RotatingLockScreenEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "The lock screen keeps one picture in place of the changing Windows Spotlight ones. Recommended for most PCs.");

        yield return Mk("opt.no-settings-app-notifications", Category.Privacy, "Privacy & security",
            "Turn off Settings app notifications",
            "Settings stops showing account notices, such as asking you to sign in again or back up the PC.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\SystemSettings\\AccountNotifications", "EnableAccountNotifications", 0, RegistryValueKind.DWord, 1)),
            detail: "Settings stops showing account notices, such as asking you to sign in again or back up the PC. Recommended for most PCs.");

        yield return Mk("opt.no-narrator-online-services", Category.Privacy, "Speech & inking",
            "Turn off Narrator online services",
            "Narrator no longer uses Microsoft's cloud for picture descriptions and extra voices.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Narrator\\NoRoam", "OnlineServicesEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Narrator no longer uses Microsoft's cloud for picture descriptions and extra voices. Recommended for most PCs.");

        yield return Mk("opt.no-narrator-scripting-support", Category.Privacy, "Speech & inking",
            "Turn off Narrator scripting support",
            "Narrator can no longer run scripts.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Narrator\\NoRoam", "ScriptingEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Narrator can no longer run scripts. Recommended for most PCs.");

        yield return Mk("opt.block-apps-account-info", Category.Privacy, "App permissions",
            "Block apps from your account info",
            "Apps can no longer read your name, picture and other account details.",
            _ => Verdict.Rec("Apps can no longer read your name and account picture."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\userAccountInformation", "Value", "Deny", RegistryValueKind.String, "Allow")),
            detail: "Apps can no longer read your name, picture and other account details. Part of the recommended set.", risk: Risk.Advanced);

        yield return Mk("opt.block-apps-reading-other-apps-diagnostic", Category.Privacy, "App permissions",
            "Block apps from reading other apps' diagnostic info",
            "Apps can no longer see diagnostic details of the other apps you run.",
            _ => Verdict.Rec("Task Manager-style apps lose access to other apps' diagnostics."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\appDiagnostics", "Value", "Deny", RegistryValueKind.String, "Allow")),
            detail: "Apps can no longer see diagnostic details of the other apps you run. Part of the recommended set.", risk: Risk.Advanced);

        yield return Mk("opt.no-recall-snapshots", Category.Privacy, "Windows AI",
            "Turn off Recall snapshots",
            "Recall can no longer save pictures of what is on your screen.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "TurnOffSavingSnapshots", 1, RegistryValueKind.DWord, null),
              // the name Microsoft gives this policy; the one above is from before Recall came out
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis", 1, RegistryValueKind.DWord, null)),
            detail: "Recall can no longer save pictures of what is on your screen. Recommended for most PCs.");

        yield return Mk("opt.no-ai-agent-settings", Category.Privacy, "Windows AI",
            "Turn off the AI agent in Settings",
            "Removes the AI agent from Windows Settings.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableSettingsAgent", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the AI agent from Windows Settings. Recommended for most PCs.");

        yield return Mk("opt.no-ai-agent-connectors", Category.Privacy, "Windows AI",
            "Turn off AI agent connectors",
            "AI agents can no longer use connectors to reach other apps and services.",
            _ => Verdict.No("Windows has no such switch on home PCs. Its own is in Settings > System > AI components, and is off unless you turned it on."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAgentConnectors", 1, RegistryValueKind.DWord, null)),
            detail: "AI agents can no longer use connectors to reach other apps and services.");

        yield return Mk("opt.no-ai-agent-workspaces", Category.Privacy, "Windows AI",
            "Turn off AI agent workspaces",
            "AI agents can no longer work in a workspace of their own in Windows.",
            _ => Verdict.No("Windows has no such switch on home PCs. Its own is in Settings > System > AI components, and is off unless you turned it on."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAgentWorkspaces", 1, RegistryValueKind.DWord, null)),
            detail: "AI agents can no longer work in a workspace of their own in Windows.");

        yield return Mk("opt.no-remote-ai-agent-connectors", Category.Privacy, "Windows AI",
            "Turn off remote AI agent connectors",
            "AI agents can no longer use connectors that run on other computers.",
            _ => Verdict.No("Windows has no such switch on home PCs. Its own is in Settings > System > AI components, and is off unless you turned it on."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableRemoteAgentConnectors", 1, RegistryValueKind.DWord, null)),
            detail: "AI agents can no longer use connectors that run on other computers.");

        yield return Mk("opt.no-copilot-key", Category.Privacy, "Windows AI",
            "Turn off the Copilot key",
            "The Copilot key on the keyboard no longer opens Copilot.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CopilotKey", "SetCopilotHardwareKey", "", RegistryValueKind.String, null),
              // the documented policy, which Windows reads for the signed-in account: an empty app makes the key open Search
              new RegistryAction(RegistryHive.CurrentUser, "SOFTWARE\\Policies\\Microsoft\\Windows\\CopilotKey", "SetCopilotHardwareKey", "", RegistryValueKind.String, null)),
            detail: "The Copilot key on the keyboard no longer opens Copilot. Recommended for most PCs.");

        yield return Mk("opt.no-copilot-runtime", Category.Privacy, "Windows AI",
            "Turn off the Copilot runtime",
            "Stops the Copilot runtime from running in Windows.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "AllowCopilotRuntime", 0, RegistryValueKind.DWord, null)),
            detail: "Stops the Copilot runtime from running in Windows. Recommended for most PCs.");

        yield return Mk("opt.make-copilot-unavailable-windows", Category.Privacy, "Windows AI",
            "Make Copilot unavailable in Windows",
            "Takes Copilot out of the Windows desktop and taskbar.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\Shell\\Copilot", "IsCopilotAvailable", 0, RegistryValueKind.DWord, 0)),
            detail: "Takes Copilot out of the Windows desktop and taskbar. Recommended for most PCs.");

        yield return Mk("opt.no-bing-chat-eligibility", Category.Privacy, "Windows AI",
            "Turn off Bing Chat eligibility",
            "Windows Search no longer offers Bing Chat and Copilot.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\Shell\\Copilot\\BingChat", "IsUserEligible", 0, RegistryValueKind.DWord, 0)),
            detail: "Windows Search no longer offers Bing Chat and Copilot. Recommended for most PCs.");

        yield return Mk("opt.block-apps-generative-ai", Category.Privacy, "Windows AI",
            "Block apps from generative AI",
            "Apps can no longer use Windows' generative AI features.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\generativeAI", "Value", "Deny", RegistryValueKind.String, "Allow"),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy", "LetAppsAccessGenerativeAI", 2, RegistryValueKind.DWord, null)),
            detail: "Apps can no longer use Windows' generative AI features. Recommended for most PCs.");

        yield return Mk("opt.block-apps-windows-ai-models", Category.Privacy, "Windows AI",
            "Block apps from Windows' AI models",
            "Apps can no longer use Windows' AI models, and no usage data about them is kept.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\systemAIModels", "Value", "Deny", RegistryValueKind.String, "Allow"),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy", "LetAppsAccessSystemAIModels", 2, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\systemAIModels", "RecordUsageData", 0, RegistryValueKind.DWord, null)),
            detail: "Apps can no longer use Windows' AI models, and no usage data about them is kept. Recommended for most PCs.");

        yield return Mk("opt.block-copilots-microphone-access", Category.Privacy, "Windows AI",
            "Block Copilot's microphone access",
            "Copilot and the Microsoft 365 app can no longer use the microphone.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\microphone\\Microsoft.Copilot_8wekyb3d8bbwe", "Value", "Deny", RegistryValueKind.String, "Allow"),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\microphone\\Microsoft.MicrosoftOfficeHub_8wekyb3d8bbwe", "Value", "Deny", RegistryValueKind.String, "Allow")),
            detail: "Copilot and the Microsoft 365 app can no longer use the microphone. Recommended for most PCs.");

        yield return Mk("opt.no-paint-image-creator", Category.Privacy, "Windows AI",
            "Turn off Paint Image Creator",
            "Removes the AI Image Creator from Paint.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Paint", "DisableImageCreator", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the AI Image Creator from Paint. Recommended for most PCs.");

        yield return Mk("opt.no-paint-cocreator", Category.Privacy, "Windows AI",
            "Turn off Paint Cocreator",
            "Removes the AI Cocreator from Paint.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Paint", "DisableCocreator", 1, RegistryValueKind.DWord, null)),
            detail: "Removes the AI Cocreator from Paint. Recommended for most PCs.");

        yield return Mk("opt.no-paint-generative-fill", Category.Privacy, "Windows AI",
            "Turn off Paint generative fill",
            "Removes AI generative fill from Paint.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Paint", "DisableGenerativeFill", 1, RegistryValueKind.DWord, null)),
            detail: "Removes AI generative fill from Paint. Recommended for most PCs.");

        yield return Mk("opt.no-paint-generative-erase", Category.Privacy, "Windows AI",
            "Turn off Paint generative erase",
            "Removes AI generative erase from Paint.",
            _ => Verdict.No("Microsoft has no switch for this one in Paint."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Paint", "DisableGenerativeErase", 1, RegistryValueKind.DWord, null)),
            detail: "Removes AI generative erase from Paint.");

        yield return Mk("opt.no-paint-background-removal", Category.Privacy, "Windows AI",
            "Turn off Paint background removal",
            "Removes AI background removal from Paint.",
            _ => Verdict.No("Microsoft has no switch for this one in Paint."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Paint", "DisableRemoveBackground", 1, RegistryValueKind.DWord, null)),
            detail: "Removes AI background removal from Paint.");

        yield return Mk("opt.no-input-insights", Category.Privacy, "Windows AI",
            "Turn off input insights",
            "Windows stops learning from how you type to make suggestions.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\input\\Settings", "InsightsEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Windows stops learning from how you type to make suggestions. Recommended for most PCs.");

        yield return Mk("opt.no-copilot-nudges", Category.Privacy, "Windows AI",
            "Turn off Copilot nudges",
            "Stops the prompts and background notifications that promote Copilot.",
            s => s.Is24H2OrNewer ? Verdict.No("This version of Windows no longer uses this setting.") : Verdict.Rec(),
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowCopilotNudges", 0, RegistryValueKind.DWord, null)),
            detail: "Stops the prompts and background notifications that promote Copilot. Recommended for most PCs.");

        yield return Mk("opt.no-ai-consumer-content", Category.Privacy, "Windows AI",
            "Turn off AI consumer content",
            "Stops AI-picked content and suggestions tied to your Microsoft account.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent", "DisableConsumerAccountStateContent", 1, RegistryValueKind.DWord, null)),
            detail: "Stops AI-picked content and suggestions tied to your Microsoft account. Recommended for most PCs.");

        yield return Mk("opt.no-edge-sidebar", Category.Privacy, "Microsoft Edge AI",
            "Turn off the Edge sidebar",
            "Edge no longer shows the bar with Copilot and other apps on its right side.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "HubsSidebarEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "The strip of icons beside the page is gone, so websites get the full width. Restart Edge to see it. It uses Microsoft's own Edge policy.");

        yield return Mk("opt.no-edge-copilot-page-reading-cdp", Category.Privacy, "Microsoft Edge AI",
            "Stop Edge Copilot reading pages (CDP)",
            "Closes a second way for Copilot to read pages: Edge's developer interface (CDP).",
            _ => Verdict.No("Edge dropped this in version 133. \"Stop Edge Copilot reading pages\" does the job now."),
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "CopilotCDPPageContext", 0, RegistryValueKind.DWord, null)),
            detail: "Closes a second way for Copilot to read pages: Edge's developer interface (CDP).");

        yield return Mk("opt.no-edge-copilot-page-reading", Category.Privacy, "Microsoft Edge AI",
            "Stop Edge Copilot reading pages",
            "Copilot can no longer read the page you have open in Edge.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "CopilotPageContext", 0, RegistryValueKind.DWord, null)),
            detail: "Copilot can no longer read the page you have open in Edge. Recommended for most PCs.");

        yield return Mk("opt.no-edge-copilot-page-reading-work", Category.Privacy, "Microsoft Edge AI",
            "Stop Edge Copilot reading pages (work accounts)",
            "Copilot for work accounts can no longer read the page you have open in Edge.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "EdgeEntraCopilotPageContext", 0, RegistryValueKind.DWord, null)),
            detail: "Copilot for work accounts can no longer read the page you have open in Edge. Recommended for most PCs.");

        yield return Mk("opt.hide-m365-copilot-icon-edge", Category.Privacy, "Microsoft Edge AI",
            "Hide the Microsoft 365 Copilot icon in Edge",
            "Edge's toolbar no longer has the button for work and school Copilot.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "Microsoft365CopilotChatIconEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Edge's toolbar no longer has the button for work and school Copilot. Recommended for most PCs.");

        yield return Mk("opt.no-edge-ai-history-search", Category.Privacy, "Microsoft Edge AI",
            "Turn off Edge AI history search",
            "Edge searches your history without AI.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "EdgeHistoryAISearchEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Edge searches your history without AI. Recommended for most PCs.");

        yield return Mk("opt.no-edge-inline-ai-writing", Category.Privacy, "Microsoft Edge AI",
            "Turn off Edge inline AI writing",
            "Edge stops offering to write text for you with AI.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "ComposeInlineEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Edge stops offering to write text for you with AI. Recommended for most PCs.");

        yield return Mk("opt.no-edge-on-device-ai", Category.Privacy, "Microsoft Edge AI",
            "Turn off Edge's local AI model",
            "Edge no longer downloads and uses its own AI model on this PC.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "GenAILocalFoundationalModelSettings", 1, RegistryValueKind.DWord, null)),
            detail: "Edge no longer downloads and uses its own AI model on this PC. Recommended for most PCs.");

        yield return Mk("opt.no-edge-ai-for-websites", Category.Privacy, "Microsoft Edge AI",
            "Turn off Edge's built-in AI APIs",
            "Websites can no longer use the AI features built into Edge.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "BuiltInAIAPIsEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Websites can no longer use the AI features built into Edge. Recommended for most PCs.");

        yield return Mk("opt.no-edge-ai-generated-themes", Category.Privacy, "Microsoft Edge AI",
            "Turn off Edge AI-generated themes",
            "Removes AI-made themes from Edge.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "AIGenThemesEnabled", 0, RegistryValueKind.DWord, null)),
            detail: "Removes AI-made themes from Edge. Recommended for most PCs.");

        yield return Mk("opt.no-ai-edge-devtools", Category.Privacy, "Microsoft Edge AI",
            "Turn off AI in Edge DevTools",
            "Removes the AI features from Edge's developer tools.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "DevToolsGenAiSettings", 2, RegistryValueKind.DWord, null)),
            detail: "Removes the AI features from Edge's developer tools. Recommended for most PCs.");

        yield return Mk("opt.stop-edge-sharing-history-copilot", Category.Privacy, "Microsoft Edge AI",
            "Stop Edge sharing history with Copilot",
            "Edge stops sharing your browsing history with Copilot Search.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Policies\\Microsoft\\Edge", "ShareBrowsingHistoryWithCopilotSearchAllowed", 0, RegistryValueKind.DWord, null)),
            detail: "Edge stops sharing your browsing history with Copilot Search. Recommended for most PCs.");

        yield return Mk("opt.stop-office-ai-training-content", Category.Privacy, "Microsoft Office AI",
            "Stop Office AI training on your content",
            "Office no longer collects what you do to train AI.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Policies\\Microsoft\\office\\16.0\\common\\ai\\training", "optionalconnectedexperiencesenabled", 0, RegistryValueKind.DWord, null)),
            detail: "Office no longer collects what you do to train AI. Recommended for most PCs.");

        yield return Mk("opt.no-office-connected-services", Category.Privacy, "Microsoft Office AI",
            "Turn off Office connected services",
            "Turns off Office's online features, including the AI ones.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Policies\\Microsoft\\office\\16.0\\common\\privacy", "controllerconnectedservicesenabled", 2, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Policies\\Microsoft\\office\\16.0\\common\\privacy", "usercontentdisabled", 2, RegistryValueKind.DWord, null)),
            detail: "Turns off Office's online features, including the AI ones. Recommended for most PCs.");

        yield return Mk("opt.no-copilot-word", Category.Privacy, "Microsoft Office AI",
            "Turn off Copilot in Word",
            "Removes Copilot from Word.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Office\\16.0\\Word\\Options", "EnableCopilot", 0, RegistryValueKind.DWord, null)),
            detail: "Removes Copilot from Word. Recommended for most PCs.");

        yield return Mk("opt.no-copilot-excel", Category.Privacy, "Microsoft Office AI",
            "Turn off Copilot in Excel",
            "Removes Copilot from Excel.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Office\\16.0\\Excel\\Options", "EnableCopilot", 0, RegistryValueKind.DWord, null)),
            detail: "Removes Copilot from Excel. Recommended for most PCs.");

        yield return Mk("opt.no-copilot-onenote", Category.Privacy, "Microsoft Office AI",
            "Turn off Copilot in OneNote",
            "Removes Copilot and Copilot notebooks from OneNote.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Office\\16.0\\OneNote\\Options\\Other", "EnableCopilot", 0, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Office\\16.0\\OneNote\\Options\\Other", "EnableCopilotNotebooks", 0, RegistryValueKind.DWord, null),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Office\\16.0\\OneNote\\Options\\Other", "EnableCopilotSkittle", 0, RegistryValueKind.DWord, null)),
            detail: "Removes Copilot and Copilot notebooks from OneNote. Recommended for most PCs.");

        yield return Mk("opt.no-office-ai-content-safety", Category.Privacy, "Microsoft Office AI",
            "Turn off Office AI content safety",
            "Office no longer sends alt text, rewrites and summaries through its AI content check.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Policies\\Microsoft\\office\\16.0\\common\\ai", "contentsafetyserviceenabled", 0, RegistryValueKind.DWord, null)),
            detail: "Office no longer sends alt text, rewrites and summaries through its AI content check. Recommended for most PCs.");

        yield return Mk("opt.no-pop-up-notifications", Category.Customize, "Notifications",
            "Turn off pop-up notifications",
            "Apps no longer show pop-ups in the corner of the screen.",
            _ => Verdict.Rec("This covers every app, so chat messages, calendar reminders and Windows Security stop popping up too."),
            L(CU(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", 0, 1)),
            detail: "The same switch as Notifications in Windows' own Settings. The programs themselves keep working; only their pop-ups stop. Switch it off here to get them back.");

        yield return Mk("opt.no-notification-sounds", Category.Customize, "Notifications",
            "Turn off notification sounds",
            "Notifications arrive without a sound.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings", "NOC_GLOBAL_SETTING_ALLOW_NOTIFICATION_SOUND", 0, RegistryValueKind.DWord, 1)),
            detail: "Notifications arrive without a sound. Part of the recommended set.");

        yield return Mk("opt.hide-notifications-lock-screen", Category.Customize, "Notifications",
            "Hide notifications on the lock screen",
            "Notifications no longer show while the PC is locked.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings", "NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK", 0, RegistryValueKind.DWord, 1),
              new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\PushNotifications", "LockScreenToastEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Notifications no longer show while the PC is locked. Part of the recommended set.");

        yield return Mk("opt.hide-reminders-calls-lock-screen", Category.Customize, "Notifications",
            "Hide reminders and calls on the lock screen",
            "Reminders and incoming internet calls no longer show while the PC is locked.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings", "NOC_GLOBAL_SETTING_ALLOW_CRITICAL_TOASTS_ABOVE_LOCK", 0, RegistryValueKind.DWord, 1)),
            detail: "Reminders and incoming internet calls no longer show while the PC is locked. Part of the recommended set.");

        yield return Mk("opt.hide-notification-bell-icon", Category.Customize, "Notifications",
            "Hide the notification bell icon",
            "Takes the notification bell off the taskbar.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowNotificationIcon", 0, RegistryValueKind.DWord, 1)),
            detail: "Takes the notification bell off the taskbar. Part of the recommended set.");

        yield return Mk("opt.no-capability-access-notifications", Category.Customize, "Notifications",
            "Turn off capability access notifications",
            "Windows stops telling you when an app asks for access to something.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings\\Windows.SystemToast.CapabilityAccess", "Enabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Windows stops telling you when an app asks for access to something. Recommended for most PCs.");

        yield return Mk("opt.no-startup-app-notifications", Category.Customize, "Notifications",
            "Turn off startup app notifications",
            "Windows stops telling you when an app adds itself to startup.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings\\Windows.SystemToast.StartupApp", "Enabled", 0, RegistryValueKind.DWord, 0)),
            detail: "Windows stops telling you when an app adds itself to startup. Recommended for most PCs.");

        yield return Mk("opt.no-clock-change-notifications", Category.Customize, "Notifications",
            "Turn off clock change notifications",
            "Windows stops telling you when the clock changes for daylight saving time.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Desktop", "DstNotification", 0, RegistryValueKind.DWord, 1)),
            detail: "Windows stops telling you when the clock changes for daylight saving time. Recommended for most PCs.");

        yield return Mk("opt.no-narrator-audio-ducking", Category.Customize, "Sound",
            "Turn off Narrator audio ducking",
            "Narrator no longer lowers the volume of other apps while it speaks.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Software\\Microsoft\\Narrator\\NoRoam", "DuckAudio", 0, RegistryValueKind.DWord, 1)),
            detail: "Narrator no longer lowers the volume of other apps while it speaks. Recommended for most PCs.");

        yield return Mk("opt.no-voice-activation-apps", Category.Customize, "Sound",
            "Turn off voice activation for apps",
            "Apps can no longer listen for voice commands.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "Software\\Microsoft\\Windows\\CurrentVersion\\SpeechOneCore\\Settings", "AgentActivationEnabled", 0, RegistryValueKind.DWord, 1)),
            detail: "Apps can no longer listen for voice commands. Recommended for most PCs.");

        yield return Mk("opt.no-last-used-voice-activation", Category.Customize, "Sound",
            "Turn off last-used voice activation",
            "Windows no longer remembers and reuses the last voice activation choice.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "Software\\Microsoft\\Windows\\CurrentVersion\\SpeechOneCore\\Settings", "AgentActivationLastUsed", 0, RegistryValueKind.DWord, 1)),
            detail: "Windows no longer remembers and reuses the last voice activation choice. Recommended for most PCs.");

        yield return Mk("opt.no-accessibility-activation-sounds", Category.Customize, "Sound",
            "Turn off accessibility activation sounds",
            "No sound when Sticky Keys, Filter Keys or a similar feature turns on.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Accessibility", "Sound on Activation", 0, RegistryValueKind.DWord, 1)),
            detail: "No sound when Sticky Keys, Filter Keys or a similar feature turns on. Recommended for most PCs.");

        yield return Mk("opt.no-accessibility-warning-sounds", Category.Customize, "Sound",
            "Turn off accessibility warning sounds",
            "No warning sounds from the accessibility features.",
            Always,
            L(new RegistryAction(RegistryHive.CurrentUser, "Control Panel\\Accessibility", "Warning Sounds", 0, RegistryValueKind.DWord, 1)),
            detail: "No warning sounds from the accessibility features. Recommended for most PCs.");

        yield return Mk("opt.no-device-extra-installers", Category.Updates, "Update behaviour",
            "Stop devices installing extra software",
            "Plugging in a mouse or keyboard no longer starts its maker's own installer.",
            Always,
            L(LM(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Installer", "DisableCoInstallers", 1, 0)),
            detail: "Windows skips the add-on installers that some drivers bring along. The driver itself still installs, and you can get the maker's app from its website.");

        yield return Mk("opt.no-early-updates", Category.Updates, "Update behaviour",
            "Wait for updates like everyone else",
            "New features and fixes arrive with the normal updates, not early.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "IsContinuousInnovationOptedIn", 0, RegistryValueKind.DWord, null)),
            detail: "New features and fixes arrive with the normal updates, not early. Recommended for most PCs.");

        yield return Mk("opt.no-early-restart", Category.Updates, "Update behaviour",
            "Don't restart early to finish updates",
            "Windows doesn't restart as soon as it can, during active hours too, to finish an update.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "Software\\Microsoft\\WindowsUpdate\\UX\\Settings", "IsExpedited", 0, RegistryValueKind.DWord, 0)),
            detail: "Windows doesn't restart as soon as it can, during active hours too, to finish an update. Recommended for most PCs.");

        yield return Mk("opt.no-updates-on-limited-data", Category.Updates, "Update behaviour",
            "Turn off updates over connections with a data limit",
            "Windows doesn't download updates over a mobile hotspot or another connection with a data limit.",
            Always,
            L(new RegistryAction(RegistryHive.LocalMachine, "SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "AllowAutoWindowsUpdateDownloadOverMeteredNetwork", 0, RegistryValueKind.DWord, 0)),
            detail: "Windows doesn't download updates over a mobile hotspot or another connection with a data limit. Recommended for most PCs.");
    }
}
