using System.Windows;
using TrapShack.Ui;

namespace TrapShack.DryRun;

/// <summary>The Sandbox test's look at Windows, on made-up pictures. Nothing on this PC is touched or pictured.</summary>
static class WindowsLookChecks
{
    public static void Run(Action<bool, string> check)
    {
        const int W = 400, H = 300;
        WindowsLook.Shot Plain(byte b = 90, byte g = 60, byte r = 140) { var px = new byte[W * H * 4]; for (var i = 0; i < px.Length; i += 4) (px[i], px[i + 1], px[i + 2]) = ((byte)(b + i / 4 % W / 8), g, r); return new(px, W, H); }
        WindowsLook.Shot With(WindowsLook.Shot s, int x, int y, int side, byte v) { var px = (byte[])s.Px.Clone(); for (var j = y; j < y + side; j++) for (var i = x; i < x + side; i++) for (var c = 0; c < 3; c++) px[(j * W + i) * 4 + c] = v; return s with { Px = px }; }
        var item = new Int32Rect(10, 10, 76, 90); var clean = With(Plain(), 24, 14, 48, 200); var boxed = With(clean, 24, 30, 32, 0);
        check(WindowsLook.BlackBox(clean, item) == 0, "a clean icon has a black box");
        check(WindowsLook.BlackBox(boxed, item) == 32, $"a black box isn't measured ({WindowsLook.BlackBox(boxed, item)})");
        check(WindowsLook.BlackBox(With(clean, 24, 30, 32, 25), item) == 0, "dark grey counts as black");
        check(WindowsLook.BlackBox(With(Plain(), 0, 0, 200, 0), item) == null, "a black desktop counts as a box");
        check(WindowsLook.BlackBox(boxed, new(-50, -50, 40, 40)) == 0 && WindowsLook.BlackBox(boxed, new(380, 280, 200, 200)) == 0, "an icon off the screen isn't handled");
        check(WindowsLook.Empty(With(Plain(0, 0, 0) with { Px = new byte[W * H * 4] }, 0, 0, 1, 0)) && !WindowsLook.Empty(clean), "an empty picture isn't told apart");
        var whole = new Int32Rect(0, 0, W, H);
        check(WindowsLook.Different(clean, clean, whole) == 0 && WindowsLook.Different(clean, Plain(200), whole) > 0.9 && WindowsLook.Different(clean, new(new byte[16], 2, 2), whole) == 1, "how different two pictures are is wrong");
        check(WindowsLook.Cut(boxed, new(24, 30, 32, 32)) is { Width: 32, Height: 32 } cut && cut.IsBlack(0, 0) && cut.IsBlack(31, 31) && WindowsLook.Cut(boxed, new(900, 0, 5, 5)) == null, "a part is cut out wrong");

        var bar = new Int32Rect(0, 260, W, 40);
        WindowsLook.Stage S(string name, bool undone, WindowsLook.Shot d, params (string, int?)[] icons) => new(name, undone, d, clean, icons.Select(i => new WindowsLook.Icon(i.Item1, i.Item2)).ToList(), bar, false);
        string Said(params WindowsLook.Stage[] s) => string.Join("|", WindowsLook.Judge(s).Where(r => r.Outcome != "PASS").Select(r => r.Outcome + " " + r.Name));
        var before = S("Before", false, clean, ("A", 0), ("Dark", 20));
        void Is(string got, string want) => check(got == want, $"the warnings are wrong: '{got}' instead of '{want}'");
        Is(Said(before, S("On", false, Plain(200), ("A", 3), ("Dark", 20)), S("Off", true, clean, ("A", 0), ("Dark", 20))), "CHECK Before: icons");
        Is(Said(S("Before", false, clean, ("A", 0)), S("On", false, boxed, ("A", 32))), "FAIL On: icons");
        Is(Said(S("Before", false, clean, ("A", 0)), S("Off", true, Plain(200), ("A", 0))), "CHECK Off: desktop as before|CHECK Off: taskbar as before");
        Is(Said(S("Before", false, clean, ("A", 0), ("B", 0)), S("Off", true, clean, ("A", 0))), "FAIL Off: icons are back");
        Is(Said(S("Before", false, clean, ("A", 0)), S("On", false, clean, ("A", 0)) with { Taskbar = null, Explorer = null }), "FAIL On: taskbar|FAIL On: File Explorer");
        Is(Said(S("Before", false, clean, ("A", 0)), S("On", false, clean, ("A", null))), "SKIP On: icons");
        Is(Said(S("Before", false, clean, ("A", 0)), S("Off", true, new(new byte[W * H * 4], W, H))), "SKIP Off: pictures");
        Is(Said(), "FAIL Pictures of Windows");

        var html = WindowsLook.Html(new[] { "Before", "Home <on>" }, new FullTest.Row[] { new("x", "On: icons", "FAIL", "a <b> box"), new("x", "fine", "PASS") }, f => !f.Contains("Start"));
        check(html.Contains("Wrong: On: icons") && html.Contains("a &lt;b&gt; box") && !html.Contains("fine") && html.Contains("src=\"1%20Before%20-%20Desktop.png\"") && html.Contains("No picture") && html.Contains("Home &lt;on&gt;"), "the page with the pictures is wrong");
        var refused = false; try { _ = new WindowsLook("nowhere"); } catch (InvalidOperationException) { refused = true; }
        check(refused || SelfTest.Allowed, "it runs outside Windows Sandbox");
    }
}
