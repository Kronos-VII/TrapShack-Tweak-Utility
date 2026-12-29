using System.Runtime.InteropServices;
using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace TrapShack.Core;

/// <summary>
/// One reversible change. Every action can: describe itself, say whether it is applicable on this PC,
/// detect whether it is currently applied, capture the original state, apply, and revert.
/// </summary>
public abstract class TweakAction
{
    public abstract string Describe();
    public virtual bool IsApplicable() => true;
    /// <summary>Whether a saved original can still be put back, also when this part no longer counts on this PC.</summary>
    public virtual bool CanPutBack() => IsApplicable();
    /// <summary>True while Windows doesn't say whether this part exists, so "not here" can't be believed.</summary>
    public virtual bool Unknown => false;
    /// <summary>False only for changes inside the signed-in account, which Windows allows without administrator rights.</summary>
    public virtual bool NeedsAdmin => true;
    public abstract bool IsApplied();
    /// <summary>Returns the original state as text (stored so Revert can restore it exactly).</summary>
    public abstract string? Capture();
    public abstract void Apply();
    /// <param name="saved">What Capture returned before the tweak was applied, or null if unknown.</param>
    public abstract void Revert(string? saved);
    /// <summary>
    /// What the self-test compares before applying and after undoing: the setting itself, without things that change on
    /// their own (whether a service happens to be running, whether a task is "Ready" or "Running" right now).
    /// </summary>
    public virtual string? TestState() => Capture();

    /// <summary>
    /// For two settings that share something, before this one is undone: the other one's saved original, corrected where it
    /// only saw this one's change. Null when it is right as it is. Without this, undoing them in the order they were
    /// applied would bring this one back at the end.
    /// </summary>
    /// <param name="theirs">What the other one saved.</param>
    /// <param name="mine">What this one saved, and is about to put back.</param>
    public virtual string? Corrected(TweakAction other, string theirs, string mine) => null;
}

// ---------------------------------------------------------------------------------------------
// Registry
// ---------------------------------------------------------------------------------------------

static class RegText
{
    /// <summary>
    /// A value and its kind as they can be written back. Windows also has values without a kind, and numbers of the wrong
    /// size, which .NET hands over as something else than their kind says.
    /// </summary>
    public static (RegistryValueKind Kind, string Text) Save(RegistryKey k, string name)
    {
        var kind = k.GetValueKind(name);
        return k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch
        {
            byte[] b => (kind == RegistryValueKind.None ? kind : RegistryValueKind.Binary, Convert.ToBase64String(b)),
            long l => (RegistryValueKind.QWord, l.ToString(CultureInfo.InvariantCulture)),
            string[] m => (kind, string.Join("\n", m)),
            var v => (kind, Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""),
        };
    }

    public static object Load(RegistryValueKind kind, string text) => kind switch
    {
        RegistryValueKind.DWord => int.Parse(text, CultureInfo.InvariantCulture),
        RegistryValueKind.QWord => long.Parse(text, CultureInfo.InvariantCulture),
        RegistryValueKind.Binary or RegistryValueKind.None => Convert.FromBase64String(text),
        RegistryValueKind.MultiString => text.Length == 0 ? Array.Empty<string>() : text.Split('\n'),
        _ => text,
    };

    public static string Hive(RegistryHive hive) => hive switch
    {
        RegistryHive.LocalMachine => "HKLM",
        RegistryHive.Users => "HKU",
        RegistryHive.ClassesRoot => "HKCR",
        _ => "HKCU",
    };
}

public sealed class RegistryAction : TweakAction
{
    readonly RegistryHive _hive;
    readonly string _path;
    readonly string _name;
    readonly RegistryValueKind _kind;
    readonly Func<object> _value;
    readonly object? _windowsDefault;
    readonly Func<object?, bool>? _matcher;
    readonly Func<bool>? _applicable;

    /// <param name="windowsDefault">
    /// Value to restore if no backup exists (for example the tweak was applied by another tool).
    /// Null means "delete the value", which is the Windows default for policy keys.
    /// </param>
    /// <param name="matcher">
    /// Optional smarter "is this already applied?" test, for values where several numbers mean the same thing.
    /// </param>
    public RegistryAction(RegistryHive hive, string path, string name, object value,
        RegistryValueKind kind = RegistryValueKind.DWord, object? windowsDefault = null,
        Func<object?, bool>? matcher = null, Func<bool>? applicable = null)
        : this(hive, path, name, () => value, kind, windowsDefault, matcher, applicable) { }

