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
        (new[] { "will no longer be on this PC" }, "Move files first"),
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

    public static string For(string? note) =>
        note == null ? "Caution" : Map.FirstOrDefault(m => m.Words.Any(w => note.Contains(w, StringComparison.OrdinalIgnoreCase))).Label ?? "Caution";
}
