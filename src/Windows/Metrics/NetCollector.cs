using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace TaskbarStats.Metrics;

internal sealed unsafe partial class NetCollector
{
    private const bool TrafficNeedsRights = true;
    private const uint Target = 0x01010101; // 1.1.1.1

    private static readonly Guid KernelNetwork = new("7DD42A49-5329-4832-8DFD-43D979153A88");
    private static NetCollector? _current;
    private nint _echo;
    private ulong _session;

    private void WatchNetwork()
    {
        _current = this;
        nint handle;
        _ = Native.NotifyUnicastIpAddressChange(0, &OnAddressChange, 0, 0, &handle);
    }

    [UnmanagedCallersOnly]
    private static void OnAddressChange(nint context, nint row, int kind)
    {
        // 1 = added, 2 = removed. The others only change a detail.
        if (kind is 1 or 2) _current?.OnNetworkChanged();
        else if (_current is { } net) net._networkChanged = true;
    }

    private static uint* TargetAddress(uint* sockaddr, ushort port)
    {
        sockaddr[0] = 2 /* AF_INET */ | (uint)IPAddress.HostToNetworkOrder((short)port) << 16;
        (sockaddr[1], sockaddr[2], sockaddr[3]) = (Target, 0, 0);
        return sockaddr;
    }

    /// <summary>The adapter Windows uses to reach the Internet.</summary>
    private static Adapter? ActiveAdapter()
    {
        var address = stackalloc uint[4];
        uint index;
        if (Native.GetBestInterfaceEx((byte*)TargetAddress(address, 53), &index) != 0) index = 0;

        uint size = 16 << 10;
        while (true)
        {
            byte* buffer = (byte*)NativeMemory.Alloc(size);
            try
            {
                // Without anycast, multicast and DNS addresses, with gateways.
                uint error = Native.GetAdaptersAddresses(0, 0x2 | 0x4 | 0x8 | 0x80, 0, buffer, &size);
                if (error == 111 /* ERROR_BUFFER_OVERFLOW */) continue;
                if (error != 0) return null;
                byte* found = null;
                for (byte* a = buffer; a != null; a = *(byte**)(a + 8))
                {
                    if (*(int*)(a + 104) != 1 /* up */ || *(int*)(a + 100) == 24 /* loopback */) continue;
                    if (index != 0 && *(uint*)(a + 4) == index)
                    {
                        found = a;
                        break;
                    }
                    if (found == null && *(nint*)(a + 208) != 0) found = a; // it has a gateway
                }
                return found == null ? null : Describe(found);
            }
            finally { NativeMemory.Free(buffer); }
        }
    }

    private static Adapter Describe(byte* a)
    {
        int length = Math.Min(8, *(int*)(a + 88));
        var mac = new StringBuilder();
        for (int i = 0; i < length; i++) mac.Append(i == 0 ? "" : ":").Append(a[80 + i].ToString("x2"));
        string ip = "–";
        for (byte* u = *(byte**)(a + 24); u != null && ip == "–"; u = *(byte**)(u + 8))
        {
            byte* address = *(byte**)(u + 16);
            if (*(ushort*)address == 2 /* AF_INET */) ip = new IPAddress(*(uint*)(address + 4)).ToString();
        }
        return new Adapter(
            Marshal.PtrToStringAnsi(*(nint*)(a + 16)) ?? "", *(uint*)(a + 4), new string(*(char**)(a + 72)), Hardware.Clean(new string(*(char**)(a + 64))),
            length > 0 ? mac.ToString() : "–", ip, IsWifi: *(int*)(a + 100) == 71);
    }

    private static (long Sent, long Received)? ReadCounters(Adapter adapter)
    {
        byte* row = stackalloc byte[1352]; // MIB_IF_ROW2
        Unsafe.InitBlock(row, 0, 1352);
        *(uint*)(row + 8) = adapter.Index;
        return Native.GetIfEntry2(row) == 0 ? (*(long*)(row + 1280), *(long*)(row + 1208)) : null;
    }

    private double? PingLatency()
    {
        if (_echo is 0 or -1) _echo = Native.IcmpCreateFile();
        if (_echo is 0 or -1) return null;
        byte* data = stackalloc byte[32], reply = stackalloc byte[256];
        for (int i = 0; i < 32; i++) data[i] = (byte)('a' + i % 23);
        long start = Stopwatch.GetTimestamp();
        uint count = Native.IcmpSendEcho(_echo, Target, data, 32, null, reply, 256, 1000);
        return count > 0 && *(uint*)(reply + 4) == 0 ? Stopwatch.GetElapsedTime(start).TotalMilliseconds : null;
    }

    private bool _sockets;

