using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>Opens the real window over a plain sheet for a few seconds and measures its corners on the screen: round in a window, square when it fills the screen, round again after.</summary>
static class ShapeChecks
{
    public static int Run(string? pictures)
    {
        Log.Dir = Directory.CreateTempSubdirectory("trapshack-shape-").FullName;
        System.Reflection.Assembly.SetEntryAssembly(typeof(App).Assembly);
        App.LayoutTest = true; MainWindow.CheckMode = true;
        var problems = new List<string>();
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) => { problems.Add("crash: " + e.Exception.Message); e.Handled = true; };
        app.Dispatcher.BeginInvoke(async () =>
        {
            try { await Look(problems, pictures); } catch (Exception ex) { problems.Add("stopped: " + ex); }
            app.Shutdown();
        });
        app.Run();
        foreach (var p in problems) Console.WriteLine("  FAIL: " + p);
        Console.WriteLine(problems.Count == 0 ? "PASSED: the window's shape" : $"FAILED: {problems.Count}");
        Environment.Exit(Math.Min(problems.Count, 100));
        return 0;
    }

    static async Task Look(List<string> problems, string? pictures)
    {
        void Check(bool ok, string what) { if (!ok) problems.Add(what); }
        Check(WindowShape.Possible, "this PC can't show round corners, so nothing was measured");
        var sheet = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = Brushes.Magenta, WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40, Width = 1160, Height = 760, Topmost = true, ShowActivated = false, ShowInTaskbar = false };
        sheet.Show();
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = 90, Top = 80, Width = 1060, Height = 680, Topmost = true, ShowActivated = false, ShowInTaskbar = false };
        w.Show(); await w.CheckReady.Task; w.CheckOpen("cleaner"); await Task.Delay(1500);

        foreach (var light in new[] { false, true })
        {
            TrapShack.Ui.ThemeMode.Apply(light); await Task.Delay(500);
            Measure(light ? "light" : "dark", true);
        }
        TrapShack.Ui.ThemeMode.Apply(false);
        w.BusyOverlay.Visibility = Visibility.Visible; await Task.Delay(400); Measure("while it is busy", true);
        w.BusyOverlay.Visibility = Visibility.Collapsed;
        w.Width = 1100; w.Height = 700; await Task.Delay(400); Measure("another size", true);
        w.WindowState = WindowState.Maximized; await Task.Delay(700);
        Check(w.WindowFill.CornerRadius.TopLeft == 0 && w.WindowEdge.Visibility != Visibility.Visible && w.Background is SolidColorBrush { Color.A: 255 }, "it isn't square and solid when it fills the screen");
        w.WindowState = WindowState.Normal; await Task.Delay(700); Measure("back in a window", true);
        w.Hide(); sheet.Close();

        void Measure(string when, bool round)
        {
            GetWindowRect(new WindowInteropHelper(w).Handle, out var r);
            var shot = Grab(r.Left - 6, r.Top - 6, r.Right - r.Left + 12, r.Bottom - r.Top + 12);
            if (pictures != null)
            {
                Directory.CreateDirectory(pictures);
                using var f = File.Create(Path.Combine(pictures, when + ".png"));
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(shot)); png.Save(f);
            }
            int wide = shot.PixelWidth, high = shot.PixelHeight; var px = new byte[wide * high * 4]; shot.CopyPixels(px, wide * 4, 0);
            // magenta is the sheet behind it: red and blue high, green low
            bool Behind(int x, int y) { var i = (y * wide + x) * 4; return px[i] > 200 && px[i + 1] < 60 && px[i + 2] > 200; }
            foreach (var (name, right, bottom) in new[] { ("top left", false, false), ("top right", true, false), ("bottom left", false, true), ("bottom right", true, true) })
            {
                int X(int d) => right ? wide - 7 - d : 6 + d; int Y(int d) => bottom ? high - 7 - d : 6 + d;
                Check(Behind(X(2), Y(2)) == round && Behind(X(0), Y(5)) == round, $"{when}: the {name} corner isn't {(round ? "round" : "square")}");
                Check(!Behind(X(7), Y(7)) && !Behind(X(0), Y(30)) && !Behind(X(30), Y(0)), $"{when}: there is a hole near the {name} corner");
            }
        }
    }

    static BitmapSource Grab(int x, int y, int w, int h)
    {
        var screen = GetDC(IntPtr.Zero); var mem = CreateCompatibleDC(screen); var bmp = CreateCompatibleBitmap(screen, w, h); var old = SelectObject(mem, bmp);
        try
        {
            BitBlt(mem, 0, 0, w, h, screen, x, y, 0x00CC0020);
            return new FormatConvertedBitmap(Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), PixelFormats.Bgr32, null, 0);
        }
        finally { SelectObject(mem, old); DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
    }

    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Box box);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int how);
}
