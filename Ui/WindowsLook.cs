using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>
/// The part of the Sandbox test that looks at Windows itself. The other parts prove that a value is written and comes back;
/// only a picture shows what Windows makes of it. It takes the desktop, the taskbar, Start and a folder before anything is
/// applied, with everything applied and after undo, and warns about black boxes on icons, a taskbar or folder window that is
/// gone, and a desktop that doesn't come back. Only inside Windows Sandbox: it restarts File Explorer each time.
/// </summary>
internal sealed class WindowsLook
{
    const string Part = "How Windows looks";
    public const string Folder = "Windows pictures", Page = "Look here.html";

    // ============================================================================================ what a picture shows
    /// <summary>A picture as plain values: blue, green, red and one unused byte for each pixel.</summary>
    internal sealed record Shot(byte[] Px, int Width, int Height)
    {
        public bool IsBlack(int x, int y) { var i = (y * Width + x) * 4; return Px[i] <= 2 && Px[i + 1] <= 2 && Px[i + 2] <= 2; }
    }

    /// <summary>One icon. Box: the side of the biggest black square on it. Null when what is behind it is black too.</summary>
    internal sealed record Icon(string Name, int? Box);

    internal sealed record Stage(string Name, bool Undone, Shot Desktop, Shot? Explorer, List<Icon> Icons, Int32Rect? Taskbar, bool TaskbarHides);

    /// <summary>True when nothing can be seen: Windows doesn't draw the Sandbox while its window is minimised.</summary>
    internal static bool Empty(Shot s)
    {
        for (var i = 4; i < s.Px.Length; i += 4)
            if (Math.Abs(s.Px[i] - s.Px[0]) > 3 || Math.Abs(s.Px[i + 1] - s.Px[1]) > 3 || Math.Abs(s.Px[i + 2] - s.Px[2]) > 3) return false;
        return true;
    }

    /// <summary>The side of the biggest completely black square inside <paramref name="r"/>; null when the background is black as well.</summary>
    internal static int? BlackBox(Shot s, Int32Rect r)
    {
        int x0 = Math.Max(0, r.X), y0 = Math.Max(0, r.Y), x1 = Math.Min(s.Width, r.X + r.Width), y1 = Math.Min(s.Height, r.Y + r.Height);
        if (x1 - x0 < 4 || y1 - y0 < 4) return 0;
        int edge = 0, dark = 0;
        void Edge(int x, int y) { edge++; if (s.IsBlack(x, y)) dark++; }
        for (var x = x0; x < x1; x++) { Edge(x, y0); Edge(x, y1 - 1); }
        for (var y = y0; y < y1; y++) { Edge(x0, y); Edge(x1 - 1, y); }
        if (dark * 2 > edge) return null;

        // each value: the biggest black square that ends in this pixel
        var above = new int[x1 - x0 + 1];
        var best = 0;
        for (var y = y0; y < y1; y++)
        {
            var corner = 0;
            for (var x = x0; x < x1; x++)
            {
                var i = x - x0 + 1; var was = above[i];
                above[i] = s.IsBlack(x, y) ? 1 + Math.Min(corner, Math.Min(above[i], above[i - 1])) : 0;
                corner = was;
                best = Math.Max(best, above[i]);
            }
        }
        return best;
    }

    /// <summary>How much of a part of two pictures looks different, from 0 to 1, in blocks of 16 pixels.</summary>
    internal static double Different(Shot a, Shot b, Int32Rect r)
    {
        if (a.Width != b.Width || a.Height != b.Height) return 1;
        int blocks = 0, other = 0;
        for (var y = Math.Max(0, r.Y); y + 16 <= Math.Min(a.Height, r.Y + r.Height); y += 16)
            for (var x = Math.Max(0, r.X); x + 16 <= Math.Min(a.Width, r.X + r.Width); x += 16)
            {
                long sum = 0;
                for (var v = 0; v < 16; v++)
                    for (var i = ((y + v) * a.Width + x) * 4; i < ((y + v) * a.Width + x + 16) * 4; i++)
                        if (i % 4 != 3) sum += Math.Abs(a.Px[i] - b.Px[i]);
                blocks++; if (sum > 12 * 16 * 16 * 3) other++;
            }
        return blocks == 0 ? 0 : (double)other / blocks;
    }

