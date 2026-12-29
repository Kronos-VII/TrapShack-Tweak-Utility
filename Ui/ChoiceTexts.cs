namespace TrapShack.Ui;

/// <summary>The line under the name of each drop-down on Tweaks and Debloat: what it changes, in plain words.</summary>
public static class ChoiceTexts
{
    static readonly Dictionary<string, string> Lines = new()
    {
        ["Start layout"] = "How much of Start is pinned apps and how much is recommendations",
        ["Start menu size"] = "How much of the screen the Start menu takes up",
        ["All apps view in Start"] = "How Start lists all your apps",
        ["Alt+F4 shut down window"] = "What is already picked when you press Alt+F4 on the desktop",
        ["Taskbar position"] = "Which side of the screen the taskbar is on",
        ["Taskbar button size"] = "When the buttons on the taskbar are small",
        ["Taskbar search"] = "How search shows on the taskbar",
        ["Taskbar transparency"] = "Whether you can see your wallpaper through the taskbar",
        ["Taskbar preview delay"] = "How long you point at a taskbar button before its preview shows",
        ["Combine taskbar buttons"] = "Whether windows of the same app share one taskbar button",
        ["Combine buttons on other screens"] = "The same for the taskbar on your second and third screens",
        ["Show taskbar apps on"] = "Which taskbars show an open app when you have more than one screen",
        ["Browser tabs in Alt+Tab"] = "How many browser tabs show beside your windows when you press Alt+Tab",
        ["Desktop spotlight"] = "Microsoft's daily picture on your desktop, and the icon that comes with it",
        ["File Explorer opens to"] = "What you see first when you open File Explorer",
        ["Drive letters"] = "Where File Explorer puts the letter of a drive, such as C:",
        ["Opening folders"] = "Whether a folder opens in the same window or a new one",
        ["Opening items"] = "Whether files and folders open with one click or two",
        ["Typing in a folder"] = "What happens when you start typing in a File Explorer window",
        ["Folder path in the title bar"] = "How File Explorer names the folder you are in",
        ["Encrypted and compressed files"] = "Whether their names stand out in colour",
        ["Shortcut names"] = "What Windows calls a new shortcut",
        ["Icon cache size"] = "How much space Windows keeps for ready-made icons",
        ["Visual effects"] = "Which set of animations and shadows Windows uses",
    };

    /// <summary>Nothing for one without a line of its own; the checks make sure there is none.</summary>
    public static string? For(string title) => Lines.GetValueOrDefault(title);
}
