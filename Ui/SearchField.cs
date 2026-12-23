using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace TrapShack.Ui;

/// <summary>What every search box can do: Esc empties it, and so does the small cross that shows while there is text in it.</summary>
public static class SearchField
{
    public static readonly DependencyProperty OnProperty = DependencyProperty.RegisterAttached("On", typeof(bool), typeof(SearchField), new PropertyMetadata(false, (d, e) =>
    {
        if (d is not TextBox box) return;
        box.PreviewKeyDown -= OnKey;
        box.RemoveHandler(ButtonBase.ClickEvent, (RoutedEventHandler)OnCross);
        if (e.NewValue is not true) return;
        box.PreviewKeyDown += OnKey;
        box.AddHandler(ButtonBase.ClickEvent, (RoutedEventHandler)OnCross);
    }));
    public static bool GetOn(DependencyObject d) => (bool)d.GetValue(OnProperty);
    public static void SetOn(DependencyObject d, bool value) => d.SetValue(OnProperty, value);

    static void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || sender is not TextBox { Text.Length: > 0 } box) return;
        box.Text = "";
        e.Handled = true;
    }

    static void OnCross(object sender, RoutedEventArgs e)
    {
        var box = (TextBox)sender;
        box.Text = "";
        box.Focus();
        e.Handled = true;
    }
}
