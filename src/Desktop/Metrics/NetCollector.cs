using System.Diagnostics;
using System.Net.NetworkInformation;

namespace TaskbarStats.Metrics;

internal sealed partial class NetCollector
{
    private const bool TrafficNeedsRights = false;

    public volatile bool Watching;

    private static string? Model(NetworkInterface nic) => Machine.Current.NetworkModel(nic);

    private static string InterfaceName(NetworkInterface nic) => Machine.Current.InterfaceName(nic);

    private static bool IsWifi(NetworkInterface nic) => Machine.Current.IsWifi(nic);

    // Never null: the button of the panel opens a Windows setting.
    private static string ReadSsid(NetworkInterface nic) => Machine.Current.Ssid(nic) ?? "Wi-Fi";

    /// <summary>A ping needs an outside tool here, whose start would count as latency. The time of a TCP connection does not.</summary>
    private static Task<double?> PingLatency() => Task.FromResult<double?>(null);

    private void StartTrace()
    {
        var token = _stop.Token;
        new Thread(() =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    if (Watching)
                    {
                        var traffic = Machine.Current.Traffic();
                        if (_tracing)
                            lock (_lock)
                                foreach (var (pid, (down, up)) in traffic)
                                {
                                    var total = _traffic.GetValueOrDefault(pid);
                                    _traffic[pid] = (total.Down + down, total.Up + up);
                                }
                    }
                    _tracing = Watching;
                }
                catch (Exception e) { Trace.WriteLine($"Traffic: {e.Message}"); }
                token.WaitHandle.WaitOne(_tracing ? 1000 : 200);
            }
        })
        { IsBackground = true, Name = "Traffic" }.Start();
    }

    private static void StopTrace() { }
}
