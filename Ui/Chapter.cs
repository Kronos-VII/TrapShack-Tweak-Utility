using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace TrapShack.Ui;

/// <summary>The big number at the top of a chapter side: "4/9" for how many are done, or "11 programs" for how many there are.</summary>
public static class Chapter
{
    static Run Lit(string s)
    {
        var r = new Run(s);
        r.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        return r;
    }

    /// <summary>Shows "done/total": the done part bright, the rest faint.</summary>
    public static void Count(TextBlock t, int done, int total)
    {
        t.Inlines.Clear();
        t.Inlines.Add(Lit(done.ToString()));
        t.Inlines.Add(new Run("/" + total));
        t.Visibility = Visibility.Visible;
    }

    /// <summary>Shows how many there are, with a small word after it.</summary>
    public static void Total(TextBlock t, int n, string one, string many)
    {
        t.Inlines.Clear();
        t.Inlines.Add(Lit(n.ToString()));
        t.Inlines.Add(new Run(" " + (n == 1 ? one : many)) { FontSize = 17, FontWeight = FontWeights.SemiBold });
        t.Visibility = Visibility.Visible;
    }

    public static void Hide(TextBlock t) => t.Visibility = Visibility.Collapsed;
}
