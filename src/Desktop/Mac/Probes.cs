using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace TaskbarStats.Mac;

/// <summary>
/// Values that macOS only gives through interfaces without documentation, so a new version may break them.
/// They are read, or first tried, in a second process: if it falls, the app just shows "–".
/// </summary>
internal static unsafe class Probes
{
    public static int Run(string name)
    {
        double[]? values = name switch { "smart" => Smart(), "frequency" => TryFrequencies(), _ => null };
        if (values is null) return 1;
        Console.WriteLine(string.Join(' ', values.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        return 0;
    }

    /// <summary>Null when the probe found nothing or fell.</summary>
    public static double[]? Ask(string name)
    {
        string answer = Metrics.Machine.Run(Environment.ProcessPath!, "--probe", name).Trim();
        return answer == "" ? null : answer.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
    }

    // ---- health of the drive ----

    /// <summary>Bytes read, bytes written, temperature, health.</summary>
    private static double[]? Smart()
    {
        foreach (uint service in Native.ServicesWith("NVMe SMART Capable"))
        {
            // kIONVMeSMARTUserClientTypeID, kIOCFPlugInInterfaceID
            nint type = Native.CFUUIDGetConstantUUIDWithBytes(0, 0xAA, 0x0F, 0xA6, 0xF9, 0xC2, 0xD6, 0x45, 0x7F, 0xB1, 0x0B, 0x59, 0xA1, 0x32, 0x53, 0x29, 0x2F),
                plug = Native.CFUUIDGetConstantUUIDWithBytes(0, 0xC2, 0x44, 0xE8, 0x58, 0x10, 0x9C, 0x11, 0xD4, 0x91, 0xD4, 0x00, 0x50, 0xE4, 0xC6, 0x42, 0x6F);
            if (Native.IOCreatePlugInInterfaceForService(service, type, plug, out nint plugin, out _) != 0 || plugin == 0) continue;
            // kIONVMeSMARTInterfaceID, given as its 16 bytes
            var id = new Id(0xCCD1DB19, 0xFD9A, 0x4DAF, 0xBF, 0x95, 0x12, 0x45, 0x4B, 0x23, 0x0A, 0xB6);
            nint smart = 0;
            var query = (delegate* unmanaged<nint, Id, nint*, int>)(*(nint**)plugin)[1];
            if (query(plugin, id, &smart) != 0 || smart == 0) continue;
            byte* log = stackalloc byte[512];
            new Span<byte>(log, 512).Clear();
            // reserved, QueryInterface, AddRef, Release, version and revision, SMARTReadData
            var read = (delegate* unmanaged<nint, byte*, int>)(*(nint**)smart)[5];
            if (read(smart, log) != 0) continue;
            double kelvin = *(ushort*)(log + 1);
            return [*(ulong*)(log + 32) * 512_000.0, *(ulong*)(log + 48) * 512_000.0, kelvin - 273, Math.Max(0, 100 - log[5])];
        }
        return null;
    }

    /// <summary>A CFUUIDBytes: the bytes in reading order.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Id(uint a, ushort b, ushort c, byte d, byte e, byte f, byte g, byte h, byte i, byte j, byte k)
    {
        private readonly uint _a = BitConverter.IsLittleEndian ? System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(a) : a;
        private readonly ushort _b = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(b), _c = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(c);
        private readonly byte _d = d, _e = e, _f = f, _g = g, _h = h, _i = i, _j = j, _k = k;
    }

    private static double[]? TryFrequencies()
    {
        if (Frequencies.Open() is not { } reader) return null;
        reader.Read();
        Thread.Sleep(200);
        return reader.Read() is { } f ? [f.Efficiency, f.Performance, f.All] : null;
    }
}

/// <summary>Speed of Apple processors, from the time that each core has spent in each of its states.</summary>
internal sealed class Frequencies
{
    private const string IOReport = "/usr/lib/libIOReport.dylib";
    [DllImport(IOReport)] private static extern nint IOReportCopyChannelsInGroup(nint group, nint subgroup, ulong a, ulong b, ulong c);
    [DllImport(IOReport)] private static extern nint IOReportCreateSubscription(nint a, nint channels, out nint subscribed, ulong b, nint c);
    [DllImport(IOReport)] private static extern nint IOReportCreateSamples(nint subscription, nint channels, nint a);
    [DllImport(IOReport)] private static extern nint IOReportCreateSamplesDelta(nint before, nint after, nint a);
    [DllImport(IOReport)] private static extern nint IOReportChannelGetSubGroup(nint channel);
    [DllImport(IOReport)] private static extern nint IOReportChannelGetChannelName(nint channel);
    [DllImport(IOReport)] private static extern int IOReportStateGetCount(nint channel);
    [DllImport(IOReport)] private static extern nint IOReportStateGetNameForIndex(nint channel, int index);
    [DllImport(IOReport)] private static extern long IOReportStateGetResidency(nint channel, int index);

    private nint _subscription, _channels, _before;
    private double[] _efficiency = [], _performance = [];

    /// <summary>Null where there is nothing to read: Intel processors and virtual machines.</summary>
    public static Frequencies? Open()
    {
        var reader = new Frequencies();
        foreach (uint device in Native.Services("AppleARMIODevice"))
        {
            if (Native.Name(device) == "pmgr")
            {
                reader._efficiency = Native.Property(device, "voltage-states1-sram", Table);
                reader._performance = Native.Property(device, "voltage-states5-sram", Table);
            }
            Native.IOObjectRelease(device);
        }
        if (reader._performance.Length == 0) return null;
        nint channels = IOReportCopyChannelsInGroup(Native.Key("CPU Stats"), Native.Key("CPU Core Performance States"), 0, 0, 0);
        if (channels == 0) return null;
        reader._channels = Native.CFDictionaryCreateMutableCopy(0, 0, channels);
        Native.CFRelease(channels);
        reader._subscription = IOReportCreateSubscription(0, reader._channels, out _, 0, 0);
        return reader._subscription == 0 ? null : reader;
    }

    /// <summary>Pairs of frequency and voltage; in Hz, or in kHz since the M4.</summary>
    private static double[] Table(nint data)
    {
        var bytes = Native.Data(data);
        var all = Enumerable.Range(0, bytes.Length / 8).Select(i => (double)BitConverter.ToUInt32(bytes, i * 8)).Where(f => f > 0).ToArray();
        return all.Length == 0 ? [] : all.Select(f => f / (all.Max() > 1e8 ? 1e6 : 1e3)).ToArray();
    }

    /// <summary>In MHz, since the previous call. Null the first time, or when the states do not match the table.</summary>
    public (double Efficiency, double Performance, double All)? Read()
    {
        nint now = IOReportCreateSamples(_subscription, _channels, 0);
        if (now == 0) return null;
        nint before = _before;
        _before = now;
        if (before == 0) return null;
        nint delta = IOReportCreateSamplesDelta(before, now, 0);
        Native.CFRelease(before);
        if (delta == 0) return null;
        var efficiency = new List<double>();
        var performance = new List<double>();
        try
        {
            nint items = Native.CFDictionaryGetValue(delta, Native.Key("IOReportChannels"));
            for (nint i = 0; items != 0 && i < Native.CFArrayGetCount(items); i++)
            {
                nint channel = Native.CFArrayGetValueAtIndex(items, i);
                if (Native.Text(IOReportChannelGetSubGroup(channel)) != "CPU Core Performance States") continue;
                bool slow = Native.Text(IOReportChannelGetChannelName(channel))?.StartsWith('E') == true;
                if (Speed(channel, slow ? _efficiency : _performance) is not { } speed) return null;
                (slow ? efficiency : performance).Add(speed);
            }
        }
        finally { Native.CFRelease(delta); }
        if (performance.Count == 0) return null;
        return (efficiency.DefaultIfEmpty().Average(), performance.Average(), efficiency.Concat(performance).Average());
    }

    private static double? Speed(nint channel, double[] table)
    {
        double time = 0, sum = 0;
        int state = 0;
        for (int i = 0; i < IOReportStateGetCount(channel); i++)
        {
            if (Native.Text(IOReportStateGetNameForIndex(channel, i)) is "IDLE" or "DOWN" or "OFF") continue;
            if (state >= table.Length) return null;
            double spent = IOReportStateGetResidency(channel, i);
            time += spent;
            sum += spent * table[state++];
        }
        if (state != table.Length) return null;
        return time > 0 ? sum / time : table[0]; // asleep all the time
    }
}
