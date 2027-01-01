namespace TrapShack.Core;

/// <summary>
/// Two or three words for why a setting carries a warning, taken from the warning itself, so its label says more than "Caution".
/// The first match wins: what can hurt most comes first.
/// </summary>
public static class CautionWord
{
    static readonly (string[] Words, string Label)[] Map =
    {
        (new[] { "X3D" }, "Not for X3D"),
        (new[] { "inside OneDrive" }, "Move your files out of OneDrive first"),
        (new[] { "only browser here" }, "Install another browser first"),
        (new[] { "over IPv6 only" }, "Your internet needs it"),
        (new[] { "security patches", "security feature", "security setting", "Smart App Control", "protect", "encryption", "about threats", "unsigned files" }, "Less protection"),
        (new[] { "joined to a domain", "Company IT" }, "Work PC"),
        (new[] { "battery" }, "Uses battery"),
        (new[] { "hard disk" }, "Slower on this drive"),
        (new[] { "GB of memory", "memory management" }, "Keep on this PC"),
        (new[] { "app notifications" }, "Hides all alerts"),
        (new[] { "dual-booting" }, "Dual boot only"),
        (new[] { "firmware supports" }, "Can lose Sleep"),
        (new[] { "downloading drivers" }, "No auto drivers"),
        (new[] { "links and help pages in Edge" }, "Needs a browser"),
        (new[] { "crashes" }, "Less stable"),
        (new[] { "Win+L" }, "Can't lock PC"),
        (new[] { "Printing" }, "No printing"),
        (new[] { "webcam" }, "No camera"),
        (new[] { "Voice chat in Discord" }, "No microphone"),
        (new[] { "screen-time" }, "No Family Safety"),
        (new[] { "VPN" }, "Can stop VPNs"),
        (new[] { "Phone Link", "Texting" }, "No phone calls"),
        (new[] { "Xbox", "Game Pass", "peer-to-peer games" }, "Xbox games"),
        (new[] { "Remote Desktop", "Remote Assistance" }, "No remote access"),
        (new[] { "fingerprint" }, "No fingerprint"),
        (new[] { "auto-brightness" }, "No auto-brightness"),
        (new[] { "touch keyboard", "stop you typing" }, "Can stop typing"),
    };

    /// <summary>The setting doesn't suit this PC's parts, as opposed to a trade-off anyone may choose (less protection, no camera).</summary>
    public static bool AboutThisPc(string? note) => For(note) is "Not for X3D" or "Uses battery" or "Slower on this drive" or "Keep on this PC";

    // what a setting costs, in the notes of settings that are otherwise fine to use
    static readonly string[] Costs =
    {
        "stop working", "stops working", "no longer", "lose", "undocumented", "stops optimizing", "stop popping up", "a moment slower", "encrypt",
        "more battery", "power use", "more processor time", "keeps using power", "lost or stolen", "can't be on together", "Leave it off", "if the power goes out",
    };

    /// <summary>The note names a real downside, so it is shown as a warning. A reason to use a setting, or why it can't be used here, is only information.</summary>
    public static bool IsDownside(Fit fit, string? note) =>
        note != null && (fit == Fit.Caution || fit != Fit.Unavailable && Costs.Any(c => note.Contains(c, StringComparison.OrdinalIgnoreCase)));

    public static string For(string? note) =>
        note == null ? "Caution" : Map.FirstOrDefault(m => m.Words.Any(w => note.Contains(w, StringComparison.OrdinalIgnoreCase))).Label ?? "Caution";
}
