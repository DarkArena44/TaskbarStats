using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace TaskbarStats.Metrics;

internal sealed partial class NetCollector
{
    private static readonly Guid KernelNetwork = new("7DD42A49-5329-4832-8DFD-43D979153A88");

    private const bool TrafficNeedsRights = true;

    private readonly Ping _ping = new();
    private TraceEventSession? _session;

    private static string? Model(NetworkInterface nic) => Hardware.Clean(nic.Description);

    private static string InterfaceName(NetworkInterface nic) => nic.Name;

    private static bool IsWifi(NetworkInterface nic) => nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;

    private async Task<double?> PingLatency()
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            var reply = await _ping.SendPingAsync(PingTarget, 1000);
            if (reply.Status == IPStatus.Success) return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }
        catch (Exception e) { Trace.WriteLine($"Ping: {e.Message}"); }
        return null;
    }

    private static string? ReadSsid(NetworkInterface nic)
    {
        try
        {
            if (!Guid.TryParse(nic.Id, out Guid guid)) return null;
            if (Native.WlanOpenHandle(2, 0, out _, out nint handle) != 0) return null;
            try
            {
                // wlan_intf_opcode_current_connection
                if (Native.WlanQueryInterface(handle, ref guid, 7, 0, out uint size, out nint data, 0) != 0) return null;
                try
                {
                    // WLAN_CONNECTION_ATTRIBUTES: SSID length at 520, then 32 bytes.
                    if (size < 556) return null;
                    int length = Math.Clamp(Marshal.ReadInt32(data, 520), 0, 32);
                    if (length == 0) return null;
                    var ssid = new byte[length];
                    Marshal.Copy(data + 524, ssid, 0, length);
                    return Encoding.UTF8.GetString(ssid);
                }
                finally { Native.WlanFreeMemory(data); }
            }
            finally { _ = Native.WlanCloseHandle(handle, 0); }
        }
        catch (Exception e)
        {
            Trace.WriteLine($"SSID: {e.Message}");
            return null;
        }
    }

    private void StartTrace()
    {
        try
        {
            using (var identity = WindowsIdentity.GetCurrent())
                if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) return;

            var session = new TraceEventSession("TaskbarStatsNet") { StopOnDispose = true };
            _session = session;
            session.EnableProvider(KernelNetwork, TraceEventLevel.Informational, 0x10 | 0x20); // IPv4, IPv6
            session.Source.Dynamic.All += OnEvent;
            _tracing = true;
            new Thread(() =>
            {
                try { session.Source.Process(); }
                catch (Exception e) { Trace.WriteLine($"ETW: {e.Message}"); }
                _tracing = false;
            })
            { IsBackground = true, Name = "TaskbarStatsNet" }.Start();
        }
        catch (Exception e)
        {
            Trace.WriteLine($"ETW: {e.Message}");
            _tracing = false;
        }
    }

    private void OnEvent(TraceEvent data)
    {
        if (data.ProviderGuid != KernelNetwork) return;
        int id = (int)data.ID;
        bool sent = id is 10 or 26 or 42 or 58;
        if (!sent && id is not (11 or 27 or 43 or 59)) return;
        try
        {
            // The header pid is often not the owner of the socket.
            int pid = Convert.ToInt32(data.PayloadByName("PID"));
            long size = Convert.ToInt64(data.PayloadByName("size"));
            lock (_lock)
            {
                var total = _traffic.GetValueOrDefault(pid);
                _traffic[pid] = sent ? (total.Down, total.Up + size) : (total.Down + size, total.Up);
            }
        }
        catch (Exception e) { Trace.WriteLine($"ETW event: {e.Message}"); }
    }

    private void StopTrace() => _session?.Dispose();
}
