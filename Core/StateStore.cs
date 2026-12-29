using System.IO;
using System.Text.Json;

namespace TrapShack.Core;

/// <summary>
/// Remembers the ORIGINAL value of everything TrapShack changes, so every toggle can be put back exactly
/// as it was. Stored in %ProgramData%\TrapShack\state.json. Keys look like "tweak.id/actionIndex".
///
/// The file is replaced in one step and the previous version is kept as state.json.bak, so a crash or a power cut while
/// saving can never lose the undo data.
/// </summary>
public sealed class StateStore
{
    readonly string _file = Path.Combine(Log.Dir, "state.json");
    readonly object _gate = new();
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    readonly Dictionary<string, string> _data;

    string BackupFile => _file + ".bak";

    /// <summary>Set when the undo file was damaged and had to be recovered (or could not be), so the app can say so.</summary>
    public string? LoadProblem { get; private set; }

    public StateStore()
    {
        _data = Load();
        if (SettingNames.Update(_data)) Save();   // made by a version that used earlier names
    }

    Dictionary<string, string> Load()
    {
        if (TryRead(_file, out var data)) return data;
        var damaged = File.Exists(_file);
        if (damaged) KeepDamagedCopy();

        if (TryRead(BackupFile, out data))
        {
            LoadProblem = "The undo file was damaged, so TrapShack loaded its last good copy.";
            Log.Error(LoadProblem);
            return data;
        }
        if (damaged)
        {
            LoadProblem = "The undo file was damaged and no good copy was found. Settings can still be switched back to Windows' defaults.";
            Log.Error(LoadProblem);
        }
        return new();
    }

    static bool TryRead(string file, out Dictionary<string, string> data)
    {
        data = new();
        try
        {
            if (!File.Exists(file)) return false;
            if (JsonSerializer.Deserialize<Dictionary<string, string>>(SafeFile.Read(file)) is not { } read) return false;
            data = read;
            return true;
        }
        catch (Exception ex) { Log.Error($"Could not read {Path.GetFileName(file)}: {ex.Message}"); return false; }
    }

    void KeepDamagedCopy()
    {
        try { File.Copy(_file, _file + ".damaged", true); } catch { /* best effort: only for looking at later */ }
    }

    public bool Has(string key) { lock (_gate) return _data.ContainsKey(key); }

    public string? Get(string key) { lock (_gate) return _data.TryGetValue(key, out var v) ? v : null; }

    public void Set(string key, string value)
    {
        lock (_gate) { _data[key] = value; Save(); }
    }

    /// <summary>
    /// Saves an original value and refuses to carry on if it can't be written to disk: nothing is ever changed on the PC
    /// without a backup that will still be there after a restart.
    /// </summary>
    public void SetOriginal(string key, string value)
    {
        lock (_gate)
        {
            var had = _data.TryGetValue(key, out var old);
            _data[key] = value;
            if (Save()) return;
            if (had) _data[key] = old!; else _data.Remove(key);
            throw new IOException($"The undo backup couldn't be saved in {Log.Dir}, so nothing was changed. Check that the drive isn't full or write-protected.");
        }
    }

    /// <summary>
    /// Several changes at once with a single save: a value to keep, or null to forget the key. With <paramref name="must"/>
    /// it refuses to carry on if they can't be written to disk, and nothing is remembered then (see <see cref="SetOriginal"/>).
    /// </summary>
    public void Change(IEnumerable<KeyValuePair<string, string?>> changes, bool must = false)
    {
        lock (_gate)
        {
            var before = new List<KeyValuePair<string, string?>>();
            void Put(string key, string? value) { if (value == null) _data.Remove(key); else _data[key] = value; }
            foreach (var (key, value) in changes)
            {
                var old = _data.GetValueOrDefault(key);
                if (old == value) continue;
                before.Add(new(key, old));
                Put(key, value);
            }
            if (before.Count == 0 || Save() || !must) return;
            for (var i = before.Count - 1; i >= 0; i--) Put(before[i].Key, before[i].Value);
            throw new IOException($"The undo backup couldn't be saved in {Log.Dir}, so nothing was changed. Check that the drive isn't full or write-protected.");
        }
    }

    /// <summary>Several keys at once with a single save (first run after an update can mark dozens).</summary>
    public void SetMany(IEnumerable<string> keys, string value)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var k in keys) if (!_data.TryGetValue(k, out var old) || old != value) { _data[k] = value; changed = true; }
            if (changed) Save();
        }
    }

    public void Remove(string key)
    {
        lock (_gate) { if (_data.Remove(key)) Save(); }
    }

    public bool HasPrefix(string prefix)
    {
        lock (_gate) return _data.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    public void RemovePrefix(string prefix)
    {
        lock (_gate)
        {
            var keys = _data.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            foreach (var k in keys) _data.Remove(k);
            if (keys.Count > 0) Save();
        }
    }

    bool Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            var tmp = _file + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(f, _data, Pretty);
                f.Flush(flushToDisk: true);
            }
            if (File.Exists(_file)) File.Replace(tmp, _file, BackupFile, ignoreMetadataErrors: true);
            else File.Move(tmp, _file);
            return true;
        }
        catch (Exception ex) { Log.Error("Could not save state file: " + ex.Message); return false; }
    }
}
