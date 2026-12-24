using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>A startup entry that was removed, with everything needed to put it back exactly as it was.</summary>
public sealed class RemovedStartup
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public DateTime When { get; set; }

    // an entry in a Run key
    public bool EveryUser { get; set; }
    public string RunKey { get; set; } = "";
    public string ValueName { get; set; } = "";
    public bool Expands { get; set; }              // the text holds names such as %ProgramFiles%
    public string Text { get; set; } = "";
    public string SwitchKey { get; set; } = "";    // Windows' own on/off flag for it
    public string? Switch { get; set; }

    // a scheduled one
    public string? TaskPath { get; set; }
    public string? TaskXml { get; set; }
    public string? TaskRights { get; set; }
    public int TaskLogon { get; set; }
}

/// <summary>
/// Removes startup entries whose program is no longer on the PC, and puts them back. The copy is saved before anything
/// is removed, and an entry whose program exists is never touched.
/// </summary>
public static class StartupRemoval
{
    static readonly object Gate = new();
    static string FilePath => Path.Combine(Log.Dir, "startup-removed.json");

    /// <summary>What was removed, newest first.</summary>
    public static List<RemovedStartup> All()
    {
        lock (Gate)
            try { return Load().OrderByDescending(r => r.When).ToList(); }
            catch (Exception ex) { Log.Error("Removed startup entries: " + ex.Message); return new(); }
    }

    static List<RemovedStartup> Load() => File.Exists(FilePath) ? JsonSerializer.Deserialize<List<RemovedStartup>>(SafeFile.Read(FilePath)) ?? new() : new();
    static void Save(List<RemovedStartup> list) { Directory.CreateDirectory(Log.Dir); SafeFile.Write(FilePath, JsonSerializer.Serialize(list)); }

    /// <summary>Windows itself says the program isn't there. "Not allowed to look" is no proof.</summary>
    internal static bool SurelyGone(string command)
    {
        if (!StartupApps.IsGone(command)) return false;
        command = Environment.ExpandEnvironmentVariables(command.Trim());
        var path = command.StartsWith('"') ? command.Split('"')[1] : command[..(command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) + 4)];
        try { File.GetAttributes(path); return false; }
        catch (Exception ex) { return ex is FileNotFoundException or DirectoryNotFoundException; }
    }

    /// <summary>Removes a leftover entry. Returns null, or what went wrong.</summary>
    public static string? Remove(StartupEntry e)
    {
        lock (Gate)
            try
            {
                if (!e.Leftover) return "Only an entry whose program is gone can be removed.";
                var copy = e.Kind == StartupKind.Task ? StartupMore.CopyTask(e.ApprovedName) : CopyRun(e);
                if (copy == null) return "Windows no longer lists this one.";
                if (!SurelyGone(copy.Command)) return "Its program is on this PC again.";
                copy.Name = e.Name;
                copy.When = DateTime.Now;

                // saved first: without a way back, nothing is removed
                var list = Load();
                list.Add(copy);
                Save(list);
                try
                {
                    if (copy.TaskPath != null) StartupMore.DeleteTask(copy.TaskPath);
                    else
                    {
                        using (var run = Root(copy).OpenSubKey(copy.RunKey, true)!) run.DeleteValue(copy.ValueName);
                        using var flags = Root(copy).OpenSubKey(copy.SwitchKey, true);
                        flags?.DeleteValue(copy.ValueName, false);
                    }
                }
                catch
                {
                    if (IsThere(copy)) { list.Remove(copy); Save(list); }   // still there, so there is nothing to put back
                    throw;
                }
                Log.Info("Startup entry removed: " + e.Name);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
    }

    /// <summary>Puts a removed entry back as it was, switched on or off as before. Returns null, or what went wrong.</summary>
    public static string? PutBack(RemovedStartup r)
    {
        lock (Gate)
            try
            {
                var list = Load();
                if (list.FirstOrDefault(x => x.When == r.When && x.Name == r.Name) is not { } saved) return "This one was already put back.";
                if (IsThere(saved)) return "Windows already has an entry with this name, so it was left alone.";
                if (saved.TaskPath != null) StartupMore.CreateTask(saved);
                else
                {
                    // the switch first: an entry that was off must not count as on for a moment
                    if (saved.Switch != null) using (var flags = Root(saved).CreateSubKey(saved.SwitchKey, true)) flags.SetValue(saved.ValueName, Convert.FromBase64String(saved.Switch), RegistryValueKind.Binary);
                    using var run = Root(saved).CreateSubKey(saved.RunKey, true);
                    run.SetValue(saved.ValueName, saved.Text, saved.Expands ? RegistryValueKind.ExpandString : RegistryValueKind.String);
                }
                list.Remove(saved);
                Save(list);
                Log.Info("Startup entry put back: " + r.Name);
                return null;
            }
            catch (Exception ex) { return ex.Message; }
    }

    static RegistryKey Root(RemovedStartup r) => r.EveryUser ? Registry.LocalMachine : Registry.CurrentUser;

    static bool IsThere(RemovedStartup r)
    {
        if (r.TaskPath != null) return StartupMore.HasTask(r.TaskPath);
        using var run = Root(r).OpenSubKey(r.RunKey);
        return run?.GetValue(r.ValueName) != null;
    }

    static RemovedStartup? CopyRun(StartupEntry e)
    {
        using var run = e.ApprovedRoot.OpenSubKey(e.RunKey);
        if (run?.GetValue(e.ApprovedName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string text) return null;
        using var flags = e.ApprovedRoot.OpenSubKey(e.ApprovedSub);
        return new RemovedStartup
        {
            Command = text, Text = text, Expands = run.GetValueKind(e.ApprovedName) == RegistryValueKind.ExpandString,
            EveryUser = e.ApprovedRoot.Name == Registry.LocalMachine.Name, RunKey = e.RunKey, ValueName = e.ApprovedName,
            SwitchKey = e.ApprovedSub, Switch = flags?.GetValue(e.ApprovedName) is byte[] b ? Convert.ToBase64String(b) : null,
        };
    }
}
