using System.Collections.Concurrent;
using System.IO;
using System.IO.Enumeration;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace TrapShack.Core;

/// <summary>What one rule found during a scan.</summary>
public sealed class CleanScan
{
    public CleanRule Rule { get; init; } = null!;
    public List<string> Files { get; } = new();
    /// <summary>The size of each file in <see cref="Files"/>, same order, read while scanning so cleaning needn't ask again.</summary>
    public List<long> Sizes { get; } = new();
    public List<(string Key, string? Value)> Registry { get; } = new();
    public long Bytes { get; set; }
    public int Count => Files.Count + Registry.Count;
    public void Add(string file, long size) { Files.Add(file); Sizes.Add(size); Bytes += size; }

    /// <summary>Three significant figures throughout, so every size in a list lines up: 5.0 MB, 36.4 MB, 186 MB, 1.24 GB.</summary>
    public static string Format(long bytes)
    {
        static string Fig(double v, string unit) => (v < 100 ? v.ToString("0.0") : v.ToString("0")) + " " + unit;
        return bytes < 1024 ? $"{bytes} B"
             : bytes < 1024L * 1024 ? Fig(bytes / 1024.0, "KB")
             : bytes < 1024L * 1024 * 1024 ? Fig(bytes / (1024.0 * 1024), "MB")
             : Fig(bytes / (1024.0 * 1024 * 1024), "GB");
    }
}

/// <summary>What a clean did: things deleted, space freed, and things left because they're in use.</summary>
public readonly record struct CleanResult(int Count, long Bytes, int Left);

/// <summary>How far a clean is, for the page. It counts while files go, so a program with thousands of them doesn't look stuck.</summary>
public sealed class CleanMeter
{
    internal int DoneItems, GoneItems, LeftItems; internal long GoneBytes;
    /// <summary>Files looked at so far, whether they could go or not.</summary>
    public int Done => Volatile.Read(ref DoneItems);
    public int Count => Volatile.Read(ref GoneItems);
    public int Left => Volatile.Read(ref LeftItems);
    public long Bytes => Interlocked.Read(ref GoneBytes);
}

/// <summary>PC Cleaner at work: finds what a rule may clean, and deletes it when you press Clean.</summary>
public static class CleanerEngine
{
    // ------------------------------------------------------------------------------------------ scan (reads only)
    public static CleanScan Scan(CleanRule rule, CancellationToken token)
    {
        CleanSafety.LookAgain();
        var scan = new CleanScan { Rule = rule };
        var keep = KeptFiles(rule);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in rule.Targets)
        {
            // one place that can't be read doesn't stop the others
            try
            {
                var patterns = target.Pattern.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var folder in CleanPlaces.Find(target.Folder, followLinks: false).Where(Directory.Exists))
                    foreach (var file in Files(folder, patterns, keep, target.Reach != CleanReach.ThisFolder, token))
                        if (MayGo(file.Path, file.Written, file.Created, keep) && seen.Add(file.Path)) scan.Add(file.Path, file.Size);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { }
        }