    public RegistryAction(RegistryHive hive, string path, string name, Func<object> value,
        RegistryValueKind kind = RegistryValueKind.DWord, object? windowsDefault = null,
        Func<object?, bool>? matcher = null, Func<bool>? applicable = null)
    {
        _hive = hive; _path = path; _name = name; _value = value; _kind = kind;
        _windowsDefault = CleanWindows.HasNoValue(ValueKey) ? null : windowsDefault; _matcher = matcher; _applicable = applicable;
    }

    public RegistryHive Hive => _hive;
    public string Path => _path;
    public string ValueName => _name;
    public RegistryValueKind Kind => _kind;
    public override bool NeedsAdmin => _hive != RegistryHive.CurrentUser;
    public override bool IsApplicable() => _applicable?.Invoke() ?? true;
    public override bool CanPutBack() => true;

    string HiveName => RegText.Hive(_hive);

    /// <summary>Which registry value this writes, and to what: used to find settings that would fight each other.</summary>
    public string ValueKey => $"{HiveName}\\{_path}|{_name}".ToLowerInvariant();
    public string TargetText => Display(_value());

    /// <summary>
    /// True when this still counts as on with the other one's value. Two settings like that can share a value: whichever
    /// is applied first, both stay on.
    /// </summary>
    public bool AlsoAccepts(RegistryAction other) => _matcher?.Invoke(other._value()) ?? false;

    /// <summary>For the tests: what "Windows default" puts back when there's no backup (null = the value is removed).</summary>
    public string? DefaultText => _windowsDefault == null ? null : Display(_windowsDefault);

    /// <summary>For the tests: true when the value as Windows has it now equals this setting's Windows default.</summary>
    public bool CurrentIsDefault(out string current)
    {
        var now = RegUtil.Read(_hive, _path, _name);
        current = now == null ? "(no value)" : Display(now);
        if (_windowsDefault == null) return now == null;
        if (now == null) return false;
        return Same(now, _windowsDefault) || string.Equals(Display(now), Display(_windowsDefault), StringComparison.OrdinalIgnoreCase);
    }

    public bool IsMachinePolicy =>
        _hive == RegistryHive.LocalMachine && _path.Contains("\\Policies\\", StringComparison.OrdinalIgnoreCase);

    public override string Describe() => $"{HiveName}\\{_path}  →  {_name} = {Display(_value())}";

    static string Display(object v) => v is byte[] b ? BitConverter.ToString(b).Replace('-', ' ') : v.ToString() ?? "";

    public override bool IsApplied() => IsOnWith(RegUtil.Read(_hive, _path, _name));

    /// <summary>Would this count as on if the registry value were this? Null: the value isn't there.</summary>
    public bool IsOnWith(object? value) => _matcher != null ? _matcher(value) : Same(value, _value());

    static bool Same(object? a, object b)
    {
        try
        {
            return (a, b) switch
            {
                (null, _) => false,
                (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
                (string x, string y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase),
                (int x, int y) => x == y,
                (long x, long y) => x == y,
                (string[] x, string[] y) => x.AsSpan().SequenceEqual(y),
                _ => false,
            };
        }
        catch { return false; }
    }

    public override string? Capture()
    {
        using var b = RegUtil.Base(_hive);
        using var k = b.OpenSubKey(_path);
        if (k == null || !k.GetValueNames().Any(n => string.Equals(n, _name, StringComparison.OrdinalIgnoreCase)))
            return "absent";

        var (kind, payload) = RegText.Save(k, _name);
        return $"{kind}|{payload}";
    }

    public override void Apply()
    {
        using var b = RegUtil.Base(_hive);
        using var k = b.CreateSubKey(_path, true) ?? throw new InvalidOperationException($"Cannot open {HiveName}\\{_path}");
        k.SetValue(_name, _value(), _kind);
    }

    public override void Revert(string? saved)
    {
        using var b = RegUtil.Base(_hive);

        if (saved == null)
        {
            if (_windowsDefault != null)
            {
                using var kd = b.CreateSubKey(_path, true);
                kd?.SetValue(_name, _windowsDefault, _kind);
            }
            else Delete(b);
            return;
        }

        if (saved == "absent") { Delete(b); return; }

        var sep = saved.IndexOf('|');
        if (sep < 0) { Delete(b); return; }
        var kind = Enum.Parse<RegistryValueKind>(saved[..sep]);
        var payload = saved[(sep + 1)..];

        using var k = b.CreateSubKey(_path, true);
        k?.SetValue(_name, RegText.Load(kind, payload), kind);
    }

    void Delete(RegistryKey b)
    {
        using var k = b.OpenSubKey(_path, true);
        k?.DeleteValue(_name, false);
    }
}

/// <summary>
/// Makes a registry value NOT exist (the Windows default for many policy and preference values).
/// Switching off puts back exactly what was there before.
/// </summary>
public sealed class RegistryDeleteAction : TweakAction
{
    readonly RegistryHive _hive;
    readonly string _path;
    readonly string _name;
    readonly RegistryAction _inner;

