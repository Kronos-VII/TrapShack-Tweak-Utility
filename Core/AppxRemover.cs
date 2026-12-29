using System.Diagnostics;
using System.IO;
using System.Text;

namespace TrapShack.Core;

/// <summary>
/// Removes several Windows apps with one PowerShell instead of starting it again for each. It is told about one app at a
/// time and answers before the next, so every app still has its own result and Stop still works in between. Windows' slow
/// list of apps for new accounts is read once at most.
/// </summary>
internal sealed class AppxRemover : IDisposable
{
    readonly Process _run;
    readonly string _done = "DONE-" + Guid.NewGuid().ToString("N");
    readonly StringBuilder _errors = new();

    /// <summary>Null when PowerShell doesn't start: each app is then removed with one of its own.</summary>
    public static AppxRemover? Start(string before = "")
    {
        if (Shell.DryRunner != null) return null;
        try { return new(before); }
        catch (Exception ex) { Log.Quiet("Removing apps: starting PowerShell for each instead (" + ex.Message.Trim() + ")"); return null; }
    }

    /// <param name="before">Only the tests: pretend commands instead of Windows' own.</param>
    AppxRemover(string before)
    {
        // The names come in as text on a line of their own and are never run as a command
        var script = "$ProgressPreference='SilentlyContinue'\ntry { [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false } catch { }\n" + before + "\n" + $$"""
            $all = $null
            while (($line = [Console]::In.ReadLine()) -ne $null) {
              $ask, $names = $line.Split('|')
              if ($ask -eq '1' -and $all -eq $null) { $all = @(Get-AppxProvisionedPackage -Online) }
              $new = @(if ($ask -eq '1') { $all })
              {{AppxAction.Each.Replace("\n", "\n  ")}}
              [Console]::Out.WriteLine('{{_done}}')
            }
            """;
        _run = Process.Start(new ProcessStartInfo(Shell.SystemTool("powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -OutputFormat Text -Command " + Shell.Quote(script))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8,
        }) ?? throw new InvalidOperationException("PowerShell didn't start");
        _run.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (_errors) _errors.AppendLine(e.Data); };
        _run.BeginErrorReadLine();
    }

    /// <summary>Removes one app. Null when there was no answer; it then has to be tried the other way.</summary>
    public Shell.Result? Remove(IReadOnlyList<string> patterns, bool provisioned, int timeoutMs = 900_000)
    {
        if (patterns.Any(p => p.AsSpan().ContainsAny('|', '\r', '\n'))) return null;
        try
        {
            if (_run.HasExited) return null;
            lock (_errors) _errors.Clear();
            Log.Echo("PS> Remove " + string.Join(", ", patterns));
            _run.StandardInput.WriteLine((provisioned ? "1|" : "0|") + string.Join("|", patterns));
            _run.StandardInput.Flush();
            var said = new StringBuilder();
            var clock = Stopwatch.StartNew();
            while (true)
            {
                var next = _run.StandardOutput.ReadLineAsync();
                if (!next.Wait(Math.Max(1, timeoutMs - (int)clock.ElapsedMilliseconds))) { Kill(); return new(-1, said.ToString(), "Timed out"); }
                if (next.Result is not { } line) return null;   // it ended before it was done
                if (line == _done) break;
                said.AppendLine(line);
            }
            lock (_errors) return new(0, said.ToString(), _errors.ToString());
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or AggregateException) { Log.Quiet("Removing apps: " + ex.Message.Trim()); return null; }
    }

    void Kill() { try { _run.Kill(true); } catch { /* already gone */ } }

    public void Dispose()
    {
        try { _run.StandardInput.Close(); if (!_run.WaitForExit(3000)) Kill(); } catch { Kill(); }
        _run.Dispose();
    }
}
