using System.IO;
using System.Text;

namespace TrapShack.Core;

/// <summary>Writing files so that a crash, a power cut or a full disk leaves either the old file or the whole new one.</summary>
public static class SafeFile
{
    public static void Write(string path, string text, Encoding? encoding = null)
    {
        var tmp = path + ".tmp";
        try
        {
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var w = new StreamWriter(f, encoding ?? new UTF8Encoding(false), leaveOpen: true)) w.Write(text);
                f.Flush(flushToDisk: true);   // really on the disk, not just in Windows' memory
            }
            File.Move(tmp, path, true);
        }
        catch { try { File.Delete(tmp); } catch { } throw; }
    }

    /// <summary>Reads a file that another program (an antivirus, usually) may have open for a moment.</summary>
    public static string Read(string path)
    {
        for (var i = 1; ; i++)
        {
            try { return File.ReadAllText(path); }
            catch (IOException ex) when (i < 10 && ex is not (FileNotFoundException or DirectoryNotFoundException)) { Thread.Sleep(100); }
        }
    }
}