    public RegistryDeleteAction(RegistryHive hive, string path, string name,
        RegistryValueKind kind = RegistryValueKind.DWord, object? windowsDefault = null)
    {
        _hive = hive; _path = path; _name = name;
        _inner = new RegistryAction(hive, path, name, 0, kind, windowsDefault);
    }

    public RegistryHive Hive => _hive;
    public string Path => _path;
    public override bool NeedsAdmin => _hive != RegistryHive.CurrentUser;

    string HiveName => RegText.Hive(_hive);

    public override string Describe() => $"{HiveName}\\{_path}  →  {_name} removed (Windows default)";

    public string ValueName => _name;
    public string ValueKey => $"{HiveName}\\{_path}|{_name}".ToLowerInvariant();

    public override bool IsApplied() => RegUtil.Read(_hive, _path, _name) == null;

    public override string? Capture() => _inner.Capture();

    public override void Apply()
    {
        using var b = RegUtil.Base(_hive);
        using var k = b.OpenSubKey(_path, true);
        k?.DeleteValue(_name, false);
    }

    public override void Revert(string? saved) => _inner.Revert(saved);
}

/// <summary>
/// Sets or clears one bit of a binary registry value (Windows keeps several visual effects as bits of
/// UserPreferencesMask). Only that bit is touched, so several of these can share one value; switching off puts
/// exactly that bit back.
/// </summary>
public sealed class RegistryBitAction : TweakAction
{
    readonly RegistryHive _hive;
    readonly string _path, _name;
    readonly int _index;
    readonly byte _mask;
    readonly bool _set, _defaultSet;

    /// <param name="set">True sets the bit, false clears it.</param>
    /// <param name="defaultSet">The bit as Windows ships it (used only if no backup exists).</param>
    public RegistryBitAction(RegistryHive hive, string path, string name, int byteIndex, byte mask, bool set, bool defaultSet)
    {
        _hive = hive; _path = path; _name = name; _index = byteIndex; _mask = mask; _set = set; _defaultSet = defaultSet;
    }

    public RegistryHive Hive => _hive;
    public string Path => _path;
    public override bool NeedsAdmin => _hive != RegistryHive.CurrentUser;

    public string ValueName => _name;
    string HiveName => RegText.Hive(_hive);

    public override string Describe() => $"{HiveName}\\{_path}  →  {_name} byte {_index} bit 0x{_mask:X2} {(_set ? "on" : "off")}";

    /// <summary>The bit as it is now, or null when the value isn't there.</summary>
    bool? Bit() => RegUtil.Read(_hive, _path, _name) is byte[] b && b.Length > _index ? (b[_index] & _mask) != 0 : null;

    public override bool IsApplicable() => Bit() != null;

    public override bool IsApplied() => Bit() == _set;

    /// <summary>The same for a value that was saved earlier.</summary>
    public bool IsOnWith(object? value) => value is byte[] b && b.Length > _index && (b[_index] & _mask) != 0 == _set;

    public override string? Capture() => Bit() switch { true => "1", false => "0", _ => null };

    void Write(bool on)
    {
        using var root = RegUtil.Base(_hive);
        using var k = root.OpenSubKey(_path, true) ?? throw new InvalidOperationException($"Cannot open {HiveName}\\{_path}");
        if (k.GetValue(_name) is not byte[] b || b.Length <= _index) throw new InvalidOperationException($"{_name} isn't there to change.");
        b[_index] = (byte)(on ? b[_index] | _mask : b[_index] & ~_mask);
        k.SetValue(_name, b, RegistryValueKind.Binary);
    }

