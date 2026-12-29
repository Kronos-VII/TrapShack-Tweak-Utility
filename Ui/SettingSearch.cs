using System.Text.RegularExpressions;

namespace TrapShack.Ui;

/// <summary>
/// How a setting is found by what is typed: every word has to be in its name or description, or an everyday word for the
/// same thing has to be ("fps" finds gaming settings, "ads" finds suggestions).
/// </summary>
public static class SettingSearch
{
    static readonly Dictionary<string, string[]> Also = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fps"] = new[] { "game", "gaming", "frame" },
        ["lag"] = new[] { "latency", "delay", "input" },
        ["ping"] = new[] { "network", "latency" },
        ["stutter"] = new[] { "latency", "background", "frame" },
        ["ads"] = new[] { "advert", "suggest", "promot", "sponsor" },
        ["ad"] = new[] { "advert", "suggest", "promot", "sponsor" },
        ["adverts"] = new[] { "advert", "suggest", "promot", "sponsor" },
        ["spying"] = new[] { "telemetry", "diagnostic", "tracking", "activity" },
        ["spyware"] = new[] { "telemetry", "diagnostic", "tracking", "activity" },
        ["tracking"] = new[] { "telemetry", "diagnostic", "activity", "location" },
        ["privacy"] = new[] { "telemetry", "diagnostic", "tracking", "activity", "location" },
        ["popup"] = new[] { "notification", "pop-up", "tips" },
        ["popups"] = new[] { "notification", "pop-up", "tips" },
        ["alerts"] = new[] { "notification" },
        ["dark"] = new[] { "theme" },
        ["encryption"] = new[] { "bitlocker" },
        ["weather"] = new[] { "widget" },
        ["news"] = new[] { "widget", "feed" },
        ["wifi"] = new[] { "wi-fi", "network", "wireless" },
        ["internet"] = new[] { "network", "dns" },
        ["boot"] = new[] { "startup", "start-up", "restart" },
        ["bootup"] = new[] { "startup", "start-up" },
        ["rightclick"] = new[] { "right-click", "context menu" },
        ["right"] = new[] { "right-click" },
        ["ram"] = new[] { "memory" },
        ["cpu"] = new[] { "processor", "core parking" },
        ["gpu"] = new[] { "graphics" },
        ["nvidia"] = new[] { "graphics card" },
        ["ssd"] = new[] { "drive", "disk" },
        ["hdd"] = new[] { "drive", "disk", "hard disk" },
        ["login"] = new[] { "sign-in", "sign in", "lock screen" },
        ["lockscreen"] = new[] { "lock screen" },
        ["audio"] = new[] { "sound" },
        ["volume"] = new[] { "sound" },
        ["battery"] = new[] { "power" },
        ["hibernate"] = new[] { "hibernat", "sleep" },
        ["screensaver"] = new[] { "screen saver", "display" },
        ["animations"] = new[] { "animation", "visual effect", "transparen" },
        ["blur"] = new[] { "transparen" },
        ["speed"] = new[] { "performance", "faster" },
        ["slow"] = new[] { "performance", "faster" },
        ["fast"] = new[] { "performance", "faster" },
        ["xbox"] = new[] { "game bar", "game dvr" },
        ["recording"] = new[] { "game bar", "game dvr", "capture" },
        ["aim"] = new[] { "mouse" },
        ["sensitivity"] = new[] { "mouse" },
        ["cloud"] = new[] { "onedrive", "sync" },
        ["bloatware"] = new[] { "consumer features", "suggest" },
        ["bing"] = new[] { "web search" },
        ["ai"] = new[] { "copilot", "recall" },
        ["cortana"] = new[] { "search" },
        ["extensions"] = new[] { "file extension" },
    };

    /// <summary>For the test: every one of these has to find a setting.</summary>
    public static IEnumerable<string> EverydayWords => Also.Keys;

    public static bool Hit(TweakVM v, string q) => Rank(v, q) < 4;

    /// <summary>0 the name has the whole text, 1 the name has every word, 2 the description does, 3 found by a word for the same thing, 4 no match.</summary>
    public static int Rank(TweakVM v, string q) => v.T.Actions.OfType<Core.RegistryAction>().Any(a => a.ValueName.Length > 7 && a.ValueName.Equals(q.Trim(), StringComparison.OrdinalIgnoreCase))
        ? 2   // the exact name of the registry value it sets
        : Rank(v.Title, $"{v.Title}\n{v.Summary}\n{v.T.Detail}\n{v.T.ChoiceGroup}", q);

    /// <summary>What is typed the way settings used to be named ("disable copilot", "set phone service to disabled") finds "Turn off ..." as well.</summary>
    static string Renamed(string q) => Regex.Replace(Regex.Replace(q.Trim(), @"^(?:set (.+) to disabled?|no (.+))$", "turn off $1$2", RegexOptions.IgnoreCase), @"\bdisabled?\b", "turn off", RegexOptions.IgnoreCase);

    public static int Rank(string title, string all, string q)
    {
        q = q.Replace("optimis", "optimiz", StringComparison.OrdinalIgnoreCase);   // both spellings find it
        var renamed = Renamed(q);
        return renamed == q.Trim() ? RankOne(title, all, q) : Math.Min(RankOne(title, all, q), RankOne(title, all, renamed));
    }

    static int RankOne(string title, string all, string q)
    {
        q = q.Trim();
        if (q.Length == 0 || title.Contains(q, StringComparison.OrdinalIgnoreCase) && (q.Length > 3 || q.Length == title.Length)) return 0;
        var rank = 1;
        foreach (var w in q.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Has(title, w)) continue;
            if (Has(all, w)) rank = Math.Max(rank, 2);
            else if (Also.TryGetValue(w, out var same) && same.Any(s => Has(all, s))) rank = 3;
            else return 4;
        }
        return rank;
    }

    /// <summary>Very short words only count at the start of a word: "ram" is not in "program".</summary>
    static bool Has(string text, string word) => word.Length > 3
        ? text.Contains(word, StringComparison.OrdinalIgnoreCase)
        : Regex.IsMatch(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(word), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
