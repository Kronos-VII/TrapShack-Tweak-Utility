using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>Which settings a PC's hardware rules out of every Apply recommended button. They can still be switched on by hand.</summary>
public static class HardwareRules
{
    static readonly HashSet<string> CpuTuning = new()
    {
        "opt.power-processor-min-state", "opt.power-processor-energy-performance-preference",
        "opt.power-processor-performance-boost-mode", "opt.power-processor-performance-decrease-policy",
        "opt.power-processor-performance-increase-policy",
        "opt.power-processor-performance-decrease-threshold", "opt.power-processor-performance-increase-threshold",
    };

    static readonly HashSet<string> MemoryTuning = new() { "perf.sysmain", "opt.gaming-performance-prefetch", "perf.svchost-split" };

    /// <summary>For the tests: every setting a hardware rule names.</summary>
    internal static IEnumerable<string> HardwareGated => CpuTuning.Concat(MemoryTuning);

    /// <summary>
    /// Why this PC's hardware rules a setting out of every button, or null. Laptops never get desktop power settings,
    /// X3D chips stay on AMD's Balanced values, and PCs with little memory keep Windows' memory management.
    /// </summary>
    public static string? HardwareReason(Tweak t, SystemInfo pc)
    {
        if (pc.IsLaptop && t.Actions.Any(a => a is PowerCfgAction))
            return "This is a laptop: desktop power settings cost battery life and add heat.";
        if (pc.HasX3D && CpuTuning.Contains(t.Id))
            return "AMD's X3D chips pick the right cores for games themselves when the power plan is left on Balanced values.";
        if (MemoryTuning.Contains(t.Id) && pc.IsLowRam)
            return $"This PC has {pc.RamGb:0} GB of memory, so Windows' own memory management (including memory compression) should stay on.";
        if (MemoryTuning.Contains(t.Id) && pc.IsLaptop)
            return "On a laptop, leave Windows' own memory management on.";
        return null;
    }
}
