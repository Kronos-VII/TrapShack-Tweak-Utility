using System.IO;
using System.Text.Json;

namespace TrapShack.Core.Drivers;

/// <summary>
/// Remembers the last drivers you installed, so the next scan (usually after the restart) can prove they really took:
/// it reads what Windows now has and compares it with what was installed.
/// </summary>
public static class InstallHistory
{
    public sealed record Entry(string Id, string Device, string Source, string From, string To, DateTime? ToDate, DateTime When);

    /// <summary>true = Windows now has it; false = it isn't there; null = waiting for the restart.</summary>
    public sealed record Check(Entry Entry, bool? Confirmed, string Text);

    static string FilePath => Path.Combine(Log.Dir, "Drivers", "last-install.json");

    public static void Save(IEnumerable<DriverOffer> installed)
    {
        var list = installed.Select(o => new Entry(o.Id, o.DeviceName, o.Source.ToString(), o.CurrentVersion, o.NewVersion, o.NewDate, DateTime.Now)).ToList();
        if (list.Count == 0) return;
        // drivers from an earlier round that still wait for the same restart are checked after it too
        list = Joined(list, Load(), DateTime.Now.AddMilliseconds(-Environment.TickCount64));
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            SafeFile.Write(FilePath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't save install history: " + ex.Message); }
    }

    /// <summary>The new ones first, then those installed since the PC started, each device once.</summary>
    internal static List<Entry> Joined(List<Entry> now, List<Entry> before, DateTime started) =>
        now.Concat(before.Where(e => e.When >= started)).DistinctBy(e => e.Id, StringComparer.OrdinalIgnoreCase).ToList();

    public static List<Entry> Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<List<Entry>>(SafeFile.Read(FilePath)) ?? new() : new(); }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't read install history: " + ex.Message); return new(); }
    }

    /// <summary>A device whose older driver was put back on purpose is no longer waiting for the new one.</summary>
    public static void Forget(string id)
    {
        var left = Load().Where(e => !e.Id.Equals(id, StringComparison.OrdinalIgnoreCase)).ToList();
        try { if (left.Count == 0) Clear(); else SafeFile.Write(FilePath, JsonSerializer.Serialize(left, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Log.Error("[Drivers] Couldn't save install history: " + ex.Message); }
    }

    public static void Clear() { try { File.Delete(FilePath); } catch { } }

    /// <summary>Checks each remembered install against what Windows reports right now.</summary>
    public static List<Check> Verify(PcProfile pc)
    {
        var pending = PreFlight.RestartPending();
        var result = new List<Check>();
        foreach (var e in Load())
        {
            bool? ok;
            if (e.Source == nameof(OfferSource.AmdChipset))
            {
                var now = DriverVersion.Parse(AmdChipset.InstalledVersion());
                var want = DriverVersion.Parse(e.To);
                ok = now != null && want != null && now >= want;
            }
            else
            {
                var d = pc.Devices.FirstOrDefault(x => x.InstanceId.Equals(e.Id, StringComparison.OrdinalIgnoreCase));
                ok = d != null && ((e.To.Length > 0 && DriverVersion.Parse(d.DriverVersion) is { } v && DriverVersion.Parse(e.To) is { } w && v >= w)
                                   || (e.ToDate is { } td && d.DriverDate is { } dd && dd.Date >= td.Date));
            }
            if (ok == false && pending) ok = null;
            var text = ok switch
            {
                true => "Confirmed: Windows is using it",
                null => "Finishes after a restart",
                _ => "Not in use: Windows still has the old driver",
            };
            result.Add(new Check(e, ok, text));
        }
        return result;
    }
}
