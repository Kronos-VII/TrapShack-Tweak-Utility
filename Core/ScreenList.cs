using System.Runtime.InteropServices;

namespace TrapShack.Core;

/// <summary>One screen that is on: its own name, the picture size and rate Windows sends it, and whether it is the main one.</summary>
public sealed record ScreenNow(string Name, int Width, int Height, int Hz, bool Main)
{
    public string Text => $"{Width} × {Height}" + (Hz > 1 ? $" at {Hz} Hz" : "");
}

/// <summary>The screens' own names, which Windows only gives through its display configuration.</summary>
static class ScreenNames
{
    const int Active = 2, PathSize = 72, ModeSize = 64, TargetName = 2, NameSize = 420;

    /// <summary>By the screen's device path. Empty when Windows doesn't say.</summary>
    public static Dictionary<string, string> Read()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)   // a screen can be plugged in between the two calls
            {
                if (GetDisplayConfigBufferSizes(Active, out var paths, out var modes) != 0) return names;
                var path = new byte[Math.Max(1, paths) * PathSize];
                var mode = new byte[Math.Max(1, modes) * ModeSize];
                var said = QueryDisplayConfig(Active, ref paths, path, ref modes, mode, IntPtr.Zero);
                if (said == 122) continue;   // more than there was room for: ask again
                if (said != 0) return names;
                for (var i = 0; i < paths; i++)
                {
                    // the target half of a path starts after the 20 bytes of its source: adapter (8 bytes), then the target's number
                    var ask = new byte[NameSize];
                    BitConverter.GetBytes(TargetName).CopyTo(ask, 0);
                    BitConverter.GetBytes(NameSize).CopyTo(ask, 4);
                    Array.Copy(path, i * PathSize + 20, ask, 8, 12);
                    if (DisplayConfigGetDeviceInfo(ask) != 0) continue;
                    var kind = BitConverter.ToUInt32(ask, 24);
                    var name = Str(ask, 36, 64);
                    if (name.Length == 0 && kind is 0x80000000 or 6 or 11 or 13) name = "Built-in screen";   // a laptop's own panel has no name
                    if (name.Length > 0) names[Str(ask, 164, 128)] = name;
                }
                return names;
            }
        }
        catch (Exception ex) { Log.Quiet("Names of the screens: " + ex.Message); }
        return names;
    }

    static string Str(byte[] b, int at, int chars)
    {
        var s = System.Text.Encoding.Unicode.GetString(b, at, chars * 2);
        var end = s.IndexOf('\0');
        return (end < 0 ? s : s[..end]).Trim();
    }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(int flags, out int paths, out int modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(int flags, ref int paths, [Out] byte[] path, ref int modes, [Out] byte[] mode, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] ask);
}
