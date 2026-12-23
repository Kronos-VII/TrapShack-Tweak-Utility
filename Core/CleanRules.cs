using System.IO;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>How far below a folder a rule reaches.</summary>
public enum CleanReach { ThisFolder, Subfolders, SubfoldersThenFolder }

/// <summary>What a rule leaves alone: single files, whole folders, or part of the registry.</summary>
public enum KeepKind { Files, Folder, Registry }

public sealed record CleanTarget(string Folder, string Pattern, CleanReach Reach);
public sealed record CleanRegItem(string KeyPath, string? ValueName);
public sealed record CleanKeep(KeepKind Kind, string Where, string? Pattern);

/// <summary>One thing PC Cleaner can clean, such as the cache of one program.</summary>
public sealed class CleanRule
{
    public string Name { get; set; } = "";
    /// <summary>The heading it is listed under: a name of its own, or a number from the rules format.</summary>
    public string? Heading { get; set; }
    public int? HeadingCode { get; set; }

    // Where its program shows itself. One hit is enough; a rule without any is never used.
    public List<string> SeenInRegistry { get; } = new();
    public List<string> SeenOnDrive { get; } = new();
    public string? SeenByCode { get; set; }

    public List<CleanTarget> Targets { get; } = new();
    public List<CleanRegItem> Registry { get; } = new();
    public List<CleanKeep> Keeps { get; } = new();

    public string? Warning { get; set; }
    public bool OnByDefault { get; set; } = true;
    /// <summary>
    /// GPU and game shader caches. Not ticked by default: deleting them makes games rebuild their shaders, which
    /// stutters for a while, so they are only cleaned when you tick them yourself.
    /// </summary>
    public bool ShaderCache { get; set; }
    /// <summary>Windows' event logs. Not ticked by default: they are small, and they show why a PC crashed.</summary>
    public bool EventLogs { get; set; }
    /// <summary>Left unticked until you tick it yourself. Still measured, so you can see how big it is.</summary>
    public bool StartsUnticked => ShaderCache || EventLogs;

    public bool Usable => (SeenByCode != null || SeenInRegistry.Count + SeenOnDrive.Count > 0) && Targets.Count + Registry.Count > 0;

    /// <summary>The same program, with nothing to clean yet.</summary>
    public CleanRule Sibling(string name)
    {
        var twin = new CleanRule { Name = name, Heading = Heading, HeadingCode = HeadingCode, SeenByCode = SeenByCode };
        twin.SeenInRegistry.AddRange(SeenInRegistry);
        twin.SeenOnDrive.AddRange(SeenOnDrive);
        twin.Keeps.AddRange(Keeps);
        return twin;
    }
}

/// <summary>
/// Reads cleaning rules written in the winapp2.ini format. The bundled list comes from the winapp2 project and is
/// licensed CC BY-SA 4.0; see Assets/Cleaner/LICENSES.txt.
/// </summary>
public static class CleanRules
{
    /// <summary>The rules inside the program: only those that are on by default, carry no warning and pass the safety net.</summary>
    public static List<CleanRule> Bundled()
    {
        var program = typeof(CleanRules).Assembly;
        if (program.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("winapp2.ini", StringComparison.OrdinalIgnoreCase)) is not { } file) return new();
        using var reader = new StreamReader(program.GetManifestResourceStream(file)!);
        var rules = CleanSafety.Filter(Read(reader).Where(r => r.OnByDefault && r.Warning == null).ToList()).SelectMany(WithoutShaders).ToList();
        foreach (var r in rules) r.EventLogs = r.Targets.Any(t => t.Folder.Contains(@"\winevt\", StringComparison.OrdinalIgnoreCase));
        return rules;
    }

    public static List<CleanRule> Parse(string text) => Read(new StringReader(text)).ToList();

    static IEnumerable<CleanRule> Read(TextReader text)
    {
        CleanRule? rule = null;
        while (text.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line is "" or [';' or '#', ..]) continue;
            if (line is ['[', .. var title, ']'])
            {
                if (rule is { Usable: true }) yield return rule;
                title = title.Trim();
                // the list opens with a block about itself
                var about = title.StartsWith("winapp2", StringComparison.OrdinalIgnoreCase) || title.StartsWith("version", StringComparison.OrdinalIgnoreCase);
                rule = about ? null : new CleanRule { Name = title.TrimEnd('*').TrimEnd() };
            }
            else if (rule != null && line.Split('=', 2, StringSplitOptions.TrimEntries) is [var entry, { Length: > 0 } value]) Fill(rule, entry, value);
        }
        if (rule is { Usable: true }) yield return rule;
    }

