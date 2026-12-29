using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Which settings a PC's hardware rules out of every Apply recommended button. They can still be switched on by hand.</summary>
public static class HardwareRules
{
    static readonly HashSet<string> CpuTuning = new()
    {
        "opt.power.cpu-lowest-speed", "opt.power.cpu-speed-or-saving",
        "opt.power.cpu-boost", "opt.power.cpu-slow-down-style",
        "opt.power.cpu-speed-up-style",
        "opt.power.cpu-slow-down-point", "opt.power.cpu-speed-up-point",
    };

    static readonly HashSet<string> MemoryTuning = new() { "perf.sysmain", "opt.no-prefetch", "perf.svchost-split" };

    /// <summary>For the tests: every setting a hardware rule names.</summary>
    internal static IEnumerable<string> HardwareGated => CpuTuning.Concat(MemoryTuning);

    /// <summary>
    /// Fine to switch on here, but not worth it for everyone, so no button does it. An X3D chip with one kind of cores has nothing to
    /// pick between: these settings do no harm, and gain next to nothing for the extra power.
    /// </summary>
    public static string? OptionalReason(Tweak t, SystemInfo pc) => pc.HasOneCcdX3D && CpuTuning.Contains(t.Id)
        ? "Your choice on this Ryzen X3D chip: games run about the same either way, and it uses more power at rest." : null;

    /// <summary>
    /// Why this PC's hardware rules a setting out of every button, or null. Laptops never get desktop power settings,
    /// X3D chips with two kinds of cores stay on AMD's Balanced values, and PCs with little memory keep Windows' memory management.
    /// </summary>
    public static string? HardwareReason(Tweak t, SystemInfo pc)
    {
        if (pc.IsLaptop && t.Actions.Any(a => a is PowerCfgAction))
            return "This is a laptop: desktop power settings cost battery life and add heat.";
        if (pc.X3DPicksCores && CpuTuning.Contains(t.Id))
            return "Your Ryzen X3D chip has two kinds of cores, and AMD's driver picks the right ones for games when the power plan is left on Balanced values.";
        if (MemoryTuning.Contains(t.Id) && pc.IsLowRam)
            return $"This PC has {pc.RamGb:0} GB of memory, so Windows' own memory management (including memory compression) should stay on.";
        if (MemoryTuning.Contains(t.Id) && pc.IsLaptop)
            return "On a laptop, leave Windows' own memory management on.";
        return null;
    }
}
