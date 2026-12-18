using System.Windows;
using System.Windows.Controls;

namespace TrapShack.Ui;

/// <summary>The count on the card above a list ("4 of 9 installed", "7 tools"). With nothing to count, its pill goes away.</summary>
public static class Chapter
{
    public static void Count(TextBlock t, int done, int total, string word) => Show(t, $"{done} of {total} {word}", done > 0);

    public static void Total(TextBlock t, int n, string one, string many) => Show(t, $"{n} {(n == 1 ? one : many)}", false);

    public static void Hide(TextBlock t) => Show(t, "", false);

    /// <summary>A tick only when something in the list is done; a plain total gets a list mark.</summary>
    static void Show(TextBlock t, string text, bool done)
    {
        t.Text = text;
        if (t.Parent is not FrameworkElement pill) return;
        pill.Tag = done ? "tick" : "list";
        pill.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
    }
}
