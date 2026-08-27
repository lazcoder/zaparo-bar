using System.Diagnostics;
using System.Net.NetworkInformation;

namespace ZaparoBar.Metrics;

public readonly record struct NetworkSample(
    double DownloadBytesPerSecond,
    double UploadBytesPerSecond,
    ulong SessionDownloadBytes,
    ulong SessionUploadBytes);

/// <summary>
/// Throughput across every operational adapter, from the adapters' own byte
/// counters. Loopback and tunnel adapters are skipped so a VPN does not make
/// the same traffic count twice.
/// </summary>
public sealed class NetworkMonitor
{
    private static readonly TimeSpan AdapterListLifetime = TimeSpan.FromSeconds(15);

    private readonly Dictionary<string, (long Received, long Sent)> _previous = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private NetworkInterface[] _adapters = [];
    private TimeSpan _adaptersFetchedAt;
    private bool _hasAdapters;
    private TimeSpan _lastReadAt;
    private ulong _sessionDown;
    private ulong _sessionUp;

    public NetworkMonitor() => Sample();

    public NetworkSample Sample()
    {
        TimeSpan now = _clock.Elapsed;
        double seconds = (now - _lastReadAt).TotalSeconds;
        _lastReadAt = now;

        long downDelta = 0;
        long upDelta = 0;
        var seen = new HashSet<string>();

        foreach (NetworkInterface adapter in GetAdapters(now))
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            {
                continue;
            }

            long received;
            long sent;
            try
            {
                IPInterfaceStatistics stats = adapter.GetIPStatistics();
                received = stats.BytesReceived;
                sent = stats.BytesSent;
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            seen.Add(adapter.Id);

            if (_previous.TryGetValue(adapter.Id, out var last))
            {
                // A counter that went backwards means the adapter reset; skip that tick.
                if (received >= last.Received) downDelta += received - last.Received;
                if (sent >= last.Sent) upDelta += sent - last.Sent;
            }

            _previous[adapter.Id] = (received, sent);
        }

        // Forget adapters that disappeared, so a returning one starts clean.
        foreach (string gone in _previous.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _previous.Remove(gone);
        }

        if (seconds <= 0)
        {
            return new NetworkSample(0, 0, _sessionDown, _sessionUp);
        }

        _sessionDown += (ulong)downDelta;
        _sessionUp += (ulong)upDelta;

        return new NetworkSample(downDelta / seconds, upDelta / seconds, _sessionDown, _sessionUp);
    }

    /// <summary>
    /// Enumerating adapters walks the whole IP Helper table, which is far too
    /// expensive to repeat every second just to read two counters off it. The
    /// list is cached; the byte counters behind it are still read live.
    /// </summary>
    private NetworkInterface[] GetAdapters(TimeSpan now)
    {
        if (_hasAdapters && now - _adaptersFetchedAt < AdapterListLifetime)
        {
            return _adapters;
        }

        _adaptersFetchedAt = now;
        _hasAdapters = true;
        try
        {
            _adapters = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            _adapters = [];
        }

        return _adapters;
    }
}
