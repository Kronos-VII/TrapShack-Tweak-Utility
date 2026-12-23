using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TrapShack.Core;

/// <summary>The apps on a PC, saved to a file so another PC can get the same ones. It holds their ids and the day, and nothing about the PC.</summary>
public sealed class AppList
{
    const int MaxBytes = 1024 * 1024, Most = 500;
    static readonly Regex Id = new(@"^[A-Za-z0-9][\w+\-]*(\.[\w+\-]+)+$|^9[A-Z0-9]{11}$", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.ECMAScript);

    public string App { get; set; } = "TrapShack app list";
    public string Made { get; set; } = "";
    public List<string> Apps { get; set; } = new();

    public static AppList Create(IEnumerable<string> ids) => new() { Made = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Apps = Good(ids) };

    static List<string> Good(IEnumerable<string> ids) => ids.Where(i => i is { Length: <= 128 } && Id.IsMatch(i)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(i => i, StringComparer.OrdinalIgnoreCase).Take(Most).ToList();

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public static AppList Load(string path)
    {
        if (new FileInfo(path).Length > MaxBytes) throw new FormatException("That file is too big to be a list of apps.");
        return Parse(SafeFile.Read(path));
    }

    /// <summary>Reads a file somebody else may have made: only ids that can't be anything but an id are kept. The exception's message is for the page.</summary>
    public static AppList Parse(string json)
    {
        AppList? l;
        try { l = JsonSerializer.Deserialize<AppList>(json); }
        catch (JsonException) { throw new FormatException("That file isn't a list of apps saved by TrapShack."); }
        var apps = Good(l?.Apps ?? new());
        if (apps.Count == 0) throw new FormatException("There are no apps in that file.");
        return new() { Made = l!.Made ?? "", Apps = apps };
    }

    /// <summary>Parts that come with Windows or that other apps bring along themselves: they don't belong in a list of your apps.</summary>
    static readonly string[] Parts =
    {
        "Microsoft.AppInstaller", "Microsoft.Edge", "Microsoft.EdgeWebView2Runtime", "Microsoft.OneDrive", "Microsoft.UI.Xaml", "Microsoft.VCLibs", "Microsoft.WindowsAppRuntime", "Microsoft.DotNet.Native", "Microsoft.GameInput", "Microsoft.WindowsTerminal",
    };
    public static bool IsPart(string id) => Parts.Any(p => id.Equals(p, StringComparison.OrdinalIgnoreCase) || id.StartsWith(p + ".", StringComparison.OrdinalIgnoreCase));

    /// <summary>The ids in winget's own export file.</summary>
    public static List<string> ParseExport(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var ids = new List<string>();
        if (doc.RootElement.TryGetProperty("Sources", out var sources) && sources.ValueKind == JsonValueKind.Array)
            foreach (var s in sources.EnumerateArray())
                if (s.TryGetProperty("Packages", out var packages) && packages.ValueKind == JsonValueKind.Array)
                    foreach (var p in packages.EnumerateArray())
                        if (p.TryGetProperty("PackageIdentifier", out var id) && id.GetString() is { Length: > 0 } text) ids.Add(text);
        return ids;
    }

    /// <summary>Every app winget knows on this PC. Null when it couldn't say. Takes about ten seconds.</summary>
    public static List<string>? Installed()
    {
        if (!WingetService.Available) return null;
        var file = Path.Combine(Log.Dir, "winget-list.json");
        try
        {
            Directory.CreateDirectory(Log.Dir);
            File.Delete(file);
            // its answer isn't always 0 when it left out a program it doesn't know, so the file counts
            Shell.Run(WingetService.Exe!, $"export -o \"{file}\" --source winget --accept-source-agreements --disable-interactivity", 120_000);
            return File.Exists(file) ? ParseExport(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) { Log.Error("App list: " + ex.Message); return null; }
        finally { try { File.Delete(file); } catch { } }
    }
}
