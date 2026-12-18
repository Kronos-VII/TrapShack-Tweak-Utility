# T.T.U interface review

The comparison baseline is `ef64307`. Review `ui/premium-modernization` before merging. The Linux cloud build can compile WPF and package a Windows executable. It cannot render the app, run the Windows registry dry run, or establish visual or performance parity.

## Changes to review

- `Theme/Theme.xaml`, `Ui/AccentTheme.cs` and `Core/Settings.cs` define the matte surfaces, accent contrast and default red. Existing saved accent choices remain in effect.
- `Ui/AccentLogo.cs` uses the original SVG polygon coordinates in a common WPF view box. The source art and the square icon assets are unchanged.
- `MainWindow.xaml` and its partial classes provide the dashboard, hardware readings, shortcuts, category navigation, settings and system details. The readings use the existing polling schedule. Charts start empty and collect real samples. Disk usage is a snapshot taken when the dashboard refreshes.
- `Ui/TweakVM.cs` supplies badge icons. Category headings group existing rows after choices are assembled. Catalog IDs and change operations are unchanged.
- `Ui/EmptyNote.cs`, `Ui/LiveMark.cs`, the page XAML files and the dialog, console and progress views cover monitoring, utilities and secondary windows.

## Windows review

The Windows UI review workflow runs on pushes to the review branch. Three Windows jobs capture current pages, scaled layouts and transient UI. The [Windows gallery](windows-review/) contains selected captures and a baseline from the original version. The runner capped the baseline window to its desktop. Current captures use an offscreen layout with verified dimensions. Full Actions artifacts expire after three days. Dialog and progress screenshots use sample content. Hardware data is from the runner.

The page suite includes each catalogued Debloat category available on the machine. It checks the layout and accessible names at 1440 × 900 and 980 × 640 in dark red, light red and dark blue. The scaling suite exercises selected pages at five display sizes. Each current suite also checks the shared backdrop and contrast across all ten presets and black, white and grey custom values. These checks cannot assess aesthetics, interactive behavior or real monitor transitions.

## Local Windows comparison

Use an isolated Windows 11 machine with the .NET 10 SDK. Run these PowerShell commands from the branch root. The baseline is extracted to a temporary directory so the active checkout stays in place. Run each capture separately and inspect the output even when the harness reports clipping.

```powershell
$review = Join-Path $env:TEMP ("TTU-review-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $review
git archive --format=zip --output="$review/base.zip" ef64307
Expand-Archive "$review/base.zip" "$review/base"
dotnet run --project "$review/base/tests/DryRun" -c Release -- --pictures "$review/before"
dotnet run --project tests/DryRun -c Release -- --pictures "$review/after"
dotnet run --project tests/DryRun -c Release
```

The full picture harness uses the default red, blue and amber in both themes. The original baseline uses the earlier red. Compare the dashboard and Tweaks against the supplied references using the actual device values. Check the smallest window, maximized 1080p, 1440p and 4K displays, and actual Windows scaling at 100%, 125%, 150% and 200%. Rendered image sizes alone cannot verify per-monitor DPI changes.

Check keyboard focus, wrapping, category scrolling, folded groups, technical details, missing sensors and theme switching. Open the restart prompt and cancel it. Do not confirm a restart, apply tweaks, remove apps or run cleanup during visual review. Compare startup time, memory and responsiveness on the same machine with the same sensor availability.