    /// <summary>A setting that writes the whole value saved it with this bit already changed.</summary>
    public override string? Corrected(TweakAction other, string theirs, string mine)
    {
        const string Kind = "Binary|";
        if (other is not RegistryAction r || r.Hive != _hive || !theirs.StartsWith(Kind, StringComparison.Ordinal)
            || !r.Path.Equals(_path, StringComparison.OrdinalIgnoreCase) || !r.ValueName.Equals(_name, StringComparison.OrdinalIgnoreCase)) return null;
        var b = Convert.FromBase64String(theirs[Kind.Length..]);
        if (b.Length <= _index) return null;
        b[_index] = (byte)(mine == "1" ? b[_index] | _mask : b[_index] & ~_mask);
        return Kind + Convert.ToBase64String(b);
    }

    public override void Apply() => Write(_set);

    public override void Revert(string? saved) => Write(saved == null ? _defaultSet : saved == "1");
}

/// <summary>
/// Makes a registry key exist or not exist (some Explorer items, such as the folders under This PC, are shown only
/// while their key is there). Switching off puts back whether it was there.
/// </summary>
public sealed class RegistryKeyAction : TweakAction
{
    readonly RegistryHive _hive;
    readonly string _path;
    readonly bool _present;

    public RegistryKeyAction(RegistryHive hive, string path, bool present) { _hive = hive; _path = path; _present = present; }

    public RegistryHive Hive => _hive;
    public string Path => _path;
    public override bool NeedsAdmin => _hive != RegistryHive.CurrentUser;

    string HiveName => RegText.Hive(_hive);

    public override string Describe() => $"{HiveName}\\{_path}  →  key {(_present ? "added" : "removed")}";

    public bool Present => _present;
    public override bool IsApplied() => RegUtil.KeyExists(_hive, _path) == _present;

    /// <summary>"absent", or "present" followed by the key's own values, so switching off puts back exactly that.</summary>
    public override string? Capture()
    {
        using var root = RegUtil.Base(_hive);
        using var k = root.OpenSubKey(_path);
        if (k == null) return "absent";
        var sb = new StringBuilder("present");
        foreach (var name in k.GetValueNames())
        {
            var (kind, text) = RegText.Save(k, name);
            var payload = kind is RegistryValueKind.Binary or RegistryValueKind.None ? text : Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            sb.Append('\n').Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(name))).Append('|').Append(kind).Append('|').Append(payload);
        }
        return sb.ToString();
    }

    public override void Apply()
    {
        using var root = RegUtil.Base(_hive);
        if (_present) { using var k = root.CreateSubKey(_path, true); return; }
        using (var k = root.OpenSubKey(_path))
        {
            if (k == null) return;
            // only a key without sub-keys is removed, so nothing that couldn't be put back is ever lost
            if (k.SubKeyCount > 0) throw new InvalidOperationException($"{HiveName}\\{_path} has sub-keys, so it was left alone.");
        }
        root.DeleteSubKey(_path, false);
    }

    public override void Revert(string? saved)
    {
        using var root = RegUtil.Base(_hive);
        if (saved == null) saved = _present ? "absent" : "present";
        if (saved == "absent")
        {
            using (var k = root.OpenSubKey(_path)) { if (k == null || k.SubKeyCount > 0) return; }
            root.DeleteSubKey(_path, false);
            return;
        }
        using var key = root.CreateSubKey(_path, true);
        foreach (var line in saved.Split('\n').Skip(1))
        {
            var parts = line.Split('|');
            if (parts.Length != 3) continue;
            var name = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]));
            var kind = Enum.Parse<RegistryValueKind>(parts[1]);
            var text = kind is RegistryValueKind.Binary or RegistryValueKind.None ? parts[2] : Encoding.UTF8.GetString(Convert.FromBase64String(parts[2]));
            key.SetValue(name, RegText.Load(kind, text), kind);
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Services
// ---------------------------------------------------------------------------------------------

public sealed class ServiceAction : TweakAction
{
    public const string Disabled = "disabled";
    readonly string _name;
    readonly string _target;
    readonly string _windowsDefault;
    readonly Func<bool>? _applicable;
    readonly bool _disabledCounts;

    /// <param name="windowsDefault">
    /// Startup type Windows ships with (sc.exe words: auto, delayed-auto, demand). Used only if no backup exists.
    /// </param>
    /// <param name="applicable">Optional extra condition: when it returns false this part is left out on this PC.</param>
    /// <param name="disabledCounts">A service that is switched off altogether also counts as done, so this never turns it back on.</param>
    public ServiceAction(string serviceName, string targetMode = Disabled, string windowsDefault = "demand", Func<bool>? applicable = null, bool disabledCounts = false)
    {
        _disabledCounts = disabledCounts;
        _name = serviceName; _target = targetMode; _windowsDefault = windowsDefault; _applicable = applicable;
    }

