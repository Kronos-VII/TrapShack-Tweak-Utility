using System.Windows;
using System.Windows.Controls;
using TrapShack.Core;
using TrapShack.Ui;

namespace TrapShack;

/// <summary>System info's PC card: a picture of the specs, shown first, then copied or saved.</summary>
public partial class MainWindow
{
    DateTime _cardClosed = DateTime.MinValue;

    void OnPcCard(object sender, RoutedEventArgs e)
    {
        // a click on the button while it is open has already closed it
        if (_info == null || (DateTime.Now - _cardClosed).TotalMilliseconds < 250) return;
        CardView.Child = new PcCard(_info, _sys);
        CardNote.Text = CardHint;
        CardPop.HorizontalOffset = PcCardBtn.ActualWidth - CardPanel.Width;   // right edges line up
        CardPop.IsOpen = true;
    }

    const string CardHint = "Copy it, then paste it into Discord. Your PC's name and network aren't on it.";

    void OnCardClosed(object? sender, EventArgs e) { _cardClosed = DateTime.Now; CardView.Child = null; }

    async void OnCardCopy(object sender, RoutedEventArgs e)
    {
        if (_info == null) return;
        try { CardNote.Text = await CopyAsync(PcCard.ForClipboard(PcCard.Picture(_info, _sys))) ? "Copied. Paste it with Ctrl + V." : "Another program is using the clipboard. Try again in a moment."; }
        catch (Exception ex) { Log.Error("PC card: " + ex); CardNote.Text = "The picture couldn't be copied. Save it instead."; }
    }

