using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// The programs that open with Windows without being in a Run key or the Startup folder: apps from the Microsoft Store, and
/// programs that Task Scheduler starts. Switching one uses the switch Windows itself has for it, so it can always be put back.
/// </summary>
public static class StartupMore
{
    // ------------------------------------------------------------------------------------------ Store apps
    const string Model = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\";
    const string Packages = Model + @"Repository\Packages", AppData = Model + "SystemAppData";

    /// <summary>Windows' own values for a Store app's startup task: off, off by you, on, off by policy, on by policy.</summary>
    public static (bool On, bool Locked)? StoreState(object? value) => value is int n && n is >= 0 and <= 4 ? (n is 2 or 4, n is 3 or 4) : null;

    /// <summary>"Name_1.2.3.0_x64__publisher" → "Name_publisher"; null for the language and scale parts of an app.</summary>
    public static string? Family(string fullName) => fullName.Split('_') is { Length: 5 } p && p[3].Length == 0 ? p[0] + "_" + p[4] : null;

    /// <summary>The startup tasks an app's manifest declares: the id, and the name when it is written out in full.</summary>
    public static List<(string Id, string Name)> StoreTasks(XDocument manifest) => manifest.Descendants().Where(e => e.Name.LocalName == "StartupTask")
        .Select(e => (e.Attribute("TaskId")?.Value ?? "", Plain(e.Attribute("DisplayName")?.Value))).Where(t => t.Item1.Length > 0).ToList();

    static string Plain(string? text) => text == null || text.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? "" : text.Trim();

