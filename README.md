<p align="center"><img src="docs/banner.png" alt="TrapShack Tweak Utility: debloat, optimize and clean Windows 10 and 11" width="100%"></p>

<p align="center">
  One program, no installer. Every switch explains what it does.<br>
  Turn it off, and what was there before comes back.
</p>

<p align="center">
  <a href="https://github.com/Kronos-VII/TrapShack-Tweak-Utility/releases/latest"><b>Download</b></a> &nbsp;|&nbsp;
  <a href="#what-it-does">What it does</a> &nbsp;|&nbsp;
  <a href="#screenshots">Screenshots</a> &nbsp;|&nbsp;
  <a href="#is-it-safe">Is it safe?</a> &nbsp;|&nbsp;
  <a href="#questions">Questions</a>
</p>

<p align="center"><img src="docs/showcase.gif" alt="A tour of the app, from the opening screen to the light theme" width="100%"></p>
<p align="center"><sub><a href="https://github.com/Kronos-VII/TrapShack-Tweak-Utility/raw/main/docs/showcase.mp4">Download the tour as a video</a> (MP4, 7 MB)</sub></p>

## Get started

1. Download **TrapShack.Tweak.Utility.zip** from the [latest release](https://github.com/Kronos-VII/TrapShack-Tweak-Utility/releases/latest) and unzip it.
2. Open **TrapShack Tweak Utility.exe**. It asks for administrator rights, because it changes Windows settings.
3. Press **Apply All** on the Dashboard, or go through the pages and pick your own.

It runs on 64-bit Windows 10 and 11, with nothing else to install.

> [!NOTE]
> The program isn't code-signed, so Windows SmartScreen may warn you the first time. Only download it from this page.
> GitHub shows the SHA-256 fingerprint of every release file if you want to check yours.

## What it does

| Page | What it is for |
|:---|:---|
| **Dashboard** | Your PC at a glance, what is recommended for it, and one button to apply it. |
| **Tweaks** | Gaming and performance, privacy, notifications, power, sound, updates and customization. |
| **Debloat** | Turns off ads, tracking, Windows AI and clutter, and removes built-in apps you don't use. |
| **Temperatures** | Processor, graphics card and drives, live, with up to an hour of history. |
| **System** | All your hardware in one place. |

And under **Utilities**:

| Tool | What it does |
|:---|:---|
| **PC Cleaner** | Finds temporary files and caches. Nothing is deleted until you press Clean. |
| **Drivers** | Finds newer verified drivers and backs up the old ones first. |
| **Startup apps** | Switches off programs that open with Windows. |
| **Install apps** | Installs, updates and uninstalls apps, one or many at once, and shows what an uninstaller left behind. |
| **Repair tools** | Finds out what is wrong with Windows or your network, then fixes it with Windows' own tools. |
| **Restore points** | Makes and uses Windows restore points and registry backups. |
| **PC Health** | One score, what is wrong, and a fix beside each problem where there is one. |
| **FPS check** | Looks at six things that often hold games back, such as Resizable BAR or the wrong refresh rate. |
| **Test my gear** | Tests your mouse, keyboard, controller, screen, headset and microphone. |

Press <kbd>Ctrl</kbd> + <kbd>K</kbd> to search all of it. Everyday words work too, such as "lag", "ads" or "wifi".

## Screenshots

<p align="center"><img src="docs/screenshots/dashboard.png" alt="The Dashboard" width="100%"></p>

<table>
  <tr>
    <td width="50%"><img src="docs/screenshots/tweaks.png" alt="The Tweaks page"><br><b>Tweaks.</b> Every setting says what it changes.</td>
    <td width="50%"><img src="docs/screenshots/debloat.png" alt="The Debloat page"><br><b>Debloat.</b> Safe settings first, advanced ones apart.</td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/pc-health.png" alt="The PC Health page"><br><b>PC Health.</b> What is wrong, and what to do about it.</td>
    <td><img src="docs/screenshots/fps-check.png" alt="The FPS check page"><br><b>FPS check.</b> What can hold your games back.</td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/test-my-gear.png" alt="The controller test"><br><b>Test my gear.</b> Buttons, triggers and stick drift.</td>
    <td><img src="docs/screenshots/temperatures.png" alt="The Temperatures page"><br><b>Temperatures.</b> Live, and up to an hour back.</td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/light-theme.png" alt="The Dashboard in the light theme"><br><b>Light theme.</b></td>
    <td><img src="docs/screenshots/blue-accent.png" alt="The Dashboard with a blue accent colour"><br><b>Your own accent colour.</b></td>
  </tr>
</table>

<sub>PC Health, FPS check, Test my gear and Temperatures are shown with example readings.</sub>

## Is it safe?

* **It backs up first.** Before a batch of changes it saves a registry backup and asks Windows for a restore point.
  It also keeps the original value of everything it changes, so switching a setting off puts back what was there.
* **It fits your PC.** Settings that don't suit your hardware are locked or left out of the recommended set.
* **It leaves protection alone.** *Apply recommended* never changes Memory integrity, VBS or UAC.
* **It tells you what happened.** Each run ends with what changed, what was already on, and anything that didn't work and why.

> [!IMPORTANT]
> **BitLocker:** on desktop PCs, *Apply All* on the Dashboard and *Apply recommended* on Debloat also turn BitLocker drive
> encryption off. Laptops always keep it. To keep it on a desktop, untick it in the list you see first.
>
> **What can't be undone:** deleted files, and removing some Windows apps. The app labels those apps before you remove them.

## Questions

<details><summary><b>What do "Apply All" and "Apply recommended" apply?</b></summary><br>

* On the **Dashboard**: everything recommended for this PC from Debloat and Tweaks, except the Customization page.
* On **any other page**: only that page's recommended settings.
* You see the whole list first, by section. Untick what you don't want, or search and add optional settings, such as removing Edge or turning off Memory Integrity. Nothing optional is ticked for you, and the riskier ones say what they cost.
* A setting that Windows switches back by itself twice, or that you chose *Keep as is* for, is no longer part of it.
* Game Mode is left alone when Process Lasso or CPUCores is installed, so two programs never manage the same thing.
* Disk Cleanup and temporary files run last, quietly in the background, and only the first time. Your Downloads folder is kept.
</details>

<details><summary><b>Windows changed some settings back. What now?</b></summary><br>

Big Windows updates sometimes do that. The Dashboard shows a small card listing them, with *Turn back on* and *Keep as is*.
</details>

<details><summary><b>Can I use the same settings on another PC?</b></summary><br>

Yes. *Settings > Profiles* saves the settings you use to a file, and *Save as profile* in the apply list saves what you ticked without applying it. It holds nothing about you or your PC. When you load one, you
see every setting in it first, by section and with a search, and choose what to turn on. Settings that don't suit that PC are left out.
</details>

<details><summary><b>Why aren't shader caches and event logs ticked in PC Cleaner?</b></summary><br>

Games have to rebuild deleted shader caches, which stutters for a while. Event logs are small, and they show why a PC crashed.
You can still tick both.
</details>

<details><summary><b>Why is there no processor temperature?</b></summary><br>

Reading it needs the PawnIO driver, and Windows may block that kind of driver when Memory integrity is on. Everything else works without it.
</details>

<details><summary><b>How do updates work?</b></summary><br>

The app checks this page for a newer release when it opens and every few hours. You see what changed and choose *Update now* or
*Later*. A download that doesn't match the size and SHA-256 fingerprint GitHub lists is thrown away.
</details>

<details><summary><b>Where does it keep its files?</b></summary><br>

In `C:\ProgramData\TrapShack`: the undo file (`state.json`), registry backups, settings and the log (`trapshack.log`).
</details>

Something not working? [Open an issue](https://github.com/Kronos-VII/TrapShack-Tweak-Utility/issues) and say what you did, what happened and which Windows version you have.

## Build it yourself

Double-click `build.bat`. It checks for the .NET 10 SDK, offers to install it, and puts `TrapShack Tweak Utility.exe` in `dist\`.

<details><summary><b>Folders and tests</b></summary><br>

| Folder | What is in it |
|:---|:---|
| `Assets` | Icon, logos and cleaning rules |
| `Core` | Changes and undo, backups, hardware detection, sensors, cleaner, drivers, updater |
| `Theme` | Colours, buttons, cards and switches |
| `Tweaks` | Every setting, by area |
| `Ui` | The pages |
| `tests` | Dry-run tests and layout pictures |

* `dotnet run --project tests/DryRun -c Release` applies and undoes every setting against a pretend registry. Nothing on your PC changes.
* `dotnet run --project tests/DryRun -c Release -- --pictures <folder>` opens every page at different sizes and looks for text that is cut off.
* Every push builds the program and runs its self-test on a throwaway Windows machine.
* `--selftest` really changes settings, so it only runs in Windows Sandbox or on a GitHub build machine.
</details>

---

<sub>© TrapShack. Third-party parts keep their own licences: see <a href="THIRD-PARTY-NOTICES.txt">third-party notices</a>.</sub>
