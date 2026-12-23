using TrapShack.Core;

namespace TrapShack.Tweaks;

/// <summary>System Restore can't be switched with a registry value, so it has its own code.</summary>
public static partial class Catalog
{
    static IEnumerable<Tweak> SystemRestoreSetting()
    {
        // Recommended on: restore points are what TrapShack's own safety net relies on.
        yield return Mk("opt.keep-system-restore-on", Category.Performance, "Responsiveness",
            "Keep System Restore switched on for the system drive",
            "Windows can make restore points, so a bad driver or update can be undone.",
            s => s.IsVirtualMachine ? Verdict.Opt("Virtual machines usually use snapshots instead.") : Verdict.Rec(),
            L(new CustomAction(
                "Run Enable-ComputerRestore on the system drive (restore runs Disable-ComputerRestore if it was off before)",
                isApplied: RestorePoints.IsEnabled,
                apply: () =>
                {
                    var r = Shell.PowerShell("Enable-ComputerRestore -Drive \"$env:SystemDrive\\\" -ErrorAction Stop", 120_000);
                    if (!r.Ok) throw new InvalidOperationException((r.Output + r.Error).Trim());
                },
                revert: saved =>
                {
                    if (saved != "off") return;   // it was already on before: leave it on
                    Ps("Disable-ComputerRestore -Drive \"$env:SystemDrive\\\" -ErrorAction Stop");
                },
                capture: () => RestorePoints.IsEnabled() ? "on" : "off")),
            detail: "Turns on System Protection for the Windows drive, the same as System Properties > System Protection > Configure > Turn on. " +
                    "Restore points then work, including the ones TrapShack makes before big changes.");
    }
}