    /// <summary>The service this changes (the repair tool leaves services TrapShack manages alone).</summary>
    public string ServiceName => _name;
    public string TargetMode => _target;
    public string WindowsDefault => _windowsDefault;
    /// <summary>True when the service being switched off altogether also counts as this being on.</summary>
    public bool DisabledCounts => _disabledCounts;
    /// <summary>For the tests: the startup type the service has right now (sc.exe words), or null.</summary>
    public string? CurrentStartMode => CurrentMode();

    string KeyPath => $@"SYSTEM\CurrentControlSet\Services\{_name}";

    public override string Describe() => $"Service \"{_name}\"  →  startup type: {_target}";

    public override bool IsApplicable() => RegUtil.KeyExists(RegistryHive.LocalMachine, KeyPath) && (_applicable?.Invoke() ?? true);

    public override bool CanPutBack() => RegUtil.KeyExists(RegistryHive.LocalMachine, KeyPath);

    /// <summary>Current startup mode in the vocabulary sc.exe understands.</summary>
    string? CurrentMode()
    {
        var start = RegUtil.ReadInt(RegistryHive.LocalMachine, KeyPath, "Start");
        return start == null ? null : Mode(start.Value, RegUtil.ReadInt(RegistryHive.LocalMachine, KeyPath, "DelayedAutostart") == 1);
    }

    static string Mode(int start, bool delayed) => start switch
    {
        0 => "boot",
        1 => "system",
        2 => delayed ? "delayed-auto" : "auto",
        3 => "demand",
        _ => "disabled",
    };

    bool IsOnWith(string mode) => mode == _target || _disabledCounts && mode == Disabled;

    /// <summary>Would this count as on with the startup type a registry backup holds?</summary>
    public bool IsOnWith(int start, bool delayed) => IsOnWith(Mode(start, delayed));

    static string? StartWord(string number) => number switch { "0" => "boot", "1" => "system", "2" => "auto", "3" => "demand", "4" => "disabled", _ => null };

    bool IsRunning() => Shell.Run("sc.exe", $"query {_name}", 15_000).Output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);

    public override bool IsApplied() => CurrentMode() is { } mode && IsOnWith(mode);

    public override string? Capture() => $"{CurrentMode()}|{(IsRunning() ? 1 : 0)}";

    /// <summary>The other one was applied on top of this one, so it saved this one's startup type.</summary>
    public override string? Corrected(TweakAction other, string theirs, string mine) =>
        other is ServiceAction s && s._name.Equals(_name, StringComparison.OrdinalIgnoreCase) && s._target != _target
        && theirs.Split('|')[0] == _target && CurrentMode() != _target ? mine : null;

    public override string? TestState() => CurrentMode();

    public override void Apply()
    {
        var r = Shell.Run("sc.exe", $"config {_name} start= {_target}", 30_000);
        if (!r.Ok) throw new InvalidOperationException($"Windows didn't allow the change to its service {_name}: {(r.Output + r.Error).Trim()}");
        if (_target == Disabled) Shell.Run("sc.exe", $"stop {_name}", 30_000);
    }

    public override void Revert(string? saved)
    {
        // Without a backup, fall back to the startup type Windows ships with for this service.
        var mode = _windowsDefault;
        var wasRunning = false;
        if (!string.IsNullOrEmpty(saved))
        {
            var parts = saved.Split('|');
            // an older version saved this service as its registry number ("DWord|3")
            if (parts[0] == "DWord") mode = parts.Length > 1 ? StartWord(parts[1]) ?? mode : mode;
            else
            {
                if (parts[0] is "boot" or "system" or "auto" or "delayed-auto" or "demand" or "disabled") mode = parts[0];
                wasRunning = parts.Length > 1 && parts[1] == "1";
            }
        }

        var r = Shell.Run("sc.exe", $"config {_name} start= {mode}", 30_000);
        if (!r.Ok) throw new InvalidOperationException($"Windows didn't allow its service {_name} to be put back: {(r.Output + r.Error).Trim()}");
        if (wasRunning) Shell.Run("sc.exe", $"start {_name}", 30_000);
    }
}

// ---------------------------------------------------------------------------------------------
// Scheduled tasks
// ---------------------------------------------------------------------------------------------

public sealed class ScheduledTaskAction : TweakAction
{
    readonly string _fullPath;
    readonly bool _shippedOff;

