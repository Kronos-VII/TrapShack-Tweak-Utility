using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Security;

namespace TrapShack.Core;

/// <summary>
/// What an unexpected error means, in one plain sentence. .NET's own wording never reaches the screen: it goes to the log.
/// Messages TrapShack wrote itself already say what happened, so those are kept.
/// </summary>
public static class PlainError
{
    const int SharingViolation = unchecked((int)0x80070020), LockViolation = unchecked((int)0x80070021),
              HandleDiskFull = unchecked((int)0x80070027), DiskFull = unchecked((int)0x80070070);

    public static string Say(Exception ex)
    {
        while (ex is AggregateException { InnerException: { } inner }) ex = inner;
        if (IsOurs(ex)) return Sentence(ex.Message);
        return ex switch
        {
            UnauthorizedAccessException or SecurityException => "Windows or your antivirus didn't allow it.",
            HttpRequestException or SocketException => "The internet connection didn't work.",
            TimeoutException or OperationCanceledException => "It took too long to answer.",
            IOException { HResult: DiskFull or HandleDiskFull } => "The drive is full.",
            IOException { HResult: SharingViolation or LockViolation } => "Another program is using a file it needs.",
            FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException => "A file or folder it needs is missing.",
            IOException => "A file couldn't be read or written.",
            _ => "Something unexpected went wrong.",
        };
    }

    /// <summary>Thrown by TrapShack's own code with a message of its own, not by .NET on its behalf.</summary>
    static bool IsOurs(Exception ex) =>
        ex is TweakException || ex.Message.Trim().Length > 0
        && (ex.GetType() == typeof(IOException) || ex.GetType() == typeof(InvalidOperationException) || ex.GetType() == typeof(InvalidDataException))
        && ex.TargetSite?.Module.Assembly == typeof(PlainError).Assembly;

    static string Sentence(string s) { s = s.Trim(); return s[^1] is '.' or '!' or '?' ? s : s + "."; }
}