        var keptKeys = KeptKeys(rule);
        scan.Registry.AddRange(rule.Registry.Where(r => MayGo(r, keptKeys) && CleanPlaces.InRegistry(r.KeyPath, r.ValueName))
            .Select(r => (r.KeyPath, r.ValueName)));
        return scan;
    }

    static bool MayGo(string file, DateTime written, DateTime created, List<(string Dir, string? Pattern)> keep)
    {
        if (IsExcluded(file, keep) || IsProtected(file) || CleanSafety.IsKept(file)) return false;
        var recent = DateTime.UtcNow.AddHours(-RecentHours);
        // something new in a Temp folder can belong to an installer that's still running or waits for a restart
        if ((written > recent || created > recent) && CleanSafety.InTemp(file)) return false;
        // Is a program using it? Asking for every file was the slow part of a scan, so only two kinds are asked about: files
        // written lately, and Windows' own logs, which are held open however old they are. Nothing uses what is in the
        // Recycle Bin, and there can be thousands of new files in it. Cleaning reports what it really freed.
        var mayBeInUse = written > recent || file.Contains(@"\winevt\", StringComparison.OrdinalIgnoreCase);
        return !mayBeInUse || InRecycleBin(file) || Deletable(file);
    }

    static bool MayGo(CleanRegItem item, List<CleanPlaces.RegPlace> kept) =>
        CleanSafety.RegistryAllowed(item.KeyPath, item.ValueName) && !kept.Any(CleanPlaces.RegPlace.Of(item.KeyPath).IsIn);

    const int RecentHours = 24;

    /// <summary>
    /// Every file under <paramref name="root"/> matching one of the patterns, with its size and last-write time read
    /// in the same pass (one directory read gives all three, instead of asking Windows again for every file).
    /// Patterns follow the same rules as Windows' own file search. Linked folders (junctions) are never followed,
    /// folders excluded by the rule are never entered, and folders Windows refuses to open are skipped.
    /// </summary>
    static IEnumerable<(string Path, long Size, DateTime Written, DateTime Created)> Files(string root, string[] patterns,
        List<(string Dir, string? Pattern)> excl, bool recurse, CancellationToken token)
    {
        var scanRoot = root.TrimEnd('\\') + "\\";
        if (excl.Any(r => r.Pattern == null && scanRoot.StartsWith(r.Dir, StringComparison.OrdinalIgnoreCase))) return Array.Empty<(string, long, DateTime, DateTime)>();
        var exprs = patterns.Select(FileSystemName.TranslateWin32Expression).ToArray();
        var skipDirs = excl.Where(r => r.Pattern == null).Select(r => r.Dir).ToArray();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recurse,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,          // hidden and system files are cleaned too, as before
            ReturnSpecialDirectories = false,
        };
        return new FileSystemEnumerable<(string, long, DateTime, DateTime)>(root,
            (ref FileSystemEntry e) => (e.ToFullPath(), e.Length, e.LastWriteTimeUtc.UtcDateTime, e.CreationTimeUtc.UtcDateTime), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
            {
                if (e.IsDirectory) return false;
                foreach (var x in exprs) if (FileSystemName.MatchesWin32Expression(x, e.FileName, ignoreCase: true)) return true;
                return false;
            },
            ShouldRecursePredicate = (ref FileSystemEntry e) =>
            {
                token.ThrowIfCancellationRequested();
                if ((e.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                if (skipDirs.Length == 0) return true;
                var full = e.ToFullPath() + "\\";
                foreach (var d in skipDirs) if (full.StartsWith(d, StringComparison.OrdinalIgnoreCase)) return false;
                return true;
            },
        };
    }

    // ------------------------------------------------------------------------------------------ clean (deletes)
    /// <summary>
    /// Deletes what a scan found, several files at once. When several rules are cleaned at the same
    /// time, pass one shared <paramref name="claimed"/> set so a file two rules both found is deleted and counted once.
    /// </summary>
    public static CleanResult Clean(CleanScan scan, CancellationToken token,
        System.Collections.Concurrent.ConcurrentDictionary<string, byte>? claimed = null, CleanMeter? meter = null)
    {
        CleanSafety.LookAgain();
        int count = 0, left = 0; long bytes = 0;
        var keptKeys = KeptKeys(scan.Rule);
        var haveSizes = scan.Sizes.Count == scan.Files.Count;

        meter ??= new();
        void One(int i)
        {
            var f = scan.Files[i];
            try
            {
                if (claimed != null && !claimed.TryAdd(f, 0)) return;
                if (IsProtected(f) || CleanSafety.IsKept(f)) return;   // checked again right before deleting
                var size = haveSizes ? scan.Sizes[i] : new FileInfo(f).Length;
                if (!DeleteFile(f)) return;   // already gone: nothing freed
                Interlocked.Increment(ref count); Interlocked.Increment(ref meter.GoneItems);
                Interlocked.Add(ref bytes, size); Interlocked.Add(ref meter.GoneBytes, size);
            }
            catch { if (File.Exists(f)) { Interlocked.Increment(ref left); Interlocked.Increment(ref meter.LeftItems); } }   // a running program is using it
            finally { Interlocked.Increment(ref meter.DoneItems); }
        }

        Parallel.For(0, scan.Files.Count, new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = AtOnce }, One);

        foreach (var (key, value) in scan.Registry)
        {
            if (claimed != null && !claimed.TryAdd($"registry:{key}|{value}", 0)) continue;
            try { if (DeleteReg(new(key, value), keptKeys)) { count++; Interlocked.Increment(ref meter.GoneItems); } }
            catch { left++; Interlocked.Increment(ref meter.LeftItems); }
        }
        foreach (var target in scan.Rule.Targets.Where(t => t.Reach == CleanReach.SubfoldersThenFolder))
            PruneEmpty(CleanPlaces.Find(target.Folder, followLinks: false));
        var binned = scan.Files.Where(InRecycleBin).ToList();
        if (binned.Count > 0)
        {
            PruneRecycleBin(binned);
            try { SHUpdateRecycleBinIcon(); } catch { }
        }
        return new(count, bytes, left);
    }

    /// <summary>
    /// Empties these Temp folders, the folders themselves stay. Files in use are left, and so is what Windows replaces at the
    /// next restart. A link to a folder elsewhere is never followed.
    /// </summary>
    public static CleanResult EmptyTemp(IEnumerable<string?> roots)
    {
        var total = new CleanResult(0, 0, 0);
        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r) && Path.IsPathFullyQualified(r)).Select(r => Path.GetFullPath(r!).TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            try
            {
                if (!Directory.Exists(root)) continue;
                if (HoldsMore(root)) { Log.Error($"{root} is set as the Temp folder, but it holds more than temporary files, so it was left alone."); continue; }
                // programs in one file (this app too) run from this one
                var keep = new List<(string Dir, string? Pattern)> { (root + @"\.net\", null) };
                var scan = new CleanScan { Rule = new CleanRule { Name = "Temp" } };
                foreach (var f in Files(root, new[] { "*" }, keep, true, default)) scan.Add(f.Path, f.Size);
                var r = Clean(scan, default);
                PruneEmpty(Directory.GetDirectories(root).Where(d => !Path.GetFileName(d).Equals(".net", StringComparison.OrdinalIgnoreCase)));
                total = new(total.Count + r.Count, total.Bytes + r.Bytes, total.Left + r.Left);
            }
            catch (Exception ex) { Log.Error($"Emptying {root}: {ex.Message}"); }
        return total;
    }

    /// <summary>True for a drive itself and for every folder that has Windows, programs or somebody's files in it: a wrong TEMP setting must not empty those.</summary>
    internal static bool HoldsMore(string folder) =>
        Path.GetPathRoot(folder)?.TrimEnd('\\').Equals(folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) != false
        || Enum.GetValues<Environment.SpecialFolder>().Distinct().Select(Environment.GetFolderPath).Where(p => p.Length > 0)
            .Any(p => (p.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// How many files or folders go at the same time. More than eight is no faster on an SSD; a hard disk would only have
    /// to jump back and forth more.
    /// </summary>
    internal static int AtOnce => Math.Clamp(Environment.ProcessorCount, 2, HardDisk ? 4 : 8);
    /// <summary>Set once the app knows Windows is on a hard disk.</summary>
    internal static bool HardDisk;

    /// <summary>
    /// Deletes a file, read-only ones included. False when it was gone already. If it can't go it throws, and the file is
    /// left exactly as it was. Windows is asked once for a file, not first whether it is there and then to delete it.
    /// </summary>
    static bool DeleteFile(string f)
    {
        if (DeleteFileW(Exact(f))) return true;
        var why = Marshal.GetLastPInvokeError();
        if (why is 2 or 3) return false;   // no such file, no such folder
        if (why != 5 || !IsReadOnly(f)) throw new IOException("Windows didn't delete it.", why);
        var before = File.GetAttributes(f);
        try { File.SetAttributes(f, before & ~FileAttributes.ReadOnly); File.Delete(f); return true; }
        catch { try { File.SetAttributes(f, before); } catch { } throw; }
    }

    /// <summary>The path taken as it is written, however long, so a name ending in a dot can't turn into another file's.</summary>
    static string Exact(string path) => path.Length > 2 && path[1] == ':' && path[2] == '\\' && !path.Contains('/') ? @"\\?\" + path : path;

    static bool IsReadOnly(string f) { try { return (File.GetAttributes(f) & FileAttributes.ReadOnly) != 0; } catch { return false; } }

    /// <summary>Removes a value or a key with everything under it, except the parts the rule keeps. False when it was gone already.</summary>
    static bool DeleteReg(CleanRegItem item, List<CleanPlaces.RegPlace> kept)
    {
        if (!MayGo(item, kept)) return false;
        var place = CleanPlaces.RegPlace.Of(item.KeyPath);
        using var key = place.Key.Length == 0 ? null : place.Open(write: true);
        if (key == null) return false;
        if (item.ValueName is { } value)
        {
            if (key.GetValue(value) == null) return false;
            key.DeleteValue(value, false);
        }
        else if (kept.Any(k => k.IsIn(place))) EmptyExcept(key, place, kept);
        else place.Base!.DeleteSubKeyTree(place.Key, false);
        return true;
    }

    static void EmptyExcept(RegistryKey key, CleanPlaces.RegPlace place, List<CleanPlaces.RegPlace> kept)
    {
        foreach (var value in key.GetValueNames()) key.DeleteValue(value, false);
        foreach (var name in key.GetSubKeyNames())
        {
            var child = place with { Key = place.Key + "\\" + name };
            if (kept.Any(child.IsIn)) continue;
            if (!kept.Any(k => k.IsIn(child))) { key.DeleteSubKeyTree(name, false); continue; }
            using var open = key.OpenSubKey(name, true);
            if (open != null) EmptyExcept(open, child, kept);
        }
    }

    static bool InRecycleBin(string path) => path.Contains(RecycleBin, StringComparison.OrdinalIgnoreCase);
    const string RecycleBin = @"\$Recycle.Bin\";

    /// <summary>
    /// A deleted folder sits in the Recycle Bin as "$R…" with a small "$I…" file describing it. Once its files and that
    /// description are gone, the empty folders left over are removed too: Windows no longer shows them, and every later
    /// scan would have to walk through them. A folder that still has its description, or anything in it, stays.
    /// </summary>
    static void PruneRecycleBin(List<string> cleaned)
    {
        // thousands of files can come from one deleted folder: each folder is looked at once
        var tops = new HashSet<(string Account, string Name)>();
        foreach (var f in cleaned)
        {
            // X:\$Recycle.Bin\<account>\$Rxxxxxx\…
            var parts = f[(f.IndexOf(RecycleBin, StringComparison.OrdinalIgnoreCase) + RecycleBin.Length)..].Split('\\');
            if (parts.Length < 3 || !parts[1].StartsWith("$R", StringComparison.OrdinalIgnoreCase)) continue;
            var account = f[..(f.IndexOf(RecycleBin, StringComparison.OrdinalIgnoreCase) + RecycleBin.Length)] + parts[0];
            tops.Add((account, parts[1]));
        }
        PruneEmpty(tops.Where(t => !File.Exists(Path.Combine(t.Account, "$I" + t.Name[2..]))).Select(t => Path.Combine(t.Account, t.Name)));
    }

    /// <summary>
    /// Removes the empty folders in these, and these when nothing is left in them. The list is made from the top down, a level
    /// at a time, then emptied from the bottom up, so the folders of one level can all go at once. Windows itself refuses to
    /// remove a folder that has anything in it, so something put there meanwhile is safe.
    /// </summary>
    static void PruneEmpty(IEnumerable<string> paths)
    {
        var together = new ParallelOptions { MaxDegreeOfParallelism = AtOnce };
        // linked folders are never entered or removed; one folder that can't be read doesn't stop the rest
        var level = paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(p => Directory.Exists(p) && !CleanPlaces.IsLink(p) && !IsProtected(p + "\\")).ToList();
        var levels = new List<ConcurrentBag<string>>();
        while (level.Count > 0)
        {
            var next = new ConcurrentBag<string>();
            var here = new ConcurrentBag<string>();   // the ones with no files in them
            Parallel.ForEach(level, together, folder =>
            {
                var files = false;
                try
                {
                    foreach (var d in new FileSystemEnumerable<(string Path, bool Folder, bool Link)>(folder,
                        (ref FileSystemEntry e) => (e.IsDirectory ? e.ToFullPath() : "", e.IsDirectory, (e.Attributes & FileAttributes.ReparsePoint) != 0),
                        new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
                    {
                        if (!d.Folder || d.Link || IsProtected(d.Path + "\\")) files = true;
                        else next.Add(d.Path);
                    }
                }
                catch { files = true; }
                if (!files) here.Add(folder);
            });
            levels.Add(here);
            level = next.ToList();
        }
        for (var i = levels.Count - 1; i >= 0; i--) Parallel.ForEach(levels[i], together, folder => RemoveDirectoryW(Exact(folder)));
    }

    // ------------------------------------------------------------------------------------------ helpers
    static List<(string Dir, string? Pattern)> KeptFiles(CleanRule rule) =>
        rule.Keeps.Where(k => k.Kind != KeepKind.Registry)
            .SelectMany(k => CleanPlaces.Find(k.Where).Select(folder => (folder.TrimEnd('\\') + "\\", k.Pattern))).ToList();

    static List<CleanPlaces.RegPlace> KeptKeys(CleanRule rule) =>
        rule.Keeps.Where(k => k.Kind == KeepKind.Registry && k.Where.Length > 0).Select(k => CleanPlaces.RegPlace.Of(k.Where)).Distinct().ToList();

    static bool IsExcluded(string file, List<(string Dir, string? Pattern)> rules)
    {
        foreach (var (dir, pattern) in rules)
        {
            if (!file.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) continue;
            if (pattern == null) return true;
            if (pattern.Contains('*') || pattern.Contains('?'))
            { if (FileSystemName.MatchesSimpleExpression(pattern, Path.GetFileName(file), true)) return true; }
            else if (file[dir.Length..].Equals(pattern, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Paths never deleted whatever a rule says: browser extension storage breaks extensions when wiped, and the
    /// .net folder in Temp is where this app (and others like it) runs from.
    /// </summary>
    static readonly string[] Protected = { @"\IndexedDB\chrome-extension_", @"\Temp\.net\" };
    static bool IsProtected(string path) => Protected.Any(s => path.Contains(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>False when another program holds the file open without allowing delete (deleting it would fail anyway).</summary>
    static bool Deletable(string path)
    {
        const uint DELETE = 0x00010000, SHARE_ALL = 0x7, OPEN_EXISTING = 3;
        using var h = CreateFileW(path, DELETE, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        return !h.IsInvalid;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool DeleteFileW(string name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool RemoveDirectoryW(string name);

    [DllImport("shell32.dll")]
    static extern void SHUpdateRecycleBinIcon();
}