    /// <param name="fullPath">Full task path, e.g. \Microsoft\Windows\Application Experience\ProgramDataUpdater</param>
    /// <param name="shippedOff">True for a task Windows itself ships switched off.</param>
    public ScheduledTaskAction(string fullPath, bool shippedOff = false) { _fullPath = fullPath; _shippedOff = shippedOff; }

    public override string Describe() => $"Scheduled task {_fullPath}  →  disabled";

    public override bool IsApplicable() => Caches.TasksValid && Caches.TaskState(_fullPath) != null;

    public override bool Unknown => !Caches.TasksValid;

    public override bool IsApplied() => string.Equals(Caches.TaskState(_fullPath), "Disabled", StringComparison.OrdinalIgnoreCase);

    public override string? Capture() => Caches.TaskState(_fullPath);

    public override string? TestState() => Caches.TaskState(_fullPath) is string s
        ? (string.Equals(s, "Disabled", StringComparison.OrdinalIgnoreCase) ? "Disabled" : "Enabled") : null;

    public override void Apply()
    {
        if (!Caches.SwitchTask(_fullPath, false))
        {
            var r = Shell.Run("schtasks.exe", $"/Change /TN \"{_fullPath}\" /DISABLE", 30_000);
            if (!r.Ok) throw new InvalidOperationException($"Windows didn't allow its scheduled task {_fullPath} to be turned off: {(r.Output + r.Error).Trim()}");
        }
        Caches.SetTaskState(_fullPath, "Disabled");
    }

    public override void Revert(string? saved)
    {
        // Only re-enable tasks that were enabled before we touched them.
        if (string.Equals(saved, "Disabled", StringComparison.OrdinalIgnoreCase) || (saved == null && _shippedOff)) return;
        if (!Caches.SwitchTask(_fullPath, true))
        {
            var r = Shell.Run("schtasks.exe", $"/Change /TN \"{_fullPath}\" /ENABLE", 30_000);
            if (!r.Ok) throw new InvalidOperationException($"Windows didn't allow its scheduled task {_fullPath} to be turned on again: {(r.Output + r.Error).Trim()}");
        }
        Caches.SetTaskState(_fullPath, saved ?? "Ready");
    }
}

// ---------------------------------------------------------------------------------------------
// Store apps
// ---------------------------------------------------------------------------------------------

public sealed class AppxAction : TweakAction
{
    readonly string[] _patterns;

    public AppxAction(params string[] patterns) => _patterns = patterns;

    public IReadOnlyList<string> Patterns => _patterns;

    public override string Describe() => "Remove apps: " + string.Join(", ", _patterns);

    public override bool IsApplicable() => Caches.AppxValid;

    public override bool IsApplied() => !Caches.AppxMatchesAny(_patterns);

    public override string? Capture() => null;

    public override void Apply() => Apply(null);

    /// <param name="remover">When several are removed after each other: the PowerShell they share.</param>
    internal void Apply(AppxRemover? remover)
    {
        var here = _patterns.Where(p => Caches.AppxMatchesAny(new[] { p })).ToList();
        var provisioned = Caches.MayBeProvisioned(_patterns);
        var r = remover?.Remove(_patterns, provisioned) ?? Shell.PowerShell(Script(_patterns, provisioned), 900_000);
        if (r.ExitCode != 0) Log.Error("App removal reported: " + (r.Error + r.Output).Trim());
        Caches.RefreshAppx();
        if (Caches.AppxValid && Caches.AppxMatchesAny(_patterns))
        {
            Log.Error($"Still there after removing it ({string.Join(", ", _patterns)}): {(r.Output + r.Error).Trim()}");
            throw new InvalidOperationException(WhyKept(r.Output + r.Error));
        }
        RemovedApps.Note(here);   // so Debloat apps can offer them back
    }

    /// <summary>
    /// First off the list for new accounts (afterwards Windows can't find it there any more), then off every account. What is still there afterwards gets a second try the way Microsoft describes it for apps that
    /// come as a bundle, and a last one for this account only. Windows' reason is printed when it still says no.
    /// </summary>
    /// <param name="provisioned">False when Windows wouldn't install any of these for a new account: asking takes seconds.</param>
    internal static string Script(IEnumerable<string> patterns, bool provisioned)
    {
        var names = string.Join(",", patterns.Select(p => "'" + p.Replace("'", "''") + "'"));
        return $$"""
            $names = @({{names}})
            {{(provisioned ? "$new = @(Get-AppxProvisionedPackage -Online)" : "$new = @()")}}
            {{Each}}
            exit 0
            """;
    }

