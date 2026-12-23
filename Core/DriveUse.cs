using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace TrapShack.Core;

/// <summary>
/// What takes up the space on a drive: every folder's real size on the disk, and the biggest files. It only looks.
/// The sizes are what the files take on the disk, so online-only OneDrive files count as nothing, compressed files as what
/// they really use, and a file Windows lists in two places counts once. Links to other folders aren't followed.
/// </summary>
public sealed class DriveUse
{
    public sealed class Node
    {
        public string Name = "";
        public Node? Parent;
        /// <summary>The folders in it, biggest first; the small ones are only counted.</summary>
        public List<Node> Kids = new();
        /// <summary>With everything in it.</summary>
        public long Bytes; public int Files;
        /// <summary>Only the files right in it.</summary>
        public long OwnBytes; public int OwnFiles;
        /// <summary>The folders too small to list.</summary>
        public long SmallBytes; public int SmallCount;
        public string Path => Parent == null ? Name : System.IO.Path.Combine(Parent.Path, Name);
    }

    public sealed record BigFile(string Path, long Bytes, DateTime Changed);

    const long Small = 1 << 20;
    public const int Most = 100;

    public required string Drive { get; init; }
    public required Node Top { get; init; }
    public required List<BigFile> Biggest { get; init; }
    /// <summary>Folders Windows didn't let anybody look into.</summary>
    public int Closed { get; init; }
    public long Size { get; init; }
    public long Used { get; init; }
    public long Free => Size - Used;
    /// <summary>In use, but not in any file that can be seen: restore points and the drive's own lists. 0 when that is next to nothing.</summary>
    public long Hidden => Used - Top.Bytes is var h && h > Math.Max(1L << 30, Used / 100) ? h : 0;

    /// <summary>How far a scan is, for the page.</summary>
    public sealed class Meter { internal long BytesSeen; internal int FilesSeen; public long Bytes => Interlocked.Read(ref BytesSeen); public int Files => Volatile.Read(ref FilesSeen); }

    public static List<DriveInfo> Drives() => DriveInfo.GetDrives().Where(d => { try { return d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0; } catch (IOException) { return false; } }).ToList();

