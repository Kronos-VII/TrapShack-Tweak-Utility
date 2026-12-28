using System.Windows;
using System.Windows.Shell;

namespace TrapShack.Ui;

/// <summary>
/// Fills the app's icon on the taskbar while something is being applied, cleaned, repaired or installed, so you can follow it from another
/// program. A job that ends while you are elsewhere stays marked, full or in yellow, until you come back. Everything here runs on the window's thread.
/// </summary>
public static class TaskbarProgress
{
    static Window? _window;
    static readonly List<(string Job, double Share)> _jobs = new();   // the newest last; that one is shown
    static bool _waiting;

    public static void Attach(Window w)
    {
        _window = w; _jobs.Clear(); _waiting = false;
        w.TaskbarItemInfo = new TaskbarItemInfo();
        w.Activated += (_, _) => { if (_waiting) { _waiting = false; Draw(); } };
    }

    /// <param name="share">0 to 1; below 0 when nobody can say how far it is.</param>
    public static void Show(string job, double share)
    {
        // whole percents are all the taskbar can show, so nothing is sent for less
        share = share < 0 || double.IsNaN(share) ? -1 : Math.Round(Math.Min(share, 1), 2);
        var i = _jobs.FindIndex(j => j.Job == job);
        if (i >= 0 && _jobs[i].Share == share) return;
        if (i >= 0) _jobs[i] = (job, share); else _jobs.Add((job, share));
        _waiting = false;
        Draw();
    }

    public static void End(string job, bool good = true)
    {
        if (_jobs.RemoveAll(j => j.Job == job) == 0) return;
        _waiting = _jobs.Count == 0 && !Here;
        Draw();
        if (_waiting && _window?.TaskbarItemInfo is { } bar) { bar.ProgressValue = 1; bar.ProgressState = good ? TaskbarItemProgressState.Normal : TaskbarItemProgressState.Paused; }
    }

    /// <summary>You are looking at the app: its window or one that belongs to it is in front.</summary>
    static bool Here => _window is { WindowState: not WindowState.Minimized } w && (w.IsActive || w.OwnedWindows.Cast<Window>().Any(o => o.IsActive));

    static void Draw()
    {
        if (_window?.TaskbarItemInfo is not { } bar) return;
        if (_jobs.Count == 0) { bar.ProgressState = TaskbarItemProgressState.None; bar.ProgressValue = 0; return; }
        var share = _jobs[^1].Share;
        bar.ProgressValue = Math.Max(0, share);
        bar.ProgressState = share <= 0 ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal;
    }
}
