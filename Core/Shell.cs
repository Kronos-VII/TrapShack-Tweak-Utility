using System.IO;
using System.Diagnostics;
using System.Text;

namespace TrapShack.Core;

/// <summary>Small helpers for running external tools and logging.</summary>
public static class Shell
{
    public sealed record Result(int ExitCode, string Output, string Error)
    {
        public bool Ok => ExitCode == 0;
    }

    /// <summary>The dry-run tests answer commands here instead of running them. Always null in the app itself.</summary>
    internal static Func<string, string, Result>? DryRunner;

    public static Result Run(string file, string args, int timeoutMs = 120_000) => Run(file, args, timeoutMs, echo: true);

    /// <summary>
    /// The full path of one of Windows' own programs. Given only a name, Windows looks in the app's own folder first, so
    /// a fake "powershell.exe" in Downloads would run with administrator rights. Paths and settings links
    /// are returned as they are; a name Windows doesn't have fails instead of being searched for.
    /// </summary>
    public static string SystemTool(string file)
    {
        if (file.Contains('\\') || file.Contains('/') || file.Contains(':')) return file;
        var system = Environment.SystemDirectory;
        foreach (var dir in new[] { system, Path.Combine(system, "WindowsPowerShell", "v1.0"), Path.Combine(system, "wbem"), Environment.GetFolderPath(Environment.SpecialFolder.Windows) })
            if (File.Exists(Path.Combine(dir, file))) return Path.Combine(dir, file);
        throw new FileNotFoundException($"{file} isn't part of this Windows.", file);
    }

    /// <summary>winget's "no installed package found": an answer, not a fault.</summary>
    internal const int NotInstalled = unchecked((int)0x8A150014);

    /// <summary>A command that only looks something up. The console shows it only when it fails, so what it changes stays readable.</summary>
    public static Result Ask(string file, string args, int timeoutMs) => Run(file, args, timeoutMs, echo: false, asks: true);

    static Result Run(string file, string args, int timeoutMs, bool echo, bool asks = false)
    {
        if (DryRunner != null) return DryRunner(Path.GetFileName(file), args);
        if (echo) Log.Echo($"> {Path.GetFileName(file)} {(args.Length > 160 ? args[..160] + "…" : args)}");
        var psi = new ProcessStartInfo(SystemTool(file), args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Environment.SystemDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {file}");
        var stdout = ReadAll(p.StandardOutput);
        var stderr = ReadAll(p.StandardError);

        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { /* already gone */ }
            return new Result(-1, "", "Timed out");
        }

        // A program can leave a helper running that still holds its output open (installers do). Waiting for that helper
        // would hang, so what was printed is collected for a few seconds at most once the program itself has finished.
        var finished = Task.WaitAll(new Task[] { stdout, stderr }, 5_000);
        var result = new Result(p.ExitCode,
            finished || stdout.IsCompletedSuccessfully ? Decode(stdout.Result, CommandRunner.Oem) : "",
            finished || stderr.IsCompletedSuccessfully ? Decode(stderr.Result, CommandRunner.Oem) : "");
        if (!asks || !result.Ok && result.ExitCode != NotInstalled) EchoOutput(result);
        return result;
    }

    static async Task<byte[]> ReadAll(StreamReader from)
    {
        using var all = new MemoryStream();
        await from.BaseStream.CopyToAsync(all).ConfigureAwait(false);
        return all.ToArray();
    }

    static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    /// <summary>
    /// winget and PowerShell answer in UTF-8, Windows' older tools (icacls, sc, reg…) in the system's own code page. Text in
    /// such a code page with letters outside English is practically never valid UTF-8, so that tells them apart.
    /// </summary>
    internal static string Decode(byte[] said, Encoding old)
    {
        try { return Strict.GetString(said).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return old.GetString(said); }
    }

    /// <summary>Shows the first lines of what a command printed in the in-app console.</summary>
    static void EchoOutput(Result r)
    {
        foreach (var line in r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(40))
            Log.Echo("  " + line.TrimEnd());
        foreach (var line in r.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(15))
            Log.Echo("! " + line.TrimEnd());
        if (!r.Ok) Log.Echo($"  exit code {r.ExitCode}");
    }

    /// <summary>Runs a Windows PowerShell 5.1 script (always present on Windows 10/11).</summary>
    public static Result PowerShell(string script, int timeoutMs = 300_000) => PowerShell(script, timeoutMs, asks: false);

    /// <summary>A script that only looks something up; see <see cref="Ask"/>.</summary>
    public static Result AskPowerShell(string script, int timeoutMs = 300_000) => PowerShell(script, timeoutMs, asks: true);

    static Result PowerShell(string script, int timeoutMs, bool asks)
    {
        if (DryRunner != null) return DryRunner("powershell.exe", script);
        // without the second line it answers in an old code page, which turns "ü" or "č" into something else
        var full = "$ProgressPreference='SilentlyContinue'\ntry { [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false } catch { }\n" + script;
        if (!asks) foreach (var line in script.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(8))
            Log.Echo("PS> " + (line.Trim().Length > 150 ? line.Trim()[..150] + "…" : line.Trim()));
        return Run("powershell.exe",
            "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -OutputFormat Text -Command " + Quote(full), timeoutMs, echo: false, asks);
    }

    /// <summary>
    /// One argument in quotes, the way Windows programs read it. Commands are passed as plain, readable text (never
    /// encoded), so security programs can see what TrapShack runs instead of having to guess.
    /// </summary>
    public static string Quote(string arg) =>
        "\"" + System.Text.RegularExpressions.Regex.Replace(arg, @"(\\*)(""|\z)", m => m.Groups[1].Value + m.Groups[1].Value + (m.Groups[2].Length > 0 ? "\\\"" : "")) + "\"";

    public static void KillProcess(string imageName) =>
        Run("taskkill.exe", $"/f /im \"{imageName}\"", 15_000);
}

public static class Log
{
    static readonly object Gate = new();

    /// <summary>Where the undo backups, settings and log live. Only the dry-run tests point it elsewhere.</summary>
    public static string Dir { get; internal set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TrapShack");

    public static string FilePath => Path.Combine(Dir, "trapshack.log");

    public static void Info(string message) { Write("INFO ", message); Echo(message); }
    public static void Error(string message) { Write("ERROR", message); Echo("! " + message); }
    /// <summary>Only into the log file, not the in-app console.</summary>
    public static void Quiet(string message) => Write("INFO ", message);

    /// <summary>Lines for the in-app console. Raised on whatever thread wrote them.</summary>
    public static event Action<string>? Console;

    public static void Echo(string line)
    {
        try { Console?.Invoke(line); } catch { /* the console must never break the app */ }
    }

    static bool _sized;
    /// <summary>Once per start: a log that grew past 2 MB keeps its newest half, whole lines only.</summary>
    internal static void KeepSmall(string file, long most = 2 << 20)
    {
        try
        {
            if (new FileInfo(file) is not { Exists: true } f || f.Length <= most) return;
            var all = File.ReadAllBytes(file);
            var from = Array.IndexOf(all, (byte)'\n', (int)(all.Length - most / 2)) + 1;
            if (from <= 0) return;
            File.WriteAllBytes(file + ".new", all[from..]);
            File.Move(file + ".new", file, true);
        }
        catch { /* logging must never break the app */ }
    }

    static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                if (!_sized) { _sized = true; KeepSmall(FilePath); }
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch { /* logging must never break the app */ }
    }
}
