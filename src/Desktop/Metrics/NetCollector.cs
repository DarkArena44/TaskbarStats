using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using TaskbarStats.Mac;

namespace TaskbarStats.Metrics;

internal sealed unsafe partial class NetCollector
{
    private const bool TrafficNeedsRights = false;

    // ---- the network in use ----

    private static NetCollector? _watcher;

    private void WatchNetwork()
    {
        _watcher = this;
        nint store = Native.SCDynamicStoreCreate(0, Native.Key("TaskbarStats"), &NetworkChanged, 0);
        if (store == 0) return;
        nint* patterns = stackalloc nint[2] { Native.Key("State:/Network/Interface/[^/]+/IPv4"), Native.Key("State:/Network/Interface/[^/]+/IPv6") };
        nint list = Native.CFArrayCreate(0, patterns, 2, 0);
        Native.SCDynamicStoreSetNotificationKeys(store, 0, list);
        Native.CFRelease(list);
        Native.SCDynamicStoreSetDispatchQueue(store, Native.dispatch_get_global_queue(0, 0));
    }

    [UnmanagedCallersOnly]
    private static void NetworkChanged(nint store, nint keys, nint context)
    {
        try { _watcher?.OnNetworkChanged(); }
        catch (Exception e) { Trace.WriteLine(e); }
    }

    /// <summary>The adapter whose address a packet to the Internet would carry.</summary>
    private static Adapter? ActiveAdapter()
    {
        byte* target = stackalloc byte[28], local = stackalloc byte[28];
        foreach (int family in (ReadOnlySpan<int>)[Native.Inet, Native.Inet6])
        {
            int socket = Native.socket(family, 2 /* datagrams */, 0);
            if (socket < 0) continue;
            uint length = Address(target, family, 53), size = 28;
            // Nothing is sent: the system only chooses the way.
            bool ok = Native.connect(socket, target, length) == 0 && Native.getsockname(socket, local, &size) == 0;
            _ = Native.close(socket);
            if (ok && Find(local) is { } adapter) return adapter;
        }
        return null;
    }

    /// <summary>1.1.1.1, or the same server for IPv6. Returns the size.</summary>
    private static uint Address(byte* a, int family, int port)
    {
        uint size = family == Native.Inet ? 16u : 28u;
        new Span<byte>(a, (int)size).Clear();
        (a[0], a[1], a[2], a[3]) = ((byte)size, (byte)family, (byte)(port >> 8), (byte)port);
        if (family == Native.Inet) *(uint*)(a + 4) = 0x01010101;
        else ((ReadOnlySpan<byte>)[0x26, 0x06, 0x47, 0, 0x47, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x11, 0x11]).CopyTo(new Span<byte>(a + 8, 16));
        return size;
    }

    private static ReadOnlySpan<byte> Number(byte* address) => address[1] == Native.Inet ? new(address + 4, 4) : new(address + 8, 16);

    private static Adapter? Find(byte* local)
    {
        Native.InterfaceAddress* all;
        if (Native.getifaddrs(&all) != 0) return null;
        try
        {
            string? name = null, mac = null, ip = null;
            uint index = 0;
            for (var a = all; a != null && name is null; a = a->Next)
                if (a->Address != null && a->Address[1] == local[1] && Number(a->Address).SequenceEqual(Number(local))) name = Marshal.PtrToStringUTF8(a->Name);
            if (name is null) return null;
            for (var a = all; a != null; a = a->Next)
            {
                if (a->Address == null || Marshal.PtrToStringUTF8(a->Name) != name) continue;
                byte* s = a->Address;
                if (s[1] == Native.Inet) ip ??= $"{s[4]}.{s[5]}.{s[6]}.{s[7]}";
                else if (s[1] == 18 /* AF_LINK */)
                {
                    index = *(ushort*)(s + 2);
                    var bytes = new ReadOnlySpan<byte>(s + 8 + s[5], s[6]);
                    var text = new StringBuilder();
                    foreach (byte b in bytes) text.Append(text.Length > 0 ? ":" : "").Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    mac = text.Length > 0 ? text.ToString() : null;
                }
            }
            string shown = Ports.TryGetValue(name, out string? port) ? port : name.StartsWith("utun", StringComparison.Ordinal) ? "VPN" : name;
            return new Adapter(name, index, shown, shown, mac ?? "–", ip ?? "–", shown == "Wi-Fi");
        }
        finally { Native.freeifaddrs(all); }
    }

    private static Dictionary<string, string>? _ports;

