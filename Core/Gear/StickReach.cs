namespace TrapShack.Core.Gear;

/// <summary>How far a stick has been pushed in each direction, collected while it is circled.</summary>
public sealed class StickReach
{
    public const int Parts = 24;
    /// <summary>A healthy stick gets at least this far everywhere; many games only run at full speed from about here.</summary>
    public const double Enough = 0.92;
    static readonly string[] Ways = { "right", "upper right", "top", "upper left", "left", "lower left", "bottom", "lower right" };
    readonly double[] _far = new double[Parts];

    /// <summary>The furthest it got in one direction. Part 0 is to the right, and they go round the way angles do.</summary>
    public double this[int part] => _far[part];
    public bool Any => _far.Any(f => f > 0);
    /// <summary>True once it has been near the edge in every direction.</summary>
    public bool Round => _far.All(f => f > 0);

    public void Clear() => Array.Clear(_far);

    public void Add(double x, double y)
    {
        var far = Math.Sqrt(x * x + y * y);
        if (far < 0.5) return;   // on its way, not at the edge
        var part = (int)Math.Round(Math.Atan2(y, x) / (2 * Math.PI) * Parts);
        part = (part % Parts + Parts) % Parts;
        _far[part] = Math.Max(_far[part], Math.Min(1, far));
    }

    /// <summary>What it means in a few words.</summary>
    public string Say()
    {
        if (!Any) return "Circle it along the edge";
        if (!Round) return $"{_far.Count(f => f > 0) * 100 / Parts}% of the circle done";
        var least = Array.IndexOf(_far, _far.Min());
        return _far[least] >= Enough ? "Reaches the edge all round" : $"Only {_far[least] * 100:0}% at the {Ways[(int)Math.Round(least * 8.0 / Parts) % 8]}";
    }
}
