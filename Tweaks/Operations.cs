using System.IO;
using System.Text.RegularExpressions;
using TrapShack.Core;

namespace TrapShack.Tweaks;

/// <summary>Multi-step operations that are more than a registry value. Kept here so the catalog stays readable.</summary>

public static class OneDriveOps
{
    static IEnumerable<string> Executables()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "OneDrive", "OneDrive.exe");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft OneDrive", "OneDrive.exe");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft OneDrive", "OneDrive.exe");
    }

    public static bool IsInstalled() => Executables().Any(File.Exists);

    /// <summary>The installer Windows keeps on disk; it also works as the uninstaller.</summary>
    static string SetupExe()
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var candidates = new[]
        {
            Path.Combine(win, "SysWOW64", "OneDriveSetup.exe"),
            Path.Combine(win, "System32", "OneDriveSetup.exe"),
        };
        return candidates.FirstOrDefault(File.Exists)
               ?? throw new FileNotFoundException("Windows' OneDrive setup file was not found on this PC.");
    }

    public static void Remove()
    {
        // whichever page or profile asked for it: files in there can be online only, and without OneDrive they don't open any more
        if (PcFacts.FoldersInOneDrive() is { Count: > 0 } inside)
            throw new InvalidOperationException($"OneDrive was left alone, because your {PcFacts.Names(inside)} {(inside.Count == 1 ? "folder is" : "folders are")} inside it. " +
                $"In OneDrive's settings, open Sync and backup, then Manage backup, turn {(inside.Count == 1 ? "it" : "them")} off, and try again.");
        Shell.KillProcess("OneDrive.exe");
        var r = Shell.Run(SetupExe(), "/uninstall", 300_000);
        Log.Info($"OneDrive uninstall exit code {r.ExitCode}");
        if (IsInstalled()) throw new InvalidOperationException("OneDrive is still installed after the uninstaller ran.");
    }

    public static void Reinstall()
    {
        var r = Shell.Run(SetupExe(), "/silent", 300_000);
        Log.Info($"OneDrive install exit code {r.ExitCode}");
        if (!r.Ok && !IsInstalled()) throw new InvalidOperationException("OneDrive could not be reinstalled. Get it from microsoft.com/onedrive.");
    }
}

public static class EdgeOps
{
    static string EdgeRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application");

    public static bool IsInstalled() => File.Exists(Path.Combine(EdgeRoot, "msedge.exe"));

    static Version? ParseVersion(string dir) => Version.TryParse(Path.GetFileName(dir), out var v) ? v : null;

    public static void Remove()
    {
        if (!Directory.Exists(EdgeRoot)) return;

        // Edge's own installer is the supported way to remove it: Application\<version>\Installer\setup.exe
        var setup = Directory.GetDirectories(EdgeRoot)
            .Select(d => (Dir: d, Ver: ParseVersion(d)))
            .Where(x => x.Ver != null)
            .OrderByDescending(x => x.Ver)
            .Select(x => Path.Combine(x.Dir, "Installer", "setup.exe"))
            .FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException("Edge's installer was not found, so it cannot be removed automatically.");

        // WebView2 is a program of its own in its own folder: the apps that use it stay open, and it has to be there afterwards
        var webView = HasWebView2();
        Shell.KillProcess("msedge.exe");
        Uninstall(setup);
        // newer builds only let Edge go while this is set
        if (IsInstalled()) Allowed(() => Uninstall(setup));

        if (IsInstalled())
            throw new InvalidOperationException(
                "Windows blocked the removal on this build, so Edge was left in place. Nothing was broken.");
        if (!webView || HasWebView2()) return;
        Log.Info("WebView2 went with Edge, so it is put back");
        if (WingetService.Exe is { } winget) Shell.Run(winget, ReinstallArgs.Replace("Microsoft.Edge ", "Microsoft.EdgeWebView2Runtime "), 1_800_000);
        if (!HasWebView2()) Log.Error("WebView2 is missing. Get \"WebView2 Runtime\" on the Utilities page.");
    }

    static void Uninstall(string setup)
    {
        // without the word msedgewebview in it, this is about the browser only
        var r = Shell.Run(setup, "--uninstall --system-level --verbose-logging --force-uninstall", 300_000);
        Log.Info($"Edge uninstall exit code {r.ExitCode}");
    }

