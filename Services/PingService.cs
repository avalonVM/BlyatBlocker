using System.Net.NetworkInformation;

namespace CS2RegionPicker;

internal static class PingService
{
    internal record Sample(int? Mean, int? Jitter, int Loss);

    // Stay on the same relay for jitter. Try a fallback only if all probes timed out.
    public static async Task<Sample> MeasureAsync(IEnumerable<string> addresses, int count, int timeout, CancellationToken token)
    {
        foreach (var address in addresses.Take(3))
        {
            using var ping = new Ping();
            var replies = new List<int>();
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var reply = await ping.SendPingAsync(address, timeout).ConfigureAwait(false);
                    if (reply.Status == IPStatus.Success) replies.Add((int)reply.RoundtripTime);
                }
                catch (PingException) { }
                if (i + 1 < count) await Task.Delay(120, token).ConfigureAwait(false);
            }
            if (replies.Count == 0) continue;
            return Summarize(replies, count);
        }
        return new(null, null, 100);
    }

    internal static Sample Summarize(List<int> replies, int count)
    {
        if (replies.Count == 0) return new(null, null, 100);
        var deltas = replies.Zip(replies.Skip(1), (a, b) => Math.Abs(a - b)).ToArray();
        return new((int)Math.Round(replies.Average()),
            deltas.Length == 0 ? null : (int)Math.Round(deltas.Average()), (int)Math.Round(100.0 * (count - replies.Count) / count));
    }
}
