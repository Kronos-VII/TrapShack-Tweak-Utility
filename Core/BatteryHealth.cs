using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace TrapShack.Core;

/// <summary>How worn a laptop's battery is, from the figures the battery itself gives Windows. Only reads.</summary>
public static class BatteryHealth
{
    /// <param name="Design">What it held when new, and what it holds now, in mWh.</param>
    /// <param name="Cycles">Full charges so far; 0 when the battery doesn't say.</param>
    public readonly record struct Battery(string Name, long Design, long Full, int Cycles)
    {
        /// <summary>What is left of it, in percent. New batteries often hold a little more than promised.</summary>
        public int Left => (int)Math.Round(Math.Min(100, 100.0 * Full / Design));
    }

    /// <summary>The batteries in Windows' own battery report. One that gives no sensible figures is left out.</summary>
    public static List<Battery> Parse(string xml)
    {
        var list = new List<Battery>();
        foreach (var b in XDocument.Parse(xml).Descendants().Where(e => e.Name.LocalName == "Battery" && e.Parent?.Name.LocalName == "Batteries"))
        {
            string Text(string n) => b.Elements().FirstOrDefault(e => e.Name.LocalName == n)?.Value.Trim() ?? "";
            long Number(string n) => long.TryParse(Text(n), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;
            long design = Number("DesignCapacity"), full = Number("FullChargeCapacity");
            if (design <= 0 || full <= 0 || full > design * 2) continue;
            list.Add(new(Text("Id"), design, full, (int)Math.Clamp(Number("CycleCount"), 0, 100_000)));
        }
        return list;
    }

    public static List<Battery> Read()
    {
        Directory.CreateDirectory(Log.Dir);
        var file = Path.Combine(Log.Dir, "battery.xml");
        try
        {
            var r = Shell.Run("powercfg.exe", $"/batteryreport /xml /output \"{file}\"", 30_000);
            if (!r.Ok || !File.Exists(file)) throw new IOException("Windows' battery report couldn't be made.");
            return Parse(File.ReadAllText(file));
        }
        finally { try { File.Delete(file); } catch { } }   // it also holds the PC's name and when it was used
    }

    public static List<Found> Judge(List<Battery> all)
    {
        if (all.Count == 0) return new() { Found.Good("The battery doesn't report how worn it is, so that couldn't be judged") };   // the same every time, so not a check that failed
        var found = new List<Found>();
        for (var i = 0; i < all.Count; i++)
        {
            var b = all[i];
            var name = all.Count == 1 ? "The battery" : $"Battery {i + 1}";
            var detail = $"It holds {b.Full / 1000.0:0.#} Wh of the {b.Design / 1000.0:0.#} Wh it had when new" + (b.Cycles > 0 ? $", after {b.Cycles:N0} full charge{(b.Cycles == 1 ? "" : "s")}." : ".");
            // only the title of what is fine is shown, so the charges go in there
            if (b.Left >= 80) found.Add(Found.Good($"{name} still holds {b.Left}% of what it did when new" + (b.Cycles > 0 ? $", after {b.Cycles:N0} full charge{(b.Cycles == 1 ? "" : "s")}" : "")) with { Detail = detail });
            else if (b.Left >= 50) found.Add(Found.Note($"{name} is worn: it holds {b.Left}% of what it did when new", detail, "It lasts shorter than it used to. A limit of 80%, in the laptop maker's app, slows the wear down.") with { Key = "battery:" + i });
            else found.Add(Found.Problem($"{name} is worn out: it holds only {b.Left}% of what it did when new", detail, "Have it replaced when that gets in your way. If the laptop's case bulges, stop using it and replace it now.") with { Key = "battery:" + i });
        }
        return found;
    }
}