    /// <summary>What is done for each of $names, with $new holding the apps for new accounts.</summary>
    internal const string Each = """
        foreach ($n in $names) {
          $Error.Clear()
          $new | Where-Object { $_.DisplayName -like $n } | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Out-Null
          Get-AppxPackage -AllUsers -Name $n | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue
          if (Get-AppxPackage -AllUsers -Name $n) { Get-AppxPackage -AllUsers -Name $n -PackageTypeFilter Bundle | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue }
          if (Get-AppxPackage -Name $n) { Get-AppxPackage -Name $n | Remove-AppxPackage -ErrorAction SilentlyContinue }
          if (Get-AppxPackage -AllUsers -Name $n) { foreach ($e in $Error) { 'WHY ' + $e.Exception.Message } }
        }
        """;

    /// <summary>What to tell about an app Windows kept, from the error it gave.</summary>
    internal static string WhyKept(string said) =>
        said.Contains("0x80070032", StringComparison.OrdinalIgnoreCase)
            ? "This app is a part of this version of Windows, so Windows doesn't let it be removed."
        : said.Contains("0x80073D02", StringComparison.OrdinalIgnoreCase) ? "The app is open. Close it and try again."
        : said.Contains("0x80073CF3", StringComparison.OrdinalIgnoreCase) || said.Contains("0x80073D19", StringComparison.OrdinalIgnoreCase)
            ? "Another app or account still uses it. Restart the PC and try again."
        : "Windows kept this app. It may be open, or protected on this version of Windows. Close it and try again.";

    /// <summary>
    /// Removed Store apps can only come back through the Microsoft Store; the engine tells the user so
    /// (see Tweak.StoreRestore). Nothing to do here.
    /// </summary>
    public override void Revert(string? saved) { }
}

// ---------------------------------------------------------------------------------------------
// Anything that needs real code
// ---------------------------------------------------------------------------------------------

public sealed class CustomAction : TweakAction
{
    readonly string _describe;
    readonly Func<bool> _isApplied;
    readonly Action _apply;
    readonly Action<string?>? _revert;
    readonly Func<string?>? _capture;
    readonly Func<bool>? _applicable;

    public CustomAction(string describe, Func<bool> isApplied, Action apply,
        Action<string?>? revert = null, Func<string?>? capture = null, Func<bool>? applicable = null)
    {
        _describe = describe; _isApplied = isApplied; _apply = apply;
        _revert = revert; _capture = capture; _applicable = applicable;
    }

    public override string Describe() => _describe;
    public override bool IsApplicable() => _applicable?.Invoke() ?? true;
    public override bool IsApplied() => _isApplied();
    public override string? Capture() => _capture?.Invoke();
    public override void Apply() => _apply();
    public override void Revert(string? saved) => _revert?.Invoke(saved);

    // code-based changes have no single value to read back; on/off (plus the saved original, when there is one) is the test
    public override string? TestState() => (_isApplied() ? "on" : "off") + (_capture?.Invoke() is string c ? "|" + c : "");
}

// ---------------------------------------------------------------------------------------------
// Power plan values (the same settings the Advanced power options dialog edits)
// ---------------------------------------------------------------------------------------------

/// <summary>
/// One setting of the ACTIVE power plan, with separate plugged-in (AC) and on-battery (DC) values.
/// Reads the plan from the registry (fast) and writes with powercfg, so Windows applies it immediately.
/// </summary>
public sealed class PowerCfgAction : TweakAction
{
    readonly string _title;
    readonly string _sub;
    readonly string _setting;
    readonly int _ac, _dc, _defAc, _defDc;

    /// <param name="defaultAc">Value Windows uses when the plan has no explicit entry (plugged in).</param>
    public PowerCfgAction(string title, string subgroupGuid, string settingGuid, int ac, int dc, int defaultAc, int defaultDc)
    {
        _title = title; _sub = subgroupGuid; _setting = settingGuid;
        _ac = ac; _dc = dc; _defAc = defaultAc; _defDc = defaultDc;
    }

    const string PowerRoot = @"SYSTEM\CurrentControlSet\Control\Power";

    public string Subgroup => _sub;
    public string Setting => _setting;

    public override string Describe() => $"Power plan  →  {_title}: plugged in {_ac}, on battery {_dc}";

    public override bool IsApplicable() =>
        RegUtil.KeyExists(RegistryHive.LocalMachine, $@"{PowerRoot}\PowerSettings\{_sub}\{_setting}");

