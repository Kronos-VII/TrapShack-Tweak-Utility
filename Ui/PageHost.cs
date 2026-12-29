using System.Windows;
using TrapShack.Core;

namespace TrapShack.Ui;

/// <summary>What the Apps and Debloat apps pages need from the main window.</summary>
public interface IPageHost
{
    Window Win { get; }
    Settings Cfg { get; }
    ProgressDock Dock { get; }
    bool Busy { get; set; }
    void SuggestRestart(string text);
    /// <summary>Opens a page by its menu key, or a place on one: "apps:updates", "settings:Profiles", "tool:dns-speed" (see PlaceSearch).</summary>
    void GoTo(string page);
    /// <summary>Runs one of the repair tools. True: it worked. False: something still needs doing. Null: it was stopped, or only opened a window.</summary>
    Task<bool?> RunTool(string id);
    /// <summary>Every setting, with whether it is on.</summary>
    IReadOnlyList<TweakVM> AllSettings { get; }
    /// <summary>Switches a setting on or off, the same as its own switch does.</summary>
    Task SwitchAsync(TweakVM setting, bool on);
    /// <summary>Asks, then puts these settings back as they were. Only those still on that TrapShack can undo.</summary>
    Task UndoAsync(IReadOnlyCollection<string> ids);
    bool CanUndo(TweakVM setting);
    /// <summary>How many settings TrapShack changed that it can put back.</summary>
    int UndoCount { get; }
    /// <summary>Asks, then puts back everything TrapShack changed: the same as Restore on the Dashboard.</summary>
    Task UndoEverythingAsync();
    /// <summary>You are getting a removed app back: a setting that removed it counts as switched off on purpose from now on.</summary>
    void AppComesBack(IReadOnlyCollection<string> packages);
    /// <summary>A registry backup was put back: reads every switch again, and what went off with it counts as meant.</summary>
    Task PutBackDoneAsync();
    /// <summary>Reads every switch from Windows again.</summary>
    void RecheckNow();
    /// <summary>What a search for the setting behind a problem would test now, and what is on but can't be tested.</summary>
    (List<TweakVM> Test, List<TweakVM> Not) HuntSettings { get; }
    /// <summary>One step of that search. The page shows <see cref="Settings.Hunt"/> afterwards.</summary>
    Task HuntAsync(HuntDo what);
}

/// <summary>What can be done in the search for the setting behind a problem.</summary>
public enum HuntDo { Start, Gone, Still, Back, Retry, Restarted, Stop }

/// <summary>True becomes Collapsed, false becomes Visible.</summary>
public sealed class InverseBoolToVisibility : System.Windows.Data.IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
        throw new NotSupportedException();
}
