using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TrapShack.Core.Drivers;

/// <summary>
/// Microsoft's driver catalog, through the Windows Update Agent (the same engine as Settings > Windows Update).
/// Every driver there is WHQL-signed and matched by Microsoft to a hardware ID on this PC.
/// All COM calls happen on background (MTA) threads, never on the UI thread.
/// </summary>
public static class WindowsUpdateDrivers
{
    /// <summary>One driver Windows Update offers for this PC.</summary>
    public sealed record Hit(object Update, string UpdateId, string Title, string Class, string HardwareId,
                             string Provider, string Manufacturer, string Model, DateTime? Date, long Size,
                             string Description = "", string InfoUrl = "");

    static dynamic? _session;

    const int ServerWindowsUpdate = 2;   // ssWindowsUpdate: ask Microsoft directly, even on PCs set up for a company update server

    public static (List<Hit> Hits, string? Error) Search()
    {
        var hits = new List<Hit>();
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.Session")
                       ?? throw new InvalidOperationException("Windows Update isn't available on this PC.");
            dynamic session = Activator.CreateInstance(type)!;
            try { session.ClientApplicationID = "TrapShack Tweak Utility"; } catch { }
            dynamic searcher = session.CreateUpdateSearcher();
            searcher.ServerSelection = ServerWindowsUpdate;
            searcher.Online = true;
            dynamic result = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");
            _session = session;

            object updates = result.Updates;
            foreach (dynamic u in Items(updates))
            {
                try
                {
                    string title = Str(() => u.Title);
                    object updateObject = u;
                    hits.Add(new Hit(
                        updateObject,
                        Str(() => u.Identity.UpdateID),
                        title,
                        Str(() => u.DriverClass),
                        Str(() => u.DriverHardwareID),
                        Str(() => u.DriverProvider),
                        Str(() => u.DriverManufacturer),
                        Str(() => u.DriverModel),
                        Date(() => u.DriverVerDate),
                        Long(() => u.MaxDownloadSize),
                        Str(() => u.Description),
                        InfoLink(updateObject)));
                }
                catch (Exception ex) { Log.Error("[Drivers] Skipped one Windows Update entry: " + ex.Message); }
            }
            Log.Info($"[Drivers] Windows Update offered {hits.Count} driver(s)");
            return (hits, null);
        }
        catch (COMException ex)
        {
            var msg = Explain(ex.HResult);
            Log.Error($"[Drivers] Windows Update search failed 0x{ex.HResult:X8}: {ex.Message}");
            return (hits, msg);
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Windows Update search failed: " + ex);
            return (hits, "Windows Update couldn't be checked: " + ex.Message);
        }
    }

    /// <summary>True when "Windows Update" may be stopped from giving drivers by a policy (some tweak tools set this).</summary>
    public static bool DriversBlockedByPolicy()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
            if (k?.GetValue("ExcludeWUDriversInQualityUpdate") is int v && v == 1) return true;
            using var st = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UpdatePolicy\PolicyState");
            if (st?.GetValue("ExcludeWUDrivers") is int x && x == 1) return true;
        }
        catch { }
        return false;
    }

    /// <summary>True when the Windows Update service is set to Disabled (it has to be at least Manual for this to work).</summary>
    public static bool ServiceDisabled()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\wuauserv");
            return k?.GetValue("Start") is int v && v == 4;
        }
        catch { return false; }
    }

    /// <summary>Downloads and installs one driver. Returns whether it worked and whether Windows wants a restart.</summary>
    public static (bool Ok, bool Reboot, string Message) Install(object update, Action<string> stage)
    {
        try
        {
            dynamic session = _session ?? Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
            dynamic u = update;
            dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
            try { if (!(bool)u.EulaAccepted) u.AcceptEula(); } catch { }
            coll.Add(u);

            dynamic installer = session.CreateUpdateInstaller();
            if ((bool)installer.IsBusy)
                return (false, false, "Windows is installing other updates right now. Try again when it's finished.");

            if (!(bool)u.IsDownloaded)
            {
                stage("Downloading from Microsoft");
                dynamic downloader = session.CreateUpdateDownloader();
                downloader.Updates = coll;
                dynamic dl = downloader.Download();
                int dlCode = (int)dl.ResultCode;
                if (dlCode != 2 && dlCode != 3)
                    return (false, false, $"Download from Microsoft didn't finish ({Result(dlCode)}).");
            }

            stage("Installing");
            installer.Updates = coll;
            try { installer.ForceQuiet = true; } catch { }
            dynamic ir = installer.Install();
            int code = (int)ir.ResultCode;
            bool reboot = false;
            try { reboot = (bool)ir.RebootRequired; } catch { }
            int hr = 0;
            try { hr = (int)ir.HResult; } catch { }
            // the answer for this one driver is more exact than the one for the whole batch
            try { dynamic one = ir.GetUpdateResult(0); code = (int)one.ResultCode; if ((int)one.HResult != 0) hr = (int)one.HResult; } catch { }
            if (code == 3) Log.Error($"[Drivers] Windows installed it but reported 0x{hr:X8}");
            return code is 2 or 3
                ? (true, reboot, (code == 3 ? $"Installed, but Windows reported an error at the end (0x{hr:X8}). Check that the device works." : "Installed.") + (reboot ? " Finishes after a restart." : ""))
                : (false, reboot, $"Windows didn't install it ({Result(code)}{(hr != 0 ? $", 0x{hr:X8}" : "")}). Nothing was changed.");
        }
        catch (COMException ex)
        {
            Log.Error($"[Drivers] Install failed 0x{ex.HResult:X8}: {ex.Message}");
            return (false, false, Explain(ex.HResult));
        }
        catch (Exception ex)
        {
            Log.Error("[Drivers] Install failed: " + ex);
            return (false, false, ex.Message);
        }
    }

    static List<object> Items(object comCollection)
    {
        dynamic collection = comCollection;
        var list = new List<object>();
        int count = (int)collection.Count;
        for (var i = 0; i < count; i++)
        {
            object? item = null;
            try { item = collection.Item(i); }
            catch { try { item = collection[i]; } catch { } }
            if (item != null) list.Add(item);
        }
        return list;
    }

    /// <summary>The driver's "more information" page, only if it's https (the maker's or Microsoft's page).</summary>
    static string InfoLink(object update)
    {
        dynamic u = update;
        try
        {
            object more = u.MoreInfoUrls;
            foreach (var x in Items(more))
                if (x is string s && s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return s.Trim();
        }
        catch { }
        var support = Str(() => u.SupportUrl);
        return support.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? support : "";
    }

    static string Result(int code) => code switch
    {
        0 => "not started", 1 => "still running", 2 => "succeeded", 3 => "succeeded with errors", 4 => "failed", 5 => "stopped", _ => $"code {code}",
    };

    public static string Explain(int hr) => (uint)hr switch
    {
        0x80070422 => "The Windows Update service is turned off, so drivers can't be checked. Turn Windows updates back on (Tweaks > Update) and scan again.",
        0x8024402C or 0x80072EE2 or 0x80072EFD or 0x80072EE7 or 0x8024401C or 0x80244022 => "Couldn't reach Windows Update. Check your internet connection and scan again.",
        0x8024002E or 0x80240438 or 0x8024500C => "Windows Update is blocked on this PC (a policy or firewall), so Microsoft's drivers can't be checked.",
        0x80240016 or 0x8024001E => "Windows is busy with other updates. Try again in a few minutes.",
        0x80240024 => "Windows Update has nothing for this PC.",
        _ => $"Windows Update reported error 0x{hr:X8}. Restart the PC and try again.",
    };

    static string Str(Func<object?> get) { try { return (get()?.ToString() ?? "").Trim(); } catch { return ""; } }
    static long Long(Func<object?> get) { try { return Convert.ToInt64(get()); } catch { return 0; } }
    static DateTime? Date(Func<object?> get)
    {
        try { return get() is DateTime d && d.Year > 1990 ? d : null; } catch { return null; }
    }
}