    /// <summary>WebView2, which Teams, launchers and Windows' own apps draw their windows with.</summary>
    internal static bool HasWebView2()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "EdgeWebView", "Application");
        return Directory.Exists(root) && Directory.GetDirectories(root).Any(d => ParseVersion(d) != null && File.Exists(Path.Combine(d, "msedgewebview2.exe")));
    }

    const string AllowKey = @"SOFTWARE\Microsoft\EdgeUpdateDev", AllowValue = "AllowUninstall";

    /// <summary>Runs something while Edge's installer is told that it may go, and puts that back as it was.</summary>
    static void Allowed(Action run)
    {
        using var machine = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32);
        bool hadKey; object? was;
        using (var before = machine.OpenSubKey(AllowKey)) (hadKey, was) = (before != null, before?.GetValue(AllowValue));
        try
        {
            using (var key = machine.CreateSubKey(AllowKey)) if (was == null) key.SetValue(AllowValue, "");
            run();
        }
        finally
        {
            if (!hadKey) machine.DeleteSubKeyTree(AllowKey, false);
            else if (was == null) { using var key = machine.OpenSubKey(AllowKey, true); key?.DeleteValue(AllowValue, false); }
        }
    }

    /// <summary>Always says where to look: otherwise winget installs nothing at all while the Microsoft Store can't be reached.</summary>
    internal const string ReinstallArgs = "install --id Microsoft.Edge --exact --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";

    public static void Reinstall()
    {
        var r = Shell.Run(WingetService.Exe ?? throw new InvalidOperationException("Windows Package Manager isn't on this PC. Download Edge from microsoft.com/edge."),
            ReinstallArgs, 1_800_000);   // about 200 MB: a slow connection needs its time
        if (r.Ok || IsInstalled()) return;
        Log.Error($"Edge reinstall exited 0x{r.ExitCode:X8}: {(r.Output + r.Error).Trim()}");
        throw new InvalidOperationException("Edge didn't install. " + WingetService.WhyNot(r.ExitCode).Replace("get it from its own website", "download it from microsoft.com/edge"));
    }
}

public static class PowerPlanOps
{
    // Microsoft's template GUID for the Ultimate Performance plan.
    const string UltimateTemplate = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    // Fixed GUID for TrapShack's copy, so detection never depends on the plan's (localized) name.
    public const string TrapShackPlan = "e3be0001-ce5c-4f6d-9a2e-5d4f1b7a0001";
    const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    static readonly Regex GuidRx = new(@"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");

    public static string? ActiveGuid()
    {
        var m = GuidRx.Match(Shell.Run("powercfg.exe", "/getactivescheme", 15_000).Output);
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    public static bool IsUltimateActive()
    {
        var g = ActiveGuid();
        return g == UltimateTemplate || g == TrapShackPlan;
    }

    public static void Enable()
    {
        var list = Shell.Run("powercfg.exe", "/list", 15_000).Output.ToLowerInvariant();
        if (!list.Contains(TrapShackPlan))
        {
            var dup = Shell.Run("powercfg.exe", $"-duplicatescheme {UltimateTemplate} {TrapShackPlan}", 30_000);
            if (!dup.Ok)
                throw new InvalidOperationException("This PC does not offer the Ultimate Performance power plan.");
        }
        var set = Shell.Run("powercfg.exe", $"/setactive {TrapShackPlan}", 30_000);
        if (!set.Ok) throw new InvalidOperationException("Could not switch power plan: " + (set.Output + set.Error).Trim());
    }

    public static void Restore(string? originalGuid)
    {
        var target = string.IsNullOrEmpty(originalGuid) || originalGuid == TrapShackPlan ? Balanced : originalGuid;
        var set = Shell.Run("powercfg.exe", $"/setactive {target}", 30_000);
        // the plan that was in use before may have been deleted since: Balanced is always there
        if (!set.Ok && target != Balanced) set = Shell.Run("powercfg.exe", $"/setactive {Balanced}", 30_000);
        if (!set.Ok) throw new InvalidOperationException("Could not switch the power plan back: " + (set.Output + set.Error).Trim());
        if (Shell.Run("powercfg.exe", "/list", 15_000).Output.Contains(TrapShackPlan, StringComparison.OrdinalIgnoreCase))
            Shell.Run("powercfg.exe", $"/delete {TrapShackPlan}", 30_000);
    }
}
