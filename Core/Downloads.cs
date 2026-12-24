using System.IO;

namespace TrapShack.Core;

/// <summary>Saving a download. A connection that dies half-way often says nothing, so silence counts as the end of it.</summary>
public static class Downloads
{
    static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    /// <summary>Copies everything that arrives. When nothing arrives for a minute it gives up, instead of waiting for ever.</summary>
    /// <param name="arrived">Told how many bytes there are so far.</param>
    public static async Task CopyAsync(Stream from, Stream to, Action<long>? arrived = null, TimeSpan? patience = null)
    {
        var part = new byte[128 * 1024];
        long done = 0;
        using var silence = new CancellationTokenSource();
        while (true)
        {
            silence.CancelAfter(patience ?? Patience);
            int n;
            try { n = await from.ReadAsync(part, silence.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw new IOException("The download stopped half-way. Check your internet connection and try again."); }
            if (n == 0) return;
            await to.WriteAsync(part.AsMemory(0, n)).ConfigureAwait(false);
            arrived?.Invoke(done += n);
        }
    }
}
