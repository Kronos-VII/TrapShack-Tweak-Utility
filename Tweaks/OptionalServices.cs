using TrapShack.Core;

namespace TrapShack.Tweaks;

// Optional service switches. Each card switches one Windows service to Disabled (or Manual)
// and puts it back to its original startup type on restore. All are personal preferences, so none is applied automatically.
public static partial class Catalog
{
    /// <summary>Two services ship as Manual on Windows 11 and Automatic on Windows 10.</summary>
    static bool OnWindows11 => Environment.OSVersion.Version.Build >= 22000;

    static IEnumerable<Tweak> OptionalServices()
    {
        yield return Mk("opt.compatibility-help-on-demand", Category.Performance, "System services",
            "Start the Program Compatibility Assistant only when needed",
            "It no longer runs all the time in the background; it still starts when a program needs it.",
            Always,
            L(new ServiceAction("PcaSvc", "demand", OnWindows11 ? "demand" : "auto")),
            detail: "This is the service that offers to run an old program in a different mode after it failed. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-retail-demo-service", Category.Performance, "System services",
            "Turn off Retail Demo Service",
            "This PC can no longer run the shop display demo. Nothing else uses it, so it's safe to turn off at home.",
            Sometimes,
            L(new ServiceAction("RetailDemo", "disabled", "demand")),
            detail: "Only used by PCs on display in a shop. Safe to turn off at home. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-windows-insider-service", Category.Performance, "System services",
            "Turn off Windows Insider Service",
            "This PC can't get test versions of Windows from the Insider Program. Normal updates keep working.",
            Sometimes,
            L(new ServiceAction("wisvc", "disabled", "demand")),
            detail: "Only does something on PCs that test early versions of Windows. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-phone-service", Category.Performance, "System services",
            "Turn off Phone Service",
            "Apps on this PC can no longer make or track phone calls. Fine to turn off if you never call from here.",
            _ => Verdict.Warn("Phone Link calls from this PC stop working."),
            L(new ServiceAction("PhoneSvc", "disabled", "demand")),
            detail: "Keeps track of phone calls on this PC. You can miss it if you never call from here. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-wallet-service", Category.Performance, "System services",
            "Turn off Wallet Service",
            "Apps can no longer use Microsoft's old Wallet. Hardly any PC has one.",
            Sometimes,
            L(new ServiceAction("WalletService", "disabled", "demand")),
            detail: "Belongs to Microsoft's old Wallet. Hardly any PC uses it. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-windows-media-player-network-sharing", Category.Performance, "System services",
            "Turn off Windows Media Player Network Sharing Service",
            "TVs and consoles can no longer play this PC's Windows Media Player library. Playing it here still works.",
            Always,
            L(new ServiceAction("WMPNetworkSvc", "disabled", "demand")),
            detail: "Lets a TV or console play the music and videos on this PC. Not needed for playing them here. Part of the recommended set. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-windows-mobile-hotspot-service", Category.Performance, "System services",
            "Turn off Windows Mobile Hotspot Service",
            "This PC can no longer share its internet connection as a mobile hotspot. Your own connection isn't affected.",
            Sometimes,
            L(new ServiceAction("icssvc", "disabled", "demand")),
            detail: "Shares this PC's internet connection with other devices. Safe to turn off if you never use it as a hotspot. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-microsoft-windows-sms-router-service", Category.Performance, "System services",
            "Turn off Microsoft Windows SMS Router Service",
            "Text messages no longer reach the apps on this PC. Fine to turn off if you never read texts here.",
            _ => Verdict.Warn("Texting through Phone Link stops working."),
            L(new ServiceAction("SmsRouter", "disabled", "demand")),
            detail: "Hands incoming text messages to the right app. Only matters if you read texts on this PC. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-parental-controls-service", Category.Performance, "System services",
            "Turn off Parental Controls Service",
            "Limits you set for a child's account are no longer enforced. Fine to turn off without such an account.",
            _ => Verdict.Warn("Family Safety screen-time limits and content filters stop working on this PC."),
            L(new ServiceAction("WpcMonSvc", "disabled", "demand")),
            detail: "Enforces the limits you set for a child's account. Without such an account it has nothing to do. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-payments-nfc-se-manager", Category.Performance, "System services",
            "Turn off Payments and NFC/SE Manager",
            "Paying by holding a card or phone to this PC no longer works. Almost no PC can do that anyway.",
            Sometimes,
            L(new ServiceAction("SEMgrSvc", "disabled", "demand")),
            detail: "For paying by holding a card or phone to the PC, which almost no PC can do. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-spot-verifier-service", Category.Performance, "System services",
            "Turn off Spot Verifier Service",
            "Windows can no longer confirm drive errors in the background. A drive check you run yourself still finds them.",
            Sometimes,
            L(new ServiceAction("svsvc", "disabled", "demand")),
            detail: "Checks reported file system errors on the drive. While it's off, Windows can't confirm them in the background. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-remote-access-connection-manager", Category.Performance, "System services",
            "Turn off Remote Access Connection Manager",
            "Windows' own VPN, dial-up connections and some VPN apps can no longer connect.",
            _ => Verdict.Warn("Built-in Windows VPN connections and some VPN apps stop connecting while this is disabled."),
            L(new ServiceAction("RasMan", "disabled", OnWindows11 ? "demand" : "auto")),
            detail: "Looks after VPN and dial-up connections. While it's off, Windows' own VPN and some VPN apps can't connect. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-remote-access-auto-connection-manager", Category.Performance, "System services",
            "Turn off Remote Access Auto Connection Manager",
            "A VPN or modem no longer connects by itself when a program needs it. You can still connect it yourself.",
            _ => Verdict.Warn("VPN or dial-up connections that start automatically won't start on their own."),
            L(new ServiceAction("RasAuto", "disabled", "demand")),
            detail: "Dials a VPN or modem by itself when a program asks for something on the other side. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-remote-desktop-services", Category.Performance, "System services",
            "Turn off Remote Desktop Services",
            "Other computers can no longer connect to this one with Remote Desktop.",
            _ => Verdict.Warn("Nobody can connect to this PC with Remote Desktop while this is disabled."),
            L(new ServiceAction("TermService", "disabled", "demand")),
            detail: "Other computers can no longer connect to this one with Remote Desktop. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-remote-desktop-configuration", Category.Performance, "System services",
            "Turn off Remote Desktop Configuration",
            "Remote Desktop into this PC stops working. Fine to turn off if you don't use Remote Desktop.",
            _ => Verdict.Warn("Remote Desktop into this PC stops working while this is disabled."),
            L(new ServiceAction("SessionEnv", "disabled", "demand")),
            detail: "Looks after Remote Desktop's settings. Safe to turn off if you don't use Remote Desktop. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-remote-desktop-services-usermode-port", Category.Performance, "System services",
            "Turn off Remote Desktop Services UserMode Port Redirector",
            "Printers, drives and ports are no longer shared over Remote Desktop. Fine to turn off if you don't use that.",
            Sometimes,
            L(new ServiceAction("UmRdpService", "disabled", "demand")),
            detail: "Used to share printers and drives over Remote Desktop. Safe to turn off if you don't use that. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-xbox-live-auth-manager", Category.Performance, "System services",
            "Turn off Xbox Live Auth Manager",
            "Games and apps can no longer sign you in to Xbox Live. Leave it on for Game Pass, Store games or any game with an Xbox account.",
            _ => Verdict.Warn("Game Pass and Microsoft Store games won't start while this is off"),
            L(new ServiceAction("XblAuthManager", "disabled", "demand")),
            detail: "Signs you in to Xbox Live. Safe to turn off if you don't use Game Pass, Microsoft Store games or the Xbox app. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true, risk: Risk.Advanced);

        yield return Mk("opt.no-xbox-live-game-save", Category.Performance, "System services",
            "Turn off Xbox Live Game Save",
            "Game Pass and Store games stop copying your saves to your Xbox account. Steam and Epic have their own.",
            _ => Verdict.Warn("Cloud saves for Game Pass and Microsoft Store games stop syncing. Leave it on if you play those."),
            L(new ServiceAction("XblGameSave", "disabled", "demand")),
            detail: "Copies the saves of Game Pass and Store games to your Xbox account. Steam and Epic have their own. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-xbox-live-networking-service", Category.Performance, "System services",
            "Turn off Xbox Live Networking Service",
            "Multiplayer and party chat can stop working in Xbox games. Most games from Steam or Epic manage without it.",
            _ => Verdict.Warn("Xbox multiplayer and party chat in Game Pass and Microsoft Store games can stop working."),
            L(new ServiceAction("XboxNetApiSvc", "disabled", "demand")),
            detail: "Connects you to other players in Xbox games. Games from Steam or Epic manage without it. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-windows-biometric-service", Category.Performance, "System services",
            "Turn off Windows Biometric Service",
            "You can no longer sign in with your fingerprint or face. Your PIN and password still work.",
            s => s.IsLaptop ? Verdict.Warn("Windows Hello fingerprint and face sign-in stop working. You sign in with your PIN or password instead.") : Verdict.Opt("Windows Hello fingerprint and face sign-in stop working. You sign in with your PIN or password instead."),
            L(new ServiceAction("WbioSrvc", "disabled", "demand")),
            detail: "Runs fingerprint and face sign-in with Windows Hello. A PC without a fingerprint reader or Hello camera doesn't use it. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-touch-keyboard-handwriting-panel-service", Category.Performance, "System services",
            "Turn off Touch Keyboard and Handwriting Panel Service",
            "The touch keyboard, pen input, handwriting and the emoji panel (Win+.) stop working.",
            s => s.IsLaptop ? Verdict.Warn("On a laptop or tablet this can break the touch keyboard, handwriting and the emoji panel (Win+.).") : Verdict.Warn("Can stop you typing in Start, Search and Store apps on some Windows versions."),
            L(new ServiceAction("TabletInputService", "disabled", "demand")),
            detail: "Runs the touch keyboard, pen input, handwriting and the emoji panel (Win+.). Without it on-screen keyboards stop working, which is fine on a desktop with no touchscreen, pen or gamepad typing. TrapShack never applies this automatically. Switching it off again gives the service back the start setting it had.");

        yield return Mk("opt.no-telephony-service", Category.Performance, "System services",
            "Turn off Telephony Service",
            "Phone Link calls, modems, fax and some internet phones stop working. Leave it alone unless you use none of them.",
            _ => Verdict.Warn("Phone Link calls, faxes, modems and office phone programs such as Cisco Jabber stop working."),
            L(new ServiceAction("TapiSrv", "disabled", "demand")),
            detail: "Used by Phone Link calls, modems, fax and some internet phones. Leave it at Manual unless you use none of them. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true, risk: Risk.Advanced);

        yield return Mk("opt.no-sensor-monitoring-service", Category.Performance, "System services",
            "Turn off Sensor Monitoring Service",
            "Screen brightness no longer follows the light around you. A desktop PC rarely has a sensor for that.",
            s => s.IsLaptop ? Verdict.Warn("On a laptop or tablet, auto-brightness and screen rotation stop working.") : Verdict.Opt("On a laptop or tablet, auto-brightness and screen rotation stop working."),
            L(new ServiceAction("SensrSvc", "disabled", "demand")),
            detail: "Watches the light and tilt sensors of laptops and tablets. A desktop PC rarely has any. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);

        yield return Mk("opt.no-sensor-data-service", Category.Performance, "System services",
            "Turn off Sensor Data Service",
            "Apps no longer get readings from this PC's sensors. A desktop PC rarely has any.",
            s => s.IsLaptop ? Verdict.Warn("On a laptop or tablet, auto-brightness and screen rotation stop working.") : Verdict.Opt("On a laptop or tablet, auto-brightness and screen rotation stop working."),
            L(new ServiceAction("SensorDataService", "disabled", "demand")),
            detail: "Passes sensor readings on to apps. A desktop PC rarely has any sensors. Windows only starts it when something asks for it, so \"Apply recommended\" leaves it alone. Switching it off again gives the service back the start setting it had.", restart: true);
    }
}
