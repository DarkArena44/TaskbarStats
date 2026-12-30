using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TaskbarStats.Metrics;

/// <summary>Speeds, connection and addresses. Wi-Fi names and the traffic of each process depend on the system.</summary>
internal sealed partial class NetCollector : IDisposable
{
    private static readonly IPAddress PingTarget = IPAddress.Parse("1.1.1.1");

    private readonly object _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _refreshIp = new(0);
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly Clock _clock = new();
    private readonly Clock _processClock = new();

    private NetworkInterface? _nic;
    private long _nicFound;
    private volatile bool _networkChanged = true;
    private string? _interfaceId;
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
    private volatile bool _tracing;

    public NetCollector()
    {
        var token = _stop.Token;
        // A kept connection would still leave by the old network after a VPN starts.
        _http.DefaultRequestHeaders.ConnectionClose = true;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        _ = Task.Run(() => PingLoop(token));
        _ = Task.Run(() => PublicIpLoop(token));
        StartTrace();
    }

    public void ResetTotals()
    {
        lock (_lock) _totalUpload = _totalDownload = 0;
    }

    public void RefreshPublicIp() => _refreshIp.Release();

    public NetStats Sample(ProcessTable processes)
    {
        if (_networkChanged || Stopwatch.GetElapsedTime(_nicFound).TotalSeconds >= 10)
        {
            // Listing the adapters is slow; reading the counters of one adapter is not.
            _networkChanged = false;
            _nicFound = Stopwatch.GetTimestamp();
            _nic = ActiveInterface();
        }
        var nic = _nic;
        double seconds = 0;
        double up = 0, down = 0;
        string? name = null;
        string interfaceName = "–", mac = "–", ip = "–";

        if (nic != null)
        {
            var statistics = nic.GetIPStatistics();
            seconds = _clock.Lap();
            var now = (Sent: statistics.BytesSent, Received: statistics.BytesReceived);
            bool changed = nic.Id != _interfaceId;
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

            interfaceName = InterfaceName(nic);
            var bytes = nic.GetPhysicalAddress().GetAddressBytes();
            if (bytes.Length > 0) mac = string.Join(':', bytes.Select(b => b.ToString("x2")));
            ip = nic.GetIPProperties().UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "–";

            if (IsWifi(nic))
            {
                // Asked rarely: Windows shows the location indicator on each query.
                if (changed || Stopwatch.GetElapsedTime(_ssidRead).TotalSeconds >= 10)
                {
                    _ssidRead = Stopwatch.GetTimestamp();
                    _ssid = ReadSsid(nic);
                }
                name = _ssid;
            }
            else name = Model(nic);
        }
        _interfaceId = nic?.Id;

        var top = DrainTraffic(processes);
        lock (_lock)
        {
            double? jitter = _latencies.Count > 1
                ? _latencies.Zip(_latencies.Skip(1), (a, b) => Math.Abs(b - a)).Average()
                : null;
            return new NetStats
            {
                Name = nic is null ? null : Model(nic),
                UploadRate = up,
                DownloadRate = down,
                Online = _connectivity.TakeLast(3).Any(ok => ok), // one lost ping is not an outage
                LatencyMs = _latency,
                JitterMs = jitter,
                Connectivity = _connectivity.ToArray(),
                TotalUpload = _totalUpload,
                TotalDownload = _totalDownload,
                NetworkName = name,
                InterfaceName = interfaceName,
                InterfaceUp = nic != null,
                MacAddress = mac,
                LocalIp = ip,
                PublicIp = _publicIp,
                CountryCode = _country,
                ProcessRatesAvailable = _tracing || !TrafficNeedsRights,
                Top = top,
            };
        }
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        _networkChanged = true;
        lock (_lock) _publicIp = _country = null;
        _refreshIp.Release();
    }