    // ============================================================================================ the warnings
    /// <summary>What is wrong with the pictures. CHECK is something to look at that can be normal.</summary>
    internal static List<FullTest.Row> Judge(IReadOnlyList<Stage> stages)
    {
        var rows = new List<FullTest.Row>();
        if (stages.Count == 0) { rows.Add(new(Part, "Pictures of Windows", "FAIL", "no picture could be taken")); return rows; }
        var first = stages[0];
        foreach (var s in stages)
        {
            void Add(string what, string outcome, string detail) => rows.Add(new(Part, $"{s.Name}: {what}", outcome, detail));
            if (s.Taskbar == null) Add("taskbar", "FAIL", "the taskbar didn't come back within 30 seconds");
            else Add("taskbar", "PASS", s.TaskbarHides ? "there, and set to hide itself" : "there");
            if (Empty(s.Desktop)) { Add("pictures", "SKIP", "nothing could be seen: the Sandbox window was minimised, or this PC was locked"); continue; }
            Add("File Explorer", s.Explorer != null ? "PASS" : "FAIL", s.Explorer != null ? "a folder opens" : "a folder didn't open within 20 seconds");

            var told = s.Icons.Where(i => i.Box != null).ToList();
            // some icons have black in them: only what wasn't there before anything was applied counts
            var boxes = told.Where(i => i.Box >= 14 && (s == first || i.Box >= (first.Icons.FirstOrDefault(f => f.Name == i.Name)?.Box ?? 0) + 8)).ToList();
            if (told.Count == 0) Add("icons", "SKIP", s.Icons.Count == 0 ? "no icons were found on the desktop" : "the desktop is black, so a black box can't be told apart");
            else if (boxes.Count == 0) Add("icons", "PASS", $"no black boxes on {told.Count} icons");
            else Add("icons", s == first ? "CHECK" : "FAIL", (s == first ? "black in the icon before anything was applied: " : "a black box on: ") + string.Join(", ", boxes.Select(i => $"{i.Name} ({i.Box} pixels)")));

            if (!s.Undone || s == first || Empty(first.Desktop)) continue;
            var gone = first.Icons.Select(i => i.Name).Except(s.Icons.Select(i => i.Name)).ToList();
            Add("icons are back", gone.Count == 0 ? "PASS" : "FAIL", gone.Count == 0 ? "every icon from before is there" : "missing: " + string.Join(", ", gone));
            void Same(string what, double part, double most) =>
                Add(what + " as before", part <= most ? "PASS" : "CHECK", part <= most ? "looks the same as before" : $"{part:P0} of it looks different from before: compare the pictures");
            var bar = first.Taskbar ?? new Int32Rect(0, first.Desktop.Height, 0, 0);
            Same("desktop", Different(first.Desktop, s.Desktop, new(0, 0, first.Desktop.Width, bar.Y > first.Desktop.Height / 2 ? bar.Y : first.Desktop.Height)), 0.02);
            if (first.Taskbar != null && s.Taskbar != null)
                Same("taskbar", Different(first.Desktop, s.Desktop, bar with { Width = bar.Width * 3 / 4 }), 0.05);   // without the clock
            if (first.Explorer != null && s.Explorer != null)
                Same("folder", Different(first.Explorer, s.Explorer, new(0, 0, first.Explorer.Width, first.Explorer.Height)), 0.05);
        }
        return rows;
    }

    // ============================================================================================ the page
    static string FileOf(int at, string stage, string what) => $"{at + 1} {stage} - {what}.png";
    static readonly string[] Views = { "Desktop", "Start", "Folder" };