    /// <summary>One "Entry=value" line. Entries that can occur more than once are numbered: FileKey1, FileKey2 and so on.</summary>
    static void Fill(CleanRule rule, string entry, string value)
    {
        var parts = value.Split('|', StringSplitOptions.TrimEntries);
        switch (entry.TrimEnd("0123456789".ToCharArray()).ToLowerInvariant())
        {
            case "section": rule.Heading = value; break;
            case "langsecref": if (int.TryParse(value, out var code)) rule.HeadingCode = code; break;
            case "default": rule.OnByDefault = value.Equals("true", StringComparison.OrdinalIgnoreCase); break;
            case "warning": rule.Warning = value; break;
            case "detect": rule.SeenInRegistry.Add(value); break;
            case "detectfile": rule.SeenOnDrive.Add(value); break;
            case "specialdetect": rule.SeenByCode = value; break;
            case "filekey": rule.Targets.Add(TargetOf(parts)); break;
            case "regkey": rule.Registry.Add(new(parts[0], parts.Length > 1 ? string.Join('|', parts[1..]) : null)); break;
            case "excludekey":
                var kind = parts[0].ToUpperInvariant() switch { "REG" => KeepKind.Registry, "PATH" => KeepKind.Folder, _ => KeepKind.Files };
                rule.Keeps.Add(new(kind, parts.ElementAtOrDefault(1) ?? "", parts.ElementAtOrDefault(2)));
                break;
        }
    }

    /// <summary>"folder|pattern|RECURSE". The pattern may be left out, and so may the last word.</summary>
    static CleanTarget TargetOf(string[] parts)
    {
        var reach = ReachOf(parts.ElementAtOrDefault(2));
        var pattern = parts.ElementAtOrDefault(1) ?? "*.*";
        if (parts.Length == 2 && ReachOf(pattern) is var early and not CleanReach.ThisFolder) (reach, pattern) = (early, "*.*");
        return new(parts[0], pattern, reach);
    }

    static CleanReach ReachOf(string? word) => word?.ToUpperInvariant() switch
    {
        "RECURSE" => CleanReach.Subfolders,
        "REMOVESELF" => CleanReach.SubfoldersThenFolder,
        _ => CleanReach.ThisFolder,
    };

    // The folders where graphics drivers, DirectX, Steam and games keep compiled shaders. Browser "shader-cache"
    // folders are not included: those rebuild instantly and never cause stutter.
    static readonly Regex ShaderFolder = new(
        @"dxcache|glcache|vkcache|dxccache|nv_cache|computecache|d3dscache|shadercache|shader_cache|\\shaders\\(cache|generated)|\\shaders$|\\amd\\\*cache|\\nvidia\\\*cache|\\nvidia\\perdriverversion",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static bool HoldsShaders(CleanTarget t) => ShaderFolder.IsMatch(t.Folder) || t.Pattern.EndsWith(".upipelinecache", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives shader caches their own rules so they can stay unticked: a rule that is only shader caches is marked as
    /// one, and a rule that mixes them with other files ("Steam Games", "AMD") is split in two.
    /// </summary>
    static IEnumerable<CleanRule> WithoutShaders(CleanRule rule)
    {
        var shaders = rule.Targets.Where(HoldsShaders).ToList();
        yield return rule;
        if (shaders.Count == 0) yield break;
        if (shaders.Count == rule.Targets.Count && rule.Registry.Count == 0) { rule.ShaderCache = true; yield break; }

        var own = rule.Sibling(rule.Name + " Shader Cache");
        own.ShaderCache = true;
        own.Targets.AddRange(shaders);
        rule.Targets.RemoveAll(HoldsShaders);
        yield return own;
    }

    // The heading numbers of the rules format, in the order PC Cleaner lists them.
    static readonly (int Code, string Name)[] Headings =
    {
        (3025, "Windows"), (3006, "Microsoft Edge"), (3021, "Applications"), (3022, "Internet"), (3023, "Multimedia"), (3024, "Utilities"),
        (3026, "Firefox"), (3027, "Opera"), (3028, "Safari"), (3029, "Google Chrome"), (3030, "Thunderbird"), (3031, "Microsoft Store"),
        (3033, "Vivaldi"), (3034, "Brave"), (3035, "Opera GX"), (3036, "Spotify"), (3037, "Avast Secure Browser"), (3038, "AVG Secure Browser"),
        (3039, "Arc Browser"), (3040, "iTunes"), (3042, "WhatsApp"), (3043, "Norton Private Browser"), (3044, "Avira Secure Browser"),
    };

    /// <summary>The heading a rule is listed under and its place in the list: known ones first, then the rule's own, then the rest.</summary>
    public static (string Name, int Order) HeadingOf(CleanRule rule)
    {
        var known = Array.FindIndex(Headings, h => h.Code == rule.HeadingCode);
        if (known >= 0) return (Headings[known].Name, known);
        return string.IsNullOrWhiteSpace(rule.Heading) ? ("Other applications", int.MaxValue) : (rule.Heading, Headings.Length);
    }
}