    /// <summary>The adapter Windows uses to reach the Internet.</summary>
    private static NetworkInterface? ActiveInterface()
    {
        IPAddress? local = null;
        try
        {
            // Connecting a UDP socket sends nothing: it only asks Windows for the route.
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(PingTarget, 53);
            local = (socket.LocalEndPoint as IPEndPoint)?.Address;
        }
        catch (SocketException) { /* no route: offline */ }

        var up = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .ToList();
        return up.FirstOrDefault(n => n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(local)))
            ?? up.FirstOrDefault(n => n.GetIPProperties().GatewayAddresses.Count > 0);
    }

    private async Task PingLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            long start = Stopwatch.GetTimestamp();
            double? latency = await PingLatency() ?? await TcpLatency();

            lock (_lock)
            {
                _latency = latency;
                _connectivity.Enqueue(latency != null);
                if (_connectivity.Count > 90) _connectivity.Dequeue();
                if (latency is { } value) _latencies.Enqueue(value);
                if (_latencies.Count > 10) _latencies.Dequeue();
            }

            var wait = TimeSpan.FromSeconds(1) - Stopwatch.GetElapsedTime(start);
            try { await Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, token); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Some networks drop ping: the time of a TCP connection is close enough.</summary>
    private static async Task<double?> TcpLatency()
    {
        using var timeout = new CancellationTokenSource(1000);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        long start = Stopwatch.GetTimestamp();
        try
        {
            await socket.ConnectAsync(PingTarget, 443, timeout.Token);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException) { return null; }
    }

    private async Task PublicIpLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            // One change of network raises several events: wait for it to settle, then ask once.
            try { await Task.Delay(1500, token); }
            catch (OperationCanceledException) { return; }
            while (_refreshIp.Wait(0)) { }
            bool ok = false;
            try
            {
                string body = await _http.GetStringAsync("https://www.cloudflare.com/cdn-cgi/trace", token);
                string? ip = null, country = null;
                foreach (string line in body.Split('\n', StringSplitOptions.TrimEntries))
                {
                    if (line.StartsWith("ip=") && IPAddress.TryParse(line[3..], out var parsed)) ip = parsed.ToString();
                    else if (line.StartsWith("loc=") && line.Length == 6 && char.IsAsciiLetterUpper(line[4]) && char.IsAsciiLetterUpper(line[5]))
                        country = line[4..];
                }
                if (ip != null)
                {
                    lock (_lock) (_publicIp, _country) = (ip, country);
                    ok = true;
                }
            }
            catch (Exception e) { Trace.WriteLine($"Public IP: {e.Message}"); }

            try { await _refreshIp.WaitAsync(ok ? TimeSpan.FromMinutes(30) : TimeSpan.FromSeconds(30), token); }
            catch (OperationCanceledException) { return; }
        }
    }

    private ProcessStat[] DrainTraffic(ProcessTable processes)
    {
        Dictionary<int, (long Down, long Up)> traffic;
        lock (_lock)
        {
            traffic = _traffic;
            _traffic = [];
        }
        double lap = _processClock.Lap();
        if (!_tracing || lap <= 0)
        {
            _recentTraffic.Clear();
            return [];
        }
        // Over ten seconds: most programs are silent in any given second, and the list would be empty.
        _recentTraffic.Enqueue((lap, traffic));
        while (_recentTraffic.Count > 10) _recentTraffic.Dequeue();
        double seconds = _recentTraffic.Sum(x => x.Seconds);
        traffic = _recentTraffic.SelectMany(x => x.Traffic).GroupBy(x => x.Key)
            .ToDictionary(x => x.Key, x => (x.Sum(t => t.Value.Down), x.Sum(t => t.Value.Up)));
        return processes.Top(8,
            p => traffic.GetValueOrDefault(p.Pid).Down / seconds,
            p => traffic.GetValueOrDefault(p.Pid).Up / seconds,
            skipIdle: true);
    }

    public void Dispose()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _stop.Cancel();
        StopTrace();
        _http.Dispose();
    }
}