/// <summary>
/// "Do not include drivers with Windows Updates" (ExcludeWUDriversInQualityUpdate) hides every driver from Windows Update,
/// including from this app. Tweak tools often set it so Windows doesn't swap drivers on its own. When you choose to, this
/// lifts it only while TrapShack checks or installs, then puts it back exactly as it was.
/// </summary>
public static class WuDriverPolicy
{
    const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
    const string PolicyValue = "ExcludeWUDriversInQualityUpdate";
    const string StateKey = @"SOFTWARE\Microsoft\WindowsUpdate\UpdatePolicy\PolicyState";
    const string StateValue = "ExcludeWUDrivers";

    public static bool IsOn() => WindowsUpdateDrivers.DriversBlockedByPolicy();

    /// <summary>Turns the policy off for the duration of the returned object, then restores the exact previous values.</summary>
    public static IDisposable Lift()
    {
        object? oldPolicy = Read(PolicyKey, PolicyValue);
        object? oldState = Read(StateKey, StateValue);
        if (!(oldPolicy is int p && p == 1) && !(oldState is int s && s == 1)) return new Restore(null);

        Log.Info("[Drivers] Lifting the 'no drivers from Windows Update' policy while TrapShack works");
        // written first, so if the PC or the app stops half way, the next start puts the policy back
        SaveMarker(oldPolicy, oldState);
        Write(PolicyKey, PolicyValue, 0);
        if (oldState != null) Write(StateKey, StateValue, 0);
        RestartService();
        return new Restore(() =>
        {
            Put(PolicyKey, PolicyValue, oldPolicy);
            Put(StateKey, StateValue, oldState);
            RestartService(settle: false);
            try { File.Delete(MarkerPath); } catch { }
            Log.Info("[Drivers] Restored the 'no drivers from Windows Update' policy");
        });
    }

