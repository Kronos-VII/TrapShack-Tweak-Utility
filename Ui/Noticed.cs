namespace TrapShack.Ui;

/// <summary>What somebody sees or misses after a setting is on, in one short line. Only for the ones that can be noticed; the rest say nothing.</summary>
public static class Noticed
{
    /// <summary>In this order: what matters most is said first.</summary>
    static readonly (string Id, string Says)[] Lines =
    {
        ("updates.disable-all", "Windows gets no security updates at all."),
        ("opt.never-ask-permission", "Windows no longer asks before a program changes the PC."),
        ("opt.no-smart-app-control", "Windows no longer blocks unknown apps. This can't be turned back on."),
        ("opt.no-virtualization-based-security", "Less protection from malware. Some games run a little faster."),
        ("opt.no-memory-integrity", "Any signed driver can load. Some games run a little faster."),
        ("clean.bitlocker", "Your drive is no longer encrypted."),
        ("browsers.edge-remove", "Edge is gone. Links open in your other browser."),
        ("debloat.onedrive", "OneDrive is gone, and nothing syncs any more."),
        ("opt.no-xbox-live-auth-manager", "Game Pass and Store games can't sign in."),
        ("opt.no-xbox-live-game-save", "Xbox saves no longer reach the cloud."),
        ("opt.no-xbox-live-networking-service", "Xbox party chat and multiplayer can stop."),
        ("advanced.teredo", "Xbox party chat can stop on some networks."),
        ("opt.printing-on-demand", "Printing doesn't work until you turn this back off."),
        ("opt.block-all-apps-using-microphone", "No app hears you, Discord and games included."),
        ("opt.block-all-apps-using-camera", "No app can use your camera."),
        ("advanced.notification-center", "No notifications at all, and no calendar when you click the clock."),
        ("opt.no-windows-security-notifications", "Windows Security no longer tells you about threats."),
        ("opt.no-pop-up-notifications", "Notifications no longer pop up."),
        ("opt.no-remote-access-connection-manager", "Windows' own VPN stops connecting."),
        ("opt.no-remote-desktop-services", "Nobody can connect to this PC with Remote Desktop."),
        ("opt.no-windows-biometric-service", "You sign in with your PIN or password only."),
        ("opt.no-touch-keyboard-handwriting-panel-service", "The emoji panel (Win and the full stop) stops."),
        ("opt.no-phone-service", "Phone Link can't make calls from this PC."),
        ("opt.no-parental-controls-service", "Family Safety limits stop working."),
        ("opt.stop-pc-being-locked", "Win+L no longer locks the PC."),
        ("extra.classic-s3-sleep", "Sleep works the older way, or is gone if this PC can't do it."),
        ("clean.razer-block", "Windows no longer installs drivers for new devices by itself."),
        ("opt.no-drivers-from-windows-update", "Windows Update no longer brings drivers. The Drivers page does."),
        ("updates.delay-features", "The big yearly Windows versions come later."),
        ("updates.no-auto-restart", "Windows doesn't restart by itself while you are signed in."),
        ("debloat.no-bing-copilot-windows-search", "Windows Search finds your files and apps, not the web."),
        ("debloat.search-on-taskbar.hidden", "The search box leaves the taskbar. Press Win and type instead."),
        ("opt.make-copilot-unavailable-windows", "Copilot is gone from Windows."),
        ("opt.no-recall-snapshots", "Recall takes no pictures of your screen."),
        ("custom.dark-theme", "Windows and its apps turn dark."),
        ("custom.mouse-accel", "The mouse feels different for a day or two."),
        ("opt.visual-effects.custom", "Windows open and close without moving."),
        ("cz.no-transparency", "The taskbar and Start are no longer see-through."),
        ("gaming.game-dvr", "Game Bar no longer records in the background."),
        ("essential.hibernation", "Hibernate is gone, and its file frees several GB."),
        ("opt.power.no-fast-startup", "Starting the PC can take a few seconds longer."),
        ("opt.power.sleep-when-idle", "The PC no longer falls asleep while plugged in."),
        ("opt.power.cpu-lowest-speed", "The PC uses more power when idle."),
        ("perf.background-apps", "Store apps do nothing while they are closed."),
        ("custom.taskview", "The Task View button leaves the taskbar. Win+Tab still works."),
        ("clean.lockscreen", "The lock screen is skipped: you go straight to signing in."),
        ("custom.startup-sound", "Windows starts without its sound."),
        ("cz.no-auto-play", "Nothing opens by itself when you plug in a drive."),
        ("extra.hide-settings-home-page", "Settings opens on System instead of Home."),
        ("custom.detailed-bsod", "A crash screen shows its details."),
    };
    static readonly Dictionary<string, int> At = Lines.Select((l, i) => (l.Id, i)).ToDictionary(x => x.Id, x => x.i);

    /// <summary>For the tests.</summary>
    internal static IEnumerable<string> Ids => At.Keys;

    /// <summary>The lines for these settings, what matters most first, and how many more settings there are that have none.</summary>
    public static (List<string> Says, int More) For(IReadOnlyCollection<string> ids, int most = 6)
    {
        var known = ids.Where(At.ContainsKey).Distinct().OrderBy(id => At[id]).ToList();
        return (known.Take(most).Select(id => Lines[At[id]].Says).ToList(), ids.Count - Math.Min(known.Count, most));
    }
}
