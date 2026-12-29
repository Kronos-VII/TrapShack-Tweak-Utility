using System.Windows.Input;

namespace TrapShack.Ui;

/// <summary>
/// A plain row of a section: an icon, a name, a line about it and, where there is something to press, a button. For the few
/// rows that aren't settings, apps or files: "Every app is up to date", "Save my list". Its look is in Theme.xaml.
/// </summary>
public sealed class RowNote : Notify, IFindable
{
    public RowNote(string glyph, string title, string sub, string button = "", Action? press = null)
    {
        (Glyph, Title, _sub, Button) = (glyph, title, sub, button);
        Press = new Does(() => press?.Invoke());
    }
    public string Glyph { get; }
    public string Title { get; }
    string _sub;
    public string Sub { get => _sub; set { if (Set(ref _sub, value)) Raise(nameof(HasSub)); } }
    public bool HasSub => _sub.Length > 0;
    public string Button { get; }
    public bool HasButton => Button.Length > 0;
    public ICommand Press { get; }
    bool _ready = true;
    public bool Ready { get => _ready; set => Set(ref _ready, value); }
    string IFindable.Words => Title + "\n" + Sub;

    sealed class Does(Action what) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => what();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
