using System.Windows;
using System.Windows.Input;

namespace TrapShack.Ui;

/// <summary>Themed replacement for MessageBox.</summary>
public partial class DialogWindow : Window
{
    public DialogWindow(string title, string message, string primary, string? secondary)
    {
        InitializeComponent();
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height);   // its buttons stay on a small or enlarged screen
        TitleText.Text = title;
        MessageText.Text = message;
        PrimaryButton.Content = primary;
        TitleIcon.Glyph = Dialogs.Glyph(primary, secondary == null);

        if (secondary == null) SecondaryButton.Visibility = Visibility.Collapsed;
        else SecondaryButton.Content = secondary;
    }

    /// <summary>Answers with the second button by itself after this many seconds, counting down on it.</summary>
    public void AnswerAfter(int seconds)
    {
        var text = SecondaryButton.Content;
        void Show() => SecondaryButton.Content = $"{text} ({seconds})";
        Show();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => { if (--seconds > 0) Show(); else { timer.Stop(); DialogResult = false; } };
        Closed += (_, _) => timer.Stop();
        Loaded += (_, _) => timer.Start();
    }

    void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    void OnPrimary(object sender, RoutedEventArgs e) => DialogResult = true;
    void OnSecondary(object sender, RoutedEventArgs e) => DialogResult = false;
}

public static class Dialogs
{
    /// <summary>
    /// Only set by the page check: instead of showing a question, it is noted down and answered "no" (Cancel), so
    /// nothing is ever started by a question the check can't answer.
    /// </summary>
    public static Action<string, string>? Intercept;

    /// <summary>The icon of a question goes by what its button does, so each kind of question is known at a glance.</summary>
    public static string Glyph(string act, bool telling = false) => telling ? "info" : act.Split(' ')[0] switch
    {
        "Uninstall" or "Remove" or "Delete" => "\uE74D",
        "Clean" => "broom",
        "Restart" => "restart",
        "Restore" or "Undo" or "Put" => "undo",
        "Install" or "Update" or "Download" => "down",
        "Create" => "history",
        "Apply" or "Turn" or "Run" => "\uE945",
        "Switch" => "\uE7E8",
        "Repair" => "wrench",
        _ => "help",
    };

    public static bool Confirm(Window owner, string title, string message, string ok = "Continue", string cancel = "Cancel")
    {
        if (Intercept != null) { Intercept(title, message); return false; }
        var d = new DialogWindow(title, message, ok, cancel) { Owner = owner };
        return d.ShowDialog() == true;
    }

    /// <summary>
    /// The question before settings change. Several are listed by section, each with a tick; a single one is just named.
    /// Null is no.
    /// </summary>
    public static Picked? Choose(Window owner, PickText text, IReadOnlyList<TweakVM> settings, PickShelf? shelf = null)
    {
        if (settings.Count == 1 && shelf is not { Optional.Count: > 0 })
            return Confirm(owner, text.Title, $"{text.Intro}\n\n•  {settings[0].Title}\n\n{text.Foot}".Trim(), text.Act) ? new(settings.ToList(), new(), new()) : null;
        if (Intercept != null) { Intercept(text.Title, text.Intro); return null; }
        var d = new PickWindow(text, settings, shelf) { Owner = owner };
        return d.ShowDialog() == true ? d.Result() : null;
    }

    /// <summary>The same question before apps or programs are removed. What is still ticked is in the window's Chosen.</summary>
    public static bool Choose(Window owner, PickWindow d)
    {
        if (Intercept != null) { Intercept(d.TitleText.Text, d.IntroText.Text); return false; }
        d.Owner = owner;
        return d.ShowDialog() == true;
    }

    /// <summary>A question that answers itself with no when nobody can see it.</summary>
    public static bool Keep(Window owner, string title, string message, string keep, string back, int seconds)
    {
        if (Intercept != null) { Intercept(title, message); return false; }
        var d = new DialogWindow(title, message, keep, back) { Owner = owner };
        d.AnswerAfter(seconds);
        return d.ShowDialog() == true;
    }

    public static void Info(Window owner, string title, string message)
    {
        if (Intercept != null) { Intercept(title, message); return; }
        var d = new DialogWindow(title, message, "OK", null) { Owner = owner };
        d.ShowDialog();
    }
}
