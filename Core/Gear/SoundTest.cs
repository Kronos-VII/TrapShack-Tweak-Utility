using System.IO;
using System.Runtime.InteropServices;

namespace TrapShack.Core.Gear;

/// <summary>Sounds for the left and right side, made here and played on the default device. Quiet, with a soft start and end.</summary>
public static class TestTone
{
    public const int Rate = 48000;
    /// <summary>How long both notes take together.</summary>
    public const double Seconds = 1.1;

    /// <summary>Two short notes as a complete WAV file, on the left, the right, or both.</summary>
    public static byte[] Make(bool left, bool right)
    {
        const double seconds = Seconds, loud = 0.16;
        var n = (int)(Rate * seconds);
        var data = new short[n * 2];
        for (var i = 0; i < n; i++)
        {
            var t = (double)i / Rate;
            var second = t >= seconds / 2;
            var local = second ? t - seconds / 2 : t;
            var fade = Math.Min(1, Math.Min(local / 0.02, (seconds / 2 - local) / 0.12));
            var v = (short)(Math.Sin(2 * Math.PI * (second ? 659.25 : 523.25) * t) * loud * Math.Max(0, fade) * short.MaxValue);
            if (left) data[i * 2] = v;
            if (right) data[i * 2 + 1] = v;
        }
        return Wav(data, 2, Rate);
    }

    public static byte[] Wav(short[] samples, int channels, int rate)
    {
        var bytes = samples.Length * 2;
        using var m = new MemoryStream(44 + bytes);
        using var w = new BinaryWriter(m);
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)channels);
        w.Write(rate); w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        return m.ToArray();
    }
}

/// <summary>
/// Listens to the default microphone, only after you start it. What it hears stays in memory and is gone when the test ends;
/// nothing is written to the drive or sent anywhere.
/// </summary>
public sealed class MicMeter : IDisposable
{
    public const int Rate = 44100, LongestSeconds = 10, PerSecond = 20;
    const int Block = Rate / PerSecond, Blocks = 4;

    readonly Thread _thread;
    readonly List<short> _kept = new();
    readonly List<float> _levels = new();
    readonly object _lock = new();
    volatile bool _stop;
    volatile float _level, _peak;

    /// <summary>How loud it is now, 0 to 1.</summary>
    public double Level => _level;
    /// <summary>The loudest so far. Exactly 0 means Windows only delivers silence: the microphone is blocked or muted.</summary>
    public double Peak => _peak;
    /// <summary>Why it couldn't start, or null.</summary>
    public string? Problem { get; private set; }
    public volatile bool Running;
    public double Seconds { get { lock (_lock) return (double)_kept.Count / Rate; } }

    public MicMeter()
    {
        Running = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "Microphone test" };
        _thread.Start();
    }

    /// <summary>How loud each moment was, <see cref="PerSecond"/> of them for a second.</summary>
    public float[] Levels() { lock (_lock) return _levels.ToArray(); }

    /// <summary>What was heard, as a WAV file in memory.</summary>
    public byte[] Recording() { lock (_lock) return TestTone.Wav(_kept.ToArray(), 1, Rate); }

    /// <summary>Loudness of a piece of sound, 0 to 1, on a scale that follows the ear: 0 is 60 dB below full.</summary>
    public static double LevelOf(ReadOnlySpan<short> s)
    {
        if (s.Length == 0) return 0;
        double sum = 0;
        foreach (var v in s) sum += (double)v * v;
        var rms = Math.Sqrt(sum / s.Length) / 32768;
        return rms <= 0 ? 0 : Math.Clamp(1 + 20 * Math.Log10(rms) / 60, 0, 1);
    }

    void Run()
    {
        var format = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = Rate, BytesPerSecond = Rate * 2, Align = 2, Bits = 16 };
        using var ready = new AutoResetEvent(false);
        var device = IntPtr.Zero;
        var size = Marshal.SizeOf<WAVEHDR>();
        var heads = new IntPtr[Blocks];
        var data = new IntPtr[Blocks];
        try
        {
            var code = waveInOpen(out device, -1, ref format, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);   // -1: the default microphone; tells us through the event
            if (code != 0)
            {
                device = IntPtr.Zero;
                Problem = code is 2 or 6 ? "No microphone was found." : code == 4 ? "Another program is using the microphone alone." : "Windows didn't let the app use the microphone.";
                return;
            }
            for (var i = 0; i < Blocks; i++)
            {
                data[i] = Marshal.AllocHGlobal(Block * 2);
                heads[i] = Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(new WAVEHDR { Data = data[i], Length = Block * 2 }, heads[i], false);
                if (waveInPrepareHeader(device, heads[i], size) != 0 || waveInAddBuffer(device, heads[i], size) != 0) { Problem = "The microphone didn't start."; return; }
            }
            if (waveInStart(device) != 0) { Problem = "The microphone didn't start."; return; }
            var piece = new short[Block];
            var next = 0;
            while (!_stop && Seconds < LongestSeconds)
            {
                if (!ready.WaitOne(2000)) { Problem = "The microphone stopped answering."; return; }
                // blocks come back in the order they were handed over
                while (!_stop)
                {
                    var h = Marshal.PtrToStructure<WAVEHDR>(heads[next]);
                    if ((h.Flags & 1) == 0) break;   // not filled yet
                    var n = Math.Min(Block, h.Recorded / 2);
                    Marshal.Copy(data[next], piece, 0, n);
                    _level = (float)LevelOf(piece.AsSpan(0, n));
                    _peak = Math.Max(_peak, _level);
                    lock (_lock) { _kept.AddRange(piece.AsSpan(0, n).ToArray()); _levels.Add(_level); }
                    if (waveInAddBuffer(device, heads[next], size) != 0) { Problem = "The microphone was unplugged."; return; }
                    next = (next + 1) % Blocks;
                }
            }
        }
        catch (Exception ex) { Log.Error("Microphone test: " + ex.Message); Problem = "The microphone didn't start."; }
        finally
        {
            if (device != IntPtr.Zero)
            {
                waveInReset(device);   // hands every block back, so they can be freed
                foreach (var h in heads) if (h != IntPtr.Zero) waveInUnprepareHeader(device, h, size);
                waveInClose(device);
            }
            foreach (var p in heads.Concat(data)) if (p != IntPtr.Zero) Marshal.FreeHGlobal(p);
            _level = 0;
            Running = false;
        }
    }

    public void Stop() => _stop = true;
    public void Dispose() => _stop = true;

    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WAVEFORMATEX { public ushort Tag, Channels; public int Rate, BytesPerSecond; public ushort Align, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct WAVEHDR { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr device, int id, ref WAVEFORMATEX format, IntPtr callback, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr device, IntPtr head, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr device, IntPtr head, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr device, IntPtr head, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr device);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr device);
}