    static string MarkerPath => Path.Combine(Log.Dir, "Drivers", "policy-restore.txt");

    static void SaveMarker(object? policy, object? state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(MarkerPath)!);
        SafeFile.Write(MarkerPath, $"{(policy is int p ? p.ToString() : "-")}|{(state is int s ? s.ToString() : "-")}");
    }

    /// <summary>Run at start: if an earlier run was cut off while the policy was lifted, put it back now.</summary>
    public static void RecoverIfNeeded()
    {
        try
        {
            if (!File.Exists(MarkerPath)) return;
            var parts = SafeFile.Read(MarkerPath).Trim().Split('|');
            object? Val(string x) => int.TryParse(x, out var n) ? (object?)n : null;
            Put(PolicyKey, PolicyValue, parts.Length > 0 ? Val(parts[0]) : null);
            Put(StateKey, StateValue, parts.Length > 1 ? Val(parts[1]) : null);
            RestartService(settle: false);
            File.Delete(MarkerPath);
            Log.Info("[Drivers] Put back the driver policy after an interrupted run");
        }
        catch (Exception ex) { Log.Error("[Drivers] Policy recovery failed: " + ex.Message); }
    }

    sealed class Restore : IDisposable
    {
        Action? _undo;
        public Restore(Action? undo) => _undo = undo;
        public void Dispose()
        {
            var u = Interlocked.Exchange(ref _undo, null);
            try { u?.Invoke(); } catch (Exception ex) { Log.Error("[Drivers] Restoring the driver policy failed: " + ex.Message); }
        }
    }

    /// <summary>The update service reads policies when it starts, so it's restarted for a change to count.</summary>
    /// <param name="settle">Wait until it answers, because it is asked something next: usually a moment, two seconds at most.</param>
    static void RestartService(bool settle = true) =>
        Shell.PowerShell("Restart-Service -Name wuauserv -Force -ErrorAction SilentlyContinue" + (settle ? Answers : ""), 90_000);

    internal const string Answers = "; $end = (Get-Date).AddSeconds(2); Start-Sleep -Milliseconds 300; " +
        "do { try { if ((New-Object -ComObject Microsoft.Update.ServiceManager).Services.Count -gt 0) { break } } catch { }; Start-Sleep -Milliseconds 100 } while ((Get-Date) -lt $end)";

    static object? Read(string key, string name)
    {
        try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key); return k?.GetValue(name); } catch { return null; }
    }

    static void Write(string key, string name, int value)
    {
        using var k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(key);
        k.SetValue(name, value, Microsoft.Win32.RegistryValueKind.DWord);
    }

    /// <summary>Puts a value back as it was: the same number, or removed if it didn't exist.</summary>
    static void Put(string key, string name, object? value)
    {
        using var k = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(key);
        if (value == null) k.DeleteValue(name, false);
        else k.SetValue(name, value, Microsoft.Win32.RegistryValueKind.DWord);
    }
}
