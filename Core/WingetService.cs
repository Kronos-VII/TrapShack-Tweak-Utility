using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>One progress report from a running install.</summary>
public sealed record DlProgress(string Phase, double Fraction, long Done, long Total);

public sealed record InstallResult(bool Ok, string Message, bool Cancelled = false, bool Restart = false);

/// <summary>
/// Installs and removes apps through winget (the Windows package manager) and works out which of them are already installed.
/// Nothing here ever throws to the caller; failures come back as results.
/// </summary>
public static class WingetService
{
    // winget's own "nothing to do" codes: the package is already installed / no newer version.
    const int AlreadyInstalled = -1978335135;   // 0x8A150061
    const int NoUpdate = -1978335189;           // 0x8A15002B

    static string? _exe;
    static long _lookedAt;

    /// <summary>Full path of winget.exe, or null when this PC does not have it.</summary>
    public static string? Exe
    {
        get
        {
            // App Installer can arrive, or move with an update, while TrapShack is open
            if (_exe is { Length: > 0 } && File.Exists(_exe)) return _exe;
            if (_exe is { Length: 0 } && Environment.TickCount64 - _lookedAt < 10_000) return null;
            _exe = Find() ?? "";
            _lookedAt = Environment.TickCount64;
            return _exe.Length == 0 ? null : _exe;
        }
    }

    public static bool Available => Exe != null;

    /// <summary>Looks for winget again after it was put on this PC.</summary>
    internal static void LookAgain() => _exe = null;