    internal static string Html(IReadOnlyList<string> stages, IReadOnlyList<FullTest.Row> rows, Func<string, bool> exists)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var sb = new StringBuilder("""
            <!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><title>How Windows looks</title><style>
            :root{color-scheme:light dark} body{font:15px/1.5 "Segoe UI",sans-serif;margin:24px} table{border-spacing:12px;margin-left:-12px}
            th{text-align:left;font-weight:600;vertical-align:top} td{vertical-align:top} img{width:440px;display:block;border:1px solid GrayText} li{margin:4px 0}
            </style></head><body><h1>How Windows looks</h1>

            """);
        var look = rows.Where(r => r.Outcome is "FAIL" or "CHECK").ToList();
        sb.AppendLine(look.Count == 0 ? "<p>Nothing odd was found. Look the pictures over yourself as well.</p>" : "<h2>Look at this first</h2><ul>");
        foreach (var r in look) sb.AppendLine($"<li><b>{(r.Outcome == "FAIL" ? "Wrong" : "Maybe")}: {E(r.Name)}</b><br>{E(r.Detail ?? "")}</li>");
        if (look.Count > 0) sb.AppendLine("</ul>");
        foreach (var r in rows.Where(r => r.Outcome == "SKIP")) sb.AppendLine($"<p>Not checked: {E(r.Name)}, {E(r.Detail ?? "")}</p>");
        sb.AppendLine("<p>Click a picture to see it in full size.</p><table><tr><th></th>" + string.Concat(stages.Select(s => $"<th>{E(s)}</th>")) + "</tr>");
        foreach (var v in Views)
        {
            sb.Append($"<tr><th>{v}</th>");
            for (var i = 0; i < stages.Count; i++)
            {
                var f = FileOf(i, stages[i], v); var link = Uri.EscapeDataString(f);
                sb.Append(exists(f) ? $"<td><a href=\"{link}\"><img src=\"{link}\" alt=\"{E(v + ", " + stages[i])}\"></a></td>" : "<td>No picture</td>");
            }
            sb.AppendLine("</tr>");
        }
        return sb.Append("</table></body></html>").ToString();
    }

    // ============================================================================================ taking them (Sandbox only)
    readonly string _dir;
    readonly List<Stage> _stages = new();
    readonly List<string> _names = new();
    readonly List<FullTest.Row> _trouble = new();
    static readonly string[] Programs = { "notepad.exe", "charmap.exe", "taskmgr.exe", "mstsc.exe" };
    static readonly string TestFolder = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "TrapShack look");
    static string OnDesktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public WindowsLook(string outDir)
    {
        if (!SelfTest.Allowed) throw new InvalidOperationException("Only inside Windows Sandbox.");
        Directory.CreateDirectory(_dir = Path.Combine(outDir, Folder));
        // shortcuts to look at: a fresh Sandbox has hardly any
        foreach (var at in new[] { OnDesktop, Directory.CreateDirectory(TestFolder).FullName })
            foreach (var p in Programs)
                try
                {
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                    var link = shell.CreateShortcut(Path.Combine(at, LinkName(p)));
                    link.TargetPath = Path.Combine(Environment.SystemDirectory, p); link.Save();
                }
                catch (Exception ex) { Log.Quiet("Look test: " + ex.Message); }
    }

    static string LinkName(string program) => "Look " + Path.GetFileNameWithoutExtension(program) + ".lnk";

    /// <summary>Restarts File Explorer, so everything that is set really shows, and takes the pictures. Never throws.</summary>
    public void Take(string name, bool undone = false)
    {
        var (finished, _, error) = FullTest.Within(TimeSpan.FromMinutes(3), () => TakeNow(name, undone));
        if (!finished || error != null) _trouble.Add(new(Part, $"{name}: pictures", "FAIL", error?.Message ?? "took over 3 minutes"));
    }

    void TakeNow(string name, bool undone)
    {
        var at = _names.Count; _names.Add(name);
        // the tool from Repair tools: saved icons gone, File Explorer closed
        Shell.PowerShell(UtilityCatalog.IconScript("$env:LOCALAPPDATA", "Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue"), 60_000);
        RepairVerdict.Taskbar(new(0, "", DateTime.Now));
        var bar = Wait(30, () => FindWindow("Shell_TrayWnd", null) is var h && h != 0 && IsWindowVisible(h) ? Rect(h) : null);
        var list = Wait(20, () => DesktopList() is var h && h != 0 ? (nint?)h : null);
        Thread.Sleep(4000);   // the icons and the pictures on the taskbar fill in

        var moved = MoveOwnWindows();
        nint folder = 0;
        try
        {
            Thread.Sleep(1000);
            var desktop = Screen();
            Save(desktop, at, name, "Desktop");
            var icons = list == null ? new() : Icons((nint)list, desktop, TreeScope.Children);

            Key(0x5B); Thread.Sleep(3000);          // the Windows key
            Save(Screen(), at, name, "Start");
            Key(0x1B); Thread.Sleep(800);           // Esc

            Shot? inside = null;
            CommandRunner.Open("explorer.exe", "\"" + TestFolder + "\"");
            folder = Wait(20, () => FindWindow("CabinetWClass", null) is var h && h != 0 && IsWindowVisible(h) ? (nint?)h : null) ?? 0;
            if (folder != 0)
            {
                SetWindowPos(folder, 0, 40, 40, 900, 560, 0x0040);
                Thread.Sleep(3000);
                var all = Screen();
                if (Rect(folder) is { } r && Cut(all, r) is { } cut) { inside = cut; Save(cut, at, name, "Folder"); }
                icons.AddRange(Icons(folder, all, TreeScope.Descendants).Select(i => i with { Name = i.Name + " in a folder" }));
            }
            var hides = new AppBar { Size = Marshal.SizeOf<AppBar>() };
            _stages.Add(new(name, undone, desktop, inside, icons, bar, (SHAppBarMessage(4, ref hides) & 1) != 0));
        }
        finally
        {
            if (folder != 0) PostMessage(folder, 0x0010, 0, 0);   // closes it
            foreach (var (h, r) in moved) SetWindowPos(h, 0, r.X, r.Y, 0, 0, 0x4015);
        }
    }

    /// <summary>Writes the page with all pictures beside each other and gives the warnings.</summary>
    public List<FullTest.Row> Finish()
    {
        List<FullTest.Row> rows;
        try { rows = Judge(_stages); } catch (Exception ex) { rows = new() { new(Part, "Pictures of Windows", "FAIL", ex.Message) }; }
        rows.AddRange(_trouble);
        File.WriteAllText(Path.Combine(_dir, Page), Html(_names, rows, f => File.Exists(Path.Combine(_dir, f))), Encoding.UTF8);
        foreach (var at in new[] { OnDesktop, TestFolder }) foreach (var p in Programs) try { File.Delete(Path.Combine(at, LinkName(p))); } catch { /* the Sandbox is wiped anyway */ }
        try { Directory.Delete(TestFolder); } catch { }
        return rows;
    }

    static T? Wait<T>(int seconds, Func<T?> look) where T : struct
    {
        for (var i = 0; i < seconds * 5; i++) { if (look() is { } found) return found; Thread.Sleep(200); }
        return null;
    }

    static List<Icon> Icons(nint window, Shot s, TreeScope where)
    {
        var got = FullTest.Within(TimeSpan.FromSeconds(20), () =>
        {
            var icons = new List<Icon>();
            foreach (AutomationElement e in AutomationElement.FromHandle(window).FindAll(where, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem)))
            {
                var r = e.Current.BoundingRectangle;
                if (!r.IsEmpty && r.Width > 0) icons.Add(new(e.Current.Name, BlackBox(s, new((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height))));
            }
            return icons;
        });
        return got.Value ?? new();
    }

    /// <summary>The list that holds the icons on the desktop.</summary>
    static nint DesktopList()
    {
        nint found = 0;
        EnumWindows((h, _) => { if (FindWindowEx(h, 0, "SHELLDLL_DefView", null) is var view && view != 0) found = FindWindowEx(view, 0, "SysListView32", null); return found == 0; }, 0);
        return found;
    }

    /// <summary>The test's own windows go off the screen for a moment, so they don't cover the desktop.</summary>
    static List<(nint, Int32Rect)> MoveOwnWindows()
    {
        var mine = new List<(nint, Int32Rect)>();
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var id); if (id == Environment.ProcessId && IsWindowVisible(h) && Rect(h) is { } r) mine.Add((h, r)); return true; }, 0);
        foreach (var (h, _) in mine) SetWindowPos(h, 0, -30000, -30000, 0, 0, 0x4015);   // same size and order, not activated, not waited for
        return mine;
    }

    internal static Shot Screen()
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        nint dc = GetDC(0), mem = CreateCompatibleDC(dc), bmp = CreateCompatibleBitmap(dc, w, h), was = SelectObject(mem, bmp);
        try
        {
            BitBlt(mem, 0, 0, w, h, dc, 0, 0, 0x00CC0020);
            SelectObject(mem, was);
            return Read(Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()));
        }
        finally { DeleteObject(bmp); DeleteDC(mem); ReleaseDC(0, dc); }
    }

    internal static Shot Read(BitmapSource from)
    {
        var plain = new FormatConvertedBitmap(from, PixelFormats.Bgr32, null, 0);
        var px = new byte[plain.PixelWidth * plain.PixelHeight * 4];
        plain.CopyPixels(px, plain.PixelWidth * 4, 0);
        return new(px, plain.PixelWidth, plain.PixelHeight);
    }

    internal static Shot? Cut(Shot s, Int32Rect r)
    {
        int x = Math.Max(0, r.X), y = Math.Max(0, r.Y), w = Math.Min(s.Width, r.X + r.Width) - x, h = Math.Min(s.Height, r.Y + r.Height) - y;
        if (w <= 0 || h <= 0) return null;
        var px = new byte[w * h * 4];
        for (var i = 0; i < h; i++) Buffer.BlockCopy(s.Px, ((y + i) * s.Width + x) * 4, px, i * w * 4, w * 4);
        return new(px, w, h);
    }

    void Save(Shot s, int at, string stage, string what)
    {
        using var f = File.Create(Path.Combine(_dir, FileOf(at, stage, what)));
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgr32, null, s.Px, s.Width * 4)));
        png.Save(f);
    }

    static void Key(byte key) { keybd_event(key, 0, 0, 0); Thread.Sleep(60); keybd_event(key, 0, 2, 0); }
    static Int32Rect? Rect(nint h) => GetWindowRect(h, out var r) && r.Right > r.Left && r.Bottom > r.Top ? new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;

    [StructLayout(LayoutKind.Sequential)] struct Sides { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct AppBar { public int Size; public nint Window; public int Message, Edge; public Sides Place; public nint Value; }
    delegate bool Each(nint window, nint value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindow(string kind, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint after, string kind, string? title);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, nint value);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Sides r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint how);
    [DllImport("user32.dll")] static extern bool PostMessage(nint window, uint message, nint a, nint b);
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint how, nint extra);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("shell32.dll")] static extern nint SHAppBarMessage(int message, ref AppBar data);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32.dll")] static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, int how);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint thing);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
}
