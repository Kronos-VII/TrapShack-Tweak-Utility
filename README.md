# TrapShack Tweak Utility

<p align="center"><img src="docs/social-preview.png" alt="TrapShack Tweak Utility" width="100%"></p>

<p align="center"><img src="docs/trapshack-preview.gif" alt="TrapShack Tweak Utility preview: a tour of the app's pages" width="100%"></p>
<p align="center"><a href="docs/trapshack-preview.mp4">Watch the preview as a video (MP4)</a></p>

<p align="center"><img src="docs/app-preview.png" alt="TrapShack Tweak Utility: Optimizations, Debloat and PC Cleaner pages" width="100%"></p>

A native Windows 10/11 tweak and debloat utility (WPF, .NET 10). Dark glass look with a red accent you can change, a menu along the top, every setting is a switch
with a proper restore, and everything recommended is chosen from what it detects on your PC.

## Build
Unzip into an empty folder and double-click `build.bat`. It checks for the .NET 10 SDK (offers to install it), restores packages
(internet needed the first time), builds a single `TrapShack Tweak Utility.exe` into `dist\` and opens that folder.
Options: `build.bat -Run`, `-Clean`, `-Debug`. If a build fails, send `build.log`.

## Pushing to GitHub
Double-click `push.bat`. First run it sets up git here and points it at https://github.com/Kronos-VII/TrapShack-Tweak-Utility, then asks for a one-line description, commits and pushes.

## Updating the app
TrapShack checks GitHub by itself a few seconds after it opens and every 6 hours while it stays open (Settings > Updates > Check for updates does the same on demand). When the newest release's version is higher than the running one, a popup shows what changed with **Update now** and **Later**; it waits until no apply or other dialog is in progress, asks once per version each time the app runs, and stays quiet when offline. Update now downloads the attached .exe, checks it against the size and SHA-256 fingerprint GitHub lists for it (a mismatch is thrown away and nothing changes), closes, swaps itself and reopens. An .exe uploaded by hand without a new version number is never offered: publish with `release.bat`. A release the PC already runs is never offered again, even when its version number was set wrong: the app compares its own file with the SHA-256 fingerprint GitHub lists for the release's .exe, and the updater notes the release it installed in `C:\ProgramData\TrapShack\installed-release.txt`. To ship an update: run `push.bat` (saves the code), then double-click `release.bat`. It raises the version number, builds, asks what changed and publishes the release. It installs and signs in to the GitHub CLI the first time.
The version number is only used behind the scenes so the app can tell an update is newer; it is never shown in the app. GitHub turns spaces in attached file names into dots, so each release also carries `TrapShack Tweak Utility.zip`: unzipped, it gives `TrapShack Tweak Utility.exe` with its proper name. Updating from inside the app keeps the name the program already has.

## Logo
The logo is a black O11-style gaming PC with glowing fans under a lightning bolt and a boost shot. `Assets/app.ico` holds every
Windows size: the full logo at 256, 128, 64 and 48 px, and just the PC at 32, 24 and 16 px so it stays clear in the taskbar.
Inside the app the logo follows the accent colour: `Ui/AccentLogo.cs` draws `Assets/Brand/logo-base.png` (everything that never
changes colour) and paints `logo-accent.png` (where the accent goes, and how strongly, glow included) with the live accent.
The `-small` pair is the PC on its own, used in the menu bar and on System info.

## Layout
```
Assets/    icon (app.ico), app logos (AppLogos), cleaner rules (Cleaner), brand marks (Brand: the logo layers, github.png), typeface (Fonts: Manrope, SIL Open Font License)
docs/      images for this README and GitHub: social-preview.png (banner), trapshack-preview.gif/.mp4 (a short tour), app-preview.png (real page screenshots); not built into the app
Core/      engine: actions, apply/revert, backups (state.json), hardware detection, live sensors
Theme/     colours, buttons, cards, switches, tooltips (nothing outside it sets its own colours, apart from app tiles)
Tweaks/    every setting, by area (edit or add settings here)
Ui/        page list (PageDefs.cs), what "recommended" means (Recommended.cs), the words search understands (SettingSearch.cs), pages and view models
tests/     the dry-run tests and the layout pictures; not built into the app
```

## Pages
* The menu along the top: **Home**, **Debloat**, **Optimize**, **Apps**, **My PC** (PC Cleaner, Drivers, Startup apps, Temperatures, System info) and **Tools** (Utilities, Restore points), with search (Ctrl+F) and Settings on the right. The line at the bottom shows when settings were last applied and this PC's hardware; clicking the hardware opens System info.
* **Search** understands everyday words ("fps", "ads", "wifi", "popups") as well as names. Edit `Ui/SettingSearch.cs` to add more.
* **List pages** (Debloat, Optimizations, Apps, Debloat apps, PC Cleaner, Utilities, Startup apps, Restore points, Settings): the categories are listed on the left with their counts; the chosen category's settings show on the right. Search looks through every category. Optimizations is one page: its areas are listed gaming first, updates last; Debloat lists Gaming first and Windows AI and Windows Update last.
* **Utilities**: Windows' own repair tools (DISM then SFC, Windows Update reset, network fixes, drive optimise, Xbox and audio fixes, reports) run in a pop-up terminal that only opens while a tool runs, plus shortcuts to Windows tools. Edit `Core/UtilityCatalog.cs` to add more.
* **PC Cleaner**: scans for temporary files and caches with the safe winapp2.ini rules, then cleans what you keep ticked (see Assets/Cleaner/LICENSES.txt).
  A scan reads each folder once (names, sizes and dates together); only files written in the last 24 hours are checked
  for being held open by a program. Cleaning runs three rules at a time and deletes big rules' files four at a time;
  a file two rules both found is deleted and counted once. The result shows what was really freed.
* **BitLocker**: on desktops, Apply recommended (Home and Debloat) decrypts the system drive in the background and stops
  Windows encrypting it again by itself. Laptops keep encryption (Caution, never automatic); virtual machines are optional.
  A drive whose BitLocker is only paused still counts as encrypted.
* **Settings** has a colour wheel for the accent colour (the whole app recolours as you drag), a **Light theme** switch (soft grey, the terminal stays dark),
  and **Profiles**: *Save profile* writes the settings that are on to a `.tsprofile` file; *Load profile* applies that file on another PC
  (restore point first, settings that don't suit that PC are skipped).
* **Utilities → Repair harmful tweaks** (`Core/TweakDoctor.cs`): scans for changes other tweak tools and guides make that break
  Windows or hurt games (needed services disabled, HPET forced, test mode, DEP off, CPU-core or RAM limits, graphics driver
  recovery off, page file off, TRIM off, UAC off, Store or Windows Update blocked, Defender or the firewall off with nothing
  replacing them). It lists what it found, asks, makes a restore point, puts each one back to Windows' default and checks it
  stuck. Values and services TrapShack's own settings set are never listed: those are the verified tweaks.
* **Apps detection** (`Core/AppDetect.cs`): every app is found by its uninstall entry (machine and per-user, 64- and 32-bit), its
  install folder, a winget portable install, or winget's list, so per-user installs such as Brave, Discord or Spotify show as installed.
* **Game Mode and priority managers**: when Process Lasso or CPUCores is installed or running, Apply recommended leaves
  Game Mode as it is (Optional instead of Recommended), so the two never manage the same games' priorities at once.
* **Settings → Updates → Shortcuts**: creates Desktop and Start menu shortcuts to the running copy of the app. The card below it
  lists what TrapShack needs (nothing to install; winget only for the Apps page; PawnIO only for CPU temperatures).
* **Utilities → DNS**: switch every connected adapter to Cloudflare, Google or Quad9 (IPv4 and IPv6), back to Automatic, or time each server from this PC.
* **Debloat**: one page of category cards (privacy, Windows AI, Start menu, taskbar, File Explorer, system ...) with switches and drop-downs, plus **Debloat apps** and **Apps**. Edit `Tweaks/DebloatLayout.cs` to change the cards.
* **Optimize**: one page with Gaming & Performance, Privacy & Security, Notifications, Power, Sound, Update and Customization.
Clicking the page you're already on in the menu takes you back to its start (Optimizations and Debloat to their first section, Settings to Appearance).
Edit `Ui/PageDefs.cs` to rename, reorder or move pages.

## Apply recommended, Undo, Revert
Each page has a **Quick actions** menu: *Apply recommended settings* and *Revert all to Windows defaults*. A bulk Apply makes one
restore point at the start (if Windows skips it, the apply window's log says so and the registry backup and undo file still protect you), saves a `.reg` backup, is all-or-nothing per setting, and survives restarts (settings are written to the registry, services and tasks).

* **Home** applies everything recommended for this PC in one go: the standard debloat set of the two debloat sources, plus every
  optimisation the optimisation source recommends, with nothing applied twice. Nothing on the Customization page is applied
  here: those settings come only from the Customization page's own button.
* **Every other page** applies only that page's recommended settings. The Customization page (inside Optimizations) applies the
  optimisation source's recommended customisation settings shown on that page, with one change: the taskbar goes to the left
  instead of the centre. It never changes anything shown on another page.
  Optimizations' "all areas" Apply recommended and Revert leave the Customization page alone too.
* Debloat's recommended set is the list in `Ui/Recommended.cs`. Optimizations follow the optimisation source's recommended value for
  each setting (`opt.*` settings carry it, `Recommended.OptimizationRecommended` lists the others). Where the source recommends
  Windows' own default there is nothing to change, so that switch simply stays off.
* Never applied automatically (Caution): security features such as VBS, Memory integrity, UAC, Smart App Control, the PowerShell
  execution policy, automatic maintenance and lock-screen locking, and anything that doesn't suit the hardware (laptop, HDD, CPU/GPU maker).
* Disk Cleanup and temporary files are one-time actions: in Apply recommended they run after every setting, Disk Cleanup last and
  silently in the background (it keeps the Downloads folder and what Windows needs to go back to its previous version, for
  Reset this PC and to uninstall current updates), and Apply recommended only runs them the first time. The same goes for its restore point.
  Their own buttons always work.
* If Windows switches a setting back by itself twice, or you press *Keep as is* on the Home card, that setting is no longer part of
  Apply recommended on this PC (it can still be switched on by hand), so it never keeps coming back.

## Safety
* Settings that don't suit your hardware (wrong CPU or GPU vendor, laptop, virtual machine) are warned about or locked.
* TrapShack saves the original value of everything it changes in `%ProgramData%\TrapShack\state.json`, and logs to
  `%ProgramData%\TrapShack\trapshack.log`.
* The Store, App Installer and the Xbox sign-in pieces are never removed.
* **O&O ShutUp10++** (first on Debloat → Privacy) is downloaded from O&O's own server, run only if its O&O Software signature checks out, and opened after a restore point and a backup of your policy keys.
* Single switches and Run now buttons work quietly (the switch greys out while it works and only problems pop up). The progress panel only appears for batches: Apply recommended, Revert all, loading a profile.
* The Adobe block list (Debloat → Browsers & apps) is written between marker lines in the hosts file; switching it off removes exactly that block.

## System info and temperatures
Uses the `LibreHardwareMonitorLib` package. CPU sensors need its driver, which Windows may block with Memory Integrity on; the page
says so and everything else keeps working.

System info shows one card each for Windows, the processor, every graphics card, memory, the motherboard, storage, the network
connection in use (link speed and DNS) and security (Secure Boot, TPM, virtualization security and Memory integrity). It only reads; nothing
on it changes the PC. **Copy specs** copies the hardware as a short text block for Discord, without the PC name or network details.
Temperatures reads memory straight from Windows, so its total matches System info and Task Manager.

## Debloat apps
Lists the Windows apps found on this PC (from `Core/WinAppCatalog.cs`) with a label on each: *Reinstall from Store*, *Core app*, *Can't be reinstalled* (red) or *Keep* (locked: the Store, App Installer and the Xbox sign-in pieces are never removable). Removal asks first, names anything that can't come back, removes the app for all users and from new accounts, and then offers a restart.

## Apps
Installs game launchers, game runtimes (Visual C++ 2005-2022 in 64 and 32-bit, DirectX, .NET Desktop, WebView2, Java) and everyday apps through **winget** (`Core/WingetService.cs`, catalog in `Core/AppCatalog.cs`).
* Already-installed apps are detected (winget list, program files and the uninstall list) and show an *Installed* mark instead of a check box. Picks are remembered between runs, and cleared once installed.
* Each install shows name, "3 of 19", size and percent. A failed install is retried once automatically; anything that still fails stays picked with a *Retry* button.
* If winget is missing, installing is switched off with a note; detection still works.
* Logos come from the CC0 Simple Icons set (`Core/AppIcons.cs`); apps without one get a monogram tile. All brand names and logos belong to their owners.


## Settings Windows changed back
Big Windows updates sometimes reset settings. When a setting TrapShack applied (and saw working) reads as off again, Home shows one
small card listing them, with *Turn back on* and *Keep as is*. It never pops up, and it stays hidden when nothing was reset.

## Speed
* The program is compiled ahead of time (ReadyToRun) and isn't compressed, so nothing is unpacked or compiled when it opens.
  The .exe is larger because of this.
* Startup asks the Task Scheduler and the registry directly instead of PowerShell/DISM where it can (scheduled tasks,
  provisioned apps). The slow hardware checks (drive type, Recall, graphics names) are remembered per Windows build and
  re-read quietly after the window is up.
* After the window shows, background work starts one piece at a time: installed apps, then the temperature sensors.
* While the app isn't the focused window (a game is running, or it's minimised) it does no re-checks at all, and no
  hidden animation keeps drawing frames. Checks that need PowerShell (BitLocker, Defender sample submission) are kept
  for ten minutes and refreshed straight after any change to them.

## PC Cleaner and shader caches
GPU and game shader caches (NVIDIA, AMD, Intel, DirectX, Steam's shader pre-cache and games' own shader folders) are
listed as their own rules and are **not ticked by default**: deleting them makes games rebuild their shaders, which
stutters for a while. Windows' event logs aren't ticked either: they're small, and they show why a PC crashed. Both are
still measured, so you can see their size and tick them when you want them gone.

## Dry-run tests
`dotnet run --project tests/DryRun -c Release` applies and undoes every setting against a pretend registry and pretend
Windows commands. Nothing on the PC changes and it needs no administrator rights.
`dotnet run --project tests/DryRun -- --pictures <folder>` opens every page at nine window sizes and scalings (100% to 200%), in the
dark and light themes with three accent colours, and looks for anything cut off and any control a screen reader couldn't name.

## Testing everything
**Test everything.bat** (stays on your PC, never pushed) is the one test. Double-click it and leave its window open:

1. It builds the app.
2. **This PC, reads only.** Windows asks for permission (Yes). The app reads every setting's state, the hardware,
   the sensors, startup apps, restore points, what the cleaner would find (nothing is deleted), winget and the
   Utilities' programs, then opens every page once and saves a picture of it. Every value the app can change is read
   before and after, and the report shows they're identical. Nothing is switched, removed, cleaned or installed.
   It also writes **What Apply recommended would change.txt**: for Home, Debloat, Optimizations and Customization,
   every setting the button would apply on this PC, each registry value, service or task with its value now. And it
   checks that no two recommended settings write the same value differently (they would undo each other).
3. **Windows Sandbox, everything for real** (a throwaway copy of Windows, wiped when it closes):
   * every page;
   * every setting's "Windows default" compared with the fresh Windows, before anything changes;
   * **Apply recommended for real**, with this PC's own list (handed over from step 2) plus the Sandbox's: everything
     applied together and checked still on, the app's memory restarted from disk, applied a second time, everything
     undone, and every value the app can change compared with how it started (and no backups left behind). Then the
     same for every tab on its own;
   * every setting switched on, checked, switched off and checked to be exactly as before, one by one;
   * every feature, every utility, the one-time actions and the app removals.
   It refuses to run anywhere but the Sandbox or a GitHub build machine. The test code lives in `Ui/SelfTest.cs`,
   `Ui/FullTest.cs` and `Ui/DeepCheck.cs`.
4. Everything is packed into **TrapShack test results.zip** next to the .bat. Send that one file.

Needs Windows Sandbox turned on for part 3 (Windows 11 Pro: "Turn Windows features on or off" > Windows Sandbox);
without it, parts 1, 2 and 4 still run. Only left out, everywhere: decrypting a real BitLocker drive (the Sandbox has none), opening O&O ShutUp10++'s own
window (it's downloaded and its signature checked), and the 10 to 30 minute Windows repairs (DISM and SFC), whose
programs are checked to exist.

**GitHub**: every push builds the program and runs the settings test on a Windows build machine
(`.github/workflows/build-and-test.yml`). The finished program and the report are attached to each run under Actions.