    /// <summary>Some networks drop ping: the time of a TCP connection is close enough.</summary>
    private double? TcpLatency()
    {
        if (!_sockets)
        {
            byte* information = stackalloc byte[512];
            if (Native.WSAStartup(0x202, information) != 0) return null;
            _sockets = true;
        }
        nint socket = Native.socket(2, 1, 6);
        if (socket == -1) return null;
        try
        {
            uint yes = 1;
            _ = Native.ioctlsocket(socket, unchecked((int)0x8004667E) /* FIONBIO */, &yes);
            var address = stackalloc uint[4];
            long start = Stopwatch.GetTimestamp();
            _ = Native.connect(socket, (byte*)TargetAddress(address, 443), 16);
            nint* done = stackalloc nint[65], failed = stackalloc nint[65]; // fd_set
            (done[0], done[1], failed[0], failed[1]) = (1, socket, 1, socket);
            int* timeout = stackalloc int[2] { 1, 0 };
            return Native.select(0, null, done, failed, timeout) > 0 && (int)done[0] == 1 ? Stopwatch.GetElapsedTime(start).TotalMilliseconds : null;
        }
        finally { _ = Native.closesocket(socket); }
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
        catch (IOException e)
        {
            Debug.WriteLine($"Public IP: {e.Message}");
            return null;
        }
    }

    private static string? ReadSsid(Adapter adapter)
    {
        if (!Guid.TryParse(adapter.Id, out Guid guid)) return null;
        nint handle;
        uint version, size;
        try
        {
            if (Native.WlanOpenHandle(2, 0, &version, &handle) != 0) return null;
        }
        catch (DllNotFoundException) { return null; }
        byte* data = null;
        try
        {
            // wlan_intf_opcode_current_connection; WLAN_CONNECTION_ATTRIBUTES: SSID length at 520, then 32 bytes.
            if (Native.WlanQueryInterface(handle, &guid, 7, 0, &size, &data, 0) != 0 || size < 556) return null;
            int length = Math.Clamp(*(int*)(data + 520), 0, 32);
            return length == 0 ? null : Encoding.UTF8.GetString(data + 524, length);
        }
        finally
        {
            if (data != null) Native.WlanFreeMemory(data);
            _ = Native.WlanCloseHandle(handle, 0);
        }
    }

    private const int PropertiesSize = 120 + 2 * 64;

    /// <summary>EVENT_TRACE_PROPERTIES of our session, whose name follows.</summary>
    private static byte* Properties(byte* p)
    {
        Unsafe.InitBlock(p, 0, PropertiesSize);
        *(int*)p = PropertiesSize;
        *(int*)(p + 40) = 1;       // time by the performance counter
        *(int*)(p + 44) = 0x20000; // WNODE_FLAG_TRACED_GUID
        *(int*)(p + 48) = 64;      // KB of a buffer
        *(int*)(p + 64) = 0x100;   // EVENT_TRACE_REAL_TIME_MODE
        *(int*)(p + 68) = 1;       // second between two readings
        *(int*)(p + 116) = 120;
        return p;
    }

    private void StartTrace()
    {
        if (Native.IsUserAnAdmin() == 0) return;
        const string name = "TaskbarStatsNet";
        byte* properties = stackalloc byte[PropertiesSize];
        ulong session;
        fixed (char* n = name)
        {
            uint error = Native.StartTraceW(&session, n, Properties(properties));
            if (error == 183 /* ERROR_ALREADY_EXISTS */)
            {
                // Left by a copy that was ended.
                _ = Native.ControlTraceW(0, n, Properties(properties), 1 /* STOP */);
                error = Native.StartTraceW(&session, n, Properties(properties));
            }
            if (error != 0) return;
            _session = session;
            var provider = KernelNetwork;
            if (Native.EnableTraceEx2(session, &provider, 1, 4 /* informational */, 0x10 | 0x20 /* IPv4, IPv6 */, 0, 0, 0) != 0)
            {
                StopTrace();
                return;
            }
        }
        _tracing = true;
        Start(() =>
        {
            byte* file = stackalloc byte[448]; // EVENT_TRACE_LOGFILEW
            Unsafe.InitBlock(file, 0, 448);
            fixed (char* n = name)
            {
                *(char**)(file + 8) = n;
                *(uint*)(file + 28) = 0x10000100; // EVENT_RECORD, REAL_TIME
                *(delegate* unmanaged<byte*, void>*)(file + 424) = &OnEvent;
                ulong trace = Native.OpenTraceW(file);
                if (trace != ulong.MaxValue)
                {
                    _ = Native.ProcessTrace(&trace, 1, 0, 0);
                    _ = Native.CloseTrace(trace);
                }
            }
            _tracing = false;
        });
    }

    [UnmanagedCallersOnly]
    private static void OnEvent(byte* e)
    {
        if (*(Guid*)(e + 24) != KernelNetwork) return;
        int id = *(ushort*)(e + 40);
        bool sent = id is 10 or 26 or 42 or 58;
        if ((!sent && id is not (11 or 27 or 43 or 59)) || *(ushort*)(e + 86) < 8) return;
        // The header pid is often not the owner of the socket.
        uint* data = *(uint**)(e + 96);
        _current?.CountTraffic((int)data[0], data[1], sent);
    }

    private void StopTrace()
    {
        if (_session == 0) return;
        byte* properties = stackalloc byte[PropertiesSize];
        _ = Native.ControlTraceW(_session, null, Properties(properties), 1);
        _session = 0;
    }
}
