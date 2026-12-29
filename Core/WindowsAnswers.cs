using System.Management;
using System.Runtime.InteropServices;

namespace TrapShack.Core;

/// <summary>
/// Questions asked straight from Windows instead of through PowerShell, which takes seconds just to start. Each
/// is the same source the PowerShell command reads. Only reads. Null means Windows didn't answer: ask PowerShell then.
/// </summary>
public static class WindowsAnswers
{
    /// <summary>"none" (no BitLocker on the system drive), "off", "decrypting", or "on" (encrypted, encrypting or paused).</summary>
    public static string? BitLocker()
    {
        try
        {
            using var search = Search(@"root\cimv2\Security\MicrosoftVolumeEncryption",
                $"SELECT * FROM Win32_EncryptableVolume WHERE DriveLetter = '{Environment.GetEnvironmentVariable("SystemDrive") ?? "C:"}'");
            using var found = search.Get();
            foreach (ManagementObject volume in found)
                using (volume)
                {
                    using var answer = volume.InvokeMethod("GetConversionStatus", null, null);
                    if (answer == null || Convert.ToUInt32(answer["ReturnValue"]) != 0) return null;
                    return Convert.ToUInt32(answer["ConversionStatus"]) switch { 0 => "off", 3 => "decrypting", _ => "on" };
                }
            return "none";
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.InvalidNamespace or ManagementStatus.InvalidClass) { return "none"; }
        catch (Exception ex) { return Ask("BitLocker", ex); }
    }

    /// <summary>
    /// Defender's "send samples" setting (0 to 3), as Get-MpPreference shows it; null when Defender isn't running. Windows
    /// still hands out a made-up default then, while Get-MpPreference rightly fails, so that is checked first.
    /// </summary>
    /// <returns>False when Windows didn't answer (the caller then asks PowerShell).</returns>
    public static bool DefenderSamples(out int? consent)
    {
        consent = null;
        try
        {
            var running = System.Diagnostics.Process.GetProcessesByName("MsMpEng");
            foreach (var p in running) p.Dispose();
            if (running.Length == 0) return true;
            using var search = Search(@"root\Microsoft\Windows\Defender", "SELECT SubmitSamplesConsent FROM MSFT_MpPreference");
            using var found = search.Get();
            foreach (ManagementBaseObject preference in found)
                using (preference)
                    if (preference["SubmitSamplesConsent"] is { } value) { consent = Convert.ToInt32(value); return true; }
            return false;
        }
        catch (Exception ex) { Ask("Defender samples", ex); return false; }
    }

    static readonly object DismGate = new();

    /// <summary>Whether Windows keeps disk space reserved for updates, as Get-WindowsReservedStorageState shows it.</summary>
    public static bool? ReservedStorageOn()
    {
        try
        {
            lock (DismGate)
            {
                Marshal.ThrowExceptionForHR(DismInitialize(0, null, null));   // 0 = log errors only
                try
                {
                    Marshal.ThrowExceptionForHR(DismOpenSession("DISM_{53BFAE52-B167-4E2F-A258-0A37B57FF845}", null, null, out var session));   // the Windows that is running
                    try
                    {
                        Marshal.ThrowExceptionForHR(DismGetReservedStorageState(session, out var state));
                        return state switch { 0 => false, 1 => true, _ => null };
                    }
                    finally { DismCloseSession(session); }
                }
                finally { DismShutdown(); }
            }
        }
        catch (Exception ex) { Ask("Reserved storage", ex); return null; }
    }

    /// <summary>
    /// Whether a Windows feature is on, in the words Get-WindowsOptionalFeature uses. Null when this Windows doesn't have it.
    /// </summary>
    /// <returns>False when Windows didn't answer (the caller then asks PowerShell).</returns>
    public static bool Feature(string name, out string? state)
    {
        state = null;
        try
        {
            lock (DismGate)
            {
                Marshal.ThrowExceptionForHR(DismInitialize(0, null, null));
                try
                {
                    Marshal.ThrowExceptionForHR(DismOpenSession("DISM_{53BFAE52-B167-4E2F-A258-0A37B57FF845}", null, null, out var session));
                    try
                    {
                        var said = DismGetFeatureInfo(session, name, null, 0, out var info);
                        if (said == unchecked((int)0x800F080C)) return true;   // no feature by that name
                        Marshal.ThrowExceptionForHR(said);
                        try
                        {
                            // its name comes first, then the state
                            var number = Marshal.ReadInt32(info, IntPtr.Size);
                            if (number is < 0 or > 7) return false;
                            state = new[] { "NotPresent", "DisablePending", "Disabled", "DisabledWithPayloadRemoved", "Enabled", "EnablePending", "Superseded", "PartiallyInstalled" }[number];
                            return true;
                        }
                        finally { DismDelete(info); }
                    }
                    finally { DismCloseSession(session); }
                }
                finally { DismShutdown(); }
            }
        }
        catch (Exception ex) { Ask(name, ex); return false; }
    }

    static ManagementObjectSearcher Search(string scope, string query) =>
        new(new ManagementScope(scope), new ObjectQuery(query), new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(20) });

    static string? Ask(string what, Exception ex)
    {
        Log.Quiet($"{what}: asking PowerShell instead ({ex.Message.Trim()})");
        return null;
    }

    [DllImport("dismapi.dll", CharSet = CharSet.Unicode)] static extern int DismInitialize(int logLevel, string? logFile, string? scratchFolder);
    [DllImport("dismapi.dll", CharSet = CharSet.Unicode)] static extern int DismOpenSession(string image, string? windowsFolder, string? systemDrive, out uint session);
    [DllImport("dismapi.dll")] static extern int DismGetReservedStorageState(uint session, out uint state);
    [DllImport("dismapi.dll", CharSet = CharSet.Unicode)] static extern int DismGetFeatureInfo(uint session, string name, string? package, int packageKind, out IntPtr info);
    [DllImport("dismapi.dll")] static extern int DismDelete(IntPtr info);
    [DllImport("dismapi.dll")] static extern int DismCloseSession(uint session);
    [DllImport("dismapi.dll")] static extern int DismShutdown();
}