    static string? ActivePlan() =>
        RegUtil.Read(RegistryHive.LocalMachine, $@"{PowerRoot}\User\PowerSchemes", "ActivePowerScheme") as string;

    /// <summary>
    /// What Windows uses when a plan has no value of its own: Windows keeps that per built-in plan (custom plans follow
    /// Balanced). The numbers in this list are only used if Windows doesn't say.
    /// </summary>
    (int Ac, int Dc) Defaults(string? plan)
    {
        // ask Windows itself first: it also knows the values that came with this processor
        if (FromWindows(plan) is { } own) return own;
        const string balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";
        var root = $@"{PowerRoot}\PowerSettings\{_sub}\{_setting}\DefaultPowerSchemeValues";
        int? Read(string name) =>
            (plan == null ? null : RegUtil.ReadInt(RegistryHive.LocalMachine, $@"{root}\{plan}", name))
            ?? RegUtil.ReadInt(RegistryHive.LocalMachine, $@"{root}\{balanced}", name);
        return (Read("ACSettingIndex") ?? _defAc, Read("DCSettingIndex") ?? _defDc);
    }

    [DllImport("powrprof.dll")]
    static extern uint PowerReadACDefaultIndex(IntPtr root, in Guid personality, in Guid sub, in Guid setting, out uint value);

    [DllImport("powrprof.dll")]
    static extern uint PowerReadDCDefaultIndex(IntPtr root, in Guid personality, in Guid sub, in Guid setting, out uint value);

    static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");

    (int Ac, int Dc)? FromWindows(string? plan)
    {
        try
        {
            var sub = new Guid(_sub);
            var setting = new Guid(_setting);
            foreach (var p in Guid.TryParse(plan, out var g) && g != Balanced ? new[] { g, Balanced } : new[] { Balanced })
                if (PowerReadACDefaultIndex(IntPtr.Zero, p, sub, setting, out var ac) == 0
                    && PowerReadDCDefaultIndex(IntPtr.Zero, p, sub, setting, out var dc) == 0)
                    return (unchecked((int)ac), unchecked((int)dc));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or FormatException) { }
        return null;
    }

    (int Ac, int Dc) Current()
    {
        var plan = ActivePlan();
        var def = Defaults(plan);
        if (plan == null) return def;
        var path = $@"{PowerRoot}\User\PowerSchemes\{plan}\{_sub}\{_setting}";
        return (RegUtil.ReadInt(RegistryHive.LocalMachine, path, "ACSettingIndex") ?? def.Ac,
                RegUtil.ReadInt(RegistryHive.LocalMachine, path, "DCSettingIndex") ?? def.Dc);
    }

    public override bool IsApplied() { var c = Current(); return c.Ac == _ac && c.Dc == _dc; }

    /// <summary>"ac|dc|plan": the plan is remembered, so undo puts the values back on the plan they came from.</summary>
    public override string? Capture() { var c = Current(); return $"{c.Ac}|{c.Dc}|{ActivePlan()}"; }

    public override string? TestState() { var c = Current(); return $"{c.Ac}|{c.Dc}"; }

    static void Set(string args)
    {
        var r = Shell.Run("powercfg.exe", args, 30_000);
        if (!r.Ok) throw new InvalidOperationException($"powercfg {args} failed: {(r.Output + r.Error).Trim()}");
    }

    void Write(int ac, int dc, string plan = "SCHEME_CURRENT")
    {
        Set($"/setacvalueindex {plan} {_sub} {_setting} {ac}");
        Set($"/setdcvalueindex {plan} {_sub} {_setting} {dc}");
        Set("/setactive SCHEME_CURRENT");   // makes Windows re-read the plan in use
    }

    public override void Apply() => Write(_ac, _dc);

    public override void Revert(string? saved)
    {
        var parts = saved?.Split('|');
        if (parts is { Length: >= 2 } && int.TryParse(parts[0], out var ac) && int.TryParse(parts[1], out var dc))
        {
            // a plan that has been deleted since needs nothing put back
            var plan = parts.Length > 2 && Guid.TryParse(parts[2], out var g) ? g.ToString() : null;
            if (plan == null) Write(ac, dc);
            else if (RegUtil.KeyExists(RegistryHive.LocalMachine, $@"{PowerRoot}\User\PowerSchemes\{plan}")) Write(ac, dc, plan);
            return;
        }
        var def = Defaults(ActivePlan());
        Write(def.Ac, def.Dc);
    }
}
