namespace TrapShack.Core;

public static class RestorePoint
{
    /// <summary>PowerShell itself can be blocked (a policy, an antivirus): that is an answer too, not a crash.</summary>
    /// <param name="quiet">Only looks something up: the console doesn't show the answer.</param>
    internal static Shell.Result Ask(string script, int timeoutMs, bool quiet = false)
    {
        try { return quiet ? Shell.AskPowerShell(script, timeoutMs) : Shell.PowerShell(script, timeoutMs); }
        catch (Exception ex) { Log.Error("PowerShell didn't start: " + ex.Message); return new(-1, "", ex.Message); }
    }

    /// <summary>Creates a Windows System Restore point so a full rollback is always possible.</summary>
    /// <param name="turnOn">Switch System Restore on for the Windows drive first when it's off (it is on many new PCs).</param>
    public static (bool Ok, string Message) Create(string description = "TrapShack - before changes", bool turnOn = false)
    {
        if (turnOn && !RestorePoints.IsEnabled())
        {
            Log.Info("System Restore is off: turning it on for the Windows drive");
            var on = RestorePoints.Enable();
            if (!on.Ok) return on;
        }

        // Windows normally refuses a second restore point within 24 hours. The frequency limit is lifted
        // for this one call and then put back exactly as it was.
        var script = @"
$ErrorActionPreference = 'Stop'
$k = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
$old = $null
try {
  $old = (Get-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency
  Set-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord
  Checkpoint-Computer -Description '" + description.Replace("'", "''") + @"' -RestorePointType MODIFY_SETTINGS
} catch {
  [Console]::Error.WriteLine($_.Exception.Message)
  exit 1
} finally {
  if ($null -eq $old) { Remove-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue }
  else { Set-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -Value $old -Type DWord }
}
";
        var r = Ask(script, 300_000);
        if (r.Ok) { Log.Info("Restore point created"); return (true, "Restore point created."); }

        var msg = (r.Error + r.Output).Trim();
        Log.Error("Restore point failed: " + msg);
        return (false, string.IsNullOrWhiteSpace(msg) ? "Windows didn't create a restore point." : msg);
    }
}

/// <summary>One System Restore point.</summary>
public sealed record RestorePointInfo(uint Sequence, string Description, DateTime Created, string Kind);

/// <summary>Lists, creates and deletes System Restore points, and turns System Restore on for the Windows drive.</summary>
public static class RestorePoints
{
    const string SrKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";

    /// <summary>True when System Restore is on (Windows sets RPSessionInterval to 1 when it is enabled for a drive).</summary>
    public static bool IsEnabled()
    {
        try
        {
            return RegUtil.ReadInt(Microsoft.Win32.RegistryHive.LocalMachine, SrKey, "RPSessionInterval") == 1;
        }
        catch { return false; }
    }

    public static (bool Ok, string Message) Enable()
    {
        var r = RestorePoint.Ask("Enable-ComputerRestore -Drive ($env:SystemDrive + '\\') -ErrorAction Stop", 120_000);
        return r.Ok ? (true, "System Restore is on for the Windows drive.") : (false, (r.Error + r.Output).Trim());
    }

    static string KindOf(int type) => type switch
    {
        0 => "App installed", 1 => "App removed", 10 => "Driver installed", 12 => "Settings changed",
        13 => "Cancelled", _ => "Restore point",
    };

    public static List<RestorePointInfo> List() => Direct() ?? ByPowerShell();

    /// <summary>Asked straight from Windows, the same place Get-ComputerRestorePoint reads, without waiting for PowerShell to start. Null: no answer.</summary>
    internal static List<RestorePointInfo>? Direct()
    {
        try
        {
            using var search = new System.Management.ManagementObjectSearcher(new System.Management.ManagementScope(@"root\default"),
                new System.Management.ObjectQuery("SELECT SequenceNumber, Description, RestorePointType, CreationTime FROM SystemRestore"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(20) });
            using var found = search.Get();
            var list = new List<RestorePointInfo>();
            foreach (System.Management.ManagementBaseObject p in found)
                using (p)
                    list.Add(new(Convert.ToUInt32(p["SequenceNumber"]), p["Description"] as string ?? "", Made(p["CreationTime"] as string), KindOf(Convert.ToInt32(p["RestorePointType"]))));
            return list.OrderByDescending(p => p.Created).ToList();
        }
        catch (Exception ex) { Log.Quiet("Restore points: asking PowerShell instead (" + ex.Message.Trim() + ")"); return null; }
    }

    /// <summary>"20261224031500.000000-000" is Windows' way to write a time in UTC.</summary>
    internal static DateTime Made(string? text)
    {
        try { return text == null ? DateTime.MinValue : DateTime.SpecifyKind(System.Management.ManagementDateTimeConverter.ToDateTime(text), DateTimeKind.Local); }
        catch (ArgumentOutOfRangeException) { return DateTime.MinValue; }
    }

    static List<RestorePointInfo> ByPowerShell()
    {
        var r = RestorePoint.Ask(
            "$p = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue | ForEach-Object { [pscustomobject]@{ " +
            "Seq = [uint32]$_.SequenceNumber; Desc = [string]$_.Description; Type = [int]$_.RestorePointType; " +
            "Time = $_.ConvertToDateTime($_.CreationTime).ToString('o') } }); ConvertTo-Json -InputObject $p -Compress", 60_000, quiet: true);
        var list = new List<RestorePointInfo>();
        try
        {
            var text = r.Output.Trim();
            if (text.Length == 0) return list;
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                list.Add(new RestorePointInfo(
                    e.GetProperty("Seq").GetUInt32(),
                    e.GetProperty("Desc").GetString() ?? "",
                    DateTime.TryParse(e.GetProperty("Time").GetString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var t) ? t : DateTime.MinValue,
                    KindOf(e.GetProperty("Type").GetInt32())));
            }
        }
        catch (Exception ex) { Log.Error("Reading restore points failed: " + ex.Message); }
        return list.OrderByDescending(p => p.Created).ToList();
    }

    /// <summary>Deletes one restore point with Windows' own System Restore API.</summary>
    public static (bool Ok, string Message) Delete(uint sequence)
    {
        try
        {
            var code = SRRemoveRestorePoint(sequence);
            if (code == 0) { Log.Info($"Restore point {sequence} deleted"); return (true, "Restore point deleted."); }
            return (false, $"Windows didn't delete it (error {code}).");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    [System.Runtime.InteropServices.DllImport("srclient.dll")]
    static extern int SRRemoveRestorePoint(uint index);
}
