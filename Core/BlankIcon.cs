using System.IO;

namespace TrapShack.Core;

/// <summary>
/// The empty icon that takes the place of the arrow on shortcuts. Windows has two ways to draw it: with the icon's mask, or
/// with only its see-through values. An icon whose values are all 0 counts as one without any, and the second way then paints
/// it as a black square. So one pixel in the corner is 1 of 255 here, which no eye can see, and the rest is 0 like in Windows'
/// own arrow.
/// </summary>
internal static class BlankIcon
{
    public static readonly string Place = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "blank.ico");

    /// <summary>Every size Windows asks for, so it never has to stretch one.</summary>
    public static byte[] Bytes() => Make(1, 16, 20, 24, 32, 40, 48, 64, 96, 128, 256);

    /// <summary>What earlier versions saved: it could turn into a black square.</summary>
    internal static byte[] Old() => Make(0, 16);

    /// <summary>Replaces the icon an earlier version saved. Any other file is left as it is.</summary>
    public static bool Heal(string? place = null)
    {
        place ??= Place;
        try
        {
            if (new FileInfo(place) is not { Exists: true, Length: < 5000 } || !File.ReadAllBytes(place).AsSpan().SequenceEqual(Old())) return false;
            File.WriteAllBytes(place, Bytes());
            Log.Info("The empty icon for shortcuts was replaced by one that can't turn black.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Quiet("The empty icon for shortcuts: " + ex.Message); return false; }
    }

    static byte[] Make(byte corner, params int[] sizes)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        static int Mask(int size) => (size + 31) / 32 * 4 * size;   // a row of the mask fills whole groups of 4 bytes
        static int Length(int size) => 40 + size * size * 4 + Mask(size);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        var at = 6 + 16 * sizes.Length;
        foreach (var size in sizes)
        {
            w.Write((byte)size); w.Write((byte)size); w.Write((short)0); w.Write((short)1); w.Write((short)32);   // 256 is written as 0
            w.Write(Length(size)); w.Write(at);
            at += Length(size);
        }
        foreach (var size in sizes)
        {
            w.Write(40); w.Write(size); w.Write(size * 2); w.Write((short)1); w.Write((short)32);   // bitmap header
            w.Write(0); w.Write(size * size * 4 + Mask(size)); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
            for (var i = 0; i < size * size; i++) w.Write(i == 0 ? corner << 24 : 0);   // the first is the bottom left one
            w.Write(Enumerable.Repeat((byte)0xFF, Mask(size)).ToArray());
        }
        return m.ToArray();
    }
}