    void OnCardSave(object sender, RoutedEventArgs e)
    {
        if (_info == null) return;
        var info = _info;
        CardPop.IsOpen = false;   // it would close behind the window that asks where to save
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save PC card", Filter = "PNG picture (*.png)|*.png", FileName = "My PC.png",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            System.IO.File.WriteAllBytes(dlg.FileName, PcCard.Png(PcCard.Picture(info, _sys)));
            SetStatus($"PC card saved as {System.IO.Path.GetFileName(dlg.FileName)}");
            _ = SayOnCardButton("Saved", "\uE73E");
        }
        catch (Exception ex) { Log.Error("PC card: " + ex); _ = SayOnCardButton("Couldn't save", "\uE783"); }
    }

    int _cardStamp;
    async Task SayOnCardButton(string text, string glyph)
    {
        PcCardText.Text = text; PcCardIcon.Glyph = glyph; PcCardIcon.Visibility = Visibility.Visible;
        var stamp = ++_cardStamp;
        await Task.Delay(2500);
        if (stamp != _cardStamp) return;
        PcCardText.Text = "PC card"; PcCardIcon.Visibility = Visibility.Collapsed;
    }

    /// <summary>Puts something on the clipboard; another program can be holding it for a moment, so it tries a few times.</summary>
    static async Task<bool> CopyAsync(object data)
    {
        for (var i = 0; i < 5; i++)
        {
            try { Clipboard.SetDataObject(data, true); return true; }
            catch (System.Runtime.InteropServices.ExternalException) { await Task.Delay(80); }
        }
        return false;
    }

    /// <summary>For the pictures and checks: the opened panel, and the picture itself as it would be saved.</summary>
    internal (FrameworkElement Panel, byte[] Png)? CheckCard()
    {
        if (_info is not { Count: > 1 }) return null;
        CardNote.Text = CardHint;
        CardView.Child = new PcCard(_info, _sys);
        var panel = CardPanel;
        CardPop.Child = null;
        return (panel, PcCard.Png(PcCard.Picture(_info, _sys)));
    }

    /// <summary>Sandbox only: presses the real buttons of the PC card and the backgrounds, and looks at what came of it.</summary>
    internal async Task<List<FullTest.Row>> CheckNewButtonsAsync(string pictures)
    {
        var rows = new List<FullTest.Row>();
        void Say(string name, bool ok, string detail) => rows.Add(new("New buttons", name, ok ? "PASS" : "FAIL", detail));
        void Press(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        SelectNav("system");
        for (var i = 0; i < 60 && !PcCardBtn.IsEnabled; i++) await Task.Delay(500);
        Press(PcCardBtn); await Task.Delay(700);
        Say("PC card: opens", CardPop.IsOpen && CardView.Child is PcCard, "the panel is open with the card in it");
        OnCardCopy(this, new RoutedEventArgs()); await Task.Delay(900);
        var got = Clipboard.GetImage(); var png = Clipboard.GetData("PNG") as System.IO.Stream;
        Say("PC card: Copy picture", got is { PixelWidth: 1920, PixelHeight: 1080 } && png is { Length: > 10_000 } && CardNote.Text.StartsWith("Copied"), $"{got?.PixelWidth} x {got?.PixelHeight}, PNG {png?.Length} bytes, \"{CardNote.Text}\"");
        CardPop.IsOpen = false; await Task.Delay(400);
        Say("PC card: closes", CardView.Child == null, "nothing is kept once it is closed");
        Press(CopySpecsBtn); await Task.Delay(500);
        Say("Copy specs still works", Clipboard.GetText().StartsWith("```"), Clipboard.GetText());
        CheckOpen("settings:Appearance"); await Task.Delay(400);
        foreach (RadioButton key in GroundRow.Children.Cast<RadioButton>().Reverse())
        {
            Press(key); await Task.Delay(300);
            var page = ((System.Windows.Media.SolidColorBrush)FindResource("BgBrush")).Color;
            Say($"Background: {key.Content}", Settings.Load().Background == (string)key.Tag && page == Grounds.Shade(System.Windows.Media.Color.FromRgb(8, 8, 8), (string)key.Tag, (System.Windows.Media.Color)FindResource("AccentColor")), $"saved, and the page is {page}");
        }
        // the window comes back where it was: a second window of the same kind, moved, closed and opened again
        var kept = new Settings();
        Window Another() { var o = new Window { Title = "Place", Width = 700, Height = 500, WindowStartupLocation = WindowStartupLocation.CenterScreen }; WindowPlace.Keep(o, kept); o.Show(); return o; }
        var one = Another(); one.Left = 60; one.Top = 40; one.Width = 820; one.Height = 560; await Task.Delay(300);
        var left = WindowPlace.Read(one); one.Close();
        var two = Another(); await Task.Delay(300); var back = WindowPlace.Read(two);
        Say("Window: opens where it was", left != null && back == left && kept.Window == left, $"left at {left}, back at {back}");
        two.WindowState = WindowState.Maximized; await Task.Delay(300); two.Close();
        var three = Another(); await Task.Delay(300);
        var full = three.WindowState; three.WindowState = WindowState.Normal; await Task.Delay(300); var small = WindowPlace.Read(three);
        Say("Window: maximised stays maximised", full == WindowState.Maximized && small == left, $"{full}, and made smaller again it is at {small}");
        three.Close();
        kept.Window = new(-30000, -30000, 800, 600, false); var four = Another(); await Task.Delay(300); var seen = WindowPlace.Read(four); four.Close();
        Say("Window: a screen that is gone", seen is { Left: > -200, Top: > -200 }, $"it opens at {seen}");
        // the icon on the taskbar, photographed as Windows draws it
        void Shot(string name)
        {
            int w = (int)SystemParameters.PrimaryScreenWidth, h = (int)SystemParameters.PrimaryScreenHeight;
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this); w = (int)(w * dpi.DpiScaleX); h = (int)(h * dpi.DpiScaleY);
            using var pic = new System.Drawing.Bitmap(w, 100); using var g = System.Drawing.Graphics.FromImage(pic);
            g.CopyFromScreen(0, h - 100, 0, 0, pic.Size); pic.Save(System.IO.Path.Combine(pictures, name + ".png"));
        }
        var dock = ((IPageHost)this).Dock; dock.Begin("Example", new[] { ("One", ""), ("Two", "") }, true); await Task.Delay(300);
        var first = TaskbarItemInfo.ProgressState; dock.StartStep(0); dock.EndStep(0); await Task.Delay(1500);
        Say("Taskbar: fills up while it applies", first == System.Windows.Shell.TaskbarItemProgressState.Indeterminate && TaskbarItemInfo is { ProgressState: System.Windows.Shell.TaskbarItemProgressState.Normal, ProgressValue: > 0.4 and < 0.6 }, $"first {first}, then {TaskbarItemInfo.ProgressState} at {TaskbarItemInfo.ProgressValue}");
        Shot("Taskbar half");
        dock.Finish("Example", "Example", 2, 0, false); await Task.Delay(400);
        Say("Taskbar: done", TaskbarItemInfo.ProgressState == (IsActive ? System.Windows.Shell.TaskbarItemProgressState.None : System.Windows.Shell.TaskbarItemProgressState.Normal), $"{TaskbarItemInfo.ProgressState}, window in front: {IsActive}");
        Shot("Taskbar done"); dock.Dismiss();
        return rows;
    }

    internal void CheckCardDone() { CardView.Child = null; CardPop.Child = CardPanel; }
}
