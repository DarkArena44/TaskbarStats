using System.Diagnostics;
using System.Net;

namespace TaskbarStats.Metrics;

/// <summary>A network adapter. Its name and model are those shown by the system.</summary>
internal sealed record Adapter(string Id, uint Index, string InterfaceName, string? Model, string Mac, string Ip, bool IsWifi);

/// <summary>Speeds, connection and addresses. How to read them depends on the system.</summary>
internal sealed partial class NetCollector : IDisposable
{
    private readonly object _lock = new();
    private readonly AutoResetEvent _refreshIp = new(true);
    private readonly Clock _clock = new();
    private readonly Clock _processClock = new();

    private Adapter? _adapter;
    private long _adapterFound;
    private volatile bool _networkChanged = true;
    private string? _adapterId;
    private (long Sent, long Received) _previous;
    private double _totalUpload, _totalDownload;
    private string? _ssid;
    private long _ssidRead;

    private readonly Queue<bool> _connectivity = new();
    private readonly Queue<double> _latencies = new();
    private double? _latency;
    private string? _publicIp, _country;

    private Dictionary<int, (long Down, long Up)> _traffic = [];
    private readonly Queue<(double Seconds, Dictionary<int, (long Down, long Up)> Traffic)> _recentTraffic = new();
    private ProcessStat[] _top = [];
    private volatile bool _tracing, _stopped;

    public NetCollector()
    {
        WatchNetwork();
        Start(PingLoop);
        StartTrace();
    }

    private static void Start(ThreadStart loop) => new Thread(loop, 256 << 10) { IsBackground = true }.Start();

    public void ResetTotals()
    {
        lock (_lock) _totalUpload = _totalDownload = 0;
    }

    public void RefreshPublicIp() => _refreshIp.Set();

    /// <summary>With details: the programs too.</summary>
    public NetStats Sample(ProcessTable processes, bool details)
    {
        if (_networkChanged || Stopwatch.GetElapsedTime(_adapterFound).TotalSeconds >= 10)
        {
            // Listing the adapters is slow; reading the counters of one adapter is not.
            _networkChanged = false;
            _adapterFound = Stopwatch.GetTimestamp();
            _adapter = ActiveAdapter();
        }
        var adapter = _adapter;
        double up = 0, down = 0;
        string? name = null;

        if (adapter is not null && ReadCounters(adapter) is { } now)
        {
            double seconds = _clock.Lap();
            bool changed = adapter.Id != _adapterId;
            if (!changed && seconds > 0)
            {
                long sent = Math.Max(0, now.Sent - _previous.Sent);
                long received = Math.Max(0, now.Received - _previous.Received);
                up = sent / seconds;
                down = received / seconds;
                lock (_lock)
                {
                    _totalUpload += sent;
                    _totalDownload += received;
                }
            }
            _previous = now;

            if (adapter.IsWifi)
            {
                // Asked rarely: Windows shows the location indicator on each query.
                if (changed || Stopwatch.GetElapsedTime(_ssidRead).TotalSeconds >= 10)
                {
                    _ssidRead = Stopwatch.GetTimestamp();
                    _ssid = ReadSsid(adapter);
                }
                name = _ssid;
            }
            else name = adapter.Model;
        }
        _adapterId = adapter?.Id;

        if (details) Tops(processes);
        lock (_lock)
        {
            double? jitter = null;
            if (_latencies.Count > 1)
            {
                double sum = 0, last = double.NaN;
                foreach (double latency in _latencies)
                {
                    if (!double.IsNaN(last)) sum += Math.Abs(latency - last);
                    last = latency;
                }
                jitter = sum / (_latencies.Count - 1);
            }
            var connectivity = _connectivity.ToArray();
            return new NetStats
            {
                Name = adapter?.Model,
                UploadRate = up,
                DownloadRate = down,
                Online = connectivity.AsSpan(Math.Max(0, connectivity.Length - 3)).Contains(true), // one lost ping is not an outage
                LatencyMs = _latency,
                JitterMs = jitter,
                Connectivity = connectivity,
                TotalUpload = _totalUpload,
                TotalDownload = _totalDownload,
                NetworkName = name,
                InterfaceName = adapter?.InterfaceName ?? "–",
                InterfaceUp = adapter is not null,
                MacAddress = adapter?.Mac ?? "–",
                LocalIp = adapter?.Ip ?? "–",
                PublicIp = _publicIp,
                CountryCode = _country,
                ProcessRatesAvailable = _tracing || !TrafficNeedsRights,
                Top = _top,
            };
        }
    }

