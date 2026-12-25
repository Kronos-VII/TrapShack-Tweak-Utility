using System.Runtime.InteropServices;
using System.Text;

namespace TrapShack.Core;

/// <summary>
/// Notices when a program TrapShack started (or one that program started) opens a window: some uninstallers can't work
/// silently and wait for a click, in a window that may lie behind this one. Only looks, and can bring it to the front.
/// </summary>
public sealed class OwnWindow
{
    readonly HashSet<uint> _family;
    /// <summary>What was open already. Windows uses process numbers again, so one of these could seem to belong to it.</summary>
    readonly HashSet<uint> _others;

    public OwnWindow(int process)
    {
        _family = new() { (uint)process };
        _others = Processes().Select(p => p.Id).ToHashSet();
    }

    /// <summary>The window it has open now, or zero. Programs that already ended still count as parents of what they started.</summary>
    public IntPtr Find()
    {
        Grow();
        var hit = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var id);
            if (!_family.Contains(id) || !IsWindowVisible(h) || GetWindowTextLengthW(h) == 0) return true;
            // a console a helper happens to run in asks nothing
            var kind = new StringBuilder(64);
            GetClassNameW(h, kind, kind.Capacity);
            if (kind.ToString() is "ConsoleWindowClass" or "PseudoConsoleWindow") return true;
            hit = h;
            return false;
        }, IntPtr.Zero);
        return hit;
    }

    public static void ToFront(IntPtr window) => SetForegroundWindow(window);

    /// <summary>TrapShack is started while it is open already: that window comes to the front. False when there is none to show.</summary>
    public static bool ShowOpenCopy()
    {
        var kind = $"HwndWrapper[{AppDomain.CurrentDomain.FriendlyName};";   // how WPF names this app's windows, whatever its file is called
        var main = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var id);
            if (id == Environment.ProcessId || !IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero || GetWindowTextLengthW(h) == 0) return true;   // 4 = the window it belongs to
            var name = new StringBuilder(256);
            GetClassNameW(h, name, name.Capacity);
            if (!name.ToString().StartsWith(kind, StringComparison.Ordinal)) return true;
            main = h;
            return false;
        }, IntPtr.Zero);
        if (main == IntPtr.Zero) return false;
        if (IsIconic(main)) ShowWindow(main, 9);   // 9 = as it was before it was minimised
        SetForegroundWindow(GetLastActivePopup(main));   // a question it is asking lies on top
        return true;
    }

    void Grow()
    {
        var links = Processes();
        for (var before = -1; before != _family.Count;)
        {
            before = _family.Count;
            foreach (var (id, parent) in links) if (_family.Contains(parent) && !_others.Contains(id)) _family.Add(id);
        }
    }

    static List<(uint Id, uint Parent)> Processes()
    {
        var links = new List<(uint Id, uint Parent)>();
        var all = CreateToolhelp32Snapshot(2, 0);   // 2 = every process
        if (all == new IntPtr(-1)) return links;
        try
        {
            var e = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
            for (var ok = Process32FirstW(all, ref e); ok; ok = Process32NextW(all, ref e)) links.Add((e.th32ProcessID, e.th32ParentProcessID));
            return links;
        }
        finally { CloseHandle(all); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PROCESSENTRY32W
    {
        public uint dwSize, cntUsage, th32ProcessID; public IntPtr th32DefaultHeapID; public uint th32ModuleID, cntThreads, th32ParentProcessID; public int pcPriClassBase; public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }
    delegate bool EachWindow(IntPtr window, IntPtr extra);
    [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, IntPtr extra);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint which);
    [DllImport("user32.dll")] static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint what, uint process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY32W entry);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
}
