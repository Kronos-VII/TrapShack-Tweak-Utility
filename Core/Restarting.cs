namespace TrapShack.Core;

/// <summary>Restarting Windows. With a countdown Windows closes every program by force, so whoever asks says that first.</summary>
public static class Restarting
{
    public const int Seconds = 10;
    public const string SaveFirst = "Save your work first: Windows closes every program after 10 seconds, and anything unsaved is lost.";

    public static void Now(string why) => Shell.Run("shutdown.exe", $"/r /t {Seconds} /c \"TrapShack Tweak Utility: {why}\"", 15_000);
}
