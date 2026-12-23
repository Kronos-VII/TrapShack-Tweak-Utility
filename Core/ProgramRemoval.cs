using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace TrapShack.Core;

/// <summary>
/// Runs a program's own uninstaller and waits until it is really finished. TrapShack deletes nothing itself here, and it
/// never ends an uninstaller that is under way.
/// </summary>
public static class ProgramRemoval
{
    public enum End { Gone, Restart, StillThere, Cancelled, NoUninstaller, NotAllowed, Failed, StoppedWaiting }

    /// <summary>A started uninstaller: whether anything of it still runs, and its exit code once it ended.</summary>
    public sealed record Running(Func<bool> Busy, Func<int?> Code, Action Close);

    /// <summary>What the page says about it.</summary>
    public static string Say(End end, string name) => end switch
    {
        End.Gone => $"{name} is uninstalled.",
        End.Restart => $"{name} is uninstalled. Restart the PC to finish.",
        End.Cancelled => $"{name} is still installed: its uninstaller was closed or cancelled.",
        End.StillThere => $"{name} is still installed: its uninstaller ended without removing it.",
        End.NoUninstaller => $"{name}'s own uninstaller is missing, so it can't remove itself. Installing it again first usually fixes that.",
        End.NotAllowed => $"Windows didn't allow {name}'s uninstaller to start.",
        End.StoppedWaiting => $"Its uninstaller may still be open. {name} leaves this list once it is finished.",
        _ => $"{name}'s uninstaller couldn't be started.",
    };

    /// <summary>Some entries only tell another program to do it (steam://uninstall/440): that program is never "finished".</summary>
    public static bool HandsOver(string args) => args.Contains("://");

    public static async Task<End> RunAsync(Program p, CancellationToken stopWaiting, Func<Program, Running>? start = null, Func<Program, bool>? stillThere = null, int tick = 500)
    {
        stillThere ??= Programs.StillThere;
        var command = Programs.Split(p.Command) ?? (File: "", Args: "");
        if (command.File.Length == 0) return End.NoUninstaller;
        Running run;
        try { run = start != null ? start(p) : Start(command.File, command.Args, p.Personal || HandsOver(command.Args)); }   // a launcher runs as the person it belongs to
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return End.Cancelled; }   // "No" on Windows' own question
        catch (Win32Exception ex) when (ex.NativeErrorCode == 5) { Log.Error($"Uninstall {p.Name}: {ex.Message}"); return End.NotAllowed; }
        catch (Exception ex) { Log.Error($"Uninstall {p.Name}: {ex.Message}"); return End.Failed; }

