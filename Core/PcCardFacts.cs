using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>One box on the PC card: what it is, its name in large, and up to three short lines under it.</summary>
public sealed record CardFact(string Glyph, string Title, string Name, List<string> Lines);

/// <summary>
/// What goes on the PC card, the picture of your specs to share. Only the hardware: never the PC's name, addresses, DNS, part numbers
/// or how full the drives are.
/// </summary>
public static class PcCardFacts
{
    const int MostLines = 3;

    public static List<CardFact> From(List<InfoSection> info, SystemInfo sys)
    {
        InfoSection? Sec(string title) => info.FirstOrDefault(x => x.Title == title);
        static string Row(InfoSection? sec, string label) => sec?.Rows.FirstOrDefault(r => r.Label == label)?.Value ?? "";
        static string Join(params string[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        var facts = new List<CardFact>();
        void Add(InfoSection? sec, string title, string name, IEnumerable<string> lines)
        {
            if (sec == null || string.IsNullOrWhiteSpace(name)) return;
            var all = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            if (all.Count > MostLines) all = all.Take(MostLines - 1).Append($"and {all.Count - MostLines + 1} more").ToList();
            facts.Add(new(sec.Glyph, title, name, all));
        }

        var cpu = Sec("Processor");
        Add(cpu, "Processor", ShortName(cpu?.Sub ?? sys.Cpu), new[] { Row(cpu, "Cores"), Join(Row(cpu, "Base clock") is { Length: > 0 } clock ? clock + " base clock" : "", Row(cpu, "L3 cache") is { Length: > 0 } l3 ? l3 + " L3 cache" : "") });

        var gpus = info.Where(x => x.Title == "Graphics" || x.Title.StartsWith("Graphics ")).ToList();
        var card = gpus.FirstOrDefault();
        Add(card, "Graphics", ShortName(card?.Sub ?? ""), new[] { Row(card, "VRAM") is { Length: > 0 } v ? Whole(v) + " of video memory" : "" }.Concat(gpus.Skip(1).Select(g => "Also " + ShortName(g.Sub))));

        var ram = Sec("Memory");
        Add(ram, "Memory", sys.RamGb > 0 ? $"{Math.Round(sys.RamGb):0} GB" : "", new[] { Join(Row(ram, "Modules"), Row(ram, "Speed")), Row(ram, "Maker") });

        var disks = Sec("Storage");
        Add(disks, "Storage", Regex.Match(disks?.Sub ?? "", @"[\d.,]+ [TG]B").Value, disks?.Rows.Select(r => { var p = r.Value.Split('\n'); return p.Length > 1 ? WithSize(p[0], p[1].Split(", ")[0]) : p[0]; }) ?? new List<string>());

        var screens = Sec("Screens");
        var shown = screens?.Rows.OrderByDescending(r => r.Value.Contains("main screen")).Select(r => r.Value.Replace(", main screen", "").Split('\n')).ToList() ?? new();
        if (shown.Count > 0) Add(screens, shown.Count > 1 ? "Screens" : "Screen", shown[0][0], shown[0].Skip(1).Concat(shown.Skip(1).Select(s => string.Join(", ", s))));
        else if (Row(gpus.FirstOrDefault(g => Row(g, "Display").Length > 0), "Display") is { Length: > 0 } size)   // a laptop's screen often hangs on the other card
            Add(new("Screen", "\uE7F4", new()), "Screen", size, new[] { Row(gpus.First(g => Row(g, "Display").Length > 0), "Refresh rate") });

        var board = Sec("Motherboard");
        if (board?.Sub != "Unknown board") Add(board, sys.IsLaptop ? "Laptop" : "Motherboard", board?.Sub ?? "", new[] { MakerName(Row(board, "Maker")), Row(board, "BIOS") is { Length: > 0 } bios ? "BIOS " + bios : "" });
        return facts;
    }

    /// <summary>"Windows 11 Pro 26H2, desktop": the line under the heading.</summary>
    public static string Windows(SystemInfo sys) => $"{sys.OsName} {sys.DisplayVersion}".Trim() + (sys.IsVirtualMachine ? ", virtual machine" : sys.IsLaptop ? ", laptop" : ", desktop");

    /// <summary>The name people know a part by, without the trademark signs and what the box repeats below.</summary>
    public static string ShortName(string name)
    {
        var s = Regex.Replace(name, @"\((R|TM|C)\)|[®™©]", " ", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+(CPU\s*)?@\s*[\d.]+\s*GHz.*$|\s+(\d+|Two|Four|Six|Eight|Twelve|Sixteen)-Core Processor.*$|\s+(w/|with)\s+Radeon.*$", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+(CPU|Processor)\s*$", "", RegexOptions.IgnoreCase);
        return Regex.Replace(s, @"\s+", " ").Trim();
    }

    /// <summary>"15.9 GB" is a 16 GB card: Windows gives what is left after the card's own share.</summary>
    static string Whole(string gb) => Regex.Match(gb, @"^(\d+[.,]\d+) GB$") is { Success: true } m && double.TryParse(m.Groups[1].Value, out var n) && Math.Ceiling(n) - n < 0.2 ? $"{Math.Ceiling(n):0} GB" : gb;

    /// <summary>The drive with its size and kind; a size its name already has isn't said twice.</summary>
    static string WithSize(string name, string facts)
    {
        var size = Regex.Match(facts, @"^[\d.,]+ [TG]B");
        if (size.Success && Regex.IsMatch(name, $@"(^|\W){Regex.Escape(size.Value).Replace("\\ ", @"\s?")}\b", RegexOptions.IgnoreCase)) facts = facts[size.Length..].Trim();
        return facts.Length > 0 ? $"{name}, {facts}" : name;
    }

    static string MakerName(string maker) => Regex.Replace(maker, @",?\s*(Co\.?,?\s*Ltd\.?|Inc\.?|Corporation|Corp\.?|Ltd\.?)\s*$", "", RegexOptions.IgnoreCase).Trim().TrimEnd(',');
}