    public static DriveUse Look(string root, Meter meter, CancellationToken token)
    {
        var info = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(root))!);
        long size = 0, used = 0;
        try { size = info.TotalSize; used = size - info.TotalFreeSpace; } catch (IOException) { }
        // only NTFS gives every file a number of its own that both names of one file share
        var ids = info.DriveFormat == "NTFS" ? new Ids() : null;
        var top = new Node { Name = System.IO.Path.GetFullPath(root) };
        var work = new ConcurrentStack<(Node Node, string Path)>();
        work.Push((top, top.Name));
        int open = 1, closed = 0;
        var heaps = new ConcurrentBag<PriorityQueue<BigFile, long>>();
        Exception? failed = null;

        void Worker()
        {
            var heap = new PriorityQueue<BigFile, long>();
            heaps.Add(heap);
            var buffer = Marshal.AllocHGlobal(BufferSize);
            try
            {
                var wait = new SpinWait();
                while (Volatile.Read(ref open) > 0 && failed == null)
                {
                    if (token.IsCancellationRequested) return;
                    if (!work.TryPop(out var job)) { if (wait.NextSpinWillYield) Thread.Sleep(1); else wait.SpinOnce(); continue; }
                    wait.Reset();
                    try { if (!Read(job.Node, job.Path, buffer, ids, heap, meter, (n, p) => { Interlocked.Increment(ref open); work.Push((n, p)); })) Interlocked.Increment(ref closed); }
                    finally { Interlocked.Decrement(ref open); }
                }
            }
            catch (Exception ex) { failed = ex; }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        var threads = Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount / 2, 2, 6)).Select(_ => new Thread(Worker) { IsBackground = true, Priority = ThreadPriority.BelowNormal }).ToList();
        foreach (var t in threads) t.Start();
        foreach (var t in threads) t.Join();
        token.ThrowIfCancellationRequested();
        if (failed != null) throw failed;
        Sum(top);
        return new()
        {
            Drive = info.Name.TrimEnd('\\'), Top = top, Closed = closed, Size = size, Used = used,
            Biggest = heaps.SelectMany(h => h.UnorderedItems.Select(i => i.Element)).OrderByDescending(f => f.Bytes).Take(Most).ToList(),
        };
    }

    static void Sum(Node top)
    {
        // parents first, then added up from the end: no deep recursion on oddly nested folders
        var order = new List<Node> { top };
        for (var i = 0; i < order.Count; i++) order.AddRange(order[i].Kids);
        for (var i = order.Count - 1; i >= 0; i--)
        {
            var n = order[i];
            n.Bytes = n.OwnBytes + n.Kids.Sum(k => k.Bytes);
            n.Files = n.OwnFiles + n.Kids.Sum(k => k.Files);
            var small = n.Kids.Where(k => k.Bytes < Small).ToList();
            n.SmallBytes = small.Sum(k => k.Bytes); n.SmallCount = small.Count;
            n.Kids = n.Kids.Where(k => k.Bytes >= Small).OrderByDescending(k => k.Bytes).ToList();
        }
    }

    /// <summary>The numbers of the files already counted.</summary>
    sealed class Ids
    {
        readonly HashSet<long>[] _parts = Enumerable.Range(0, 64).Select(_ => new HashSet<long>()).ToArray();
        public bool First(long id) { var p = _parts[(int)((ulong)id % 64)]; lock (p) return p.Add(id); }
    }

    // ------------------------------------------------------------------ one folder
    const int BufferSize = 64 * 1024;

    /// <summary>False when Windows didn't let us look.</summary>
    static bool Read(Node node, string path, IntPtr buffer, Ids? ids, PriorityQueue<BigFile, long> heap, Meter meter, Action<Node, string> found)
    {
        // list only, shared with everybody, so nothing another program does is in the way
        using var dir = CreateFileW(@"\\?\" + path, 1, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        if (dir.IsInvalid) return false;
        var what = 11;   // FileIdBothDirectoryRestartInfo, then FileIdBothDirectoryInfo
        long bytes = 0; var files = 0;
        while (GetFileInformationByHandleEx(dir, what, buffer, BufferSize))
        {
            what = 10;
            for (var at = buffer; ;)
            {
                var next = Marshal.ReadInt32(at);
                var attributes = (uint)Marshal.ReadInt32(at, 56);
                var name = Marshal.PtrToStringUni(at + 104, Marshal.ReadInt32(at, 60) / 2);
                var isFolder = (attributes & 0x10) != 0;
                // a link to another place carries this bit in its tag; OneDrive's and compressed files don't
                var isLink = (attributes & 0x400) != 0 && ((uint)Marshal.ReadInt32(at, 64) & 0x20000000) != 0;
                if (name is not ("." or "..") && !isLink)
                {
                    if (isFolder)
                    {
                        var kid = new Node { Name = name, Parent = node };
                        node.Kids.Add(kid);
                        found(kid, System.IO.Path.Combine(path, name));
                    }
                    else
                    {
                        var size = Marshal.ReadInt64(at, 48);
                        var id = Marshal.ReadInt64(at, 96);
                        if (size <= 0 || ids == null || id is 0 or -1 || ids.First(id))
                        {
                            bytes += Math.Max(0, size); files++;
                            if (size > 0 && (heap.Count < Most || heap.TryPeek(out _, out var least) && size > least))
                            {
                                DateTime changed; try { changed = DateTime.FromFileTime(Marshal.ReadInt64(at, 24)); } catch (ArgumentOutOfRangeException) { changed = default; }
                                heap.Enqueue(new(System.IO.Path.Combine(path, name), size, changed), size);
                                if (heap.Count > Most) heap.Dequeue();
                            }
                        }
                    }
                }
                if (next == 0) break;
                at += next;
            }
        }
        var error = Marshal.GetLastWin32Error();
        node.OwnBytes = bytes; node.OwnFiles = files;
        Interlocked.Add(ref meter.BytesSeen, bytes); Interlocked.Add(ref meter.FilesSeen, files);
        return error is 18 or 2 or 0;   // no more files; an empty drive says "not found"
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int what, IntPtr buffer, int size);

    // ------------------------------------------------------------------ what a place is
    static readonly (Regex Path, string Text)[] Known = new[]
    {
        (@"^.:\\Windows\\WinSxS$", "Windows' parts. Never delete this by hand: Windows Update needs it"),
        (@"^.:\\Windows\\Installer$", "Needed to update and uninstall programs. Leave it"),
        (@"^.:\\Windows\\SoftwareDistribution$", "Downloaded Windows updates"),
        (@"^.:\\Windows$", "Windows itself. Leave it"),
        (@"^.:\\Windows\.old(\\|$)", "Your Windows from before the last big update. Disk Cleanup removes it"),
        (@"^.:\\\$WINDOWS\.~BT$|^.:\\\$Windows\.~WS$|^.:\\\$WinREAgent$", "Files of a Windows update"),
        (@"^.:\\\$Recycle\.Bin$", "The Recycle Bin"),
        (@"^.:\\System Volume Information$", "Restore points and Windows' own lists"),
        (@"^.:\\pagefile\.sys$", "Windows' extra memory. Leave it"),
        (@"^.:\\swapfile\.sys$", "Windows' extra memory for apps. Leave it"),
        (@"^.:\\hiberfil\.sys$", "Keeps your open programs during hibernation and Fast startup"),
        (@"^.:\\Program Files( \(x86\))?$", "Installed programs. Uninstall them instead of deleting folders"),
        (@"^.:\\Program Files\\WindowsApps$", "Apps and games from the Microsoft Store"),
        (@"^.:\\ProgramData$", "Data that programs share. Don't delete it by hand"),
        (@"^.:\\ProgramData\\Package Cache$", "Needed to repair and uninstall programs. Leave it"),
        (@"^.:\\Users$", "Everybody's files, settings and app data"),
        (@"^.:\\Users\\[^\\]+\\AppData$", "Settings and data of your programs"),
        (@"^.:\\Users\\[^\\]+\\AppData\\Local\\Temp$", "Temporary files. PC Cleaner takes care of them"),
        (@"^.:\\Users\\[^\\]+\\AppData\\Local\\Packages$", "Data of apps from the Microsoft Store"),
        (@"^.:\\Users\\[^\\]+\\Downloads$", "Your downloads"),
        (@"\\steamapps\\common$", "Your Steam games. Uninstall them in Steam"),
        (@"\\steamapps\\shadercache$", "Prepared graphics for Steam games. Steam makes it again"),
        (@"\\steamapps\\workshop$", "Steam Workshop mods"),
        (@"\\Riot Games$|\\Epic Games$|\\XboxGames$|\\GOG Galaxy\\Games$|\\EA Games$|\\Battle\.net$", "Games. Uninstall them in their launcher"),
        (@"\\OneDrive[^\\]*$", "Your OneDrive files that are kept on this PC"),
        (@"\.vhdx?$", "A virtual drive, from a virtual machine, WSL or Docker"),
    }.Select(k => (new Regex(k.Item1, RegexOptions.IgnoreCase | RegexOptions.Compiled), k.Item2)).ToArray();

    /// <summary>What a well-known folder or file is, in plain words; empty for anything else.</summary>
    public static string About(string path) => Known.FirstOrDefault(k => k.Path.IsMatch(path)).Text ?? "";

    /// <summary>Opens the place in File Explorer with the item picked.</summary>
    public static bool Reveal(string path)
    {
        // a comma or quote can't be in the argument by accident: quotes aren't allowed in file names
        return !path.Contains('"') && CommandRunner.Open("explorer.exe", File.Exists(path) || Directory.Exists(path) ? $"/select,\"{path}\"" : $"\"{System.IO.Path.GetDirectoryName(path) ?? path}\"");
    }
}