    static string? Find()
    {
        try
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try { var f = Path.Combine(dir.Trim(), "winget.exe"); if (File.Exists(f)) return f; } catch { }
            }
            var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
            if (File.Exists(local)) return local;
            var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            if (Directory.Exists(pf))
            {
                var hit = Directory.GetDirectories(pf, "Microsoft.DesktopAppInstaller_*_x64__*")
                    .Select(d => Path.Combine(d, "winget.exe")).Where(File.Exists)
                    .OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (hit != null) return hit;
            }
        }
        catch (Exception ex) { Log.Error("winget lookup failed: " + ex.Message); }
        return null;
    }

    // ------------------------------------------------------------------------------ detection

    /// <summary>Returns the ids of every catalog app that is installed on this PC right now.</summary>
    public static HashSet<string> DetectInstalled()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            // winget takes the longest, so its list is read while the files and the registry are looked at
            var list = Task.Run(ReadWingetTokens);
            var names = ReadUninstallNames();
            var rest = AppCatalog.All.Where(a => !IsPresent(a, null, names)).ToList();
            foreach (var a in AppCatalog.All.Except(rest)) found.Add(a.Id);
            // Store apps are often missing from that list, so they are asked about directly: a few at a time, each is its own winget run
            var extra = new System.Collections.Concurrent.ConcurrentBag<string>();
            var direct = rest.Where(a => Available && Regex.IsMatch(a.Winget, @"^9[A-Z0-9]{11}$")).ToList();
            Parallel.ForEach(direct, new ParallelOptions { MaxDegreeOfParallelism = 4 }, a => { if (IsInstalled(a)) extra.Add(a.Id); });
            foreach (var id in extra) found.Add(id);
            var tokens = list.GetAwaiter().GetResult();
            _here = tokens;
            foreach (var a in rest) if (!found.Contains(a.Id) && Listed(a, tokens)) found.Add(a.Id);
        }
        catch (Exception ex) { Log.Error("Installed-app scan failed: " + ex.Message); }
        return found;
    }

    static volatile HashSet<string>? _here;
    /// <summary>An app outside TrapShack's own list was on this PC at the last scan.</summary>
    public static bool WasHere(string id) => _here?.Contains(id) == true;

    /// <summary>Checks one app again (used right after an install or uninstall).</summary>
    public static bool IsInstalled(AppDef a) => StillThere(a) == true;

    const int NotFound = Shell.NotInstalled;

    /// <summary>Null when it wasn't found and winget couldn't say: that isn't the same as gone.</summary>
    static bool? StillThere(AppDef a)
    {
        try
        {
            var names = ReadUninstallNames();
            if (PresentByFiles(a) || PresentByRegistry(a, names) || AppDetect.Present(a, names)) return true;
            if (!Available) return null;
            var r = Shell.Ask(Exe!, $"list --id {a.Winget} -e --accept-source-agreements --disable-interactivity", 60_000);
            if (r.ExitCode == NotFound) { Log.Echo($"  {a.Name} isn't installed"); return false; }
            return r.Ok && r.Output.Contains(a.Winget, StringComparison.OrdinalIgnoreCase) ? true : null;
        }
        catch (Exception ex) { Log.Error($"Looking for {a.Name}: {ex.Message}"); return null; }
    }

    static bool IsPresent(AppDef a, HashSet<string>? tokens, List<string> names)
    {
        if (PresentByFiles(a)) return true;
        if (PresentByRegistry(a, names)) return true;
        if (AppDetect.Present(a, names)) return true;
        return Listed(a, tokens);
    }

    /// <summary>It is in winget's own list of what is installed.</summary>
    static bool Listed(AppDef a, HashSet<string>? tokens)
    {
        if (tokens == null) return false;
        if (tokens.Contains(a.Winget)) return true;
        // winget shortens very long ids with an ellipsis when its output is narrow.
        foreach (var t in tokens)
            if (t.Length > 8 && t.EndsWith('…') && a.Winget.StartsWith(t[..^1], StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    static HashSet<string>? ReadWingetTokens()
    {
        if (!Available) return null;
        var r = Shell.Ask(Exe!, "list --accept-source-agreements --disable-interactivity", 120_000);
        if (string.IsNullOrWhiteSpace(r.Output)) return null;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in r.Output.Split('\n'))
            foreach (var t in raw.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                set.Add(t.Trim());
        return set;
    }

    static bool PresentByFiles(AppDef a)
    {
        foreach (var p in a.Paths)
        {
            try { if (File.Exists(Environment.ExpandEnvironmentVariables(p))) return true; } catch { }
        }
        var m = Regex.Match(a.Id, @"^microsoft-dotnet-desktopruntime-(\d+)$");
        if (m.Success)
        {
            try
            {
                var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", "Microsoft.WindowsDesktop.App");
                if (Directory.Exists(root) && Directory.GetDirectories(root, m.Groups[1].Value + ".*").Length > 0) return true;
            }
            catch { }
        }
        if (a.Id == "microsoft-directx")
        {
            try { return File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "d3dx9_43.dll")); } catch { }
        }
        return false;
    }

    /// <summary>
    /// Where the installed program's icon lives: its own exe from the catalog paths, or the icon its uninstall entry names.
    /// Null when the app isn't found.
    /// </summary>
    public static string? IconPath(AppDef a)
    {
        foreach (var p in a.Paths)
        {
            try { var x = Environment.ExpandEnvironmentVariables(p); if (File.Exists(x) && x.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return x; } catch { }
        }
        var exe = AppDetect.Exe(a);
        if (exe != null) return exe;
        Regex rx;
        if (!string.IsNullOrEmpty(a.Reg))
            rx = new Regex("^" + Regex.Replace(Regex.Escape(a.Reg), @"\\\{(arch|version)}", ".*") + "$", RegexOptions.IgnoreCase);
        else if (AppDetect.Hints.TryGetValue(a.Id, out var hint))
            rx = hint.Names;
        else return null;
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var root = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (root == null) continue;
                    foreach (var sub in root.GetSubKeyNames())
                    {
                        try
                        {
                            using var k = root.OpenSubKey(sub);
                            if (k?.GetValue("DisplayName") is not string n || !rx.IsMatch(n.Trim())) continue;
                            var icon = (k.GetValue("DisplayIcon") as string)?.Trim();
                            if (string.IsNullOrEmpty(icon)) continue;
                            icon = icon.Split(',')[0].Trim().Trim('"');   // "C:\app.exe",0  ->  C:\app.exe
                            icon = Environment.ExpandEnvironmentVariables(icon);
                            if (File.Exists(icon)) return icon;
                        }
                        catch { }
                    }
                }
                catch { }
            }
        return null;
    }

    internal static List<string> ReadUninstallNames()
    {
        var list = new List<string>();
        void Scan(RegistryHive hive, RegistryView view)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var root = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (root == null) return;
                foreach (var sub in root.GetSubKeyNames())
                {
                    try
                    {
                        using var k = root.OpenSubKey(sub);
                        if (k?.GetValue("DisplayName") is string n && n.Length > 0) list.Add(n);
                    }
                    catch { }
                }
            }
            catch { }
        }
        Scan(RegistryHive.LocalMachine, RegistryView.Registry64);
        Scan(RegistryHive.LocalMachine, RegistryView.Registry32);
        Scan(RegistryHive.CurrentUser, RegistryView.Registry64);
        Scan(RegistryHive.CurrentUser, RegistryView.Registry32);
        return list;
    }

    static bool PresentByRegistry(AppDef a, List<string> names)
    {
        if (string.IsNullOrEmpty(a.Reg)) return false;
        var arch = a.Id.EndsWith("-x64") ? "x64" : a.Id.EndsWith("-x86") ? "x86" : null;
        var sb = new StringBuilder("^");
        foreach (var part in Regex.Split(a.Reg, @"(\{arch\}|\{version\})"))
        {
            if (part == "{arch}") sb.Append(arch ?? "[^)]*");
            else if (part == "{version}") sb.Append(".*");
            else sb.Append(Regex.Escape(part));
        }
        sb.Append('$');
        var rx = new Regex(sb.ToString(), RegexOptions.IgnoreCase);
        return names.Any(n => rx.IsMatch(n.Trim()));
    }

    // ------------------------------------------------------------------------------ install / remove

    /// <summary>Makes sure winget's package list is fresh. Quiet and harmless when it is already fine.</summary>
    public static void RefreshSources()
    {
        if (!Available) return;
        try { Shell.Run(Exe!, "source update --disable-interactivity", 90_000); } catch { }
    }

    public static async Task<InstallResult> InstallAsync(AppDef a, IProgress<DlProgress> progress, CancellationToken ct)
    {
        var args = $"install --id {a.Winget} -e --source {(IsStore(a) ? "msstore" : "winget")} --silent --accept-package-agreements --accept-source-agreements --disable-interactivity";
        // always says where to look: otherwise winget installs nothing at all while the Microsoft Store can't be reached
        var last = "";
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            if (ct.IsCancellationRequested) return new InstallResult(false, "Stopped", true);
            var (code, text, cancelled) = await RunAsync(args, progress, ct);
            if (cancelled) return new InstallResult(false, "Stopped", true);
            if (code == 0 || code == AlreadyInstalled || code == NoUpdate) return new InstallResult(true, "Installed");
            if (AppUpdates.NeedsRestart(code)) return new InstallResult(true, "Installed. Restart to finish.", Restart: true);
            last = WhyNot(code);
            Log.Error($"winget install {a.Winget} attempt {attempt} exited 0x{code:X8}: {Summarise(text, code)}");
            // Some installers report an odd code but the app is there.
            if (await Task.Run(() => IsInstalled(a))) return new InstallResult(true, "Installed");
            if (code is NotFound or RefusesAdmin) break;   // a second try gets the same answer
            if (attempt == 1)
            {
                progress.Report(new DlProgress("Retrying…", 0, 0, 0));
                await Task.Delay(2500, CancellationToken.None);
            }
        }
        return new InstallResult(false, last);
    }

    /// <summary>Where an app can still be had when Windows' package list doesn't have it: its maker's own page.</summary>
    public static readonly Dictionary<string, string> OwnPages = new() { ["rustdesk-rustdesk"] = "https://rustdesk.com/" };

    const int RefusesAdmin = unchecked((int)0x8A150056);
    internal const string NotListed = "Windows' package list doesn't have it right now.";

    /// <summary>Why an app didn't install, and what to do. The codes are winget's own ("winget error 0x8A150101").</summary>
    public static string WhyNot(int code) => unchecked((uint)code) switch
    {
        0x8A150014 => NotListed,
        0x8A150008 or 0x80072EE7 or 0x80072EFD or 0x80072EE2 => "It couldn't be downloaded. Check the internet connection, then try again.",
        0x8A150010 or 0x8A150113 => "Its maker has no version for this PC.",
        0x8A150104 or 0x8A150110 => "Another program it needs couldn't be installed. Try again.",
        0x8A150106 => "There isn't enough free memory. Close some programs, then try again.",
        0x8A15010D or 0x8A15010E => "Another version of it is already on this PC.",
        0x8A150056 => "Its setup refuses administrator rights, and it couldn't be started without them. Get it from its own website.",
        0x8A15003A => AppUpdates.Why(unchecked((int)0x8A15010F)),
        0x8A150101 or 0x8A150102 or 0x8A150103 or 0x8A150105 or 0x8A150107 or 0x8A15010A or 0x8A15010C or 0x8A15010F or 0x8A150111 or 0x8A150011 => AppUpdates.Why(code),
        _ => $"Its setup reported a problem (0x{unchecked((uint)code):X8}). Try again, or get it from its own website.",
    };

    public static async Task<InstallResult> UninstallAsync(AppDef a, IProgress<DlProgress> progress, CancellationToken ct)
    {
        var args = $"uninstall --id {a.Winget} -e{SourceFlag(a)} --silent --accept-source-agreements --disable-interactivity";
        using var over = new CancellationTokenSource();
        Task? look = null;
        var (code, text, cancelled) = await RunStreamingAsync(args, progress, ct, id => look = Task.Run(() => WatchAsync(new OwnWindow(id), progress, over.Token)));
        over.Cancel();
        if (look != null) await look;
        if (cancelled) return new InstallResult(false, "Stopped", true);
        // some uninstallers hand over to a copy of themselves and report "done" early: it only counts once it is really gone
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); ;)
        {
            var there = await Task.Run(() => StillThere(a));
            // no answer: then the uninstaller's own word counts
            if (there == false || there == null && code == 0) return new InstallResult(true, "Uninstalled");
            if (code != 0 || waited.Elapsed.TotalSeconds > 20) break;
            await Task.Delay(400, CancellationToken.None);
        }
        if (code == 0) { Log.Error($"winget uninstall {a.Winget} finished, but it is still there"); return new InstallResult(false, "Its uninstaller finished without removing it, or is still open."); }
        Log.Error($"winget uninstall {a.Winget} exited {code}: {Summarise(text, code)}");
        if (code != NotFound) return new InstallResult(false, Summarise(text, code));
        // it is here, but winget doesn't know it (it came from its own website, for example): its own uninstaller can do it
        var own = await Task.Run(() => Entry(a, Installed()));
        if (own == null) return new InstallResult(false, "Windows' package list doesn't recognise it. Look for it under Uninstall.");
        Log.Info($"Uninstalling {a.Name} with its own uninstaller");
        var end = await ByItself(own);
        return new InstallResult(end is ProgramRemoval.End.Gone or ProgramRemoval.End.Restart, ProgramRemoval.Say(end, a.Name), Restart: end == ProgramRemoval.End.Restart);
    }

    /// <summary>The phase that says an uninstaller opened a window of its own. Many have no silent way and wait there for a click.</summary>
    public const string OwnWindowOpen = "Its own window is open";

    static async Task WatchAsync(OwnWindow family, IProgress<DlProgress> progress, CancellationToken over)
    {
        var last = IntPtr.Zero;
        try
        {
            while (!over.IsCancellationRequested)
            {
                await Task.Delay(700, over);
                var now = family.Find();
                if (now == last) continue;
                if (now != IntPtr.Zero) { OwnWindow.ToFront(now); progress.Report(new DlProgress(OwnWindowOpen, 0, 0, 0)); }
                else progress.Report(new DlProgress("Uninstalling", 0, 0, 0));
                last = now;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log.Error("Looking for the uninstaller's window: " + ex.Message); }
    }

    /// <summary>The dry-run tests put pretend ones here.</summary>
    internal static Func<List<Program>> Installed = Programs.List;
    internal static Func<Program, Task<ProgramRemoval.End>> ByItself = p => ProgramRemoval.RunAsync(p, CancellationToken.None);

    /// <summary>The one program in Windows' own list that is this app. Null when there is none, or more than one it could be.</summary>
    internal static Program? Entry(AppDef a, List<Program> programs)
    {
        var hits = programs.Where(p => PresentByRegistry(a, new() { p.Name }) || AppDetect.Hints.TryGetValue(a.Id, out var h) && h.Names.IsMatch(p.Name.Trim())).ToList();
        return hits.Count == 1 ? hits[0] : null;
    }

    /// <summary>How one of several went. No result: it was never started.</summary>
    public sealed record Removal(AppDef App, InstallResult? Result) { public bool Gone => Result?.Ok == true; }

    /// <summary>
    /// Uninstalls these one at a time. One that fails doesn't stop the rest. Stopping starts no more of them and never cuts
    /// off an uninstaller that is under way: that could leave an app half removed.
    /// </summary>
    public static async Task<List<Removal>> UninstallAllAsync(IReadOnlyList<AppDef> apps, CancellationToken stop, Action<int>? begun = null, Action<int, InstallResult>? ended = null,
        Func<AppDef, Task<InstallResult>>? remove = null, Func<bool>? windowsBusy = null, int tick = 500, IProgress<DlProgress>? progress = null)
    {
        progress ??= new Progress<DlProgress>(_ => { });
        remove ??= a => UninstallAsync(a, progress, CancellationToken.None);
        windowsBusy ??= ProgramRemoval.InstallerBusy;
        var all = new List<Removal>();
        for (var i = 0; i < apps.Count; i++)
        {
            if (stop.IsCancellationRequested) { all.Add(new(apps[i], null)); continue; }
            begun?.Invoke(i);
            InstallResult r;
            try
            {
                // Windows Installer does one thing at a time and turns the next one down
                for (var waited = 0; waited < 120_000 && await Task.Run(windowsBusy); waited += tick) await Task.Delay(tick, stop);
                r = await remove(apps[i]);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { all.Add(new(apps[i], null)); continue; }
            catch (Exception ex) { Log.Error($"Uninstall {apps[i].Name}: {ex}"); r = new InstallResult(false, ex.Message); }
            all.Add(new(apps[i], r));
            ended?.Invoke(i, r);
        }
        return all;
    }

    /// <summary>
    /// Which of these apps can't be installed right now, because Windows' package list doesn't have them. Null when it
    /// couldn't say, so nobody is told an app is gone only because the internet was. The whole list comes in one go.
    /// </summary>
    public static HashSet<string>? NotOffered(IReadOnlyCollection<AppDef> apps)
    {
        if (!Available || apps.Count == 0) return null;
        var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var r = Shell.Ask(Exe!, "search --query \"\" --source winget --accept-source-agreements --disable-interactivity", 60_000);
        var there = new HashSet<string>((r.Output ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        // thousands of apps, and most of the ones asked about: anything less is half a list or an error
        var desktop = apps.Where(a => !IsStore(a)).ToList();
        if (r.ExitCode != 0 || there.Count < 5000 || desktop.Count(a => there.Contains(a.Winget)) * 2 < desktop.Count) return null;
        foreach (var a in desktop) if (!there.Contains(a.Winget)) gone.Add(a.Winget);
        foreach (var a in apps.Where(IsStore))
            if (Shell.Ask(Exe!, $"show --id {a.Winget} -e --source msstore --accept-source-agreements --disable-interactivity", 30_000).ExitCode == NotFound) gone.Add(a.Winget);
        return gone;
    }

    /// <summary>Microsoft Store apps are identified by a 12-character id such as 9P1NXTW0PPMJ and come from the msstore source.</summary>
    static bool IsStore(AppDef a) => Regex.IsMatch(a.Winget, @"^9[A-Z0-9]{11}$");
    static string SourceFlag(AppDef a) => IsStore(a) ? " --source msstore" : "";

    static string Summarise(string text, int code)
    {
        var line = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim()).LastOrDefault(l => l.Length > 3 && !l.All(c => "-\\|/ ".Contains(c)) && !l.Contains('█') && !l.Contains('▒'));
        return string.IsNullOrEmpty(line) ? $"winget stopped with code {code}" : line!;
    }

    static readonly Regex SizeRx = new(@"([\d.,]+)\s*(B|KB|MB|GB)\s*/\s*([\d.,]+)\s*(B|KB|MB|GB)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex Address = new(@"https?://\S+\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);   // the line that starts a download

    static long ToBytes(string num, string unit)
    {
        if (!double.TryParse(num.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return 0;
        return (long)(v * unit.ToUpperInvariant() switch { "KB" => 1024.0, "MB" => 1048576.0, "GB" => 1073741824.0, _ => 1.0 });
    }

    /// <summary>Starts a program with the signed-in person's own rights. The dry-run tests put a pretend one here.</summary>
    internal static Func<string, string, ProgramRemoval.Running> AsPerson = (file, args) => ProgramRemoval.Start(file, args, asUser: true);

    /// <summary>
    /// Runs winget with these options. A few setups (Spotify's) refuse administrator rights, which TrapShack has: those run
    /// once more with the signed-in person's own.
    /// </summary>
    internal static async Task<(int Code, string Text, bool Cancelled)> RunAsync(string args, IProgress<DlProgress> progress, CancellationToken ct)
    {
        var r = await RunStreamingAsync(args, progress, ct);
        if (r.Cancelled || r.Code != RefusesAdmin || Exe == null) return r;
        if (ct.IsCancellationRequested) return (-1, "", true);
        Log.Info("Its setup refuses administrator rights: running it as the signed-in person");
        progress.Report(new DlProgress("Installing", 1, 0, 0));
        try
        {
            // another account's folder is closed to this person, who has a winget of their own
            var exe = Privileges.OtherSignedInUser() == null ? Exe : "winget.exe";
            var run = await Task.Run(() => AsPerson(Shell.SystemTool("cmd.exe"), $"/d /s /c \"\"{exe}\" {args}\""));
            try
            {
                // only winget itself is waited for: the app it installs may already be open
                int? code;
                while ((code = run.Code()) == null) await Task.Delay(300, CancellationToken.None);
                return (code.Value, "", false);
            }
            finally { run.Close(); }
        }
        catch (Exception ex) { Log.Error("Running winget as the signed-in person: " + ex.Message); return r; }
    }

    static async Task<(int Code, string Text, bool Cancelled)> RunStreamingAsync(string args, IProgress<DlProgress> progress, CancellationToken ct, Action<int>? started = null)
    {
        if (Exe == null) return (-1, "winget is not available on this PC", false);
        var psi = new ProcessStartInfo(Exe, args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        Process? p = null;
        var all = new StringBuilder();
        // Stop ends a download at once, but a setup under way is always left to finish: cut off, it leaves an app half installed
        bool settingUp = false, ended = false, loading = false;
        var gate = new object();
        void Stop() { lock (gate) { if (settingUp || ended) return; ended = true; try { p?.Kill(true); } catch { } } }
        void Follow(string line)
        {
            // winget's words are translated, so a finished download counts as the start of the setup too
            var size = SizeRx.Match(line);
            lock (gate)
            {
                if (size.Success) settingUp = ToBytes(size.Groups[3].Value, size.Groups[4].Value) is > 0 and var total && ToBytes(size.Groups[1].Value, size.Groups[2].Value) >= total;
                else if (Address.IsMatch(line)) (loading, settingUp) = (true, false);
                // winget 1.30 shows no sizes here: whatever it says after the address means the download is in
                else if (loading && line.Any(char.IsLetter) || line.Contains("Starting package", StringComparison.OrdinalIgnoreCase)) (loading, settingUp) = (false, true);
            }
            if (ct.IsCancellationRequested) Stop();   // what it needs first is in, and now the next download begins
        }
        try
        {
            p = Process.Start(psi);
            if (p == null) return (-1, "Could not start winget", false);
            started?.Invoke(p.Id);
            using var reg = ct.Register(Stop);
            progress.Report(new DlProgress("Preparing…", 0, 0, 0));

            async Task Pump(StreamReader rd)
            {
                var buf = new char[512];
                var line = new StringBuilder();
                int n;
                while ((n = await rd.ReadAsync(buf, 0, buf.Length)) > 0)
                {
                    for (var i = 0; i < n; i++)
                    {
                        var c = buf[i];
                        if (c == '\r' || c == '\n')
                        {
                            if (line.Length > 0) { var s = line.ToString(); line.Clear(); lock (all) all.AppendLine(s); Follow(s); Handle(s, progress); }
                        }
                        else line.Append(c);
                    }
                }
                if (line.Length > 0) { var s = line.ToString(); lock (all) all.AppendLine(s); Follow(s); Handle(s, progress); }
            }

            await Task.WhenAll(Pump(p.StandardOutput), Pump(p.StandardError));
            await p.WaitForExitAsync(CancellationToken.None);
            if (ended) return (-1, "", true);
            return (p.ExitCode, all.ToString(), false);
        }
        catch (Exception ex)
        {
            if (ended) return (-1, "", true);
            return (-1, ex.Message, false);
        }
        finally { p?.Dispose(); }
    }

    static void Handle(string line, IProgress<DlProgress> progress)
    {
        var m = SizeRx.Match(line);
        if (m.Success)
        {
            var done = ToBytes(m.Groups[1].Value, m.Groups[2].Value);
            var total = ToBytes(m.Groups[3].Value, m.Groups[4].Value);
            progress.Report(new DlProgress("Downloading", total > 0 ? Math.Min(1.0, (double)done / total) : 0, done, total));
            return;
        }
        if (Address.IsMatch(line)) progress.Report(new DlProgress("Downloading…", 0, 0, 0));
        else if (line.Contains("Starting package install", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("Starting package uninstall", StringComparison.OrdinalIgnoreCase))
            progress.Report(new DlProgress("Installing", 1, 0, 0));
        else if (line.Contains("Successfully verified", StringComparison.OrdinalIgnoreCase))
            progress.Report(new DlProgress("Verified", 1, 0, 0));
        else if (line.Contains("Found ", StringComparison.OrdinalIgnoreCase))
            progress.Report(new DlProgress("Starting download", 0, 0, 0));
    }

    public static string FormatMb(long bytes) =>
        bytes >= 1073741824 ? (bytes / 1073741824.0).ToString("0.0") + " GB" :
        bytes >= 1048576 ? (bytes / 1048576.0).ToString("0") + " MB" : (bytes / 1024.0).ToString("0") + " KB";

    /// <summary>"48 of 120 MB": both sizes in the unit of the total.</summary>
    public static string FormatPair(long done, long total)
    {
        if (total >= 1073741824) return $"{done / 1073741824.0:0.0} of {total / 1073741824.0:0.0} GB";
        if (total >= 1048576) return $"{done / 1048576.0:0} of {total / 1048576.0:0} MB";
        return $"{done / 1024.0:0} of {total / 1024.0:0} KB";
    }
}
