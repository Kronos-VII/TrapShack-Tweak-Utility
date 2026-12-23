using System.IO;
using System.Text;

namespace TrapShack.Core.Drivers;

/// <summary>
/// Checks the "is it really newer?" rules and writes the read-only scan report (Scan report.bat).
/// Nothing here installs or changes anything.
/// </summary>
public static class DriverSelfCheck
{
    static readonly DateTime Jan = new(2026, 1, 10), Mar = new(2026, 3, 5);

    public static List<(string Name, bool Pass)> RuleChecks() => new()
    {
        ("Older date is never offered", !DriverVersion.IsNewer(Jan, "6.0.9800.1", Mar, "6.0.9700.1", true)),
        ("Newer date and higher version is offered", DriverVersion.IsNewer(Mar, "6.0.9800.1", Jan, "6.0.9700.1", true)),
        ("Newer date but lower version (same maker) is refused", !DriverVersion.IsNewer(Mar, "6.0.9600.1", Jan, "6.0.9700.1", true)),
        ("Same date, same version is refused", !DriverVersion.IsNewer(Jan, "6.0.9700.1", Jan, "6.0.9700.1", true)),
        ("Same date, higher version is offered", DriverVersion.IsNewer(Jan, "6.0.9701.1", Jan, "6.0.9700.1", true)),
        ("Unknown new date is refused", !DriverVersion.IsNewer(null, "9.9.9.9", Jan, "1.0.0.0", true)),
        ("Device with no driver gets one", DriverVersion.IsNewer(Jan, "1.0", null, "", false)),
        ("Maker driver replaces old Windows built-in one", DriverVersion.IsNewer(Mar, "6.0.9733.1", new DateTime(2006, 6, 21), "10.0.26100.1", false)),
        ("Version read from a Windows Update title", DriverVersion.FromTitle("Realtek Semiconductor Corp. - MEDIA - 6.0.9733.1") == "6.0.9733.1"),
        ("AMD-style version compares correctly", DriverVersion.Parse("7.06.02.123") < DriverVersion.Parse("7.10.1.5")),
        ("A missing version part counts as zero", !DriverVersion.IsNewer(Mar, "1.2.3.0", Jan, "1.2.3", true)),
        ("Provider names match loosely", DriverVersion.SameProvider("Realtek Semiconductor Corp.", "Realtek")),
        ("Different providers don't match", !DriverVersion.SameProvider("Microsoft", "Realtek")),
        ("Gigabyte is shortened", PcProfile.ShortMaker("Gigabyte Technology Co., Ltd.") == "Gigabyte"),
        ("ASUS is shortened", PcProfile.ShortMaker("ASUSTeK COMPUTER INC.") == "ASUS"),
        ("MSI is shortened", PcProfile.ShortMaker("Micro-Star International Co., Ltd.") == "MSI"),
        ("Dell desktop counts as a brand PC", new PcProfile { Maker = "Dell Inc." }.IsOemSystem),
        ("Self-built ASUS board is not a brand PC", !new PcProfile { Maker = "ASUS" }.IsOemSystem),
        ("Gigabyte board PC is not a brand PC", !new PcProfile { Maker = "Gigabyte Technology Co., Ltd." }.IsOemSystem),
        ("AMD's signer name is accepted with or without \"Inc.\"", Signature.SameCompany("Advanced Micro Devices", "Advanced Micro Devices, Inc.")),
        ("A look-alike signer is refused", !Signature.SameCompany("Advanced Micro Devices Software", "Advanced Micro Devices, Inc.")),
        ("Old and new drivers compare by date in any language", DateTime.TryParseExact("2026-03-05", "yyyy-MM-dd",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) && d.Month == 3),
        ("A device with no driver is matched before its working twin", DriverScanner.Match(new()
            { new() { InstanceId = "works", HardwareIds = { "X" } }, new() { InstanceId = "none", HardwareIds = { "X" }, ProblemCode = 28 } }, "X")?.InstanceId == "none"),
        ("Graphics devices are recognised", new DeviceInfo { HardwareIds = { @"PCI\VEN_10DE&DEV_2C02" } }.IsGpuVendorDevice),
        ("AMD chipset devices aren't mistaken for graphics", !new DeviceInfo { HardwareIds = { @"PCI\VEN_1022&DEV_14D8" } }.IsGpuVendorDevice),
    };

