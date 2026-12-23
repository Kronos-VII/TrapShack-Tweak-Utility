using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace TrapShack.Core;

/// <summary>
/// A saved list of which settings are on, made to be shared: it holds a name, a description, the day and the settings,
/// and nothing about the PC it came from. Files made before that did hold the PC's name; it is never read or shown.
/// </summary>
public sealed class ProfileFile
{
    public const int NameLength = 60, AboutLength = 240;
    const int MaxBytes = 1024 * 1024, MaxSettings = 5000;

    public string App { get; set; } = "TrapShack Tweak Utility";
    public string Name { get; set; } = "";
    public string About { get; set; } = "";
    public string Made { get; set; } = "";
    public List<string> On { get; set; } = new();

    public static ProfileFile Create(string name, string about, IEnumerable<string> on) => new()
    {
        Name = Clean(name, NameLength), About = Clean(about, AboutLength),
        Made = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), On = on.OrderBy(x => x, StringComparer.Ordinal).ToList(),
    };

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Reads a file somebody else may have made, so nothing in it is trusted. The exception's message is for the page.</summary>
    public static ProfileFile Load(string path)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new FormatException("That file is too big to be a TrapShack profile.");
        return Parse(SafeFile.Read(path));
    }

    public static ProfileFile Parse(string json)
    {
        ProfileFile? p;
        try { p = JsonSerializer.Deserialize<ProfileFile>(json); }
        catch (JsonException) { throw new FormatException("That file isn't a TrapShack profile."); }
        var on = (p?.On ?? new()).Where(id => !string.IsNullOrWhiteSpace(id)).Select(SettingNames.Now).Distinct().Take(MaxSettings).ToList();
        if (p == null || on.Count == 0) throw new FormatException("There are no settings in that file.");
        return new() { Name = Clean(p.Name, NameLength), About = Clean(p.About, AboutLength), Made = p.Made ?? "", On = on };
    }

    /// <summary>The day it was saved, or null when the file doesn't say.</summary>
    public DateTime? Day => DateTime.TryParse(Made, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;

    /// <summary>One line of plain text: no line breaks, and no invisible characters that turn text around.</summary>
    public static string Clean(string? text, int max)
    {
        var s = new StringBuilder();
        foreach (var r in (text ?? "").EnumerateRunes())
        {
            var kind = Rune.GetUnicodeCategory(r);
            if (Rune.IsWhiteSpace(r) || kind == UnicodeCategory.Control) { if (s.Length > 0 && s[^1] != ' ') s.Append(' '); }
            else if (kind != UnicodeCategory.Format || r.Value == 0x200D)   // the joiner inside emoji stays
            {
                if (s.Length + r.Utf16SequenceLength > max) break;
                s.Append(r.ToString());
            }
        }
        return s.ToString().Trim();
    }

    /// <summary>A file name Windows accepts, made from the profile's name.</summary>
    public static string FileName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = string.Concat(Clean(name, NameLength).Select(c => bad.Contains(c) ? ' ' : c)).Trim(' ', '.');
        while (s.Contains("  ")) s = s.Replace("  ", " ");
        return (s.Length == 0 ? "TrapShack profile" : s + " - TrapShack profile") + ".tsprofile";
    }
}
