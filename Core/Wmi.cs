using System.Management;

namespace TrapShack.Core;

/// <summary>
/// Windows' own list of its parts (WMI), asked straight away. It is the same source PowerShell's Get-CimInstance reads, but
/// starting PowerShell for it takes a second, and it can only ask one thing after another. Only reads.
/// </summary>
internal static class Wmi
{
    public const string Main = @"root\cimv2";

    /// <summary>One thing found, with the values that were asked for.</summary>
    public sealed class Row
    {
        readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);
        internal Row(ManagementBaseObject from) { foreach (var p in from.Properties) _values[p.Name] = p.Value; }

        public object? this[string name] => _values.GetValueOrDefault(name);
        public string Text(string name) => (Convert.ToString(this[name], System.Globalization.CultureInfo.InvariantCulture) ?? "").Trim();
        public double Number(string name) => this[name] is { } v and not string ? Convert.ToDouble(v) : 0;
        public bool Yes(string name) => this[name] is true;
        public string[] Texts(string name) => (this[name] as string[])?.Where(s => !string.IsNullOrEmpty(s)).ToArray() ?? Array.Empty<string>();
        /// <summary>A time as this PC's clock shows it.</summary>
        public DateTime? Time(string name)
        {
            try { return this[name] is string { Length: > 0 } s ? ManagementDateTimeConverter.ToDateTime(s) : null; }
            catch (ArgumentOutOfRangeException) { return null; }
        }
    }

    /// <summary>Everything the question finds. Throws when Windows doesn't answer.</summary>
    public static List<Row> Ask(string scope, string query, int seconds = 30)
    {
        using var search = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(query),
            new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(seconds), ReturnImmediately = true, Rewindable = false });
        using var found = search.Get();
        var rows = new List<Row>();
        foreach (ManagementBaseObject o in found) using (o) rows.Add(new(o));
        return rows;
    }
}