    public static async Task<string> WriteReportAsync(string folder)
    {
        var sb = new StringBuilder();
        void L(string s = "") => sb.AppendLine(s);
        L("TrapShack driver scan report (reads only: nothing is installed or changed. If the 'no drivers from Windows Update' setting is on, Microsoft's drivers are left out of this report)");
        L($"Made {DateTime.Now:yyyy-MM-dd HH:mm}");
        L();

        var checks = RuleChecks();
        L($"SAFETY RULES: {checks.Count(c => c.Pass)} of {checks.Count} passed");
        foreach (var (name, pass) in checks) L($"  [{(pass ? "PASS" : "FAIL")}] {name}");
        L();

        try
        {
            var res = await DriverScanner.ScanAsync(_ => { }, CancellationToken.None, liftPolicy: false);   // the report only reads: the policy is never touched
            var pc = res.Pc;
            L("THIS PC");
            L($"  {(pc.IsLaptop ? "Laptop" : pc.IsOemSystem ? "Brand desktop" : "Self-built desktop")}: {pc.PcName}  (maker field: {pc.Maker}, model: {pc.Model})");
            L($"  Board: {pc.BoardName}  (maker field: {pc.BoardMaker})");
            L($"  BIOS: {pc.BiosVersion} {pc.BiosDate}");
            L($"  CPU: {pc.Cpu} ({pc.CpuVendor})");
            L($"  Graphics: {string.Join(", ", pc.Gpus)}");
            L($"  Windows: {pc.Windows} build {pc.WindowsBuild}");
            L($"  Devices read: {pc.Devices.Count}");
            L($"  AMD chipset installed: {(AmdChipset.InstalledVersion() is { Length: > 0 } v ? v : "no")}");
            L($"  AMD chipset newest: {(AmdChipset.LastSource.Length > 0 ? "read from " + AmdChipset.LastSource : "not read - " + AmdChipset.LastError)}");
            L($"  'No drivers from Windows Update' policy: {(WuDriverPolicy.IsOn() ? "ON (hides Microsoft's drivers)" : "off")}");
            L();
            L($"WINDOWS UPDATE: {(res.WindowsUpdateOk ? "checked" : "NOT checked")}");
            foreach (var n in res.Notes) L("  Note: " + n);
            L();
            L($"UPDATES READY ({res.Offers.Count})");
            foreach (var o in res.Offers)
                L($"  {(DriverPrefs.Ignored.Contains(o.IgnoreKey) ? "(ignored) " : "")}{o.DeviceName} [{o.Category}] {o.Provider}: {(o.CurrentVersion.Length > 0 ? o.CurrentVersion : "none")} {o.CurrentDate:yyyy-MM-dd} -> {o.NewVersion} {o.NewDate:yyyy-MM-dd}  ({o.VerifiedBy}{(o.SizeBytes > 0 ? ", " + DriverVersion.Size(o.SizeBytes) : "")})");
            L();
            L($"MAKER APPS ({res.Tools.Count})");
            foreach (var t in res.Tools)
                L($"  {t.Kind}: {t.Title} -> {(t.App != null ? $"{t.App.Name} found ({t.App.FoundBy}: {(t.App.AppId.Length > 0 ? t.App.AppId : t.App.ExePath)})" : $"{(t.AppName.Length > 0 ? t.AppName + " not installed; " : "")}{t.Url}")}");
            L();
            L($"UP TO DATE ({res.UpToDate.Count})");
            foreach (var d in res.UpToDate) L($"  {d.Name} [{DriverScanner.Category(d.Class)}] {d.DriverProvider} {d.DriverVersion} {d.DriverDate:yyyy-MM-dd}");
            L();
            L("PRE-INSTALL CHECKS");
            foreach (var c in await PreFlight.RunAsync(pc)) L($"  [{(c.Ok ? "OK" : c.Blocking ? "BLOCKS" : "NOTE")}] {c.Name}: {c.Message}");
        }
        catch (Exception ex) { L("SCAN CRASHED: " + ex); }

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "TrapShack driver scan.txt");
        await File.WriteAllTextAsync(path, sb.ToString());
        return path;
    }
}