    internal static List<StartupEntry> StoreApps()
    {
        var list = new List<StartupEntry>();
        try
        {
            using var packages = Registry.CurrentUser.OpenSubKey(Packages);
            using var data = Registry.CurrentUser.OpenSubKey(AppData);
            if (packages == null || data == null) return list;
            foreach (var full in packages.GetSubKeyNames())
            {
                try
                {
                    if (Family(full) is not { } family) continue;
                    using var known = data.OpenSubKey(family);
                    if (known == null) continue;
                    var ids = known.GetSubKeyNames().Where(id => { using var t = known.OpenSubKey(id); return StoreState(t?.GetValue("State")) != null; }).ToList();
                    if (ids.Count == 0) continue;
                    using var package = packages.OpenSubKey(full);
                    var home = package?.GetValue("PackageRootFolder") as string;
                    if (string.IsNullOrEmpty(home)) continue;
                    var manifest = Path.Combine(home, "AppxManifest.xml");
                    if (!File.Exists(manifest)) continue;   // an older version that is already gone
                    var doc = XDocument.Load(manifest);
                    var tasks = StoreTasks(doc).Where(t => ids.Contains(t.Id, StringComparer.OrdinalIgnoreCase)).ToList();
                    var app = Spoken(package?.GetValue("DisplayName") as string, full);
                    if (app.Length == 0) app = StartupApps.Tidy(family.Split('_')[0].Split('.')[^1]);
                    var maker = Plain(doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "PublisherDisplayName")?.Value);
                    foreach (var (id, name) in tasks)
                    {
                        var key = $@"{AppData}\{family}\{id}";
                        if (list.Any(e => e.ApprovedSub.Equals(key, StringComparison.OrdinalIgnoreCase))) continue;
                        using var t = known.OpenSubKey(id);
                        if (StoreState(t?.GetValue("State")) is not { } state) continue;
                        list.Add(new StartupEntry
                        {
                            Kind = StartupKind.Store, Name = tasks.Count > 1 && name.Length > 0 && name != app ? $"{app}: {name}" : app, Publisher = maker, Command = app + ", from the Microsoft Store",
                            Where = state.Locked ? "Microsoft Store app, set by your organisation" : "Microsoft Store app", Locked = state.Locked,
                            FilePath = AppxLogo.Find(home), ApprovedSub = key, ApprovedName = id, Enabled = state.On,
                        });
                    }
                }
                catch (Exception ex) { Log.Quiet($"Startup: skipped {full}: {ex.Message}"); }
            }
        }
        catch (Exception ex) { Log.Error("Reading Store startup apps: " + ex.Message); }
        return list;
    }

    /// <summary>Switches a Store app's startup task the way Task Manager does, and reads it back.</summary>
    internal static string? SetStore(string key, bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key, true);
        if (k == null || StoreState(k.GetValue("State")) is not { } now) return "Windows no longer lists this app.";
        if (now.Locked) return "Your organisation decides this one.";
        if (now.On == on) return null;
        k.SetValue("State", on ? 2 : 1, RegistryValueKind.DWord);
        k.SetValue("UserEnabledStartupOnce", 1, RegistryValueKind.DWord);
        if (!on) k.SetValue("LastDisabledTime", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), RegistryValueKind.QWord);
        return StoreState(k.GetValue("State"))?.On == on ? null : "Windows kept the old setting.";
    }

    /// <summary>An app's name as Start shows it: Windows keeps most of them as a reference to the app's own language file.</summary>
    static string Spoken(string? name, string fullName)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        foreach (var source in Sources(name, fullName))
        {
            var text = new StringBuilder(512);
            if (SHLoadIndirectString(source, text, text.Capacity, IntPtr.Zero) == 0 && Plain(text.ToString()) is { Length: > 0 } said && !said.StartsWith('@')) return said;
        }
        return name.StartsWith('@') ? "" : Plain(name);
    }

    /// <summary>The places an app keeps a name such as "ms-resource:AppTitle", in the way Windows wants to be asked.</summary>
    public static IEnumerable<string> Sources(string name, string fullName)
    {
        const string mark = "ms-resource:";
        if (name.StartsWith('@')) { yield return name; yield break; }
        if (!name.StartsWith(mark, StringComparison.OrdinalIgnoreCase)) yield break;
        var key = name[mark.Length..];
        if (key.StartsWith("//")) { yield return $"@{{{fullName}?{name}}}"; yield break; }
        var app = fullName.Split('_')[0];
        if (!key.StartsWith('/')) yield return $"@{{{fullName}?{mark}//{app}/Resources/{key}}}";
        yield return $"@{{{fullName}?{mark}//{app}/{key.TrimStart('/')}}}";
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string source, StringBuilder text, int length, IntPtr reserved);

    // ------------------------------------------------------------------------------------------ Task Scheduler
    const int AtStartup = 8, AtSignIn = 9;

    /// <summary>Windows' own tasks all live here. They are never listed, so nobody can switch one off by mistake.</summary>
    public static bool IsWindowsTask(string path) => path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase);

    static dynamic Scheduler()
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Task Scheduler isn't available"))!;
        service.Connect();
        return service;
    }

    internal static List<StartupEntry> Scheduled()
    {
        var list = new List<StartupEntry>();
        try
        {
            void Walk(object folderObject)
            {
                dynamic folder = folderObject;
                foreach (dynamic task in folder.GetTasks(1))   // 1 = hidden ones too
                {
                    try { if (Entry((object)task) is { } e) list.Add(e); }
                    catch { /* one task that can't be read: skip it */ }
                }
                foreach (dynamic sub in folder.GetFolders(0))
                    if (!IsWindowsTask((string)sub.Path + "\\")) Walk((object)sub);
            }
            Walk((object)Scheduler().GetFolder("\\"));
        }
        catch (Exception ex) { Log.Error("Reading scheduled startup programs: " + ex.Message); }
        return list;
    }

    static StartupEntry? Entry(object taskObject)
    {
        dynamic task = taskObject;
        string path = task.Path;
        if (IsWindowsTask(path)) return null;
        dynamic plan = task.Definition;
        bool start = false, signIn = false;
        foreach (dynamic trigger in plan.Triggers)
        {
            if (!(bool)trigger.Enabled) continue;
            int type = trigger.Type;
            if (type == AtStartup) start = true;
            else if (type == AtSignIn && MeantForYou((string?)trigger.UserId)) signIn = true;
        }
        if (!start && !signIn) return null;
        foreach (dynamic action in plan.Actions)
        {
            if ((int)action.Type != 0) continue;   // 0 = starts a program
            string program = ((string?)action.Path ?? "").Trim(), args = ((string?)action.Arguments ?? "").Trim();
            if (program.Length == 0) continue;
            var command = program.StartsWith('"') || !program.Contains(' ') ? $"{program} {args}".Trim() : $"\"{program}\" {args}".Trim();
            var file = StartupApps.ExeFrom(command);
            string name = task.Name;
            return new StartupEntry
            {
                Kind = StartupKind.Task, Name = TaskName(name, file), Command = command, FilePath = file, Publisher = StartupApps.PublisherOf(file),
                Where = signIn ? "Scheduled for when you sign in" : "Scheduled for when Windows starts", ApprovedSub = path, ApprovedName = path, Enabled = (bool)task.Enabled,
                Saveable = (int)plan.Actions.Count == 1 && CanSave((int)plan.Principal.LogonType),
            };
        }
        return null;
    }

    /// <summary>A task's own name is often clearer than its program's, but not when it is a code: "TempMonitor_8", "{4F2C…}".</summary>
    static string TaskName(string task, string? file)
    {
        var tidy = Regex.Replace(task, @"([_\-]?\{?[0-9A-Fa-f]{8}-[0-9A-Fa-f\-]{27}\}?|_?S-1-5-[\d\-]+)$", "").Trim();
        return StartupApps.Friendly((tidy.Length > 0 ? tidy : task).Replace('_', ' '), tidy.Contains(' ') ? null : file);
    }

    /// <summary>A sign-in task without a user counts for everyone; one for another account isn't yours to see here.</summary>
    static bool MeantForYou(string? user)
    {
        if (string.IsNullOrWhiteSpace(user)) return true;
        using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        return user.Equals(me.User?.Value, StringComparison.OrdinalIgnoreCase) || user.Split('\\')[^1].Equals(me.Name.Split('\\')[^1], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Switches a task with Task Scheduler's own Enable and Disable, and reads it back.</summary>
    internal static string? SetTask(string path, bool on)
    {
        if (IsWindowsTask(path)) return "This one belongs to Windows.";
        dynamic folder = Scheduler().GetFolder("\\");
        dynamic task = folder.GetTask(path);
        task.Enabled = on;
        return (bool)folder.GetTask(path).Enabled == on ? null : "Windows kept the old setting.";
    }

    // ------------------------------------------------------------------------------------------ removing one and putting it back
    /// <summary>Signed-in person, group or Windows' own account. A task with a saved password can't be made again without it.</summary>
    static bool CanSave(int logon) => logon is 3 or 4 or 5;

    internal static bool HasTask(string path)
    {
        try { Scheduler().GetFolder("\\").GetTask(path); return true; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }

    /// <summary>Everything about a task, as Task Scheduler itself writes it down. Null when it isn't there.</summary>
    internal static RemovedStartup? CopyTask(string path)
    {
        if (IsWindowsTask(path) || !HasTask(path)) return null;
        dynamic task = Scheduler().GetFolder("\\").GetTask(path);
        dynamic plan = task.Definition;
        int logon = plan.Principal.LogonType;
        if ((int)plan.Actions.Count != 1 || !CanSave(logon) || Entry((object)task) is not { } e) return null;
        return new RemovedStartup { Command = e.Command, TaskPath = path, TaskXml = (string)task.Xml, TaskRights = (string)task.GetSecurityDescriptor(4), TaskLogon = logon };   // 4 = who may use it
    }

    internal static void DeleteTask(string path)
    {
        if (IsWindowsTask(path)) throw new InvalidOperationException("This one belongs to Windows.");
        Scheduler().GetFolder("\\").DeleteTask(path, 0);
    }

    internal static void CreateTask(RemovedStartup r)
    {
        // 2 = make a new one, never replace; the account it runs as is part of its text
        Scheduler().GetFolder("\\").RegisterTask(r.TaskPath, r.TaskXml, 2, null, null, r.TaskLogon, r.TaskRights);
    }
}
