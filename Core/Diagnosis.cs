namespace TrapShack.Core;

/// <summary>Good: checked and fine. Note: worth knowing. Problem: needs fixing. Unknown: Windows didn't answer.</summary>
public enum FoundLevel { Good, Note, Problem, Unknown }

/// <summary>How the PC Health page puts something right: one of this app's repair tools, one of its pages, or a Windows tool.</summary>
public enum FixKind { Tool, Page, Open, /* sets the games on the weaker graphics chip to the stronger one */ Games }

public sealed record FixAction(FixKind Kind, string Target, string Label = "Fix")
{
    public static FixAction Tool(string id) => new(FixKind.Tool, id);
    public static FixAction Page(string key, string label) => new(FixKind.Page, key, label);
    public static FixAction Open(string target, string label) => new(FixKind.Open, target, label);
}

/// <summary>One thing a diagnosis found, in plain words, and what to do about it (a tool in this app where there is one).</summary>
public sealed record Found(FoundLevel Level, string Title, string? Detail = null, string? Fix = null)
{
    /// <summary>The same for the same thing every time ("stop:0x9F"), so it can be marked as solved or left out.</summary>
    public string Key { get; init; } = Title;
    /// <summary>What the Fix button does; null when nothing in software can put it right.</summary>
    public FixAction? Do { get; init; }
    /// <summary>It comes from Windows' log, so it stays there after a fix: only what happens after the fix counts then.</summary>
    public bool Logged { get; init; }
    /// <summary>Data could be lost: worth acting on before anything else.</summary>
    public bool Serious { get; init; }


    /// <summary>The one line shown under the title: what it means, in its first sentence. The rest opens on a click.</summary>
    public string Line => First(string.IsNullOrEmpty(Detail) ? Fix : Detail);

    /// <summary>What there is to read besides that line, and what to do about it.</summary>
    public string Rest => string.IsNullOrEmpty(Detail) ? "" : Detail.Trim()[Line.Length..].Trim();
    public string Steps => string.IsNullOrEmpty(Detail) ? (Fix ?? "").Trim()[Line.Length..].Trim() : Fix ?? "";

    static string First(string? text)
    {
        text = (text ?? "").Trim();
        var end = System.Text.RegularExpressions.Regex.Match(text, @"(?<=[a-z0-9)'""][.!?])\s+(?=[A-Z0-9""])");
        return end.Success ? text[..end.Index] : text;
    }

    public static Found Good(string title) => new(FoundLevel.Good, title);
    public static Found Note(string title, string? detail = null, string? fix = null) => new(FoundLevel.Note, title, detail, fix);
    public static Found Problem(string title, string? detail = null, string? fix = null) => new(FoundLevel.Problem, title, detail, fix);
}

/// <summary>One part of a diagnosis. It only reads; nothing on the PC is changed.</summary>
public sealed record DiagnosisPart(string Name, Func<CancellationToken, List<Found>> Look)
{
    /// <summary>Runs it. Something that can't be read is reported as unknown, never as fine.</summary>
    public List<Found> Run(CancellationToken token)
    {
        try { return Look(token); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            Log.Error($"Diagnosis: {Name}: {ex.Message}");
            return new() { new(FoundLevel.Unknown, $"Couldn't check: {Name.ToLowerInvariant()}", ex.Message.Trim()) };
        }
    }
}
