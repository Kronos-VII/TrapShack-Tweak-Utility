using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>What the PC uses now. <paramref name="Set"/> is null when the network hands the servers out.</summary>
public sealed record DnsNow(string? Set, string? Network)
{
    public string? InUse => Set ?? Network;
}

/// <summary>
/// Times how fast each DNS server answers this PC. It sends the same ordinary look-ups Windows sends for a website, straight to
/// each server, and changes nothing.
/// </summary>
public static class DnsSpeed
{
    /// <summary>The tools on the DNS list and the server each one sets.</summary>
    public static readonly (string Tool, string Name, string Server)[] Servers =
        { ("dns-cloudflare", "Cloudflare", "1.1.1.1"), ("dns-google", "Google", "8.8.8.8"), ("dns-quad9", "Quad9", "9.9.9.9") };
    public const string Automatic = "dns-auto", Custom = "";
    static readonly string[] Second = { "1.0.0.1", "8.8.4.4", "149.112.112.112" };
    static readonly string[] Sites = { "www.microsoft.com", "www.youtube.com", "www.discord.com", "store.steampowered.com", "www.reddit.com" };
    const int Rounds = 3, Patience = 1000;
    /// <summary>Differences smaller than this change from one test to the next, so they don't count.</summary>
    public const double Same = 4;

    /// <summary>Which tool stands for what the PC uses now; "" when it is a server that isn't on the list.</summary>
    public static string ToolInUse(DnsNow now)
    {
        if (now.Set == null) return Automatic;
        for (var i = 0; i < Servers.Length; i++) if (now.Set == Servers[i].Server || now.Set == Second[i]) return Servers[i].Tool;
        return Custom;
    }

    /// <summary>The servers of the connection that goes to the internet.</summary>
    public static DnsNow Now()
    {
        try
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.Connect(IPAddress.Parse("1.1.1.1"), 53);   // nothing is sent: Windows only picks the connection it would use
            var mine = ((IPEndPoint)s.LocalEndPoint!).Address;
            var card = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(mine)));
            if (card == null) return new(null, null);
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + card.Id);
            return new(First(k?.GetValue("NameServer") as string), First(k?.GetValue("DhcpNameServer") as string));
        }
        catch (Exception ex) { Log.Quiet("DNS in use: " + ex.Message); return new(null, null); }
    }

    /// <summary>The first address in Windows' list, which uses commas or spaces.</summary>
    public static string? First(string? list) =>
        list?.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(x => IPAddress.TryParse(x, out var a) && a.AddressFamily == AddressFamily.InterNetwork);

    /// <summary>The usual time each server takes to answer, in milliseconds; null when it didn't answer often enough.</summary>
    public static async Task<Dictionary<string, double?>> MeasureAsync(IEnumerable<string> servers, CancellationToken token = default)
    {
        var times = servers.Distinct().ToDictionary(s => s, _ => new List<double>());
        await Task.WhenAll(times.Keys.Select(s => AskAsync(s, "www.example.com", token)));   // the first question also finds the way there
        for (var round = 0; round < Rounds; round++)
            foreach (var site in Sites)
                foreach (var (server, list) in times)   // one at a time and in turn, so they can't slow each other down
                {
                    if (round > 0 && list.Count == 0) continue;   // it never answered: don't wait for it again and again
                    if (await AskAsync(server, site, token) is { } ms) list.Add(ms);
                }
        return times.ToDictionary(x => x.Key, x => x.Value.Count * 2 >= Sites.Length * Rounds ? Middle(x.Value) : (double?)null);
    }

    public static double Middle(List<double> values)
    {
        var v = values.Order().ToList();
        return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
    }

    static async Task<double?> AskAsync(string server, string site, CancellationToken token)
    {
        try
        {
            var to = IPAddress.Parse(server);
            using var s = new UdpClient(to.AddressFamily);
            s.Connect(to, 53);
            var question = Question(site, (ushort)Random.Shared.Next(1, 65536));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(Patience);
            var clock = Stopwatch.StartNew();
            await s.SendAsync(question, limit.Token).ConfigureAwait(false);
            while (true)
            {
                var r = await s.ReceiveAsync(limit.Token).ConfigureAwait(false);
                if (Answers(r.Buffer, question)) return clock.Elapsed.TotalMilliseconds;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (SocketException) { return null; }
    }

    /// <summary>An ordinary "what is the address of this site?" question.</summary>
    public static byte[] Question(string site, ushort id)
    {
        var q = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var part in site.Split('.')) { q.Add((byte)part.Length); q.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
        q.AddRange(new byte[] { 0, 0, 1, 0, 1 });
        return q.ToArray();
    }

    /// <summary>True for a good answer to this question: the same number, marked as an answer, without an error, holding something.</summary>
    public static bool Answers(byte[] a, byte[] question) =>
        a.Length >= 12 && a[0] == question[0] && a[1] == question[1] && (a[2] & 0x80) != 0 && (a[3] & 0x0F) == 0 && (a[6] << 8 | a[7]) > 0;

    /// <summary>What the test comes down to, in one or two sentences.</summary>
    public static string Verdict(IReadOnlyDictionary<string, double?> byTool, string inUse, double? custom)
    {
        var good = byTool.Where(x => x.Value != null).OrderBy(x => x.Value).ToList();
        if (good.Count == 0) return "No server answered. Your network may block DNS tests, or you are offline.";
        var best = good[0];
        var mine = inUse == Custom ? custom : byTool.GetValueOrDefault(inUse);
        var name = NameOf(best.Key);
        const string honest = " Faster DNS helps websites open sooner. It doesn't lower your ping in games.";
        if (mine is { } now && now - best.Value!.Value < Same) return (now <= best.Value.Value ? "What you use now is the fastest, so there is nothing to change." : "What you use now is about as fast as the best one. The difference is too small to notice.") + honest;
        return (mine is { } was ? $"{name} answers fastest: {best.Value:0} ms, against {was:0} ms now." : $"{name} answers fastest: {best.Value:0} ms.") + honest;
    }

    public static string NameOf(string tool) => tool == Automatic ? "Your network's own DNS" : Servers.First(s => s.Tool == tool).Name;
}
