using System.Text.RegularExpressions;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>One fact about this PC: the value on top, what it is under it and, for something that fills up, how full it is.</summary>
public sealed class SpecRow : Notify, IFindable
{
    public SpecRow(string glyph, string value, string label, double full = -1, string fullText = "", InfoGauge? live = null)
    {
        (Glyph, _value, _label, _full, FullText) = (glyph, value, label, full, fullText);
        if (live == null) return;
        void Read() { Value = live.Text; Full = live.Level; }
        Read();
        live.PropertyChanged += (_, _) => Read();   // the gauge and its row live as long as each other
    }
    public string Glyph { get; }
    string _value, _label; double _full;
    public string Value { get => _value; private set => Set(ref _value, value); }
    public string Label { get => _label; set => Set(ref _label, value); }
    public double Full { get => _full; private set { if (Set(ref _full, value)) Raise(nameof(HasFull)); } }
    public bool HasFull => _full >= 0;
    public string FullText { get; }
    string IFindable.Words => Value + "\n" + Label + "\n" + FullText;
}

/// <summary>The sections of System info: a part of the PC each, with its model in the header so the page is useful while they are closed.</summary>
public static class SpecSections
{
    static readonly Dictionary<string, (string Glyph, string About)> Known = new()
    {
        ["Operating system"] = ("start", "Edition, version and updates"),
        ["Processor"] = ("chip", "Cores, speed and cache"),
        ["Graphics"] = ("gpu", "Card, memory and driver"),
        ["Screens"] = ("\uE7F4", "Size and refresh rate of every screen"),
        ["Memory"] = ("ram", "Size, speed and maker"),
        ["Motherboard"] = ("board", "Model and BIOS"),
        ["Storage"] = ("drive", "Every drive, how full and how healthy"),
        ["Network"] = ("\uE701", "Connection, speed and addresses"),
        ["Security"] = ("shield", "Secure Boot, TPM and protection"),
    };

    static readonly Dictionary<string, string> Icons = new()
    {
        ["Edition"] = "start", ["Version"] = "update", ["Build"] = "list", ["Installed"] = "\uE787", ["Last restart"] = "\uE7E8", ["Domain"] = "\uE774",
        ["Cores"] = "chip", ["Base clock"] = "\uEC4A", ["L3 cache"] = "ram", ["Socket"] = "board", ["Vendor"] = "\uE946",
        ["VRAM"] = "ram", ["Slot"] = "board", ["Resizable BAR"] = "\uE945", ["Driver"] = "gear", ["Driver date"] = "\uE787", ["Display"] = "\uE7F4", ["Refresh rate"] = "\uEC4A",
        ["Modules"] = "ram", ["Type"] = "ram", ["Slots"] = "board", ["Speed"] = "\uEC4A", ["Maker"] = "\uE946", ["Part number"] = "list",
        ["BIOS"] = "chip", ["BIOS date"] = "\uE787", ["Firmware"] = "gear",
        ["Link speed"] = "\uEC4A", ["Local address"] = "\uE80F", ["DNS"] = "\uE774", ["Also connected"] = "\uE701",
        ["Secure Boot"] = "shield", ["TPM"] = "chip", ["Virtualization security"] = "\uE72E", ["Memory integrity"] = "ram",
    };

    public static List<SectionVM> From(List<InfoSection> info, SystemInfo sys, string pcName, string upTime) =>
        info.Select(s => Of(s, sys, pcName, upTime)).ToList();

    static SectionVM Of(InfoSection s, SystemInfo sys, string pcName, string upTime)
    {
        var (glyph, about) = Known.GetValueOrDefault(Regex.Replace(s.Title, @"\s\d+$", ""), (s.Glyph, s.Sub));
        string Row(string label) => s.Rows.FirstOrDefault(r => r.Label == label)?.Value ?? "";
        var rows = new List<object>();
        void Add(string icon, string value, string label) { if (value.Length > 0) rows.Add(new SpecRow(icon, value, label)); }

        // what only its card said before
        var brief = Regex.Replace(PcCardFacts.ShortName(s.Sub), @"^(AMD|NVIDIA|Intel)\s+(?=\S)", "", RegexOptions.IgnoreCase);
        if (s.Title == "Processor" || s.Title.StartsWith("Graphics")) { if (brief != s.Sub) Add(glyph, s.Sub, "Full name"); }
        else if (s.Title == "Network") Add(glyph, s.Sub, "Network card");
        else if (s.Title == "Memory" && s.Gauge != null) rows.Add(new SpecRow("bars", "", "Right now, of " + s.Sub, live: s.Gauge));
        else if (s.Title == "Storage" && s.Gauge != null) rows.Add(new SpecRow("bars", "", s.Sub, live: s.Gauge));
        else if (s.Title == "Operating system")
        {
            Add("\uE7F4", pcName, "PC name");
            Add("\uE950", string.Join(", ", new[] { sys.IsLaptop ? "Laptop" : "Desktop", Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit", sys.IsVirtualMachine ? "virtual machine" : "" }.Where(x => x != "")), "Type of PC");
        }

        foreach (var r in s.Rows)
        {
            var parts = r.Value.Split('\n');
            var icon = Icons.GetValueOrDefault(r.Label, glyph);
            if (s.Title is "Storage" or "Screens" && parts.Length > 1) rows.Add(new SpecRow(glyph, parts[0], $"{r.Label}, {string.Join(", ", parts.Skip(1))}", r.Full, r.FullText));
            else if (r.Label == "Last restart") rows.Add(new SpecRow(icon, r.Value, $"{RestartLabel}, {upTime} ago"));
            else rows.Add(new SpecRow(icon, string.Join(", ", parts), r.Label, r.Full, r.FullText));
        }
        return new(s.Title, rows, glyph, about)
        {
            // short facts, two by two; a drive needs the width for its name, its room and its bar
            Across = s.Title == "Storage" ? 1 : 2,
            Figure = s.Title switch
            {
                "Operating system" => Row("Edition") is { Length: > 0 } edition ? edition : sys.OsName,
                "Screens" => Words.Count(s.Rows.Count, "screen"),
                "Memory" => sys.RamGb > 0 ? $"{Math.Round(sys.RamGb):0} GB {Row("Type")}".Trim() : "",
                "Storage" => s.Gauge?.Left ?? "",
                "Network" => Row("Link speed") is { Length: > 0 } speed ? speed : "Connected",
                "Security" => Guarded(s.Rows),
                "This PC" => "",
                _ => brief,
            },
        };
    }

    public const string RestartLabel = "Last restart";

    /// <summary>"All on", or how many of them are. One that couldn't be checked isn't counted as off.</summary>
    internal static string Guarded(List<InfoRow> rows)
    {
        var known = rows.Where(r => r.Value != "Couldn't check").ToList();
        var on = known.Count(r => r.Value is "On" or "Running" || r.Value.EndsWith(", on"));
        return known.Count == 0 ? "Couldn't check" : on == known.Count ? "All on" : on == 0 ? "All off" : $"{on} of {known.Count} on";
    }
}
