namespace TrapShack.Ui;

/// <summary>One card on the Optimizations hub: a page with its icon, progress and Default / Custom counts.</summary>
public sealed record HubRow(string Key, string Title, string Groups, string Glyph,
    string Rec, bool HasRec, string Def, string Custom, bool HasCustom, double RecFill = 0)
{
    /// <summary>"15/15" for the big number on the featured card.</summary>
    public string RecShort => Rec.Replace("Recommended ", "");
    /// <summary>Longer text for the featured card (all groups, not just the first five).</summary>
    public string FullGroups { get; init; } = "";
}
