using TrapShack.Core;

namespace TrapShack.Tweaks;

/// <summary>
/// Input lag settings that depend on the hardware. Each one asks the screen, the graphics driver or the network card's driver
/// what it supports, and isn't offered when the answer is no.
/// </summary>
public static partial class Catalog
{
    public const string RefreshRateId = "gaming.refresh-rate";

    static IEnumerable<Tweak> LatencyTweaks() => Latencies().Select(t => { t.HideWhenMissing = true; return t; });

    static IEnumerable<Tweak> Latencies()
    {
        const string gpuBound = "It helps when the graphics card is working flat out.";

        yield return Mk(RefreshRateId, Category.Gaming, "Graphics",
            "Run screens at their highest refresh rate",
            "Windows can leave a fast screen at 60 Hz. The highest rate shows every frame sooner.",
            s => s.IsVirtualMachine ? Verdict.No("Not available inside a virtual machine.")
               : s.IsLaptop ? Verdict.Opt("A higher refresh rate uses more battery.")
               : Verdict.Rec(),
            L(Latency.Screens.Action("Set each screen to the highest refresh rate it reports at its current resolution")),
            detail: "The same setting as Settings > System > Display > Advanced display. A frame takes 16.7 ms at 60 Hz and 4.2 ms at 240 Hz. " +
                    "The resolution stays the same. TrapShack asks if the picture is fine, and goes back by itself if you don't answer.");

        yield return Mk("gaming.nvidia-low-latency", Category.Gaming, "Graphics",
            "NVIDIA low latency",
            "Lets only one frame wait for the graphics card, so games react sooner.",
            s => s.HasNvidiaGpu ? Verdict.Rec() : Verdict.No("Needs an NVIDIA graphics card."),
            L(Latency.Nvidia.Action("NVIDIA driver, all games  →  Maximum pre-rendered frames: 1")),
            detail: gpuBound + " DirectX 12 and Vulkan games manage this themselves. If a game has NVIDIA Reflex, turn that on too: it does more.");

        yield return Mk("gaming.amd-anti-lag", Category.Gaming, "Graphics",
            "AMD Radeon Anti-Lag",
            "Keeps the processor from running ahead of the graphics card, so games react sooner.",
            s => s.HasNvidiaGpu && !s.HasAmdDiscreteGpu ? Verdict.No("Needs an AMD Radeon graphics card for games.")
               : Verdict.Opt("The same switch as in AMD Software. It can't be on together with Radeon Chill."),
            L(Latency.Amd.Action("AMD driver  →  Radeon Anti-Lag: on")),
            detail: gpuBound + " Only offered when your Radeon driver says it supports it.");

        yield return Mk("gaming.intel-low-latency", Category.Gaming, "Graphics",
            "Intel low latency mode",
            "Lets fewer frames wait for the graphics card, so games react sooner.",
            s => !s.HasIntelArcGpu && (s.HasNvidiaGpu || s.HasAmdDiscreteGpu) ? Verdict.No("Needs Intel graphics for games.")
               : Verdict.Opt("The same switch as in Intel Graphics Software."),
            L(Latency.IntelArc.Action("Intel driver  →  Low latency mode: on")),
            detail: gpuBound + " Only offered when your Intel driver says it supports it.");

        yield return Mk("gaming.interrupt-moderation", Category.Gaming, GameExperience,
            "Turn off network card interrupt moderation",
            "Your wired network card hands over each packet at once instead of in groups. The gain is microseconds.",
            s => s.IsVirtualMachine ? Verdict.No("Not available inside a virtual machine.")
               : Verdict.Opt("A very small gain that uses more processor time. Switch it off again if downloads or games get worse."),
            L(new InterruptModeration().Action("Wired network card  →  Interrupt moderation: disabled")),
            detail: "Microsoft's advice for the lowest possible network delay. Only offered for wired cards whose driver has the setting. Takes effect after a restart.",
            restart: true);
    }
}
