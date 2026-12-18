# TrapShack Tweak Utility

<p align="center"><img src="docs/social-preview.png" alt="TrapShack Tweak Utility" width="100%"></p>

<p align="center">
  <b>Debloat, optimize and clean Windows 10 and 11, with one program and no installer.</b><br>
  Every switch explains what it does, and puts back what was there before when you turn it off.
</p>

<p align="center">
  <a href="https://github.com/Kronos-VII/TrapShack-Tweak-Utility/releases/latest"><b>⬇ Download the latest version</b></a>
</p>

<p align="center"><img src="docs/trapshack-preview.gif" alt="A tour of the app: the loading screen, Dashboard, Tweaks, Debloat, Utilities, the accent colours and the light theme" width="100%"></p>
<p align="center"><a href="docs/trapshack-preview.mp4">Watch the tour as a video (MP4)</a></p>

## Get started
1. Download **TrapShack.Tweak.Utility.zip** from the [latest release](https://github.com/Kronos-VII/TrapShack-Tweak-Utility/releases/latest) and unzip it.
2. Open **TrapShack Tweak Utility.exe**. It asks for administrator rights, because it changes Windows settings.
3. Press **Apply recommended** on the Dashboard, or go through the pages and pick your own.

It runs on any 64-bit Windows 10 or 11 PC with nothing else to install. The program isn't code-signed, so Windows
SmartScreen may warn you the first time. Only download it from this page. GitHub shows the SHA-256 fingerprint of every
release file if you want to check yours.

## What it does
<p align="center"><img src="docs/app-preview.png" alt="The Dashboard, Tweaks, Debloat apps, Utilities, Privacy and security, the light theme and a blue accent" width="100%"></p>

| | |
|---|---|
| **Dashboard** | Your PC at a glance: live temperatures and load, what's recommended for it, and one button to apply it. |
| **Debloat** | Turns off ads, tracking, Windows AI and clutter, and removes the built-in apps you don't use. |
| **Tweaks** | Gaming and performance, privacy, notifications, power, sound, updates and customization. |
| **Install apps** | Installs game launchers, the runtimes games need and everyday apps through winget. |
| **PC Cleaner** | Finds temporary files and caches using safe rules only. Nothing is deleted until you press Clean. |
| **Drivers** | Finds newer verified drivers, backs up the old ones first, and links to your maker's own tools. |
| **Startup apps** | Switches off programs that open with Windows, the same way Task Manager does. |
| **Temperatures** and **System** | Live readings, and all your hardware in one place. |
| **Repair tools** | Windows' own repair tools, network fixes, DNS servers, and a check for harmful tweaks other tools left behind. |
| **Restore points** | Make, use and delete Windows restore points. |

PC Cleaner, Drivers, Startup apps, Install apps, Repair tools and Restore points are all under **Utilities**.

Search (Ctrl+F) understands everyday words such as "fps", "ads", "lag" or "wifi". Pick any accent colour, or switch to the light theme.

## Is it safe?
* **It backs up first.** Before a batch of changes it saves a registry backup and asks Windows for a restore point. The
  original value of everything it changes is kept, so switching a setting off puts back exactly what was there.
* **It fits your PC.** Settings that don't suit your hardware (laptop, hard drive, processor or graphics maker) are locked
  or left out of the recommended set.
* **It leaves protection alone.** Security features such as Memory integrity, VBS and UAC are never changed by *Apply recommended*.
* **It tells you what happened.** Each run ends with what changed, what was already on, what can't be used on your PC,
  and anything that didn't work and why.

**What can't be undone:** deleted files, and some removed Windows apps. The app labels those apps before you remove them.
Disk Cleanup keeps your Downloads folder and everything Windows needs to go back to its previous version, to reset the PC,
and to uninstall the updates you have now.

**Worth knowing:** on desktop PCs, *Apply recommended* (Dashboard and Debloat) also turns BitLocker drive encryption off. On laptops
encryption is always left on. If you want to keep it on a desktop, apply settings one by one instead.

## Good to know
<details><summary><b>What does "Apply recommended" apply?</b></summary>

* On the **Dashboard**: everything recommended for this PC, from Debloat and Tweaks, except the Customization page.
* On **any other page**: only that page's recommended settings.
* A setting Windows switches back by itself twice, or that you chose *Keep as is* for, is no longer part of it.
* Game Mode is left alone when Process Lasso or CPUCores is installed, so two programs never manage the same thing.
* Disk Cleanup and temporary files run last, quietly in the background, and only the first time.
</details>

<details><summary><b>Windows changed some settings back. What now?</b></summary>

Big Windows updates sometimes do that. The Dashboard shows one small card listing them, with *Turn back on* and *Keep as is*.
</details>

<details><summary><b>Can I use the same settings on another PC?</b></summary>

Yes. *Settings → Profiles* saves the settings you use to a file. Load it on another PC and the settings that don't suit that PC are skipped.
</details>

<details><summary><b>Why aren't shader caches and event logs ticked in PC Cleaner?</b></summary>

Deleting shader caches makes games rebuild them, which stutters for a while. Event logs are small, and they show why a PC crashed.
Both are still measured, so you can tick them if you want them gone.
</details>

<details><summary><b>Why is there no processor temperature?</b></summary>

Reading it needs the PawnIO driver, and Windows may block that kind of driver when Memory integrity is on. Everything else keeps working without it.
</details>

<details><summary><b>How do updates work?</b></summary>

The app checks this page for a newer release when it opens and every few hours. When there is one it shows what changed, with
*Update now* and *Later*. The download is checked against the size and SHA-256 fingerprint GitHub lists, and thrown away if it doesn't match.
</details>

<details><summary><b>Where does it keep its files?</b></summary>

In `C:\ProgramData\TrapShack`: the undo file (`state.json`), registry backups, settings and the log (`trapshack.log`).
</details>

## For developers
WPF on .NET 10. Double-click `build.bat`: it checks for the .NET 10 SDK (and offers to install it), then builds one
`TrapShack Tweak Utility.exe` into `dist\`. Options: `-Run`, `-Clean`, `-Debug`.

```
Assets/    icon, app logos, cleaner rules, logo layers, typeface
Core/      the engine: changes and undo, backups, hardware detection, sensors, cleaner, drivers, updater
Theme/     colours, buttons, cards and switches
Tweaks/    every setting, by area (add or edit settings here)
Ui/        pages, the page list (PageDefs.cs), what "recommended" means (Recommended.cs), search words (SettingSearch.cs)
tests/     the dry-run tests and the layout pictures
docs/      the pictures on this page
```

**Tests**
* `dotnet run --project tests/DryRun -c Release` applies and undoes every setting against a pretend registry and pretend
  Windows commands. Nothing on your PC changes.
* `dotnet run --project tests/DryRun -c Release -- --pictures <folder>` opens every page at nine sizes and scalings, in dark and light
  with three accent colours, and looks for anything cut off and any control a screen reader couldn't name.
* `dotnet run --project tests/DryRun -c Release -- --speed` times how long every page takes to open, and what the app uses at rest.
* Every push also builds the program and runs its self-test on a throwaway Windows machine (`.github/workflows/build-and-test.yml`).
* `--selftest` really changes settings, so it refuses to run anywhere but Windows Sandbox or a GitHub build machine.

## Credits
* Cleaning rules: [winapp2.ini](https://github.com/MoscaDotTo/Winapp2), see [the licence note](Assets/Cleaner/LICENSES.txt).
* Temperatures: [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor).
* App icons: [Simple Icons](https://simpleicons.org). All brand names and logos belong to their owners.
