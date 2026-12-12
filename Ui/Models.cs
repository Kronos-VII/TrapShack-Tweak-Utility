namespace TrapShack.Ui;

/// <summary>One card on the Optimizations hub: a page with its icon, progress and Default / Custom counts.</summary>
public sealed record HubRow(string Key, string Title, string Groups, string Glyph,
    string Big, string BigUnit, string Detail, double RecFill);
