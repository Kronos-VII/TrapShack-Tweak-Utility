namespace TrapShack.Core;

/// <summary>What the less obvious things in PC Cleaner are, in a few words. The names come from the rules list.</summary>
public static class CleanNotes
{
    static readonly Dictionary<string, string> Notes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".NET Framework"] = "Leftovers and logs of the parts many programs run on",
        [".NET Platform"] = "Small notes kept by Microsoft's tools for programmers",
        ["Microsoft DirectX Shader Cache"] = "Graphics code saved by your games",
        ["Windows Event Logs"] = "Windows' and programs' notes on problems",
        ["Microsoft Diagnostics and Recovery Toolkit"] = "A list of recently opened files",
        ["Microsoft DirectX"] = "A note of the last game that used a controller or mouse",
        ["Microsoft HTML Help"] = "Lists of recently opened help files",
        ["Microsoft Management Console"] = "A list of recently opened Windows tools",
        ["Microsoft PlayReady"] = "Temporary files from watching protected video",
        ["Microsoft Sticky Notes"] = "Temporary files. Your notes stay",
        ["Microsoft Store"] = "Temporary files of the Store. Your apps stay",
        ["Universal Windows Platform"] = "Temporary files of Store apps. Apps make them again",
        ["Cursor"] = "Temporary files and logs. Your projects and settings stay",
        ["Lunar Client"] = "Temporary files of its window. Your settings and mods stay",
        ["Prism Launcher"] = "Downloaded copies it can get again. Your worlds and mods stay",
        ["Visual Studio Code"] = "Temporary files and logs. Your projects and settings stay",
        ["VSCodium"] = "Temporary files and logs. Your projects and settings stay",
        ["Windows Cryptographic Services"] = "Saved certificate checks. Windows makes them again",
        ["Windows Device Manager"] = "An old index of drivers. Your drivers stay",
        ["Windows Error Reporting"] = "Reports of crashes that already happened",
        ["Windows Event Viewer"] = "Old logs of the Event Viewer window",
        ["Windows Font Cache"] = "A saved copy for showing fonts faster. Your fonts stay",
        ["Windows Image Acquisition"] = "A log of your scanner or camera",
        ["Windows Installer"] = "Unfinished leftovers from installing programs",
        ["Windows Language Libraries"] = "Temporary files of parts that Store apps share",
        ["Windows Lock Screen"] = "Temporary files of the lock screen",
        ["Windows Logs"] = "Windows' notes on what it did",
        ["Windows Mail and Calendar"] = "Temporary files. Your mail stays",
        ["Windows Media Extensions"] = "Temporary files of video and picture add-ons",
        ["Windows Notifications"] = "Saved pictures from notifications",
        ["Windows Package Manager"] = "Logs of winget, which installs programs",
        ["Windows Photos"] = "Temporary files of the Photos app. Your pictures stay",
        ["Windows PowerShell"] = "A saved index of its commands. Your command history stays",
        ["Windows Printing"] = "Logs of the print window",
        ["Windows Program Compatibility Assistant"] = "Logs about running older programs",
        ["Windows Recycle Bin"] = "Everything you put in the Recycle Bin",
        ["Windows Search"] = "Temporary files and search history. Your files stay",
        ["Windows Settings"] = "Temporary files of the Settings app. Your settings stay",
        ["Windows Snipping Tool"] = "Temporary copies of screenshots. Saved ones stay",
        ["Windows Subsystems"] = "Temporary files and logs of small parts of Windows",
        ["Windows Temporary Files"] = "Files programs left behind after using them",
        ["Windows Update"] = "Logs and downloads that updates no longer need",
    };

    public static IReadOnlyDictionary<string, string> All => Notes;
    public static string? For(string name) => Notes.GetValueOrDefault(name);
}