    /// <summary>"en0" is "Wi-Fi".</summary>
    private static Dictionary<string, string> Ports
    {
        get
        {
            if (_ports is not null) return _ports;
            var ports = new Dictionary<string, string>();
            const string portIs = "Hardware Port: ", deviceIs = "Device: ";
            string port = "";
            foreach (string line in Tool.Run("/usr/sbin/networksetup", "-listallhardwareports").Split('\n'))
                if (line.StartsWith(portIs, StringComparison.Ordinal)) port = line[portIs.Length..];
                else if (line.StartsWith(deviceIs, StringComparison.Ordinal)) ports.TryAdd(line[deviceIs.Length..].Trim(), port);
            return _ports = ports;
        }
    }

    private byte[] _counters = new byte[2048];

    private (long Sent, long Received)? ReadCounters(Adapter adapter)
    {
        int* query = stackalloc int[6] { 4 /* CTL_NET */, 17 /* PF_ROUTE */, 0, 0, 6 /* NET_RT_IFLIST2 */, (int)adapter.Index };
        while (true)
        {
            nint size = _counters.Length;
            fixed (byte* answer = _counters)
                if (Native.sysctl(query, 6, answer, &size, 0, 0) == 0)
                    return size >= 112 && answer[3] == 0x12 /* RTM_IFINFO2 */ ? (*(long*)(answer + 104), *(long*)(answer + 96)) : null;
            if (_counters.Length > 1 << 20) return null;
            _counters = new byte[_counters.Length * 2]; // an adapter with many addresses
        }
    }

    // Never null: the button of the panel opens a Windows setting.
    private static string ReadSsid(Adapter _) => "Wi-Fi";

    // ---- the Internet ----

    /// <summary>A ping needs an outside tool here, whose start would count as latency. The time of a TCP connection does not.</summary>
    private static double? PingLatency() => null;

    private static double? TcpLatency()
    {
        int socket = Native.socket(Native.Inet, 1, 0);
        if (socket < 0) return null;
        try
        {
            int second = 1;
            _ = Native.setsockopt(socket, 6 /* TCP */, 0x20 /* TCP_CONNECTIONTIMEOUT */, &second, 4);
            byte* target = stackalloc byte[16];
            uint size = Address(target, Native.Inet, 443);
            long start = Stopwatch.GetTimestamp();
            return Native.connect(socket, target, size) == 0 ? Stopwatch.GetElapsedTime(start).TotalMilliseconds : null;
        }
        finally { _ = Native.close(socket); }
    }

    private static string? Fetch(string address)
    {
        try
        {
            using var web = Web.Get(address, 10);
            if (web.Status != 200) return null;
            var body = new byte[4096];
            int length = 0, read;
            while ((read = web.Read(body.AsSpan(length))) > 0) length += read;
            return Encoding.UTF8.GetString(body, 0, length);
        }
        catch (Exception e) when (e is IOException or TimeoutException)
        {
            Trace.WriteLine($"Public IP: {e.Message}");
            return null;
        }
    }

    // ---- traffic of the programs ----

    private readonly object _watch = new();
    private bool _watching, _reading;
    private Dictionary<int, (long Down, long Up)> _counted = [];

    /// <summary>It costs a tool started every second or two: only while someone looks at it.</summary>
    public bool Watching
    {
        set
        {
            lock (_watch)
            {
                _watching = value;
                if (!value || _reading) return;
                _reading = true;
            }
            Start(ReadTraffic);
        }
    }

    private static void StartTrace() { }

    private void StopTrace() => Watching = false;

    private void ReadTraffic()
    {
        while (true)
        {
            lock (_watch)
                if (!_watching)
                {
                    _reading = _tracing = false;
                    return;
                }
            try { CountTraffic(); }
            catch (Exception e) { Trace.WriteLine($"Traffic: {e.Message}"); }
            _tracing = true;
            Thread.Sleep(1000);
        }
    }

    /// <summary>The first call only prepares the next one.</summary>
    private void CountTraffic()
    {
        var next = new Dictionary<int, (long Down, long Up)>();
        // "Google Chrome H.1234,5678,910,". Without "-n", it looks up the name of each address, for seconds.
        foreach (string line in Tool.Run("/usr/bin/nettop", "-P", "-x", "-n", "-L", "1", "-J", "bytes_in,bytes_out").Split('\n'))
        {
            var cells = line.Split(',');
            int dot = cells[0].LastIndexOf('.');
            if (cells.Length < 3 || dot < 0 || !int.TryParse(cells[0].AsSpan(dot + 1), out int pid) || !long.TryParse(cells[1], out long down) || !long.TryParse(cells[2], out long up)) continue;
            next[pid] = (down, up);
        }
        if (next.Count == 0) return;
        if (_tracing)
            foreach (var (pid, (down, up)) in next)
            {
                var before = _counted.GetValueOrDefault(pid);
                if (down > before.Down) CountTraffic(pid, down - before.Down, sent: false);
                if (up > before.Up) CountTraffic(pid, up - before.Up, sent: true);
            }
        _counted = next;
    }
}