    public ProcessStat[] Tops(ProcessTable processes) => _top = DrainTraffic(processes);

    private void OnNetworkChanged()
    {
        _networkChanged = true;
        lock (_lock) _publicIp = _country = null;
        _refreshIp.Set();
    }

    /// <summary>One ping a second, and now and then the public address.</summary>
    private void PingLoop()
    {
        long askAt = 0;
        Thread? asking = null;
        bool ok = false;
        while (!_stopped)
        {
            long start = Stopwatch.GetTimestamp();
            double? latency = PingLatency() ?? TcpLatency();
            lock (_lock)
            {
                _latency = latency;
                _connectivity.Enqueue(latency != null);
                if (_connectivity.Count > 90) _connectivity.Dequeue();
                if (latency is { } value) _latencies.Enqueue(value);
                if (_latencies.Count > 10) _latencies.Dequeue();
            }

            long now = Environment.TickCount64;
            if (asking is { IsAlive: false })
            {
                asking = null;
                askAt = now + (Volatile.Read(ref ok) ? 30 * 60_000 : 30_000);
            }
            // One change of network raises several events: wait for it to settle, then ask once.
            if (_refreshIp.WaitOne(0)) askAt = now + 1500;
            if (asking is null && now >= askAt) asking = Background.Run(() => Volatile.Write(ref ok, ReadPublicIp()));

            int wait = 1000 - (int)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (wait > 0) Thread.Sleep(wait);
        }
    }

    private bool ReadPublicIp()
    {
        string? ip = null, country = null;
        foreach (string line in (Fetch("https://www.cloudflare.com/cdn-cgi/trace") ?? "").Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("ip=", StringComparison.Ordinal) && IPAddress.TryParse(line.AsSpan(3), out var parsed)) ip = parsed.ToString();
            else if (line.StartsWith("loc=", StringComparison.Ordinal) && line.Length == 6 && char.IsAsciiLetterUpper(line[4]) && char.IsAsciiLetterUpper(line[5]))
                country = line[4..];
        }
        if (ip is null) return false;
        lock (_lock) (_publicIp, _country) = (ip, country);
        return true;
    }

    private void CountTraffic(int pid, long size, bool sent)
    {
        lock (_lock)
        {
            var total = _traffic.GetValueOrDefault(pid);
            _traffic[pid] = sent ? (total.Down, total.Up + size) : (total.Down + size, total.Up);
        }
    }

    private ProcessStat[] DrainTraffic(ProcessTable processes)
    {
        double lap = _processClock.Lap();
        if (!_tracing || lap <= 0)
        {
            _recentTraffic.Clear();
            return [];
        }
        Dictionary<int, (long Down, long Up)> traffic;
        lock (_lock)
        {
            traffic = _traffic;
            _traffic = [];
        }
        // Over ten seconds: most programs are silent in any given second, and the list would be empty.
        _recentTraffic.Enqueue((lap, traffic));
        double seconds = 0;
        foreach (var part in _recentTraffic) seconds += part.Seconds;
        while (_recentTraffic.Count > 1 && seconds > 10.5) seconds -= _recentTraffic.Dequeue().Seconds;
        if (_recentTraffic.Count > 1)
        {
            traffic = [];
            foreach (var part in _recentTraffic)
                foreach (var (pid, t) in part.Traffic)
                {
                    var total = traffic.GetValueOrDefault(pid);
                    traffic[pid] = (total.Down + t.Down, total.Up + t.Up);
                }
        }
        return processes.Top(8,
            p => traffic.GetValueOrDefault(p.Pid).Down / seconds,
            p => traffic.GetValueOrDefault(p.Pid).Up / seconds,
            skipIdle: true);
    }

    public void Dispose()
    {
        _stopped = true;
        StopTrace();
    }
}