        try
        {
            var handsOver = HandsOver(command.Args);
            int idle = 0, gone = 0;
            while (true)
            {
                var busy = await Task.Run(run.Busy);
                if (!await Task.Run(() => stillThere(p)))
                {
                    // off Windows' list, but it may still be deleting its files: wait for it, up to a minute (some leave a page or a helper open)
                    if (!busy || ++gone * tick >= 60_000) return p.Msi && run.Code() is 3010 or 1641 ? End.Restart : End.Gone;
                }
                else if (!busy && !handsOver)
                {
                    // an uninstaller that started a copy of itself needs a moment before Windows' list changes
                    if (p.Msi && run.Code() is 1602) return End.Cancelled;
                    if (++idle * tick >= 4_000) return !p.Msi ? End.Cancelled : run.Code() is 3010 or 1641 ? End.Restart : End.StillThere;
                }
                // nobody tells us when it is turned down in the launcher: ten minutes are plenty
                else if (handsOver) { if (++idle * tick >= 600_000) return End.StoppedWaiting; }
                else idle = 0;
                if (stopWaiting.IsCancellationRequested) return End.StoppedWaiting;
                try { await Task.Delay(tick, stopWaiting); } catch (OperationCanceledException) { return End.StoppedWaiting; }
            }
        }
        finally { run.Close(); }
    }

    // ------------------------------------------------------------------ several, one after another
    /// <summary>How one of several went. No end: it was never started.</summary>
    public sealed record Result(Program Program, End? End)
    {
        public bool Gone => End is ProgramRemoval.End.Gone or ProgramRemoval.End.Restart;
    }

    /// <summary>
    /// What other programs need goes last: a game asks its launcher to remove it, and some uninstallers need a runtime.
    /// </summary>
    public static List<Program> InOrder(IEnumerable<Program> programs) =>
        programs.Distinct().OrderBy(p => HandsOver(p.Command) ? 0 : p.Kind switch { ProgramKind.Ordinary => 1, ProgramKind.Security => 2, ProgramKind.Runtime => 3, _ => 4 }).ToList();

    /// <summary>
    /// Runs the uninstallers strictly one at a time, in the order given. One that fails or is cancelled doesn't stop the
    /// rest; stopping starts no more of them.
    /// </summary>
    public static async Task<List<Result>> RunAllAsync(IReadOnlyList<Program> programs, CancellationToken stop, Action<int>? begun = null, Action<int, End>? ended = null,
        Func<Program, CancellationToken, Task<End>>? run = null, Func<Program, bool>? stillThere = null, Func<bool>? windowsBusy = null, int tick = 500)
    {
        run ??= (p, t) => RunAsync(p, t);
        stillThere ??= Programs.StillThere;
        windowsBusy ??= InstallerBusy;
        var results = new List<Result>();
        for (var i = 0; i < programs.Count; i++)
        {
            var p = programs[i];
            if (stop.IsCancellationRequested) { results.Add(new(p, null)); continue; }
            begun?.Invoke(i);
            End end;
            try
            {
                // Windows Installer does one thing at a time and turns the next one down; what came before may still be finishing
                for (var waited = 0; waited < 120_000 && await Task.Run(windowsBusy); waited += tick) await Task.Delay(tick, stop);
                // one uninstaller can take another program along
                end = await Task.Run(() => stillThere(p)) ? await run(p, stop) : End.Gone;
            }
            catch (OperationCanceledException) { results.Add(new(p, null)); continue; }
            catch (Exception ex) { Log.Error($"Uninstall {p.Name}: {ex}"); end = End.Failed; }
            results.Add(new(p, end));
            ended?.Invoke(i, end);
        }
        return results;
    }

    /// <summary>One line about all of them; for a single program the same words as always.</summary>
    public static string Sum(IReadOnlyList<Result> results)
    {
        if (results.Count == 1) return results[0].End is { } only ? Say(only, results[0].Program.Name) : $"{results[0].Program.Name} is still installed: its uninstaller wasn't started.";
        string Names(Func<Result, bool> which)
        {
            var names = results.Where(which).Select(r => r.Program.Name).ToList();
            return string.Join(", ", names.Take(5)) + (names.Count > 5 ? $" and {names.Count - 5} more" : "");
        }
        var text = $"{results.Count(r => r.Gone)} of {results.Count} programs uninstalled.";
        if (results.Any(r => r.End == End.Restart)) text += $" Restart the PC to finish {Names(r => r.End == End.Restart)}.";
        if (results.Any(r => r is { Gone: false, End: not null and not End.StoppedWaiting })) text += $" Still installed: {Names(r => r is { Gone: false, End: not null and not End.StoppedWaiting })}.";
        if (results.Any(r => r.End == End.StoppedWaiting)) text += $" May still be open: {Names(r => r.End == End.StoppedWaiting)}.";
        if (results.Any(r => r.End == null)) text += $" Not started: {Names(r => r.End == null)}.";
        return text;
    }

    /// <summary>True while Windows Installer is putting something on this PC or taking it off.</summary>
    internal static bool InstallerBusy()
    {
        try
        {
            if (!Mutex.TryOpenExisting(@"Global\_MSIExecute", out var m)) return false;
            using (m)
            {
                try { if (!m.WaitOne(0)) return true; } catch (AbandonedMutexException) { }
                m.ReleaseMutex();
                return false;
            }
        }
        catch (Exception ex) { Log.Quiet("Windows Installer: " + ex.Message); return false; }
    }

    // ------------------------------------------------------------------ starting it
    /// <summary>
    /// Starts it inside a job, so the copies uninstallers make of themselves are waited for too. A program installed for one
    /// person is started with that person's own rights: any ordinary program can write that part of the registry, so what it
    /// names must never get administrator rights from here.
    /// </summary>
    internal static Running Start(string file, string args, bool asUser)
    {
        if (asUser && Privileges.IsAdmin)
        {
            try { return Launch(file, args, true); }
            // it asks for administrator rights itself: Windows then shows its own question, as it would from Settings
            catch (Win32Exception ex) when (ex.NativeErrorCode == 740)
            { return Launch(Shell.SystemTool("cmd.exe"), $"/d /s /c \"start \"\" /wait \"{file}\" {args}\"", true); }
        }
        return Launch(file, args, false);
    }

    static Running Launch(string file, string args, bool asUser)
    {
        // batch files only run through Windows' command program
        if (Path.GetExtension(file).ToLowerInvariant() is ".bat" or ".cmd") (file, args) = (Shell.SystemTool("cmd.exe"), $"/d /s /c \"\"{file}\" {args}\"");
        var line = new StringBuilder($"\"{file}\" {args}".TrimEnd(), 32768);
        var folder = Path.GetDirectoryName(file) ?? Environment.SystemDirectory;
        var hidden = Path.GetFileName(file).Equals("cmd.exe", StringComparison.OrdinalIgnoreCase);
        var start = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
        const uint Suspended = 0x4, NoWindow = 0x08000000, UnicodeBlock = 0x400;
        var flags = Suspended | (hidden ? NoWindow : 0);
        PROCESS_INFORMATION pi;
        if (asUser)
        {
            var token = UserToken();
            var block = IntPtr.Zero;
            try
            {
                CreateEnvironmentBlock(out block, token, false);
                if (!CreateProcessWithTokenW(token, 0, file, line, flags | (block != IntPtr.Zero ? UnicodeBlock : 0), block, folder, ref start, out pi)) throw new Win32Exception();
            }
            finally { if (block != IntPtr.Zero) DestroyEnvironmentBlock(block); CloseHandle(token); }
        }
        else if (!CreateProcessW(file, line, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, folder, ref start, out pi)) throw new Win32Exception();

        var job = CreateJobObjectW(IntPtr.Zero, null);
        var inJob = job != IntPtr.Zero && AssignProcessToJobObject(job, pi.hProcess);
        ResumeThread(pi.hThread);
        CloseHandle(pi.hThread);
        bool Ended() => WaitForSingleObject(pi.hProcess, 0) == 0;
        return new(
            () => !Ended() || inJob && QueryInformationJobObject(job, 1, out JOBOBJECT_BASIC_ACCOUNTING_INFORMATION info, Marshal.SizeOf<JOBOBJECT_BASIC_ACCOUNTING_INFORMATION>(), IntPtr.Zero) && info.ActiveProcesses > 0,
            () => Ended() && GetExitCodeProcess(pi.hProcess, out var code) ? (int)code : null,
            // closing the handles leaves whatever still runs alone
            () => { CloseHandle(pi.hProcess); if (job != IntPtr.Zero) CloseHandle(job); });
    }

    /// <summary>The rights of the signed-in person, taken from their desktop.</summary>
    static IntPtr UserToken()
    {
        var window = GetShellWindow();
        if (window == IntPtr.Zero) throw new InvalidOperationException("Windows' desktop isn't running.");
        GetWindowThreadProcessId(window, out var id);
        var process = OpenProcess(0x1000, false, id);   // only enough to ask who it is
        if (process == IntPtr.Zero) throw new Win32Exception();
        try
        {
            if (!OpenProcessToken(process, 0x0002, out var token)) throw new Win32Exception();   // duplicate
            // TOKEN_QUERY | ASSIGN_PRIMARY | DUPLICATE | ADJUST_DEFAULT | ADJUST_SESSIONID, as a primary token
            try { return DuplicateTokenEx(token, 0x018B, IntPtr.Zero, 2, 1, out var copy) ? copy : throw new Win32Exception(); }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STARTUPINFO
    {
        public int cb; public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }
    [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
    [StructLayout(LayoutKind.Sequential)]
    struct JOBOBJECT_BASIC_ACCOUNTING_INFORMATION { public long User, Kernel, PeriodUser, PeriodKernel; public uint PageFaults, TotalProcesses, ActiveProcesses, Terminated; }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessW(string file, StringBuilder line, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string folder, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool CreateProcessWithTokenW(IntPtr token, uint logon, string file, StringBuilder line, uint flags, IntPtr env, string folder, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
    [DllImport("userenv.dll", SetLastError = true)] static extern bool CreateEnvironmentBlock(out IntPtr block, IntPtr token, bool inherit);
    [DllImport("userenv.dll")] static extern bool DestroyEnvironmentBlock(IntPtr block);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int level, int type, out IntPtr copy);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObjectW(IntPtr attributes, string? name);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll")] static extern bool QueryInformationJobObject(IntPtr job, int what, out JOBOBJECT_BASIC_ACCOUNTING_INFORMATION info, int size, IntPtr needed);
}
